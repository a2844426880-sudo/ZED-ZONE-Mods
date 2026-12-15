using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedTitanMech
{
    internal sealed class TitanGrenadeProjectile
    {
        public Vector2 StartPos;
        public Vector2 TargetPos;
        public float Elapsed;
        public float Duration;
        public SByte ZLevel;
        public GameObject VisualGo;
        public LineRenderer Trail;
        public GameObject HeadGo;
        public bool IsAcidMortar;
        public bool VisualOnly;
        public int RenderLayer;
        public int SortLayerId;
        public int AboveOrder;
        public float WorldZ;
    }

    internal sealed class TitanAcidPool
    {
        public Vector2 Center;
        public float Remaining;
        public float TickTimer;
        public SByte ZLevel;
        public bool VisualOnly;
        public GameObject VisualGo;
        public LineRenderer RingLr;
    }

    internal sealed class TitanSwarmMissile
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Remaining;
        public float Speed;
        public BasicCharacterController Target;
        public SByte ZLevel;
        public bool VisualOnly;
        public GameObject VisualGo;
        public LineRenderer Trail;
        public GameObject HeadGo;
        public List<Vector2> TrailPts;
        public int RenderLayer;
        public int SortLayerId;
        public int AboveOrder;
        public float WorldZ;
    }

    internal sealed class TitanFadeLineFX
    {
        public float Remaining;
        public float Duration;
        public Color StartCol;
        public Color EndCol;
        public GameObject Go;
        public LineRenderer Lr;
    }

    public sealed class TitanMechAttachment : MonoBehaviour
    {
        private struct LegRig
        {
            public Transform Thigh;
            public Transform Shin;
            public Transform Foot;
            public float SideSign;
        }

        private struct ShieldSubmeshPart
        {
            public Transform Node;
            public Vector3[] LocalVerts;
            public int[] LocalTris;
        }

        private sealed class HitSubmeshPart
        {
            public Transform Node;
            public string NodeName;
            public Vector3[] LocalVerts;
            public int[] SingleTris;
            public Vector2[] Projected2D;
            public float MinX, MaxX, MinY, MaxY;
        }

        private static readonly Dictionary<IntPtr, TitanMechAttachment> ActiveByVehiclePtr = new Dictionary<IntPtr, TitanMechAttachment>();
        internal const string MechPersistPrefix = "ZED_TITAN_MECH:";

        private static GameObject _cachedExplosionPrefab;
        private static bool _searchedExplosionPrefab;
        private static GameObject _cachedHeavyBulletPrefab;
        private static bool _searchedHeavyBulletPrefab;
        private static Material _cachedTracerMat;
        private static Texture2D _cachedTracerWhiteTex;
        private static Sprite _projectileGlowSprite;
        private static readonly Dictionary<IntPtr, BasicVehicle> ActiveTitanBullets = new Dictionary<IntPtr, BasicVehicle>(128);

        private BasicVehicle _vehicle;
        private string _liveryId = "wasteland_olive";
        private bool _bound;
        private bool _mechHeadlightsOn;
        private int _lastHeadlightHotkeyFrame = -1;
        internal bool IsEngineRunning { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; } = true;
        internal const float ArmorDisableHpFloor = 1f;
        internal const float FieldRepairMaxRatio = 0.50f;
        internal const float FieldRepairRestoreRatio = 0.15f;
        internal const int FieldRepairIronCost = 4;
        private float _lastEngineOffWarnAt = -10f;
        private bool _wasArmorDisabled;
        private float _nextDisabledSmokeAt;
        private float _lastDisabledWarnAt = -10f;
        internal bool IsArmorDisabled { [HideFromIl2Cpp] get => _vehicle != null && CurrentHullHp <= 1.5f; }

        private float _reactorFuel = 1000f;
        private bool _fuelInitializedFromLoadout;
        private bool _lowFuelWarned;
        private float _lastFuelWarnAt = -10f;
        private float _nextFuelPersistAt;
        internal float MaxReactorFuel { [HideFromIl2Cpp] get => TitanPowerFuelSystem.GetMaxReactorFuel(Loadout?.CoreId); }
        internal float ReactorFuel { [HideFromIl2Cpp] get => _reactorFuel; }
        internal float ReactorFuelRatio { [HideFromIl2Cpp] get => MaxReactorFuel > 1f ? Mathf.Clamp01(_reactorFuel / MaxReactorFuel) : 0f; }
        internal bool IsFuelDepleted { [HideFromIl2Cpp] get => _reactorFuel <= 0.1f; }
        internal Vector2 TorsoDirWorld2D { [HideFromIl2Cpp] get => _torsoDirWorld2D; }

        private GameObject _chestLamp3dL;
        private GameObject _chestLamp3dR;
        private Material _chestLampOnMat;
        private Mesh _chestLampDiscMesh;

        private float _lastRenderLegYaw = -999f;
        private Vector2 _lastRenderTorsoDir = Vector2.zero;
        private float _lastRenderWalkPhase = -1f;
        private float _lastRenderGaitAmp = -1f;
        private float _lastRenderStompPhase = -1f;
        private float _lastRenderRecoil = -1f;
        private float _lastRenderMgSpin = -1f;
        private float _lastRenderDirtyTime = -10f;
        private bool _forceRenderDirty = true;
        private bool _hasRenderedInitialFrame;
        private bool _offscreenSleeping;

        private readonly List<Renderer> _origCarRenderers = new List<Renderer>(16);
        private readonly List<MeshRenderer> _mechRenderers = new List<MeshRenderer>(16);

        private Transform _mechRoot;
        private Transform _pelvisNode;
        private Transform _torsoNode;
        private Transform _rightMgBodyNode;
        private Transform _rightMgBarrelsPivot;
        private LegRig _legL;
        private LegRig _legR;

        private Material _mechMat;
        private Material _quadMat;
        private GameObject _audioRigGo;
        private AudioSource _mechAudio;
        private AudioSource _reactorAudio;
        private AudioSource _servoAudio;
        private AudioSource _trackRollAudio;
        private AudioSource _railgunChargeAudio;
        private AudioSource _flamerLoopAudio;
        private AudioSource _empShieldAudio;
        private bool _railgunFullLockPlayed;
        private bool _flamerFiringActive;
        private float _flamerStopHoldTimer;
        private float _lastFortressArmorSfxAt = -10f;
        private float _lastReconCritSfxAt = -10f;
        private float _lastNaniteRepairSfxAt = -10f;
        private bool _wasNanoRepairing;
        private const int VulcanVoiceCount = 10;
        private GameObject _vulcanAudioBankGo;
        private readonly List<AudioSource> _vulcanVoices = new List<AudioSource>(VulcanVoiceCount);
        private int _vulcanVoiceCursor;

        private Vector2 _prevTorsoDir2D = Vector2.zero;
        private float _prevLegYawDeg = -35f;
        private bool _servoTrackingPrimed;
        private float _servoLoad;
        private float _servoChassisBias;

        private CapsuleCollider2D _ballisticHitCollider;
        private float _lastArmorImpactJoltTime = -10f;

        private GameObject _spotGoL;
        private GameObject _spotGoR;
        private Light2D _spotL;
        private Light2D _spotR;
        private float _headlightBaseIntensity = 0.25f;
        private float _nextSpotlightRetryTime = -1f;

        private Vector3 _mechValidScale = Vector3.one;
        private float _origOrtho = 2.6f;
        private Vector3 _origQuadScale = Vector3.one;
        private Vector3 _origCamLocalPos = new Vector3(4f, 4f, 0f);
        private Vector3 _targetCamLocalPos = new Vector3(10f, 10f, 0f);
        private float _targetOrtho = 5.70f;
        private Vector3 _targetQuadScale = Vector3.one;
        private RenderTexture _mechRt;

        private float _legYawDeg = -35f;
        private Vector2 _legDirWorld2D = new Vector2(1f, -0.7f).normalized;
        private Vector2 _torsoDirWorld2D = new Vector2(1f, -0.7f).normalized;
        private float _walkPhase;
        private float _gaitAmp;
        private Vector2 _desiredMoveVel = Vector2.zero;
        private Vector2 _currentMoveVel = Vector2.zero;
        private float _lastPostFixedTime = -10f;
        private int _prevStepHalf = -1;
        private float _mgSpinDeg;
        private float _fireCooldown;
        private float _recoilOffset;
        private float _trampleTick;
        private float _isFiringUiTimer;

        internal int SpeedGear = 2;
        internal float GrenadeCooldown;
        internal float StompCooldown;
        internal string MoveStateLabel = "驻停待命";
        internal Vector2Int LastDesignedCargoSize = new Vector2Int(12, 16);
        internal Vector2Int LastActualCargoSize = new Vector2Int(12, 16);
        internal bool LastCargoShrinkClamped;
        internal TitanLoadoutState Loadout { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; } = new TitanLoadoutState();

        internal float CurrentHullHp
        {
            [HideFromIl2Cpp]
            get => (_vehicle != null && _vehicle.bodyworkData != null)
                ? _vehicle.bodyworkData.hp
                : (_vehicle != null ? _vehicle.vehicleBodyWorkHP : 0f);
        }

        internal float MaxHullHp
        {
            [HideFromIl2Cpp]
            get => TitanModularCatalog.GetTorsoMaxHp(Loadout != null ? Loadout.TorsoId : "torso_standard");
        }

        internal float MaxCoreEnergy
        {
            [HideFromIl2Cpp]
            get => (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal)) ? 150f : 100f;
        }
        internal float CoreEnergy = 100f;

        [HideFromIl2Cpp]
        internal string GetLiveryId() => _liveryId;
        [HideFromIl2Cpp]
        internal BasicVehicle GetVehicle() => _vehicle;
        internal BasicVehicle Vehicle { [HideFromIl2Cpp] get => _vehicle; }
        [HideFromIl2Cpp]
        internal bool IsHeadlightsOn() => _mechHeadlightsOn;
        [HideFromIl2Cpp]
        internal float GetCurrentGearSpeed()
        {
            float baseSpd;
            if (Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal))
            {
                baseSpd = SpeedGear == 1 ? 3.4f : (SpeedGear == 3 ? 6.8f : 5.0f);
            }
            else
            {
                baseSpd = SpeedGear == 1 ? 2.8f : (SpeedGear == 3 ? 5.4f : ZedTitanMechPlugin.CfgWalkSpeed.Value);
            }
            float torsoMul = 1.0f;
            if (Loadout != null)
            {
                if (string.Equals(Loadout.TorsoId, "torso_fortress", StringComparison.Ordinal)) torsoMul = 0.88f;
                else if (string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal)) torsoMul = 1.25f;
            }
            return baseSpd * torsoMul;
        }
        [HideFromIl2Cpp]
        internal float GetCurrentActualSpeed() => _currentMoveVel.magnitude;
        [HideFromIl2Cpp]
        internal bool IsFiringOrBusy() => _isFiringUiTimer > 0f || _pendingSalvoShots > 0 || _stompPhase > 0.001f || _ramChargeTimer > 0f || _jetLeapTimer > 0f || IsChainsawSawing;

        private float _stompPhase;
        private bool _stompTriggeredImpact;
        private int _pendingSalvoShots;
        private float _salvoShotTimer;
        private Vector2 _salvoAimWorld2D;
        private string _pendingSalvoKind = "left_grenade";
        private int _pendingSalvoTotal = 6;
        private bool _pendingSalvoVisualOnly;

        // Multiplayer remote/puppet state & throttled sync cache
        private bool _applyingNetState;
        private bool _hasRemoteNetPose;
        private float _remoteLegYawDeg = -35f;
        private Vector2 _remoteTorsoDir2D = new Vector2(1f, -0.7f).normalized;
        private float _remoteWalkPhase;
        private float _remoteGaitAmp;
        private float _remoteStompPhase;
        private float _remoteRecoilOffset;
        private float _remoteMgSpinDeg;
        private int _remoteFlagsBitmask;
        private float _lastRemotePoseRxTime = -10f;
        private float _nextNetPoseSendAt;
        private float _lastSentNetPoseAt = -10f;
        private float _lastSentLegYaw = -999f;
        private Vector2 _lastSentTorsoDir = Vector2.zero;
        private float _lastSentWalkPhase = -1f;
        private float _lastSentGaitAmp = -1f;
        private float _lastSentStompPhase = -1f;
        private int _lastSentFlags = -1;
        private float _nextNetFlamerActAt;
        private int _remotePrevStepHalf = -1;
        private bool _remotePrevSawing;
        private float _remoteJetTrailTick;

        private readonly List<TitanGrenadeProjectile> _activeGrenades = new List<TitanGrenadeProjectile>(8);
        private readonly List<TitanAcidPool> _activeAcidPools = new List<TitanAcidPool>(8);
        private readonly List<TitanSwarmMissile> _activeSwarmMissiles = new List<TitanSwarmMissile>(16);
        private readonly List<TitanFadeLineFX> _activeFadeLines = new List<TitanFadeLineFX>(12);

        private readonly Dictionary<string, MeshFilter> _nodeMeshFilters = new Dictionary<string, MeshFilter>(StringComparer.Ordinal);
        private readonly Dictionary<string, MeshRenderer> _nodeMeshRenderers = new Dictionary<string, MeshRenderer>(StringComparer.Ordinal);
        private readonly Dictionary<string, TitanPartNodeGeometry> _tempLoadoutNodes = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
        private readonly Dictionary<string, TitanPartNodeGeometry> _activeNodeGeoms = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Material> _hdPartMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly Dictionary<string, Color32[]> _customPartLayers = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _customPartTexOff = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _customPartTexOn = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly Dictionary<string, Material> _customPartMatOff = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly Dictionary<string, Material> _customPartMatOn = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly HashSet<string> _attemptedDiskPaintParts = new HashSet<string>(StringComparer.Ordinal);
        private string _loadedCustomPaintUid = "";

        private const float RailgunChargeMaxTime = 2.0f;
        private const float RailgunOverloadMaxTime = 4.0f;
        private const float RailgunOverheatLockSec = 10.0f;

        private float _empShieldTimer;
        private float _ramChargeTimer;
        private Vector2 _ramDirWorld2D = Vector2.right;
        private readonly Dictionary<IntPtr, float> _ramHitCooldowns = new Dictionary<IntPtr, float>();
        private float _jetLeapTimer;
        private Vector2 _jetLeapDir = Vector2.right;
        private float _jetTrailTick;
        private float _railgunHoldTime;
        private float _railgunOverheatTimer;
        private float _lastRailgunWarnToastAt = -10f;
        private float _lastNanoRepairActiveAt = -10f;

        internal bool RailgunCharging { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }
        internal bool RailgunOverheated { [HideFromIl2Cpp] get => _railgunOverheatTimer > 0.001f; }
        internal float RailgunOverheatRemaining { [HideFromIl2Cpp] get => _railgunOverheatTimer; }
        internal float RailgunChargeRatio { [HideFromIl2Cpp] get => RailgunCharging ? Mathf.Clamp01(_railgunHoldTime / RailgunChargeMaxTime) : 0f; }
        internal float RailgunOverloadRatio
        {
            [HideFromIl2Cpp]
            get
            {
                if (_railgunOverheatTimer > 0.001f)
                    return Mathf.Clamp01(_railgunOverheatTimer / RailgunOverheatLockSec);
                if (RailgunCharging && _railgunHoldTime > RailgunChargeMaxTime)
                    return Mathf.Clamp01((_railgunHoldTime - RailgunChargeMaxTime) / (RailgunOverloadMaxTime - RailgunChargeMaxTime));
                return 0f;
            }
        }
        internal float EmpShieldRemaining { [HideFromIl2Cpp] get => _empShieldTimer; }
        internal float RamChargeRemaining { [HideFromIl2Cpp] get => _ramChargeTimer; }
        internal float JetLeapRemaining { [HideFromIl2Cpp] get => _jetLeapTimer; }
        internal int PendingSalvoShots { [HideFromIl2Cpp] get => _pendingSalvoShots; }
        internal int PendingSalvoTotal { [HideFromIl2Cpp] get => _pendingSalvoTotal; }
        internal float FireCooldownRemaining { [HideFromIl2Cpp] get => _fireCooldown; }
        internal bool IsNanoRepairingNow { [HideFromIl2Cpp] get => (Time.unscaledTime - _lastNanoRepairActiveAt) <= 0.35f; }

        internal float ChainsawTemp { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }
        internal bool ChainsawOverheated { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }
        internal bool IsChainsawSawing { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }
        private float _nextSawTickAt;
        private float _sawCutLoadUntil;
        private float _nextSawNoiseAt;
        private float _nextOverheatSmokeAt;
        private float _lastSawOverheatToastAt = -10f;
        private int _sawHitCounter;
        private int _flamerHitCounter;
        private float _trackDustDistAccum;
        private int _trackThrottleSign;
        private Vector3 _lastTrackTracePos;
        private bool _hasTrackTracePos;
        private readonly Dictionary<IntPtr, float> _acidMeltUntilByCharPtr = new Dictionary<IntPtr, float>(32);
        private float _lastDamagedAt = -20f;
        private bool _ammoDirty;
        private float _nextAmmoPersistAt;
        private float _lastWarnToastAt = -10f;

        private static readonly List<TitanMechAttachment> _sharedActiveCache = new List<TitanMechAttachment>(8);
        [HideFromIl2Cpp]
        internal static List<TitanMechAttachment> GetAllActiveMechs()
        {
            PruneAndCollect(_sharedActiveCache);
            return _sharedActiveCache;
        }

        private float _stompRippleElapsed;
        private int _stompRippleStage;
        private Vector2 _stompRippleCenter;
        private float _stompRippleSeedDeg;

        private GameObject _headingChevronGo;
        private LineRenderer _headingChevronLr;

        private GameObject _vulcanFxRootGo;
        private GameObject _vulcanMuzzleRigGo;
        private ParticleSystem _vulcanSmokePs;
        private ParticleSystemRenderer _vulcanSmokePsRenderer;
        private readonly List<ParticleSystem> _vulcanFlameSystems = new List<ParticleSystem>(4);
        private readonly List<ParticleSystemRenderer> _vulcanFlameRenderers = new List<ParticleSystemRenderer>(4);
        private GameObject _vulcanImpactRigGo;
        private readonly List<ParticleSystem> _vulcanImpactSystems = new List<ParticleSystem>(4);
        private readonly List<ParticleSystemRenderer> _vulcanImpactRenderers = new List<ParticleSystemRenderer>(4);
        private ParticleSystem _fallbackImpactSparkPs;
        private ParticleSystemRenderer _fallbackImpactSparkPsRenderer;
        private Light2D _vulcanMuzzleLight;
        private float _baseGunLightIntensity = 0.80f;
        private float _currentGunLightPeak = 0.80f;
        private float _gunLightFadeDuration = 0.15f;
        private float _muzzleLightTimer;

        private Texture2D _fallbackPuffTex;
        private Material _fallbackPuffMat;

        private readonly List<ShieldSubmeshPart> _shieldParts = new List<ShieldSubmeshPart>(16);
        private readonly List<HitSubmeshPart> _hitParts = new List<HitSubmeshPart>(16);
        private int _hitProjCacheFrame = -1;
        private float _hitAabbMinX, _hitAabbMaxX, _hitAabbMinY, _hitAabbMaxY;
        private float _lastBroadphaseSyncTime = -10f;
        private CapsuleDirection2D _lastBroadphaseDir = (CapsuleDirection2D)(-1);
        private GameObject _distortionShieldGo;
        private MeshFilter _distortionShieldMf;
        private MeshRenderer _distortionShieldMr;
        private Mesh _distortionShieldMesh;
        private Material _distortionShieldMat;
        private Texture _cachedManualBlitTex;
        private Il2CppStructArray<Vector3> _shieldVertBuffer;
        private Il2CppStructArray<Vector2> _shieldUvBuffer;
        private int _shieldTotalVerts;
        private float _distortionShieldTimer;

        public TitanMechAttachment(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static bool TryGet(BasicVehicle vehicle, out TitanMechAttachment att)
        {
            if (vehicle == null)
            {
                att = null;
                return false;
            }
            if (ActiveByVehiclePtr.TryGetValue(vehicle.Pointer, out att) && att != null)
            {
                return true;
            }
            ActiveByVehiclePtr.Remove(vehicle.Pointer);
            att = null;
            return false;
        }

        [HideFromIl2Cpp]
        internal static void PruneAndCollect(List<TitanMechAttachment> dst)
        {
            dst.Clear();
            List<IntPtr> dead = null;
            foreach (var kv in ActiveByVehiclePtr)
            {
                if (kv.Value == null || kv.Value._vehicle == null)
                {
                    dead ??= new List<IntPtr>(4);
                    dead.Add(kv.Key);
                    continue;
                }
                dst.Add(kv.Value);
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++) ActiveByVehiclePtr.Remove(dead[i]);
            }
        }

        [HideFromIl2Cpp]
        internal void BindVehicle(BasicVehicle vehicle, string liveryId, TitanLoadoutState overrideLoadout = null)
        {
            if (_bound && _vehicle == vehicle)
            {
                if (overrideLoadout != null)
                {
                    _applyingNetState = true;
                    try { ApplyLoadoutAndRebuild3D(overrideLoadout, null, true); }
                    finally { _applyingNetState = false; }
                }
                else if (!string.IsNullOrEmpty(liveryId) && string.IsNullOrEmpty(Loadout?.CustomThemeId))
                {
                    SetLivery(liveryId);
                }
                return;
            }

            _vehicle = vehicle;
            Loadout = overrideLoadout != null
                ? overrideLoadout.Clone()
                : TitanModularCatalog.ParseFromVehicleData(vehicle.vehicleData);
            if (!string.IsNullOrEmpty(liveryId) && TitanBlueprintLoader.Liveries.ContainsKey(liveryId) &&
                overrideLoadout == null &&
                (vehicle.vehicleData?.inventoryData == null || !vehicle.vehicleData.inventoryData.inventoryId.Contains("|")))
            {
                Loadout.LiveryId = liveryId;
            }
            _liveryId = TitanBlueprintLoader.Liveries.ContainsKey(Loadout.LiveryId) ? Loadout.LiveryId : "wasteland_olive";
            Loadout.LiveryId = _liveryId;
            _fuelInitializedFromLoadout = false;
            CoreEnergy = MaxCoreEnergy;
            ActiveByVehiclePtr[vehicle.Pointer] = this;

            TitanAudioSynth.EnsureInitialized();
            string modDir = ZedTitanMechPlugin.ModDirectory;
            if (!TitanBlueprintLoader.EnsureLoaded(modDir))
            {
                ZedTitanMechPlugin.LogSource?.LogError("[ZedTitanMech] 绑定机甲失败：蓝图未就绪。");
                return;
            }

            SetupAudioSource();
            ConfigureCompactCollider();
            HideOriginalCarRenderers();
            Build3DMechHierarchy();
            UpgradeVehicleCameraAndQuad();
            ConfigureHeadlightsAndTitle();
            SilenceHostVehicleAudio();
            ApplyLoadoutAndRebuild3D(Loadout, null, true);
            TitanFactoryManager.IgnoreFactoryCollisionsForMech(_vehicle);

            _legYawDeg = -35f;
            _legDirWorld2D = ScreenDirToWorld2D(new Vector2(Mathf.Cos(_legYawDeg * Mathf.Deg2Rad), Mathf.Sin(_legYawDeg * Mathf.Deg2Rad)));
            _torsoDirWorld2D = _legDirWorld2D;

            _bound = true;
            RefreshAtlasTexture();
            ApplyPoseAndMarkDirty();
            SyncDynamicBroadphaseCollider(true);

            ZedTitanMechPlugin.LogSource?.LogInfo(
                $"[ZedTitanMech] 已完成实机 3D 模块化机甲装配: hostId={vehicle.vehicleData?.vehicleId}, loadout={TitanModularCatalog.BuildLoadoutShortDescription(Loadout)}, validScale={_mechValidScale}");
        }

        [HideFromIl2Cpp]
        private void SetupAudioSource()
        {
            if (_audioRigGo == null)
            {
                _audioRigGo = new GameObject("ZedTitanAudioRig");
                _audioRigGo.hideFlags = HideFlags.HideAndDontSave;
                if (_vehicle != null)
                    _audioRigGo.transform.position = _vehicle.transform.position;
            }
            if (_mechAudio == null)
            {
                _mechAudio = _audioRigGo.AddComponent<AudioSource>();
                _mechAudio.playOnAwake = false;
                _mechAudio.spatialBlend = 0f;
                _mechAudio.priority = 48;
                _mechAudio.volume = 1.0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_mechAudio);
            }
            if (_reactorAudio == null)
            {
                _reactorAudio = _audioRigGo.AddComponent<AudioSource>();
                _reactorAudio.playOnAwake = false;
                _reactorAudio.loop = true;
                _reactorAudio.spatialBlend = 0f;
                _reactorAudio.priority = 56;
                _reactorAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_reactorAudio);
                if (TitanAudioSynth.ClipReactorHum != null)
                {
                    _reactorAudio.clip = TitanAudioSynth.ClipReactorHum;
                    _reactorAudio.Play();
                }
            }
            if (_servoAudio == null)
            {
                _servoAudio = _audioRigGo.AddComponent<AudioSource>();
                _servoAudio.playOnAwake = false;
                _servoAudio.loop = true;
                _servoAudio.spatialBlend = 0f;
                _servoAudio.priority = 52;
                _servoAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_servoAudio);
                if (TitanAudioSynth.ClipServoWhir != null)
                {
                    _servoAudio.clip = TitanAudioSynth.ClipServoWhir;
                    _servoAudio.Play();
                }
            }
            if (_trackRollAudio == null)
            {
                _trackRollAudio = _audioRigGo.AddComponent<AudioSource>();
                _trackRollAudio.playOnAwake = false;
                _trackRollAudio.loop = true;
                _trackRollAudio.spatialBlend = 0f;
                _trackRollAudio.priority = 54;
                _trackRollAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_trackRollAudio);
                if (TitanAudioSynth.ClipTrackRoll != null)
                {
                    _trackRollAudio.clip = TitanAudioSynth.ClipTrackRoll;
                    _trackRollAudio.Play();
                }
            }
            if (_railgunChargeAudio == null)
            {
                _railgunChargeAudio = _audioRigGo.AddComponent<AudioSource>();
                _railgunChargeAudio.playOnAwake = false;
                _railgunChargeAudio.loop = true;
                _railgunChargeAudio.spatialBlend = 0f;
                _railgunChargeAudio.priority = 42;
                _railgunChargeAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_railgunChargeAudio);
            }
            if (_flamerLoopAudio == null)
            {
                _flamerLoopAudio = _audioRigGo.AddComponent<AudioSource>();
                _flamerLoopAudio.playOnAwake = false;
                _flamerLoopAudio.loop = true;
                _flamerLoopAudio.spatialBlend = 0f;
                _flamerLoopAudio.priority = 44;
                _flamerLoopAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_flamerLoopAudio);
            }
            if (_empShieldAudio == null)
            {
                _empShieldAudio = _audioRigGo.AddComponent<AudioSource>();
                _empShieldAudio.playOnAwake = false;
                _empShieldAudio.loop = true;
                _empShieldAudio.spatialBlend = 0f;
                _empShieldAudio.priority = 50;
                _empShieldAudio.volume = 0f;
                ZedTitanMechPlugin.BindVanillaSfxMixer(_empShieldAudio);
            }
            if (_vulcanAudioBankGo == null)
            {
                _vulcanVoices.Clear();
                _vulcanVoiceCursor = 0;
                _vulcanAudioBankGo = new GameObject("ZedTitanVulcanAudioBank");
                _vulcanAudioBankGo.hideFlags = HideFlags.HideAndDontSave;
                _vulcanAudioBankGo.transform.SetParent(_audioRigGo.transform, false);
                _vulcanAudioBankGo.transform.localPosition = Vector3.zero;
                for (int i = 0; i < VulcanVoiceCount; i++)
                {
                    var vSrc = _vulcanAudioBankGo.AddComponent<AudioSource>();
                    vSrc.playOnAwake = false;
                    vSrc.loop = false;
                    vSrc.spatialBlend = 0f;
                    vSrc.priority = 28;
                    vSrc.volume = 0.90f;
                    ZedTitanMechPlugin.BindVanillaSfxMixer(vSrc);
                    _vulcanVoices.Add(vSrc);
                }
            }
        }

        [HideFromIl2Cpp]
        private MeshRenderer GetQuadMeshRenderer()
        {
            if (_vehicle == null) return null;
            if (_vehicle.vehicleQuadRenderer != null) return _vehicle.vehicleQuadRenderer;
            return _vehicle.vehicleQuadObj != null ? _vehicle.vehicleQuadObj.GetComponent<MeshRenderer>() : null;
        }

        [HideFromIl2Cpp]
        private void ConfigureCompactCollider()
        {
            try
            {
                var col = _vehicle.vehicleCollider2D;
                if (col != null)
                {
                    col.size = new Vector2(1.55f, 1.55f);
                    col.offset = new Vector2(0f, -0.05f);
                }
                EnsureBallisticHitCollider();
                var rb = _vehicle.m_rigidbody;
                if (rb != null)
                {
                    rb.rotation = 0f;
                    rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                    rb.angularVelocity = 0f;
                    rb.mass = Mathf.Max(rb.mass, 45f);
                }
                if (_vehicle.vehicleData != null)
                {
                    _vehicle.vehicleData.eularAngleZ = 0f;
                }
                try { _vehicle.SetVehicleEularZ(0f); } catch { }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 调整机甲碰撞体积失败: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void EnsureBallisticHitCollider()
        {
            if (_vehicle == null) return;
            GameObject hostGo = _vehicle.vehicleCollisionHandler != null
                ? _vehicle.vehicleCollisionHandler.gameObject
                : (_vehicle.vehicleCollider2D != null ? _vehicle.vehicleCollider2D.gameObject : null);
            if (hostGo == null) return;

            if (_ballisticHitCollider == null)
            {
                _ballisticHitCollider = hostGo.AddComponent<CapsuleCollider2D>();
                if (_ballisticHitCollider != null)
                {
                    _ballisticHitCollider.isTrigger = true;
                    _ballisticHitCollider.direction = CapsuleDirection2D.Vertical;
                    _ballisticHitCollider.size = new Vector2(2.35f, 3.85f);
                    _ballisticHitCollider.offset = new Vector2(0f, 1.50f);
                    _ballisticHitCollider.enabled = true;
                }
            }
            if (_ballisticHitCollider != null)
            {
                _ballisticHitCollider.isTrigger = true;
                if (!_ballisticHitCollider.enabled)
                    _ballisticHitCollider.enabled = true;
                SyncDynamicBroadphaseCollider(false);
            }
        }

        [HideFromIl2Cpp]
        internal void HideOriginalCarRenderers()
        {
            _origCarRenderers.Clear();
            var modelGo = _vehicle.vehicleModel;
            if (modelGo == null) return;

            var existing = modelGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                var r = existing[i];
                if (r == null) continue;
                if (_mechRoot != null && (r.transform == _mechRoot || r.transform.IsChildOf(_mechRoot))) continue;
                _origCarRenderers.Add(r);
                r.enabled = false;
                try { r.forceRenderingOff = true; } catch { }
                if (r.gameObject.layer == 19) r.gameObject.layer = 2;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = null;
            }

            var pss = modelGo.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
            {
                var ps = pss[i];
                if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        [HideFromIl2Cpp]
        internal void EnforceRendererState()
        {
            for (int i = 0; i < _origCarRenderers.Count; i++)
            {
                var r = _origCarRenderers[i];
                if (r == null) continue;
                if (r.enabled) r.enabled = false;
                try { if (!r.forceRenderingOff) r.forceRenderingOff = true; } catch { }
                if (r.gameObject.layer == 19) r.gameObject.layer = 2;
            }
            for (int i = 0; i < _mechRenderers.Count; i++)
            {
                var r = _mechRenderers[i];
                if (r != null && !r.enabled)
                {
                    r.enabled = true;
                }
            }
            if (_vehicle != null && _vehicle.vehicleCamera != null)
            {
                var cam = _vehicle.vehicleCamera;
                if (Mathf.Abs(cam.orthographicSize - _targetOrtho) > 0.02f)
                    cam.orthographicSize = _targetOrtho;
                if ((cam.transform.localPosition - _targetCamLocalPos).sqrMagnitude > 0.01f)
                    cam.transform.localPosition = _targetCamLocalPos;
                if (_mechRt != null && cam.targetTexture != _mechRt)
                {
                    cam.targetTexture = _mechRt;
                    try { cam.ResetAspect(); } catch { }
                }
                if (_mechRt != null && _vehicle.vehicleRenderTexture != _mechRt)
                    _vehicle.vehicleRenderTexture = _mechRt;

                var quad = _vehicle.vehicleQuadObj;
                if (quad != null && (quad.transform.localScale - _targetQuadScale).sqrMagnitude > 0.01f)
                    quad.transform.localScale = _targetQuadScale;

                var qMr = GetQuadMeshRenderer();
                if (qMr != null && _quadMat != null && _mechRt != null)
                {
                    if (_quadMat.mainTexture != _mechRt)
                    {
                        _quadMat.mainTexture = _mechRt;
                        if (_quadMat.HasProperty("_BaseMap"))
                            _quadMat.SetTexture("_BaseMap", _mechRt);
                    }
                    if (qMr.sharedMaterial != _quadMat)
                    {
                        qMr.sharedMaterial = _quadMat;
                        _vehicle.vehicleMat = _quadMat;
                    }
                }
            }
            if (_vehicle != null)
            {
                SuppressHostVehicleHeadlights();
                EnsureBallisticHitCollider();
            }
        }

        [HideFromIl2Cpp]
        internal void SilenceHostVehicleAudio()
        {
            if (_vehicle == null) return;
            try { _vehicle.StopEngine(); } catch { }
            try { _vehicle.SetVehicleAudioSuspended(true); } catch { }
            try
            {
                var eng = _vehicle.engine;
                if (eng != null)
                {
                    eng.OnEngineStop();
                    eng.SetAudioSuspended(true);
                    eng.enabled = false;
                    if (eng.idleAudioSource != null) { eng.idleAudioSource.Stop(); eng.idleAudioSource.mute = true; }
                    if (eng.engineAudioSource != null) { eng.engineAudioSource.Stop(); eng.engineAudioSource.mute = true; }
                    if (eng.otherAudioSource != null) { eng.otherAudioSource.Stop(); eng.otherAudioSource.mute = true; }
                }
            }
            catch { }
            try
            {
                var tires = _vehicle.tireList;
                if (tires != null)
                {
                    for (int i = 0; i < tires.Count; i++)
                    {
                        var t = tires[i];
                        if (t == null) continue;
                        t.StopAllAudio();
                        t.SetAudioSuspended(true);
                        t.enabled = false;
                        if (t.tireAudio != null) { t.tireAudio.Stop(); t.tireAudio.mute = true; }
                        if (t.skidAudio != null) { t.skidAudio.Stop(); t.skidAudio.mute = true; }
                        if (t.effectAudio != null) { t.effectAudio.Stop(); t.effectAudio.mute = true; }
                        if (t.activedTireMark1 != null) t.activedTireMark1.SetActive(false);
                        if (t.activedTireMark2 != null) t.activedTireMark2.SetActive(false);
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void OnPilotExited()
        {
            _desiredMoveVel = Vector2.zero;
            _currentMoveVel = Vector2.zero;
            _servoLoad = 0f;
            _trackThrottleSign = 0;
            _hasTrackTracePos = false;
            IsChainsawSawing = false;
            _railgunFullLockPlayed = false;
            _flamerFiringActive = false;
            _flamerStopHoldTimer = 0f;
            _wasNanoRepairing = false;
            if (_servoAudio != null) _servoAudio.volume = 0f;
            if (_trackRollAudio != null) _trackRollAudio.volume = 0f;
            if (_railgunChargeAudio != null) { _railgunChargeAudio.volume = 0f; _railgunChargeAudio.Stop(); }
            if (_flamerLoopAudio != null) { _flamerLoopAudio.volume = 0f; _flamerLoopAudio.Stop(); }
            if (_empShieldAudio != null) { _empShieldAudio.volume = 0f; _empShieldAudio.Stop(); }
            TitanChainsawAudio.StopImmediate();
            MoveStateLabel = "驻停待命";
            SilenceHostVehicleAudio();
            if (_headingChevronGo != null && _headingChevronGo.activeSelf) _headingChevronGo.SetActive(false);
        }

        [HideFromIl2Cpp]
        private Material CreateMechMaterial(Texture2D initialTex)
        {
            Shader shader = null;
            string[] candidates =
            {
                "Universal Render Pipeline/Unlit",
                "Unlit/Texture",
                "Sprites/Default",
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                shader = Shader.Find(candidates[i]);
                if (shader != null) break;
            }

            Material mat;
            if (shader != null)
            {
                mat = new Material(shader);
                mat.color = Color.white;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
                if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            }
            else if (_vehicle.originalBodySharedMat != null)
            {
                mat = new Material(_vehicle.originalBodySharedMat);
                mat.color = Color.white;
            }
            else
            {
                mat = new Material(Shader.Find("Standard"));
            }

            mat.name = "ZedTitanMechMaterial";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.mainTexture = initialTex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", initialTex);
            return mat;
        }

        [HideFromIl2Cpp]
        private Material ResolveNodeMaterial(TitanPartNodeGeometry geom)
        {
            if (geom == null || !geom.IsHdMesh) return _mechMat;
            bool lampOn = IsHeadlightsOn();
            string partId = geom.PartId ?? "";

            if (!string.IsNullOrEmpty(partId) && _customPartTexOff.TryGetValue(partId, out Texture2D custOff) && custOff != null)
            {
                Texture2D custOn = null;
                bool useCustomOn = lampOn && _customPartTexOn.TryGetValue(partId, out custOn) && custOn != null;
                Texture2D targetTex = useCustomOn ? custOn : custOff;
                var matDict = useCustomOn ? _customPartMatOn : _customPartMatOff;
                if (matDict.TryGetValue(partId, out var cMat) && cMat != null)
                {
                    if (cMat.mainTexture == null || cMat.mainTexture.Pointer != targetTex.Pointer)
                    {
                        cMat.mainTexture = targetTex;
                        if (cMat.HasProperty("_BaseMap")) cMat.SetTexture("_BaseMap", targetTex);
                    }
                    return cMat;
                }
                var newMat = CreateMechMaterial(targetTex);
                newMat.name = $"ZedTitanCustomMat_{partId}_{(lampOn ? "on" : "off")}";
                matDict[partId] = newMat;
                return newMat;
            }

            Texture2D hdTex = TitanBlueprintLoader.ResolveHdTexture(geom, _liveryId, lampOn);
            if (hdTex == null) return _mechMat;

            string cacheKey = $"{partId}|{_liveryId}|{(lampOn ? 1 : 0)}";
            if (_hdPartMaterials.TryGetValue(cacheKey, out var cached) && cached != null)
            {
                if (cached.mainTexture == null || cached.mainTexture.Pointer != hdTex.Pointer)
                {
                    cached.mainTexture = hdTex;
                    if (cached.HasProperty("_BaseMap")) cached.SetTexture("_BaseMap", hdTex);
                }
                return cached;
            }

            var mat = CreateMechMaterial(hdTex);
            mat.name = $"ZedTitanHdMat_{partId}_{_liveryId}_{(lampOn ? "on" : "off")}";
            _hdPartMaterials[cacheKey] = mat;
            return mat;
        }

        [HideFromIl2Cpp]
        internal Material CreateUnlitMechMatForStudio(Texture2D tex) => CreateMechMaterial(tex);

        [HideFromIl2Cpp]
        internal Material GetChestLampOnMatForStudio()
        {
            EnsureChestLampOnAssets();
            return _chestLampOnMat;
        }

        [HideFromIl2Cpp]
        internal Mesh GetChestLampDiscMeshForStudio()
        {
            EnsureChestLampOnAssets();
            return _chestLampDiscMesh;
        }

        [HideFromIl2Cpp]
        internal void GetChestLampLocalSpecForStudio(
            out Vector3 posL,
            out Vector3 posR,
            out Quaternion rotL,
            out Quaternion rotR,
            out Vector3 glowScale)
        {
            GetActiveTorsoChestLampLocalSpec(out posL, out posR, out rotL, out rotR, out glowScale);
        }

        [HideFromIl2Cpp]
        internal string GetEffectivePaintThemeId()
        {
            if (Loadout != null && !string.IsNullOrEmpty(Loadout.CustomThemeId) &&
                !string.Equals(Loadout.CustomThemeId, "default", StringComparison.Ordinal))
            {
                return TitanPaintThemes.NormalizeId(Loadout.CustomThemeId);
            }
            return string.Equals(_liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase)
                ? "obsidian_guard"
                : "default";
        }

        [HideFromIl2Cpp]
        private void CollectEquippedPartIdsForPaint(List<string> outPartIds)
        {
            outPartIds.Clear();
            if (Loadout == null) return;
            void TryAdd(string pid)
            {
                if (!string.IsNullOrEmpty(pid) && !outPartIds.Contains(pid))
                    outPartIds.Add(pid);
            }
            TryAdd(Loadout.TorsoId);
            TryAdd(Loadout.RightArmId);
            TryAdd(Loadout.LeftShoulderId);
            TryAdd(Loadout.LegsId);
            TryAdd(Loadout.CoreId);
        }

        [HideFromIl2Cpp]
        internal void EnsureCustomPaintLayersLoadedFromDisk(bool forceReload = false)
        {
            string uid = Loadout?.PaintUid ?? "";
            if (string.IsNullOrEmpty(uid))
            {
                if (!string.IsNullOrEmpty(_loadedCustomPaintUid) || _customPartLayers.Count > 0)
                {
                    _customPartLayers.Clear();
                    _attemptedDiskPaintParts.Clear();
                    _loadedCustomPaintUid = "";
                }
                return;
            }

            if (forceReload || !string.Equals(_loadedCustomPaintUid, uid, StringComparison.Ordinal))
            {
                _customPartLayers.Clear();
                _attemptedDiskPaintParts.Clear();
                _loadedCustomPaintUid = uid;
            }

            var partIds = new List<string>(5);
            CollectEquippedPartIdsForPaint(partIds);
            for (int i = 0; i < partIds.Count; i++)
            {
                string pid = partIds[i];
                if (!_attemptedDiskPaintParts.Add(pid)) continue;
                if (!TitanBlueprintLoader.TryGetFirstHdGeomForPart(pid, out var geom) || geom == null) continue;
                int w = geom.HdTexWidth > 0 ? geom.HdTexWidth : 1024;
                int h = geom.HdTexHeight > 0 ? geom.HdTexHeight : 1024;
                if (TitanPaintPersistence.LoadPartLayerPng(uid, pid, w, h, out var loaded) &&
                    loaded != null && TitanPaintThemes.HasAnyVisiblePixels(loaded))
                {
                    _customPartLayers[pid] = loaded;
                }
            }
        }

        [HideFromIl2Cpp]
        private void ReleaseCustomPaintForPart(string partId)
        {
            if (_customPartMatOff.TryGetValue(partId, out var mo))
            {
                if (mo != null) Destroy(mo);
                _customPartMatOff.Remove(partId);
            }
            if (_customPartMatOn.TryGetValue(partId, out var mon))
            {
                if (mon != null) Destroy(mon);
                _customPartMatOn.Remove(partId);
            }
            if (_customPartTexOff.TryGetValue(partId, out var to))
            {
                if (to != null) Destroy(to);
                _customPartTexOff.Remove(partId);
            }
            if (_customPartTexOn.TryGetValue(partId, out var ton))
            {
                if (ton != null) Destroy(ton);
                _customPartTexOn.Remove(partId);
            }
        }

        [HideFromIl2Cpp]
        internal void RebuildCustomPaintTexturesForCurrentLoadout()
        {
            string themeId = GetEffectivePaintThemeId();
            bool needCustomTheme = !string.Equals(themeId, "default", StringComparison.Ordinal) &&
                                   !string.Equals(themeId, "obsidian_guard", StringComparison.Ordinal);
            bool realistic = Loadout == null || Loadout.PaintRealisticShade;

            var partIds = new List<string>(5);
            CollectEquippedPartIdsForPaint(partIds);

            // 清理已卸下零件的自定义贴图材质缓存
            var staleParts = new List<string>(4);
            foreach (var kv in _customPartTexOff)
            {
                if (!partIds.Contains(kv.Key)) staleParts.Add(kv.Key);
            }
            for (int i = 0; i < staleParts.Count; i++)
                ReleaseCustomPaintForPart(staleParts[i]);

            for (int i = 0; i < partIds.Count; i++)
            {
                string pid = partIds[i];
                if (!TitanBlueprintLoader.TryGetFirstHdGeomForPart(pid, out var geom) || geom == null)
                {
                    ReleaseCustomPaintForPart(pid);
                    continue;
                }

                _customPartLayers.TryGetValue(pid, out Color32[] workLayer);
                bool hasLayer = workLayer != null && TitanPaintThemes.HasAnyVisiblePixels(workLayer);
                if (!needCustomTheme && !hasLayer)
                {
                    ReleaseCustomPaintForPart(pid);
                    continue;
                }

                Color32[] olOff = TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOff ?? geom.HdTexObsidianOff, out int tw, out int th);
                if (olOff == null || tw <= 0 || th <= 0)
                {
                    ReleaseCustomPaintForPart(pid);
                    continue;
                }
                Color32[] olOn = geom.HdTexOliveOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOn, out _, out _) : olOff;
                Color32[] obOff = geom.HdTexObsidianOff != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOff, out _, out _) : olOff;
                Color32[] obOn = geom.HdTexObsidianOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOn, out _, out _) : obOff;

                int total = tw * th;
                var themeBuf = new Color32[total];
                var compBuf = new Color32[total];
                var ilUploadBuf = new Il2CppStructArray<Color32>(total);

                TitanPaintThemes.ComputeThemeBasePixels(olOff, olOn, obOff, obOn, themeId, false, themeBuf);
                TitanPaintThemes.CompositePartPixels(themeBuf, hasLayer ? workLayer : null, realistic, compBuf);

                if (!_customPartTexOff.TryGetValue(pid, out var texOff) || texOff == null || texOff.width != tw || texOff.height != th)
                {
                    if (texOff != null) Destroy(texOff);
                    texOff = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                    {
                        name = $"ZedTitan_CustomOff_{pid}",
                        filterMode = geom.HdFilterMode,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    _customPartTexOff[pid] = texOff;
                }
                compBuf.AsSpan().CopyTo(ilUploadBuf.AsSpan());
                texOff.SetPixels32(ilUploadBuf);
                texOff.Apply(false, false);

                bool hasSeparateOn = !ReferenceEquals(olOn, olOff) || !ReferenceEquals(obOn, obOff);
                if (hasSeparateOn)
                {
                    TitanPaintThemes.ComputeThemeBasePixels(olOff, olOn, obOff, obOn, themeId, true, themeBuf);
                    TitanPaintThemes.CompositePartPixels(themeBuf, hasLayer ? workLayer : null, realistic, compBuf);
                    if (!_customPartTexOn.TryGetValue(pid, out var texOn) || texOn == null || texOn.width != tw || texOn.height != th)
                    {
                        if (texOn != null) Destroy(texOn);
                        texOn = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                        {
                            name = $"ZedTitan_CustomOn_{pid}",
                            filterMode = geom.HdFilterMode,
                            wrapMode = TextureWrapMode.Clamp,
                            hideFlags = HideFlags.HideAndDontSave,
                        };
                        _customPartTexOn[pid] = texOn;
                    }
                    compBuf.AsSpan().CopyTo(ilUploadBuf.AsSpan());
                    texOn.SetPixels32(ilUploadBuf);
                    texOn.Apply(false, false);
                }
                else
                {
                    if (_customPartTexOn.TryGetValue(pid, out var oldOn))
                    {
                        if (oldOn != null) Destroy(oldOn);
                        _customPartTexOn.Remove(pid);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        internal Color32[] ClonePartCustomLayerOrEmpty(string partId, int w, int h)
        {
            EnsureCustomPaintLayersLoadedFromDisk();
            if (!string.IsNullOrEmpty(partId) && _customPartLayers.TryGetValue(partId, out var existing) &&
                existing != null && existing.Length == w * h)
            {
                var copy = new Color32[existing.Length];
                Array.Copy(existing, copy, copy.Length);
                return copy;
            }
            return new Color32[Math.Max(1, w * h)];
        }

        [HideFromIl2Cpp]
        internal void ApplyAndPersistCustom3DPaint(string themeId, bool realisticShading, Dictionary<string, Color32[]> partLayers)
        {
            if (Loadout == null) return;
            string normTheme = TitanPaintThemes.NormalizeId(themeId);
            if (string.Equals(normTheme, "obsidian_guard", StringComparison.Ordinal))
            {
                Loadout.LiveryId = "obsidian_guard";
                Loadout.CustomThemeId = "";
            }
            else if (string.Equals(normTheme, "default", StringComparison.Ordinal))
            {
                Loadout.LiveryId = "wasteland_olive";
                Loadout.CustomThemeId = "";
            }
            else
            {
                Loadout.LiveryId = "wasteland_olive";
                Loadout.CustomThemeId = normTheme;
            }
            _liveryId = Loadout.LiveryId;
            Loadout.PaintRealisticShade = realisticShading;

            bool anyVisiblePassed = false;
            if (partLayers != null)
            {
                foreach (var kv in partLayers)
                {
                    if (kv.Value != null && TitanPaintThemes.HasAnyVisiblePixels(kv.Value))
                    {
                        anyVisiblePassed = true;
                        break;
                    }
                }
            }

            if (anyVisiblePassed && string.IsNullOrEmpty(Loadout.PaintUid))
                Loadout.PaintUid = TitanPaintPersistence.GeneratePaintUid();

            string uid = Loadout.PaintUid ?? "";
            if (!string.IsNullOrEmpty(uid) && partLayers != null)
            {
                foreach (var kv in partLayers)
                {
                    string pid = kv.Key;
                    Color32[] px = kv.Value;
                    if (string.IsNullOrEmpty(pid)) continue;
                    _attemptedDiskPaintParts.Add(pid);

                    if (px != null && TitanPaintThemes.HasAnyVisiblePixels(px) &&
                        TitanBlueprintLoader.TryGetFirstHdGeomForPart(pid, out var geom) && geom != null)
                    {
                        int tw = geom.HdTexWidth > 0 ? geom.HdTexWidth : 1024;
                        int th = geom.HdTexHeight > 0 ? geom.HdTexHeight : 1024;
                        if (px.Length == tw * th)
                        {
                            var copy = new Color32[px.Length];
                            Array.Copy(px, copy, copy.Length);
                            _customPartLayers[pid] = copy;
                            TitanPaintPersistence.SavePartLayerPng(uid, pid, copy, tw, th);
                            continue;
                        }
                    }

                    _customPartLayers.Remove(pid);
                    TitanPaintPersistence.DeletePartLayerPng(uid, pid);
                }

                // 若该机甲涂装文件夹下已空无一图，则清理目录与 PaintUid，避免存档长出无效短标签
                string dir = TitanPaintPersistence.GetMechPaintDir(uid, createIfMissing: false);
                bool anyFileLeft = false;
                try
                {
                    if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                        anyFileLeft = System.IO.Directory.GetFiles(dir, "*.png").Length > 0;
                }
                catch { }
                if (!anyFileLeft)
                {
                    TitanPaintPersistence.DeleteAllLayersForUid(uid);
                    Loadout.PaintUid = "";
                    _loadedCustomPaintUid = "";
                    _attemptedDiskPaintParts.Clear();
                    _customPartLayers.Clear();
                }
                else
                {
                    _loadedCustomPaintUid = uid;
                }
            }

            MarkLoadoutDirtyAndPersist();
            RebuildCustomPaintTexturesForCurrentLoadout();
            RefreshAtlasTexture();
            _vehicle?.MarkVehicleVisualDirty(4);
        }

        [HideFromIl2Cpp]
        private GameObject CreateSubmeshGo(string nodeName, Transform parent, Vector3 localPos)
        {
            var go = new GameObject("TM_" + nodeName);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = parent.gameObject.layer;
            var tf = go.transform;
            tf.SetParent(parent, false);
            tf.localPosition = localPos;
            tf.localRotation = Quaternion.identity;
            tf.localScale = Vector3.one;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mechMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _mechRenderers.Add(mr);
            _nodeMeshFilters[nodeName] = mf;
            _nodeMeshRenderers[nodeName] = mr;

            if (TitanBlueprintLoader.MeshesByNode.TryGetValue(nodeName, out var mesh) && mesh != null)
            {
                mf.sharedMesh = mesh;
                mr.enabled = true;
            }
            else
            {
                mf.sharedMesh = null;
                mr.enabled = false;
            }
            return go;
        }

        [HideFromIl2Cpp]
        private void Build3DMechHierarchy()
        {
            var modelTf = _vehicle.vehicleModel != null ? _vehicle.vehicleModel.transform : _vehicle.transform;
            int layer = modelTf.gameObject.layer;

            // Cancel out host prefab VehicleModel scaling (e.g., Vehicle5 has localScale=(2,2,2)) so Titan stays exact 4.65m world scale!
            Vector3 pScale = modelTf.localScale;
            float invX = Mathf.Abs(pScale.x) > 1e-4f ? 1f / pScale.x : 1f;
            float invY = Mathf.Abs(pScale.y) > 1e-4f ? 1f / pScale.y : 1f;
            float invZ = Mathf.Abs(pScale.z) > 1e-4f ? 1f / pScale.z : 1f;
            _mechValidScale = new Vector3(invX, invY, invZ);

            var rootGo = new GameObject("ZedTitanMechRoot");
            rootGo.hideFlags = HideFlags.HideAndDontSave;
            rootGo.layer = layer;
            _mechRoot = rootGo.transform;
            _mechRoot.SetParent(modelTf, false);
            _mechRoot.localPosition = Vector3.zero;
            _mechRoot.localRotation = Quaternion.identity;
            _mechRoot.localScale = _mechValidScale;

            var initialPal = TitanBlueprintLoader.Liveries[_liveryId];
            _mechMat = CreateMechMaterial(initialPal.AtlasLampOff);
            _mechRenderers.Clear();
            _nodeMeshFilters.Clear();
            _nodeMeshRenderers.Clear();
            _shieldParts.Clear();

            // Lower rotating assembly: circular bearing + symmetric differential hub
            var pelvisGo = CreateSubmeshGo("pelvis_base", _mechRoot, Vector3.zero);
            _pelvisNode = pelvisGo.transform;

            _legL = BuildLegChain("leg_L", +1f, TitanBlueprintLoader.HipLeftLocal);
            _legR = BuildLegChain("leg_R", -1f, TitanBlueprintLoader.HipRightLocal);

            // Upper 360-deg turret assembly
            var torsoGo = CreateSubmeshGo("torso_hull", _mechRoot, TitanBlueprintLoader.WaistPivotLocal);
            _torsoNode = torsoGo.transform;
            CreateSubmeshGo("power_core", _torsoNode, Vector3.zero);
            CreateSubmeshGo("left_shoulder_gl", _torsoNode, Vector3.zero);
            CreateSubmeshGo("right_arm_mount", _torsoNode, Vector3.zero);

            var mgBodyGo = CreateSubmeshGo("right_mg_body", _torsoNode, Vector3.zero);
            _rightMgBodyNode = mgBodyGo.transform;

            var barrelPivotGo = new GameObject("TM_right_mg_barrels_pivot");
            barrelPivotGo.hideFlags = HideFlags.HideAndDontSave;
            barrelPivotGo.layer = layer;
            _rightMgBarrelsPivot = barrelPivotGo.transform;
            _rightMgBarrelsPivot.SetParent(_torsoNode, false);
            _rightMgBarrelsPivot.localPosition = TitanBlueprintLoader.MgBarrelPivotLocal;

            CreateSubmeshGo("right_mg_barrels", _rightMgBarrelsPivot, Vector3.zero);
            CreateChestLamp3DNodes(layer);
        }

        [HideFromIl2Cpp]
        private void EnsureChestLampOnAssets()
        {
            if (_chestLampDiscMesh == null)
            {
                const int seg = 10;
                const float r = 0.115f;
                var verts = new Vector3[seg + 1];
                var uvs = new Vector2[seg + 1];
                verts[0] = Vector3.zero;
                uvs[0] = new Vector2(0.5f, 0.5f);
                for (int i = 0; i < seg; i++)
                {
                    float ang = (i / (float)seg) * Mathf.PI * 2f;
                    verts[i + 1] = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f);
                    uvs[i + 1] = new Vector2(0.5f + Mathf.Cos(ang) * 0.5f, 0.5f + Mathf.Sin(ang) * 0.5f);
                }
                var tris = new int[seg * 6];
                for (int i = 0; i < seg; i++)
                {
                    int next = (i + 1) % seg + 1;
                    int idx = i * 6;
                    tris[idx] = 0;
                    tris[idx + 1] = i + 1;
                    tris[idx + 2] = next;
                    tris[idx + 3] = 0;
                    tris[idx + 4] = next;
                    tris[idx + 5] = i + 1;
                }
                var m = new Mesh();
                m.name = "TM_ChestLampDisc";
                m.hideFlags = HideFlags.HideAndDontSave;
                m.SetVertices((Il2CppStructArray<Vector3>)verts);
                m.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                m.SetTriangles((Il2CppStructArray<int>)tris, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                _chestLampDiscMesh = m;
            }
            if (_chestLampOnMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    var mat = new Material(sh);
                    mat.name = "ZedTitanChestLampGlow";
                    mat.hideFlags = HideFlags.HideAndDontSave;
                    Color glowCol = new Color(1.0f, 0.96f, 0.78f, 1f);
                    mat.color = glowCol;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", glowCol);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", glowCol);
                    if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
                    _chestLampOnMat = mat;
                }
            }
        }

        [HideFromIl2Cpp]
        private GameObject CreateSingleChestLampGo(string goName, int layer)
        {
            var go = new GameObject(goName);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(_torsoNode, false);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(1.18f, 0.78f, 1f);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _chestLampDiscMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _chestLampOnMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        [HideFromIl2Cpp]
        private void CreateChestLamp3DNodes(int layer)
        {
            if (_torsoNode == null) return;
            EnsureChestLampOnAssets();
            if (_chestLampDiscMesh == null || _chestLampOnMat == null) return;

            _chestLamp3dL = CreateSingleChestLampGo("TM_ChestLampGlow_L", layer);
            _chestLamp3dR = CreateSingleChestLampGo("TM_ChestLampGlow_R", layer);
            SyncChestLamp3DVisuals();
        }

        [HideFromIl2Cpp]
        private void GetActiveTorsoChestLampLocalSpec(
            out Vector3 posL,
            out Vector3 posR,
            out Quaternion rotL,
            out Quaternion rotR,
            out Vector3 glowScale)
        {
            string tid = Loadout?.TorsoId ?? "torso_standard";
            if (string.Equals(tid, "torso_fortress", StringComparison.Ordinal))
            {
                // 重犀·破城犀：实测玻璃 Z∈[0.758,0.782] -> 贴靠玻璃前缘外浮 +0.012m
                posL = new Vector3(-0.660f, 0.800f, 0.794f);
                posR = new Vector3(0.660f, 0.800f, 0.794f);
                rotL = Quaternion.Euler(6.0f, 0f, 0f);
                rotR = Quaternion.Euler(6.0f, 0f, 0f);
                glowScale = new Vector3(0.90f, 0.90f, 1f);
            }
            else if (string.Equals(tid, "torso_recon", StringComparison.Ordinal))
            {
                // 夜枭·猎坦：实测玻璃 Z∈[0.673,0.707] -> 贴靠玻璃前缘外浮 +0.013m
                posL = new Vector3(-0.480f, 0.460f, 0.720f);
                posR = new Vector3(0.480f, 0.460f, 0.720f);
                rotL = Quaternion.Euler(6.7f, -6.7f, 0f);
                rotR = Quaternion.Euler(6.7f, 6.7f, 0f);
                glowScale = new Vector3(0.80f, 0.80f, 1f);
            }
            else
            {
                // 磐石·MK-II (混元 3D 2.1)：实测左右灯孔前缘 Z_u≈0.779f, Y_u≈0.553f -> 贴靠前缘外浮 +0.012m
                posL = new Vector3(-0.490f, 0.553f, 0.791f);
                posR = new Vector3(0.490f, 0.553f, 0.791f);
                rotL = Quaternion.Euler(4.0f, -2.5f, 0f);
                rotR = Quaternion.Euler(4.0f, 2.5f, 0f);
                glowScale = new Vector3(0.82f, 0.82f, 1f);
            }
        }

        [HideFromIl2Cpp]
        private void SyncChestLamp3DVisuals()
        {
            if (_torsoNode == null) return;
            bool on = IsHeadlightsOn();
            GetActiveTorsoChestLampLocalSpec(
                out Vector3 posL,
                out Vector3 posR,
                out Quaternion rotL,
                out Quaternion rotR,
                out Vector3 sc);

            if (_chestLamp3dL != null)
            {
                _chestLamp3dL.transform.localPosition = posL;
                _chestLamp3dL.transform.localRotation = rotL;
                _chestLamp3dL.transform.localScale = sc;
                if (_chestLamp3dL.activeSelf != on) _chestLamp3dL.SetActive(on);
            }
            if (_chestLamp3dR != null)
            {
                _chestLamp3dR.transform.localPosition = posR;
                _chestLamp3dR.transform.localRotation = rotR;
                _chestLamp3dR.transform.localScale = sc;
                if (_chestLamp3dR.activeSelf != on) _chestLamp3dR.SetActive(on);
            }
        }

        [HideFromIl2Cpp]
        private LegRig BuildLegChain(string prefix, float sideSign, Vector3 hipOrigin)
        {
            var thGo = CreateSubmeshGo(prefix + "_thigh", _mechRoot, hipOrigin);
            var shGo = CreateSubmeshGo(prefix + "_shin", thGo.transform, TitanBlueprintLoader.ThighToKneeLocal);
            var ftGo = CreateSubmeshGo(prefix + "_foot", shGo.transform, TitanBlueprintLoader.ShinToAnkleLocal);
            return new LegRig
            {
                Thigh = thGo.transform,
                Shin = shGo.transform,
                Foot = ftGo.transform,
                SideSign = sideSign,
            };
        }

        [HideFromIl2Cpp]
        private void UpgradeVehicleCameraAndQuad()
        {
            try
            {
                var cam = _vehicle.vehicleCamera;
                var quad = _vehicle.vehicleQuadObj;
                if (cam != null && quad != null)
                {
                    _origOrtho = Mathf.Max(0.8f, cam.orthographicSize);
                    _origQuadScale = quad.transform.localScale;
                    _origCamLocalPos = cam.transform.localPosition;

                    _targetCamLocalPos = _origCamLocalPos.sqrMagnitude > 1f
                        ? _origCamLocalPos * 2.5f
                        : new Vector3(10f, 10f, 0f);
                    cam.transform.localPosition = _targetCamLocalPos;
                    cam.nearClipPlane = 0.1f;
                    cam.farClipPlane = 80f;

                    _targetOrtho = Mathf.Max(_origOrtho * 1.90f, 5.70f);
                    float ratio = _targetOrtho / _origOrtho;
                    _targetQuadScale = new Vector3(
                        _origQuadScale.x * ratio,
                        _origQuadScale.y * ratio,
                        _origQuadScale.z);

                    cam.orthographicSize = _targetOrtho;
                    quad.transform.localScale = _targetQuadScale;

                    if (_mechRt == null)
                    {
                        _mechRt = new RenderTexture(768, 768, 24, RenderTextureFormat.ARGB32);
                        _mechRt.filterMode = FilterMode.Point;
                        _mechRt.antiAliasing = 1;
                        _mechRt.hideFlags = HideFlags.HideAndDontSave;
                        _mechRt.Create();
                    }

                    cam.targetTexture = _mechRt;
                    try { cam.ResetAspect(); } catch { }
                    _vehicle.vehicleRenderTexture = _mechRt;

                    var qMr = GetQuadMeshRenderer();
                    if (qMr != null)
                    {
                        Material srcMat = qMr.sharedMaterial != null ? qMr.sharedMaterial : _vehicle.vehicleMat;
                        if (srcMat != null)
                        {
                            if (_quadMat == null)
                            {
                                _quadMat = new Material(srcMat)
                                {
                                    name = "ZedTitanQuadMat",
                                    hideFlags = HideFlags.HideAndDontSave,
                                };
                            }
                            _quadMat.mainTexture = _mechRt;
                            if (_quadMat.HasProperty("_BaseMap"))
                                _quadMat.SetTexture("_BaseMap", _mechRt);
                            qMr.sharedMaterial = _quadMat;
                            _vehicle.vehicleMat = _quadMat;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 升级载具相机画幅异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal void SuppressHostVehicleHeadlights()
        {
            if (_vehicle == null) return;
            try
            {
                if (_vehicle.headlight_Left != null)
                {
                    if (_vehicle.headlight_Left.enabled) _vehicle.headlight_Left.enabled = false;
                    if (_vehicle.headlight_Left.gameObject != null && _vehicle.headlight_Left.gameObject.activeSelf)
                        _vehicle.headlight_Left.gameObject.SetActive(false);
                }
                if (_vehicle.headlight_Right != null)
                {
                    if (_vehicle.headlight_Right.enabled) _vehicle.headlight_Right.enabled = false;
                    if (_vehicle.headlight_Right.gameObject != null && _vehicle.headlight_Right.gameObject.activeSelf)
                        _vehicle.headlight_Right.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void ConfigureHeadlightsAndTitle()
        {
            _mechHeadlightsOn = _vehicle.vehicleData != null && _vehicle.vehicleData.isHeadLightOn;
            SuppressHostVehicleHeadlights();

            EnsureCustomSpotlights();

            if (_vehicle.vehicleData != null && _vehicle.vehicleData.inventoryData != null)
            {
                _vehicle.vehicleData.inventoryData.inventoryId = TitanModularCatalog.SerializeInventoryId(Loadout);
                _vehicle.vehicleData.inventoryData.inventoryTitleName = TitanModularCatalog.BuildMechDisplayTitle(Loadout);
                SyncDynamicCargoSize(false);
            }
            float maxHp = MaxHullHp;
            if (_vehicle.bodyworkData != null)
            {
                bool needFullTopUp = _vehicle.bodyworkData.hp < 0f;
                _vehicle.bodyworkData.maxhp = maxHp;
                if (needFullTopUp)
                    _vehicle.bodyworkData.hp = _vehicle.bodyworkData.maxhp;
                else
                    _vehicle.bodyworkData.hp = Mathf.Clamp(_vehicle.bodyworkData.hp, ArmorDisableHpFloor, maxHp);
                _vehicle.vehicleBodyWorkHP = _vehicle.bodyworkData.hp;
            }
            else
            {
                if (_vehicle.vehicleBodyWorkHP < 0f)
                    _vehicle.vehicleBodyWorkHP = maxHp;
                else
                    _vehicle.vehicleBodyWorkHP = Mathf.Clamp(_vehicle.vehicleBodyWorkHP, ArmorDisableHpFloor, maxHp);
            }
            _vehicle.inVehicleCharacterDamageTakenFloat = 0f;
            if (IsArmorDisabled)
            {
                _wasArmorDisabled = true;
                SetEngineRunning(false, false);
            }
            else
            {
                _wasArmorDisabled = false;
            }
        }

        [HideFromIl2Cpp]
        private static float GetVanillaLightDayScale()
        {
            try { return Mathf.Clamp(BasicVehicle.GetHeadLightDayScale(), 0.0f, 1.2f); }
            catch { return 1.0f; }
        }

        [HideFromIl2Cpp]
        private void EnsureCustomSpotlights()
        {
            if (_spotGoL != null && !TitanMechVfx.HasValidSortingLayers(_spotL))
            {
                _spotGoL.SetActive(false);
                Destroy(_spotGoL);
                _spotGoL = null;
                _spotL = null;
            }
            if (_spotGoR != null && !TitanMechVfx.HasValidSortingLayers(_spotR))
            {
                _spotGoR.SetActive(false);
                Destroy(_spotGoR);
                _spotGoR = null;
                _spotR = null;
            }

            if ((_spotGoL == null || _spotGoR == null) && Time.unscaledTime >= _nextSpotlightRetryTime)
            {
                Light2D src = _vehicle != null
                    ? (_vehicle.headlight_Left != null ? _vehicle.headlight_Left : _vehicle.headlight_Right)
                    : null;

                if (src != null && TitanMechVfx.HasValidSortingLayers(src))
                {
                    try { BasicVehicle.CacheHeadLightBaseValues(src); } catch { }
                    float baseInt = BasicVehicle.s_headLightBaseIntensity;
                    _headlightBaseIntensity = baseInt > 0.02f ? Mathf.Clamp(baseInt, 0.20f, 0.35f) : 0.25f;
                }
                else
                {
                    _headlightBaseIntensity = 0.25f;
                }

                if (_spotGoL == null) (_spotGoL, _spotL) = CreateSingleChestSpotlight("TitanSpotL");
                if (_spotGoR == null) (_spotGoR, _spotR) = CreateSingleChestSpotlight("TitanSpotR");

                if (_spotGoL == null || _spotL == null || _spotGoR == null || _spotR == null)
                {
                    _nextSpotlightRetryTime = Time.unscaledTime + 1.0f;
                }
            }
        }

        [HideFromIl2Cpp]
        private (GameObject, Light2D) CreateSingleChestSpotlight(string goName)
        {
            var l2d = TitanMechVfx.InstantiateSafePointLight2D(
                _vehicle, goName, out var spotGo, out bool fromVehicleHeadlight, preferVehicleHeadlight: true);
            if (spotGo == null || l2d == null) return (null, null);

            l2d.m_ApplyToSortingLayers = TitanMechVfx.BuildSafeSortingLayers(l2d.m_ApplyToSortingLayers);
            if (!TitanMechVfx.HasValidSortingLayers(l2d))
            {
                Destroy(spotGo);
                return (null, null);
            }

            l2d.shadowsEnabled = false;
            l2d.shadowIntensity = 0f;
            l2d.volumetricEnabled = false;
            l2d.volumeIntensityEnabled = false;
            l2d.volumeIntensity = 0f;

            l2d.lightCookieSprite = null;
            l2d.lightType = Light2D.LightType.Point;
            l2d.pointLightInnerRadius = 10.0f;
            l2d.pointLightOuterRadius = 26.0f;
            l2d.pointLightInnerAngle = 60f;
            l2d.pointLightOuterAngle = 116f;
            l2d.falloffIntensity = 0.55f;
            if (!fromVehicleHeadlight)
            {
                l2d.color = new Color(0.9906f, 0.8800f, 0.7200f, 1f);
            }

            float dayScale = GetVanillaLightDayScale();
            l2d.intensity = _headlightBaseIntensity * dayScale;
            TitanMechVfx.RebuildLight2DGeometry(l2d);
            l2d.enabled = true;
            spotGo.SetActive(false);
            return (spotGo, l2d);
        }

        [HideFromIl2Cpp]
        internal void PlayUiClick()
        {
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 1.0f);
        }

        [HideFromIl2Cpp]
        internal bool WasHeadlightToggledThisFrame() => _lastHeadlightHotkeyFrame == Time.frameCount;

        [HideFromIl2Cpp]
        internal void ToggleHeadlightsFromHotkey()
        {
            if (_lastHeadlightHotkeyFrame == Time.frameCount) return;
            _lastHeadlightHotkeyFrame = Time.frameCount;
            ToggleHeadlights();
        }

        [HideFromIl2Cpp]
        internal void ToggleHeadlights()
        {
            _mechHeadlightsOn = !_mechHeadlightsOn;
            if (_vehicle != null && _vehicle.vehicleData != null)
            {
                _vehicle.vehicleData.isHeadLightOn = _mechHeadlightsOn;
            }
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.78f, _mechHeadlightsOn ? 1.06f : 0.94f);
            RefreshAtlasTexture();
            SyncHeadlightTransforms();
            TitanMechManager.ShowToast(
                _mechHeadlightsOn
                    ? "【泰坦胸口探照灯】已开启（驾驶中按 Shift+L 可单独开关夜视头盔）"
                    : "【泰坦胸口探照灯】已关闭",
                true);
            _forceRenderDirty = true;
            _vehicle?.MarkVehicleVisualDirty(4);
            if (!_applyingNetState) TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal void ToggleEngine()
        {
            SetEngineRunning(!IsEngineRunning, true);
        }

        [HideFromIl2Cpp]
        internal void SetEngineRunning(bool running, bool notifyUser = true)
        {
            if (running && IsArmorDisabled)
            {
                IsEngineRunning = false;
                MoveStateLabel = "装甲瘫痪·需焊补";
                if (notifyUser) WarnArmorDisabledThrottled();
                return;
            }
            if (running && IsFuelDepleted)
            {
                IsEngineRunning = false;
                MoveStateLabel = "能源耗尽·需补能";
                if (notifyUser) WarnFuelDepletedThrottled();
                return;
            }
            if (IsEngineRunning == running) return;
            IsEngineRunning = running;
            _forceRenderDirty = true;
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.82f, running ? 1.12f : 0.78f);

            if (!running)
            {
                _desiredMoveVel = Vector2.zero;
                _currentMoveVel = Vector2.zero;
                _ramChargeTimer = 0f;
                _jetLeapTimer = 0f;
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
                _flamerFiringActive = false;
                _flamerStopHoldTimer = 0f;
                IsChainsawSawing = false;
                _wasNanoRepairing = false;
                _trackThrottleSign = 0;
                MoveStateLabel = IsArmorDisabled ? "装甲瘫痪·需焊补" : (IsFuelDepleted ? "能源耗尽·需补能" : "引擎已熄火");
                if (_reactorAudio != null)
                {
                    _reactorAudio.volume = 0f;
                    _reactorAudio.Stop();
                }
                if (_servoAudio != null) _servoAudio.volume = 0f;
                if (_trackRollAudio != null) _trackRollAudio.volume = 0f;
                if (_railgunChargeAudio != null) { _railgunChargeAudio.volume = 0f; _railgunChargeAudio.Stop(); }
                if (_flamerLoopAudio != null) { _flamerLoopAudio.volume = 0f; _flamerLoopAudio.Stop(); }
                if (_empShieldAudio != null) { _empShieldAudio.volume = 0f; _empShieldAudio.Stop(); }
                TitanChainsawAudio.StopImmediate();
                SilenceHostVehicleAudio();
            }
            else
            {
                MoveStateLabel = "驻停待命";
            }

            if (notifyUser)
            {
                TitanMechManager.ShowToast(
                    running
                        ? "泰坦机甲核心引擎已点火启动！"
                        : "泰坦机甲引擎已熄火，进入静音待机模式（按 [K] 或点击 HUD 启动）。",
                    false);
            }
            if (!_applyingNetState && _bound) TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        private void WarnEngineOffThrottled()
        {
            if (IsArmorDisabled)
            {
                WarnArmorDisabledThrottled();
                return;
            }
            if (IsFuelDepleted)
            {
                WarnFuelDepletedThrottled();
                return;
            }
            if (Time.unscaledTime - _lastEngineOffWarnAt >= 2.5f)
            {
                _lastEngineOffWarnAt = Time.unscaledTime;
                TitanMechManager.ShowToast("机甲引擎已熄火！请按 [K] 或点击 HUD【引擎熄火】重新点火。", false);
            }
        }

        [HideFromIl2Cpp]
        private void WarnFuelDepletedThrottled()
        {
            if (Time.unscaledTime - _lastFuelWarnAt >= 2.5f)
            {
                _lastFuelWarnAt = Time.unscaledTime;
                TitanMechManager.ShowToast(
                    $"机甲核心能源耗尽！请按 [Q] 打开货舱一键加注或从工具菜单补能（支持：{TitanPowerFuelSystem.GetActiveFuelHintText()}）。",
                    false);
            }
        }

        [HideFromIl2Cpp]
        private void WarnArmorDisabledThrottled()
        {
            if (Time.unscaledTime - _lastDisabledWarnAt >= 2.5f)
            {
                _lastDisabledWarnAt = Time.unscaledTime;
                TitanMechManager.ShowToast(
                    "机甲装甲过载瘫痪，无法启动或作战！请下机打开工具菜单执行【野外应急焊补】，或返回龙门架大修。",
                    false);
            }
        }

        [HideFromIl2Cpp]
        internal void CycleSpeedGear()
        {
            SpeedGear = (SpeedGear % 3) + 1;
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 0.92f + SpeedGear * 0.06f);
            if (!_applyingNetState)
                TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal void SetSpeedGear(int gear)
        {
            int target = Mathf.Clamp(gear, 1, 3);
            if (SpeedGear == target) return;
            SpeedGear = target;
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 0.92f + SpeedGear * 0.06f);
            if (!_applyingNetState)
                TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal void TriggerCockpitSalvo()
        {
            if (_vehicle == null) return;
            Vector2 aim = (Vector2)_vehicle.transform.position + _torsoDirWorld2D * 10f;
            if (TryActivateLeftShoulderSkill(GameController.instance, GameController.instance?.playerCharacter, aim))
                PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 1.03f);
        }

        [HideFromIl2Cpp]
        internal void TriggerCockpitStomp()
        {
            if (_vehicle == null) return;
            if (TryActivateLegSkill(GameController.instance?.playerCharacter))
                PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 0.94f);
        }

        [HideFromIl2Cpp]
        internal void OpenCargoTrunk()
        {
            if (_vehicle == null || _vehicle.vehicleData == null || _vehicle.vehicleData.inventoryData == null) return;
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 1.02f);
            TitanFactoryUI.ArmWorldInputShield(0.28f);
            try
            {
                SyncDynamicCargoSize(false);
                // Ensure PlayerPanel & LootInventoryPanel lazy singletons are instantiated even before the player ever presses Tab
                try
                {
                    var pp = PlayerPanel.instance;
                    if (pp != null) pp.OpenPanel();
                }
                catch { }

                var panel = LootInventoryPanel.instance;
                if (panel != null)
                {
                    var inv = _vehicle.vehicleData.inventoryData;
                    string title = TitanModularCatalog.BuildMechCargoTitle(Loadout);
                    inv.inventoryTitleName = title;
                    panel.OpenPanel(inv, title, null);
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 打开战术货舱异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal void RequestExitCockpit()
        {
            PlayClip(TitanAudioSynth.ClipUiSwitch, 0.75f, 0.88f);
            try
            {
                var player = GameController.instance?.playerCharacter;
                if (player != null && player.isDriving && player.drivingVehicle == _vehicle)
                {
                    player.GetOutVehicle();
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 离舱异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal void SyncHeadlightState(bool state)
        {
            _mechHeadlightsOn = state;
            if (_vehicle != null && _vehicle.vehicleData != null)
            {
                _vehicle.vehicleData.isHeadLightOn = state;
            }
            SuppressHostVehicleHeadlights();
            RefreshAtlasTexture();
            SyncHeadlightTransforms();
            _forceRenderDirty = true;
            _vehicle?.MarkVehicleVisualDirty(4);
        }

        [HideFromIl2Cpp]
        internal static string BuildPersistentId(string liveryId)
        {
            var st = new TitanLoadoutState
            {
                LiveryId = string.Equals(liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase)
                    ? "obsidian_guard"
                    : "wasteland_olive"
            };
            return TitanModularCatalog.SerializeInventoryId(st);
        }

        [HideFromIl2Cpp]
        internal static string BuildTitleForLivery(string liveryId)
        {
            string livCn = string.Equals(liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase)
                ? "黑曜"
                : "绿甲";
            return $"重装泰坦·制式 [{livCn}]";
        }

        [HideFromIl2Cpp]
        internal static string ParseLiveryFromTitle(string title)
        {
            if (!string.IsNullOrEmpty(title) && title.IndexOf("黑曜", StringComparison.Ordinal) >= 0)
                return "obsidian_guard";
            return "wasteland_olive";
        }

        [HideFromIl2Cpp]
        internal static string ParseLiveryFromVehicleData(VehicleData vd)
        {
            return TitanModularCatalog.ParseFromVehicleData(vd).LiveryId;
        }

        [HideFromIl2Cpp]
        internal void MarkLoadoutDirtyAndPersist()
        {
            _ammoDirty = false;
            if (_vehicle?.vehicleData?.inventoryData != null)
            {
                _vehicle.vehicleData.inventoryData.inventoryId = TitanModularCatalog.SerializeInventoryId(Loadout);
                _vehicle.vehicleData.inventoryData.inventoryTitleName = TitanModularCatalog.BuildMechCargoTitle(Loadout);
            }
        }

        [HideFromIl2Cpp]
        internal Vector2Int SyncDynamicCargoSize(bool relayoutIfOpen)
        {
            Vector2Int designed = TitanModularCatalog.ComputeCargoGridSize(Loadout, out _);
            LastDesignedCargoSize = designed;
            LastCargoShrinkClamped = false;

            var inv = _vehicle?.vehicleData?.inventoryData;
            if (inv == null)
            {
                LastActualCargoSize = designed;
                return designed;
            }

            int maxUsedX = 0;
            int maxUsedY = 0;
            try
            {
                if (inv.itemList != null)
                {
                    var im = ItemManager.instance;
                    for (int i = 0; i < inv.itemList.Count; i++)
                    {
                        var it = inv.itemList[i];
                        if (it == null || it.itemId < 0) continue;
                        var attr = im != null ? im.FindItemAttrById(it.itemId) : null;
                        int w = attr != null ? Mathf.Max(1, attr.itemSize.x) : 1;
                        int h = attr != null ? Mathf.Max(1, attr.itemSize.y) : 1;
                        if (it.rotateFlag)
                        {
                            int tmp = w; w = h; h = tmp;
                        }
                        int cx = Mathf.Max(0, it.inventoryCoordinate.x);
                        int cy = Mathf.Max(0, it.inventoryCoordinate.y);
                        maxUsedX = Math.Max(maxUsedX, cx + w);
                        maxUsedY = Math.Max(maxUsedY, cy + h);
                    }
                }
            }
            catch { }

            int finalW = Math.Max(designed.x, maxUsedX);
            int finalH = Math.Max(designed.y, maxUsedY);
            LastCargoShrinkClamped = (finalW > designed.x || finalH > designed.y);
            LastActualCargoSize = new Vector2Int(finalW, finalH);

            bool sizeChanged =
                inv.inventorySizeX != finalW ||
                inv.inventorySizeY != finalH ||
                inv.inventorySize.x != finalW ||
                inv.inventorySize.y != finalH ||
                (_vehicle != null && (_vehicle.inventorySize.x != finalW || _vehicle.inventorySize.y != finalH));

            if (sizeChanged)
            {
                inv.inventorySize = new Vector2Int(finalW, finalH);
                inv.inventorySizeX = finalW;
                inv.inventorySizeY = finalH;
                if (_vehicle != null)
                    _vehicle.inventorySize = new Vector2Int(finalW, finalH);
                try { inv.SetOccupyDataDirty(); } catch { }
                try { inv.RefreshOccupyData(); } catch { }
                try { inv.onChangeAction?.Invoke(inv); } catch { }

                if (relayoutIfOpen)
                {
                    try
                    {
                        var lp = LootInventoryPanel._instance;
                        if (lp != null && lp.gameObject != null && lp.gameObject.activeInHierarchy &&
                            LootInventoryPanel.CurrentOpenInventoryData != null && LootInventoryPanel.CurrentOpenInventoryData.Pointer == inv.Pointer)
                        {
                            string title = TitanModularCatalog.BuildMechCargoTitle(Loadout);
                            inv.inventoryTitleName = title;
                            lp.ClosePanel();
                            lp.OpenPanel(inv, title, null);
                        }
                    }
                    catch { }
                }
            }
            return LastActualCargoSize;
        }

        [HideFromIl2Cpp]
        internal void SetHullHpAndPersist(float newHp)
        {
            if (_vehicle == null) return;
            float maxHp = MaxHullHp;
            float clamped = Mathf.Clamp(newHp, ArmorDisableHpFloor, maxHp);
            if (_vehicle.bodyworkData != null)
            {
                _vehicle.bodyworkData.maxhp = maxHp;
                _vehicle.bodyworkData.hp = clamped;
            }
            _vehicle.vehicleBodyWorkHP = clamped;
            if (clamped > 1.5f) _wasArmorDisabled = false;
        }

        [HideFromIl2Cpp]
        internal void ClampHullFloorAndCheckDisable()
        {
            if (_vehicle == null) return;
            float maxHp = MaxHullHp;
            float cur = CurrentHullHp;
            float clamped = Mathf.Clamp(cur, ArmorDisableHpFloor, maxHp);
            if (_vehicle.bodyworkData != null)
            {
                _vehicle.bodyworkData.maxhp = maxHp;
                _vehicle.bodyworkData.hp = clamped;
            }
            _vehicle.vehicleBodyWorkHP = clamped;

            if (IsArmorDisabled)
            {
                if (!_wasArmorDisabled)
                {
                    _wasArmorDisabled = true;
                    SetEngineRunning(false, false);
                    PlayClip(TitanAudioSynth.ClipRailgunOverheat, 0.85f, 0.92f);
                    TitanMechManager.ShowToast(
                        "【装甲临界瘫痪】泰坦机甲结构严重受损，核心已强制熄火锁定以保护部件与货舱！请下机通过工具菜单执行【野外应急焊补】，或返回龙门架电弧大修。",
                        true);
                }
            }
            else if (_wasArmorDisabled)
            {
                _wasArmorDisabled = false;
            }
        }

        [HideFromIl2Cpp]
        internal bool TryFieldEmergencyRepair()
        {
            if (_vehicle == null) return false;
            float maxHp = MaxHullHp;
            float curHp = CurrentHullHp;
            float capHp = maxHp * FieldRepairMaxRatio;

            if (curHp >= maxHp - 1f)
            {
                TitanMechManager.ShowToast("机甲装甲完好，无需维修。", false);
                return false;
            }
            if (curHp >= capHp - 1f)
            {
                TitanMechManager.ShowToast("野外应急焊补最高只能恢复至 50% 装甲！完整修复请开回基地【重装泰坦总装龙门架】执行电弧大修。", false);
                return false;
            }

            var invs = TitanFactoryManager.CollectAccessibleInventories(null, this);
            var resolved = TitanModularCatalog.ResolveIngredients(new[]
            {
                new TitanMatReqSpec
                {
                    VanillaPreferredId = 8,
                    VanillaCnKeywords = new[] { "铁块", "金属板材" },
                    VanillaEnKeywords = new[] { "Iron" },
                    VanillaCount = FieldRepairIronCost,
                    LabelCn = "铁块"
                }
            });
            if (resolved.Count == 0 || resolved[0].ItemId < 0)
            {
                TitanMechManager.ShowToast("未能解析金属焊补材料编号，请回基地龙门架维修。", false);
                return false;
            }

            var counts = TitanFactoryManager.CountMaterialsInInventories(invs);
            int matId = resolved[0].ItemId;
            string matName = resolved[0].Name;
            counts.TryGetValue(matId, out int have);
            if (have < FieldRepairIronCost)
            {
                TitanMechManager.ShowToast(TitanL10n.L2($"野外应急焊补需要 {matName} ×{FieldRepairIronCost}（当前随身/货舱共有 {have}）。", $"Field emergency welding requires {matName} x{FieldRepairIronCost} (currently have {have} in bag/cargo)."), false);
                return false;
            }
            if (!TitanFactoryManager.ConsumeIngredients(invs, resolved))
            {
                TitanMechManager.ShowToast("应急焊补扣料失败，请检查材料是否在随身背包或未上锁的机甲货舱内。", false);
                return false;
            }

            bool wasDisabled = IsArmorDisabled;
            float nextHp = Mathf.Min(capHp, curHp + maxHp * FieldRepairRestoreRatio);
            float added = Mathf.Max(0f, nextHp - curHp);
            SetHullHpAndPersist(nextHp);
            ClampHullFloorAndCheckDisable();
            PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.80f, 1.0f);

            if (wasDisabled)
            {
                TitanMechManager.ShowToast(
                    $"【应急焊补完成】装甲恢复至 {nextHp:F0}/{maxHp:F0}（{(nextHp / maxHp * 100f):F0}%），瘫痪已解除！可登舱按 [K] 重新点火返航。",
                    true);
            }
            else
            {
                TitanMechManager.ShowToast(
                    $"【应急焊补完成】恢复 {added:F0} 点装甲，当前 {nextHp:F0}/{maxHp:F0}（野外上限 50%）。",
                    true);
            }
            if (!_applyingNetState) TitanNetSync.BroadcastMutation(this);
            return true;
        }

        [HideFromIl2Cpp]
        internal void ApplyLoadoutAndRebuild3D(TitanLoadoutState newLoadout, float? overrideHpRatio = null, bool skipPersist = false)
        {
            if (newLoadout == null) return;
            float oldMax = Mathf.Max(1f, MaxHullHp);
            float curHp = CurrentHullHp > 0f ? CurrentHullHp : oldMax;
            float prevRatio = Mathf.Clamp01(curHp / oldMax);

            Loadout = newLoadout.Clone();
            _liveryId = TitanBlueprintLoader.Liveries.ContainsKey(Loadout.LiveryId) ? Loadout.LiveryId : "wasteland_olive";
            Loadout.LiveryId = _liveryId;
            CoreEnergy = Mathf.Min(CoreEnergy, MaxCoreEnergy);

            float newMaxFuel = TitanPowerFuelSystem.GetMaxReactorFuel(Loadout.CoreId);
            if (!_fuelInitializedFromLoadout)
            {
                _fuelInitializedFromLoadout = true;
                _reactorFuel = Loadout.ReactorFuel >= 0f
                    ? Mathf.Clamp(Loadout.ReactorFuel, 0f, newMaxFuel)
                    : newMaxFuel;
            }
            else if (newLoadout.ReactorFuel >= 0f && Mathf.Abs(newLoadout.ReactorFuel - _reactorFuel) > 1f)
            {
                _reactorFuel = Mathf.Clamp(newLoadout.ReactorFuel, 0f, newMaxFuel);
            }
            else
            {
                _reactorFuel = Mathf.Clamp(_reactorFuel, 0f, newMaxFuel);
            }
            Loadout.ReactorFuel = _reactorFuel;
            if (_reactorFuel <= 0.1f)
            {
                SetEngineRunning(false, false);
            }
            SyncHostFuelTankReadout();
            if (!string.Equals(Loadout.RightArmId, "arm_blade", StringComparison.Ordinal))
            {
                IsChainsawSawing = false;
                ChainsawTemp = 0f;
                ChainsawOverheated = false;
                TitanChainsawAudio.StopImmediate();
            }

            TitanBlueprintLoader.CollectSubmeshesForLoadout(Loadout, _tempLoadoutNodes);
            EnsureCustomPaintLayersLoadedFromDisk();
            RebuildCustomPaintTexturesForCurrentLoadout();

            int prevShieldVerts = _shieldTotalVerts;
            _shieldParts.Clear();
            _hitParts.Clear();
            _activeNodeGeoms.Clear();
            _hitProjCacheFrame = -1;
            _lastBroadphaseSyncTime = -10f;
            int nextTotalVerts = 0;

            foreach (var kv in _nodeMeshFilters)
            {
                string nodeName = kv.Key;
                var mf = kv.Value;
                _nodeMeshRenderers.TryGetValue(nodeName, out var mr);
                if (mf == null || mr == null) continue;

                if (_tempLoadoutNodes.TryGetValue(nodeName, out var geom) && geom != null && geom.Mesh != null)
                {
                    _activeNodeGeoms[nodeName] = geom;
                    mf.sharedMesh = geom.Mesh;
                    mr.sharedMaterial = ResolveNodeMaterial(geom);
                    mr.enabled = true;
                    if (geom.CompactVerts != null && geom.DoubleTris != null && geom.CompactVerts.Length > 0 && geom.DoubleTris.Length > 0)
                    {
                        _shieldParts.Add(new ShieldSubmeshPart
                        {
                            Node = mf.transform,
                            LocalVerts = geom.CompactVerts,
                            LocalTris = geom.DoubleTris,
                        });
                        nextTotalVerts += geom.CompactVerts.Length;
                    }
                    bool skipHitArmor = string.Equals(nodeName, "right_mg_barrels", StringComparison.Ordinal) ||
                                        string.Equals(nodeName, "right_mg_body", StringComparison.Ordinal) ||
                                        string.Equals(nodeName, "right_mg_flash", StringComparison.Ordinal);
                    if (!skipHitArmor && geom.ExactLocalVerts != null && geom.SingleTris != null &&
                        geom.ExactLocalVerts.Length > 0 && geom.SingleTris.Length >= 3)
                    {
                        _hitParts.Add(new HitSubmeshPart
                        {
                            Node = mf.transform,
                            NodeName = nodeName,
                            LocalVerts = geom.ExactLocalVerts,
                            SingleTris = geom.SingleTris,
                            Projected2D = new Vector2[geom.ExactLocalVerts.Length],
                        });
                    }
                }
                else
                {
                    mf.sharedMesh = null;
                    mr.sharedMaterial = _mechMat;
                    mr.enabled = false;
                }
            }

            if (_distortionShieldGo != null && nextTotalVerts != prevShieldVerts)
            {
                Destroy(_distortionShieldGo);
                _distortionShieldGo = null;
                _distortionShieldMf = null;
                _distortionShieldMr = null;
                if (_distortionShieldMesh != null)
                {
                    Destroy(_distortionShieldMesh);
                    _distortionShieldMesh = null;
                }
                _shieldVertBuffer = null;
                _shieldUvBuffer = null;
                _shieldTotalVerts = 0;
            }

            float nextMaxHp = MaxHullHp;
            float targetRatio = overrideHpRatio ?? prevRatio;
            if (_vehicle != null)
            {
                if (_vehicle.bodyworkData != null)
                {
                    _vehicle.bodyworkData.maxhp = nextMaxHp;
                    _vehicle.bodyworkData.hp = Mathf.Clamp(nextMaxHp * targetRatio, 1f, nextMaxHp);
                    _vehicle.vehicleBodyWorkHP = _vehicle.bodyworkData.hp;
                }
                else
                {
                    _vehicle.vehicleBodyWorkHP = Mathf.Clamp(nextMaxHp * targetRatio, 1f, nextMaxHp);
                }
            }

            if (!skipPersist) MarkLoadoutDirtyAndPersist();
            SyncDynamicCargoSize(true);
            RefreshAtlasTexture();
            ApplyPoseAndMarkDirty();
            if (_bound) SyncDynamicBroadphaseCollider(true);
            _forceRenderDirty = true;
            _vehicle?.MarkVehicleVisualDirty(4);
            if (!_applyingNetState && !skipPersist && _bound) TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal bool CanEnterDrive(out string reason)
        {
            if (Loadout != null && Loadout.IsDriveReady())
            {
                reason = null;
                return true;
            }
            reason = "机甲缺少【核心躯干 / 下肢底盘 / 动力炉心】关键部件，无法驾驶！请先在总装龙门架装齐。";
            return false;
        }

        [HideFromIl2Cpp]
        internal float ModifyIncomingDamage(float incomingDamage)
        {
            _lastDamagedAt = Time.unscaledTime;
            float dmg = Mathf.Max(0f, incomingDamage);
            if (Loadout != null && string.Equals(Loadout.TorsoId, "torso_fortress", StringComparison.Ordinal))
            {
                dmg *= 0.65f;
                if (incomingDamage > 1f && Time.unscaledTime - _lastFortressArmorSfxAt >= 0.65f)
                {
                    _lastFortressArmorSfxAt = Time.unscaledTime;
                    PlayClip(TitanAudioSynth.ClipFortressArmor, 0.72f, UnityEngine.Random.Range(0.95f, 1.05f));
                }
            }
            if (_empShieldTimer > 0f)
                dmg *= 0.20f;
            if (_ramChargeTimer > 0f)
                dmg *= 0.50f;
            return dmg;
        }

        [HideFromIl2Cpp]
        internal string GetPrimaryButtonLabel()
        {
            switch (Loadout?.RightArmId)
            {
                case "arm_vulcan": return TitanL10n.L("30mm火神炮", "30mm火神砲", "30mm Vulcan");
                case "arm_railgun": return TitanL10n.L("105mm电磁炮", "105mm電磁砲", "105mm Railgun");
                case "arm_flamer": return TitanL10n.L("双联喷火器", "雙聯噴火器", "Twin Flamer");
                case "arm_blade": return TitanL10n.L("高频链锯刃", "高頻鏈鋸刃", "Chainsaw");
                default: return TitanL10n.L("右臂空缺", "右臂空缺", "No R-Arm");
            }
        }

        [HideFromIl2Cpp]
        internal string GetPrimaryAmmoReadout()
        {
            string rId = Loadout?.RightArmId ?? "";
            if (string.IsNullOrEmpty(rId)) return TitanL10n.L("未装配", "未裝配", "Empty");
            if (string.Equals(rId, "arm_blade", StringComparison.Ordinal))
            {
                return ChainsawOverheated
                    ? TitanL10n.L("过热冷却!", "過熱冷卻!", "OVERHEAT!")
                    : TitanL10n.L($"热锯 {ChainsawTemp:F0}%", $"熱鋸 {ChainsawTemp:F0}%", $"Heat {ChainsawTemp:F0}%");
            }
            string aid = TitanModularCatalog.GetPrimaryAmmoIdForArm(rId);
            if (string.IsNullOrEmpty(aid)) return TitanL10n.L("能量驱动", "能量驅動", "Energy");
            int total = Loadout.GetTotalAmmo(aid);
            if (string.Equals(rId, "arm_railgun", StringComparison.Ordinal))
            {
                if (RailgunOverheated) return TitanL10n.L($"过热 {_railgunOverheatTimer:F1}s", $"過熱 {_railgunOverheatTimer:F1}s", $"Hot {_railgunOverheatTimer:F1}s");
                if (RailgunCharging) return TitanL10n.L($"蓄力 {RailgunChargeRatio * 100f:F0}%", $"蓄力 {RailgunChargeRatio * 100f:F0}%", $"Charge {RailgunChargeRatio * 100f:F0}%");
            }
            return total > 0
                ? TitanL10n.L($"弹药:{total}", $"彈藥:{total}", $"Ammo:{total}")
                : TitanL10n.L("弹尽(需装箱)", "彈盡(需裝箱)", "Empty(Load)");
        }

        [HideFromIl2Cpp]
        internal string GetSecondaryButtonLabel()
        {
            switch (Loadout?.LeftShoulderId)
            {
                case "left_grenade": return TitanL10n.L("6联榴弹", "6聯榴彈", "6x Grenade");
                case "left_acid_mortar": return TitanL10n.L("强酸迫击", "強酸迫擊", "Acid Mortar");
                case "left_emp_shield": return _empShieldTimer > 0f
                    ? TitanL10n.L($"护盾({_empShieldTimer:F1}s)", $"護盾({_empShieldTimer:F1}s)", $"Shield({_empShieldTimer:F1}s)")
                    : TitanL10n.L("护盾EMP", "護盾EMP", "EMP Shield");
                case "left_swarm": return TitanL10n.L("蜂群飞弹", "蜂群飛彈", "Swarm Pod");
                default: return TitanL10n.L("左肩空缺", "左肩空缺", "No L-Pod");
            }
        }

        [HideFromIl2Cpp]
        internal string GetLegButtonLabel()
        {
            switch (Loadout?.LegsId)
            {
                case "legs_tracked": return TitanL10n.L("野牛冲锋", "野牛衝鋒", "Bull Charge");
                case "legs_thruster": return TitanL10n.L("喷射飞跃", "噴射飛躍", "Jet Leap");
                case "legs_hydraulic": return TitanL10n.L("震地重踏", "震地重踏", "Heavy Stomp");
                default: return TitanL10n.L("无下肢", "無下肢", "No Legs");
            }
        }

        [HideFromIl2Cpp]
        internal void SetLivery(string liveryId)
        {
            if (!TitanBlueprintLoader.Liveries.ContainsKey(liveryId)) return;
            _liveryId = liveryId;
            if (Loadout != null)
            {
                Loadout.LiveryId = liveryId;
                Loadout.CustomThemeId = "";
            }
            RebuildCustomPaintTexturesForCurrentLoadout();
            MarkLoadoutDirtyAndPersist();
            RefreshAtlasTexture();
            _vehicle?.MarkVehicleVisualDirty(4);
            if (!_applyingNetState) TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal void ToggleLivery()
        {
            SetLivery(_liveryId == "wasteland_olive" ? "obsidian_guard" : "wasteland_olive");
        }

        [HideFromIl2Cpp]
        internal void SyncHostFuelTankReadout()
        {
            if (_vehicle == null || _vehicle.fuelTankData == null) return;
            float maxTk = _vehicle.vehicleFuelTankSize > 1f ? _vehicle.vehicleFuelTankSize : 100f;
            float ratio = ReactorFuelRatio;
            // Keep >= 0.8f so vanilla car HUD never falsely pops engine-stall warnings independent of Titan engine control
            _vehicle.fuelTankData.fuel = Mathf.Clamp(ratio * maxTk, 0.8f, maxTk);
        }

        [HideFromIl2Cpp]
        internal void AddReactorFuel(float delta)
        {
            float maxF = MaxReactorFuel;
            _reactorFuel = Mathf.Clamp(_reactorFuel + delta, 0f, maxF);
            if (Loadout != null) Loadout.ReactorFuel = _reactorFuel;
            if (ReactorFuelRatio > 0.16f) _lowFuelWarned = false;
            SyncHostFuelTankReadout();
            MarkLoadoutDirtyAndPersist();
            if (!_applyingNetState) TitanNetSync.BroadcastMutation(this);
        }

        [HideFromIl2Cpp]
        internal void TopUpVitalStats()
        {
            if (_vehicle == null) return;
            float maxHp = MaxHullHp;
            _vehicle.vehicleBodyWorkHP = Mathf.Max(_vehicle.vehicleBodyWorkHP, maxHp);
            if (_vehicle.bodyworkData != null)
            {
                _vehicle.bodyworkData.maxhp = maxHp;
                _vehicle.bodyworkData.hp = maxHp;
            }
            _wasArmorDisabled = false;
            _reactorFuel = MaxReactorFuel;
            _lowFuelWarned = false;
            _fuelInitializedFromLoadout = true;
            if (Loadout != null) Loadout.ReactorFuel = _reactorFuel;
            CoreEnergy = MaxCoreEnergy;
            EnsureHostVehicleSystemsHealthy();
            MarkLoadoutDirtyAndPersist();
        }

        [HideFromIl2Cpp]
        internal void EnsureHostVehicleSystemsHealthy()
        {
            if (_vehicle == null) return;
            float maxHp = MaxHullHp;
            _vehicle.inVehicleCharacterDamageTakenFloat = 0f;
            if (_vehicle.bodyworkData != null)
            {
                _vehicle.bodyworkData.maxhp = maxHp;
                float clamped = Mathf.Clamp(_vehicle.bodyworkData.hp, ArmorDisableHpFloor, maxHp);
                _vehicle.bodyworkData.hp = clamped;
                _vehicle.vehicleBodyWorkHP = clamped;
            }
            else
            {
                _vehicle.vehicleBodyWorkHP = Mathf.Clamp(_vehicle.vehicleBodyWorkHP, ArmorDisableHpFloor, maxHp);
            }
            SyncHostFuelTankReadout();
            if (_vehicle.batteryData != null)
            {
                _vehicle.batteryData.hp = _vehicle.batteryData.maxhp;
                if (_vehicle.batteryData.IsBatteryPowerManaged())
                {
                    _vehicle.batteryData.SetBatteryPower(_vehicle.batteryData.GetBatteryCapacity());
                }
            }
            if (IsArmorDisabled)
            {
                _wasArmorDisabled = true;
                SetEngineRunning(false, false);
                WarnArmorDisabledThrottled();
                return;
            }
            if (IsFuelDepleted)
            {
                SetEngineRunning(false, false);
                WarnFuelDepletedThrottled();
                return;
            }
            if (Loadout != null)
            {
                if (string.Equals(Loadout.TorsoId, "torso_fortress", StringComparison.Ordinal))
                    PlayClip(TitanAudioSynth.ClipFortressArmor, 0.72f, 1.0f);
                else if (string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal))
                    PlayClip(TitanAudioSynth.ClipReconCritLock, 0.55f, 1.0f);
            }
        }

        [HideFromIl2Cpp]
        internal void RefreshAtlasTexture()
        {
            if (_mechMat == null) return;
            if (!TitanBlueprintLoader.Liveries.TryGetValue(_liveryId, out var pal))
                pal = TitanBlueprintLoader.Liveries["wasteland_olive"];
            Texture2D tex = IsHeadlightsOn() ? pal.AtlasLampOn : pal.AtlasLampOff;
            if (tex != null)
            {
                _mechMat.mainTexture = tex;
                if (_mechMat.HasProperty("_BaseMap")) _mechMat.SetTexture("_BaseMap", tex);
            }

            foreach (var kv in _activeNodeGeoms)
            {
                var geom = kv.Value;
                if (geom == null) continue;
                if (_nodeMeshRenderers.TryGetValue(kv.Key, out var mr) && mr != null)
                {
                    mr.sharedMaterial = ResolveNodeMaterial(geom);
                }
            }
            SyncChestLamp3DVisuals();
            _forceRenderDirty = true;
        }

        [HideFromIl2Cpp]
        private bool IsLocalPlayerDriver(HumanCharacterController player)
        {
            return player != null && _vehicle != null &&
                (_vehicle.driverCharacterController == player || (player.isDriving && player.drivingVehicle == _vehicle));
        }

        public void Update()
        {
            if (!_bound || _vehicle == null) return;
            if (_audioRigGo != null)
            {
                _audioRigGo.transform.position = _vehicle.transform.position;
            }
            if (Time.timeScale <= 0.001f) return;

            float dt = Time.deltaTime;
            if (IsArmorDisabled)
            {
                if (IsEngineRunning) SetEngineRunning(false, false);
                if (Time.unscaledTime >= _nextDisabledSmokeAt)
                {
                    _nextDisabledSmokeAt = Time.unscaledTime + 0.35f;
                    Vector2 smokePos = GetChestCenterWorld2D() + new Vector2(UnityEngine.Random.Range(-0.22f, 0.22f), 0.35f);
                    Vector2 smokeVel = new Vector2(UnityEngine.Random.Range(-0.25f, 0.25f), 0.95f);
                    SpawnSmokeTrailPuff(smokePos, smokeVel, new Color(0.16f, 0.16f, 0.18f, 0.72f), 0.38f, 1.35f);
                    var qMrSmoke = GetQuadMeshRenderer();
                    TitanMechVfx.EmitChainsawOverheatSteam(
                        smokePos,
                        _vehicle.transform.position.z,
                        qMrSmoke != null ? qMrSmoke.gameObject.layer : 0,
                        qMrSmoke != null ? qMrSmoke.sortingLayerID : 195132465,
                        (qMrSmoke != null ? qMrSmoke.sortingOrder : 100) + 2);
                }
            }
            if (GrenadeCooldown > 0f) GrenadeCooldown = Mathf.Max(0f, GrenadeCooldown - dt);
            if (StompCooldown > 0f) StompCooldown = Mathf.Max(0f, StompCooldown - dt);
            if (_fireCooldown > 0f) _fireCooldown = Mathf.Max(0f, _fireCooldown - dt);
            if (_recoilOffset > 0f) _recoilOffset = Mathf.Max(0f, _recoilOffset - dt * 0.9f);
            if (_trampleTick > 0f) _trampleTick = Mathf.Max(0f, _trampleTick - dt);
            if (_isFiringUiTimer > 0f) _isFiringUiTimer = Mathf.Max(0f, _isFiringUiTimer - dt);
            if (_empShieldTimer > 0f) _empShieldTimer = Mathf.Max(0f, _empShieldTimer - dt);
            if (_muzzleLightTimer > 0f)
            {
                _muzzleLightTimer = Mathf.Max(0f, _muzzleLightTimer - dt);
                if (_vulcanMuzzleLight != null)
                {
                    float dur = _gunLightFadeDuration > 0.01f ? _gunLightFadeDuration : 0.15f;
                    float u = Mathf.Clamp01(_muzzleLightTimer / dur);
                    _vulcanMuzzleLight.intensity = _currentGunLightPeak * u;
                    if (_muzzleLightTimer <= 0f && _vulcanMuzzleLight.enabled)
                        _vulcanMuzzleLight.enabled = false;
                }
            }

            bool isRemotePuppet = IsRemotePuppetInMultiplayer();

            // Core Energy Regeneration (30/s for Cold Fusion, 16/s for Standard/Autoloader) — only while reactor is running
            float maxE = MaxCoreEnergy;
            float regenPerSec = (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal)) ? 30f : 16f;
            if (IsEngineRunning && !IsArmorDisabled && !IsFuelDepleted && CoreEnergy < maxE)
            {
                CoreEnergy = Mathf.Min(maxE, CoreEnergy + regenPerSec * dt);
            }

            if (_acidMeltUntilByCharPtr.Count > 64)
            {
                _acidMeltUntilByCharPtr.Clear();
            }

            // Autoloader Core Out-of-Combat Nano-Repair (silenced when engine is off; skipped on client puppet replicas)
            bool nanoRepairingNow = false;
            if (!isRemotePuppet && IsEngineRunning && !IsArmorDisabled && !IsFuelDepleted && Loadout != null && string.Equals(Loadout.CoreId, "core_autoloader", StringComparison.Ordinal))
            {
                float maxHp = MaxHullHp;
                if (Time.unscaledTime - _lastDamagedAt >= 5.0f && CurrentHullHp > 0f && CurrentHullHp < maxHp)
                {
                    nanoRepairingNow = true;
                    SetHullHpAndPersist(CurrentHullHp + maxHp * 0.008f * dt);
                    _lastNanoRepairActiveAt = Time.unscaledTime;
                    if (!_wasNanoRepairing || Time.unscaledTime - _lastNaniteRepairSfxAt >= 3.5f)
                    {
                        _lastNaniteRepairSfxAt = Time.unscaledTime;
                        PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.44f, UnityEngine.Random.Range(0.96f, 1.04f));
                    }
                }
            }
            _wasNanoRepairing = nanoRepairingNow;

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            bool isLocalDriver = IsLocalPlayerDriver(player);

            // Reactor Fuel Consumption while Engine is Running (authoritative only for local driver or host-owned)
            if (IsEngineRunning && !IsArmorDisabled && !IsFuelDepleted && (isLocalDriver || !TitanNetSync.IsClientOnly()))
            {
                float burn = 0.25f;
                float moveSpd = GetCurrentActualSpeed();
                if (moveSpd > 0.15f)
                {
                    burn += (SpeedGear == 1 ? 0.55f : (SpeedGear == 2 ? 0.85f : 1.25f));
                }
                if (_isFiringUiTimer > 0f || RailgunCharging || IsChainsawSawing || _ramChargeTimer > 0f || _jetLeapTimer > 0f)
                {
                    burn += 0.85f;
                }
                if (_mechHeadlightsOn) burn += 0.08f;
                if (nanoRepairingNow) burn += 0.60f;
                burn *= TitanPowerFuelSystem.GetFuelBurnMultiplier(Loadout?.CoreId);

                _reactorFuel = Mathf.Max(0f, _reactorFuel - burn * dt);
                if (Loadout != null) Loadout.ReactorFuel = _reactorFuel;

                if (ReactorFuelRatio <= 0.15f && _reactorFuel > 0.1f && !_lowFuelWarned)
                {
                    _lowFuelWarned = true;
                    if (isLocalDriver)
                        TitanMechManager.ShowToast("【能源低位预警】机甲动力能源低于 15%，请尽快按 [Q] 打开货舱加注燃料！", true);
                }

                if (_reactorFuel <= 0.1f)
                {
                    _reactorFuel = 0f;
                    if (Loadout != null) Loadout.ReactorFuel = 0f;
                    SetEngineRunning(false, false);
                    SyncHostFuelTankReadout();
                    MarkLoadoutDirtyAndPersist();
                    if (isLocalDriver)
                    {
                        PlayClip(TitanAudioSynth.ClipRailgunOverheat, 0.72f, 0.85f);
                        TitanMechManager.ShowToast(
                            $"【核心能源耗尽】泰坦动力炉已熄火！请下机按 [Q] 货舱或工具菜单加注（{TitanPowerFuelSystem.GetActiveFuelHintText()}）。",
                            true);
                    }
                }
                else if (Time.unscaledTime >= _nextFuelPersistAt)
                {
                    _nextFuelPersistAt = Time.unscaledTime + 4.0f;
                    SyncHostFuelTankReadout();
                    _ammoDirty = true;
                }
            }

            // Debounced Ammo & Fuel Persistence to VehicleData
            if (_ammoDirty && Time.unscaledTime >= _nextAmmoPersistAt)
            {
                MarkLoadoutDirtyAndPersist();
            }

            if (_railgunOverheatTimer > 0f)
            {
                _railgunOverheatTimer = Mathf.Max(0f, _railgunOverheatTimer - dt);
                if (_railgunOverheatTimer <= 0.001f)
                {
                    _railgunOverheatTimer = 0f;
                    if (isLocalDriver)
                        TitanMechManager.ShowToast("105mm 电磁重炮过热已散尽，蓄力系统就绪！", true);
                }
            }

            TickGrenades(dt);
            TickAcidPools(dt, gc, player);
            TickSwarmMissiles(dt, gc, player);
            TickFadeLines(dt);
            UpdateEmpShieldRing();
            TickStompDistortionRipples(dt, gc);

            if (_vehicle.engine != null && _vehicle.engine.enabled)
            {
                SilenceHostVehicleAudio();
            }

            bool uiBlocked = TitanMechManager.IsBlockingUIOpen();
            bool inputBlocked = uiBlocked || TitanAudioSettingsUI.IsOpen;

            if (isLocalDriver)
            {
                _hasRemoteNetPose = false;
                TickLegLocomotionInputs(dt, player, inputBlocked);
                TickPlayerCombatInputs(dt, gc, player);
                MaybeBroadcastNetPose();
            }
            else if (TitanNetSync.IsOnline() && _hasRemoteNetPose && (Time.unscaledTime - _lastRemotePoseRxTime) < 3.5f)
            {
                TickRemotePuppetPresentation(dt, gc, player);
                if (_pendingSalvoShots > 0)
                {
                    TickPendingSalvo(dt, gc, player);
                }
            }
            else
            {
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
                _flamerFiringActive = false;
                _flamerStopHoldTimer = 0f;
                _ramChargeTimer = 0f;
                _jetLeapTimer = 0f;
                _desiredMoveVel = Vector2.zero;
                _trackThrottleSign = 0;
                _hasTrackTracePos = false;
                _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0f, dt * 6.0f);
                if (_gaitAmp <= 0.001f)
                {
                    _walkPhase = 0f;
                    _prevStepHalf = -1;
                }
                MoveStateLabel = "驻停待命";
                TickChainsawWeapon(dt, gc, player, false, false);
                if (_pendingSalvoShots > 0)
                {
                    TickPendingSalvo(dt, gc, player);
                }
            }

            UpdateReactorHumAudio(dt, isLocalDriver, uiBlocked, player);
            UpdateServoWhirAudio(dt, isLocalDriver, inputBlocked);
            UpdateTrackRollAudio(dt, isLocalDriver, inputBlocked);
            UpdateSpecialLoopAudios(dt, isLocalDriver, inputBlocked);
            UpdateHeadingChevron(isLocalDriver && !inputBlocked);

            if (_stompPhase > 0f)
            {
                _stompPhase += dt / 0.62f;
                if (!_stompTriggeredImpact && _stompPhase >= 0.72f)
                {
                    _stompTriggeredImpact = true;
                    ExecuteShockwaveImpact(gc, player);
                }
                if (_stompPhase >= 1.0f)
                {
                    _stompPhase = 0f;
                    _stompTriggeredImpact = false;
                }
            }
        }

        [HideFromIl2Cpp]
        private void TickLegLocomotionInputs(float dt, HumanCharacterController player, bool uiBlocked)
        {
            if (uiBlocked)
            {
                _ramChargeTimer = 0f;
                _jetLeapTimer = 0f;
                _desiredMoveVel = Vector2.zero;
                _trackThrottleSign = 0;
                _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0f, dt * 6.0f);
                MoveStateLabel = "界面操作中";
                return;
            }

            if (!IsEngineRunning)
            {
                _ramChargeTimer = 0f;
                _jetLeapTimer = 0f;
                _desiredMoveVel = Vector2.zero;
                _trackThrottleSign = 0;
                _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0f, dt * 6.0f);
                MoveStateLabel = "引擎已熄火";
                if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S) ||
                    Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.D) ||
                    Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow) ||
                    Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow))
                {
                    WarnEngineOffThrottled();
                }
                return;
            }

            // Active Falcon Vector Jet-Leap overrides regular walking until touchdown
            if (_jetLeapTimer > 0f)
            {
                _jetLeapTimer = Mathf.Max(0f, _jetLeapTimer - dt);
                _desiredMoveVel = _jetLeapDir * 10.2f;
                _gaitAmp = 0.25f;
                _trackThrottleSign = 0;
                MoveStateLabel = "矢量喷跃中";

                _jetTrailTick -= dt;
                if (_jetTrailTick <= 0f)
                {
                    _jetTrailTick = 0.042f;
                    var qMr = GetQuadMeshRenderer();
                    int layer = qMr != null ? qMr.gameObject.layer : 0;
                    int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
                    int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 2;
                    Vector2 rear = GetFootGroundCenterWorld2D() - _jetLeapDir * 0.55f;
                    TitanMechVfx.EmitJetLeapPlume(this.Pointer, rear, _vehicle.transform.position.z, _jetLeapDir, layer, sortId, aboveOrd, sortId);
                }

                if (_jetLeapTimer <= 0f)
                {
                    _desiredMoveVel = Vector2.zero;
                    Vector2 landPos = GetFootGroundCenterWorld2D();
                    var gc = GameController.instance;
                    TriggerStompDistortionShockwave(gc, landPos);
                    PlayClip(TitanAudioSynth.ClipShockwaveStomp, 0.92f, 1.08f);
                    try { CameraControl.instance?.SetCameraShake(0.42f); } catch { }
                    ApplyHostileAoEDamage(player, landPos, 4.2f, ZedTitanMechPlugin.CfgStompDamage.Value * 0.9f, 2.2f);
                }
                return;
            }

            // Active Rhino Tracked Bull-Charge (smooth crawler glide, zero stepping)
            if (_ramChargeTimer > 0f)
            {
                _ramChargeTimer = Mathf.Max(0f, _ramChargeTimer - dt);
                _desiredMoveVel = _ramDirWorld2D * 10.5f;
                _gaitAmp = 1.0f;
                _trackThrottleSign = 1;
                MoveStateLabel = "野牛重装冲锋";

                EmitTrackedMotionMarks(_ramDirWorld2D, true);
                ApplyRhinoRamImpact(player);
                return;
            }

            float turnIn = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) turnIn += 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) turnIn -= 1f;

            float throttleIn = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) throttleIn += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) throttleIn -= 1f;

            float turnMul = (Loadout != null && string.Equals(Loadout.LegsId, "legs_thruster", StringComparison.Ordinal)) ? 1.5f : 1.0f;
            if (Mathf.Abs(turnIn) > 0.01f)
            {
                _legYawDeg = Mathf.Repeat(_legYawDeg + turnIn * ZedTitanMechPlugin.CfgTurnSpeed.Value * turnMul * dt, 360f);
            }
            _legDirWorld2D = ScreenDirToWorld2D(new Vector2(Mathf.Cos(_legYawDeg * Mathf.Deg2Rad), Mathf.Sin(_legYawDeg * Mathf.Deg2Rad)));

            bool isTracked = Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal);

            if (Mathf.Abs(throttleIn) > 0.01f)
            {
                float dirSign = throttleIn > 0f ? 1f : -1f;
                float spd = GetCurrentGearSpeed() * (dirSign > 0f ? 1.0f : 0.72f);
                if (_stompPhase > 0.01f && _stompPhase < 0.78f) spd *= 0.25f;

                _desiredMoveVel = _legDirWorld2D * (dirSign * spd);

                if (isTracked)
                {
                    _trackThrottleSign = dirSign > 0f ? 1 : -1;
                    _gaitAmp = Mathf.MoveTowards(_gaitAmp, 1.0f, dt * 8.0f);
                    _walkPhase = 0f;
                    _prevStepHalf = -1;
                    EmitTrackedMotionMarks(_legDirWorld2D * dirSign, false);
                    MoveStateLabel = dirSign > 0f ? "履带平移推进" : "履带平移倒车";
                }
                else
                {
                    _trackThrottleSign = 0;
                    _gaitAmp = Mathf.MoveTowards(_gaitAmp, 1.0f, dt * 7.5f);
                    _walkPhase = Mathf.Repeat(_walkPhase + dirSign * dt * (spd * 0.27f), 1.0f);

                    int half = _walkPhase < 0.5f ? 0 : 1;
                    if (_prevStepHalf != half && _gaitAmp > 0.25f)
                    {
                        _prevStepHalf = half;
                        bool isThruster = Loadout != null && string.Equals(Loadout.LegsId, "legs_thruster", StringComparison.Ordinal);
                        var stepClip = isThruster ? (TitanAudioSynth.ClipThrusterStep ?? TitanAudioSynth.GetStepClip(half)) : TitanAudioSynth.GetStepClip(half);
                        PlayClip(stepClip, isThruster ? 0.66f : 0.74f, UnityEngine.Random.Range(0.96f, 1.04f));
                    }
                    MoveStateLabel = dirSign > 0f ? "推进迈步" : "倒退迈步";
                }

                if (_trampleTick <= 0f)
                {
                    _trampleTick = 0.22f;
                    DoFootTrample(player);
                }
            }
            else if (Mathf.Abs(turnIn) > 0.01f)
            {
                _desiredMoveVel = Vector2.zero;
                _trackThrottleSign = 0;

                if (isTracked)
                {
                    _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0.35f, dt * 7.0f);
                    _walkPhase = 0f;
                    _prevStepHalf = -1;
                    MoveStateLabel = turnIn > 0f ? "履带左转" : "履带右转";
                }
                else
                {
                    _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0.68f, dt * 6.5f);
                    _walkPhase = Mathf.Repeat(_walkPhase + dt * 1.15f, 1.0f);

                    int half = _walkPhase < 0.5f ? 0 : 1;
                    if (_prevStepHalf != half && _gaitAmp > 0.25f)
                    {
                        _prevStepHalf = half;
                        bool isThruster = Loadout != null && string.Equals(Loadout.LegsId, "legs_thruster", StringComparison.Ordinal);
                        var stepClip = isThruster ? (TitanAudioSynth.ClipThrusterStep ?? TitanAudioSynth.GetStepClip(half)) : TitanAudioSynth.GetStepClip(half);
                        PlayClip(stepClip, isThruster ? 0.48f : 0.54f, UnityEngine.Random.Range(1.02f, 1.08f));
                    }
                    MoveStateLabel = turnIn > 0f ? "左转踏步" : "右转踏步";
                }
            }
            else
            {
                _desiredMoveVel = Vector2.zero;
                _trackThrottleSign = 0;
                _gaitAmp = Mathf.MoveTowards(_gaitAmp, 0f, dt * 6.0f);
                if (_gaitAmp <= 0.001f)
                {
                    _walkPhase = 0f;
                    _prevStepHalf = -1;
                }
                MoveStateLabel = "驻停待命";
            }
        }

        [HideFromIl2Cpp]
        private void EmitTrackedMotionMarks(Vector2 moveDir, bool isCharge)
        {
            if (_vehicle == null) return;
            Vector3 curPos = _vehicle.transform.position;
            if (!_hasTrackTracePos)
            {
                _lastTrackTracePos = curPos;
                _hasTrackTracePos = true;
                return;
            }
            float moved = Vector2.Distance((Vector2)curPos, (Vector2)_lastTrackTracePos);
            if (moved < 0.01f) return;
            _lastTrackTracePos = curPos;
            _trackDustDistAccum += moved;

            float interval = isCharge ? 0.22f : 0.38f;
            if (_trackDustDistAccum < interval) return;
            _trackDustDistAccum = 0f;

            Vector2 fwd = moveDir.sqrMagnitude > 1e-4f ? moveDir.normalized : _legDirWorld2D;
            Vector2 right = new Vector2(fwd.y, -fwd.x);
            Vector2 footC = GetFootGroundCenterWorld2D();
            Vector2 treadL = footC - right * 0.62f - fwd * 0.35f;
            Vector2 treadR = footC + right * 0.62f - fwd * 0.35f;

            bool onGround = _vehicle.vehicleData == null || _vehicle.vehicleData.zLevel == 0;
            if (onGround)
            {
                try { SnowTrailController.Stamp(treadL, 0.42f, 0.35f); } catch { }
                try { SnowTrailController.Stamp(treadR, 0.42f, 0.35f); } catch { }
                try { TerrainGrassController._instance?.PressGrass(footC, 1.85f, 0.85f); } catch { }
            }

            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 1;
            TitanMechVfx.EmitTrackedDust(treadL, curPos.z, fwd, layer, sortId, belowOrd);
            TitanMechVfx.EmitTrackedDust(treadR, curPos.z, fwd, layer, sortId, belowOrd);
        }

        public void FixedUpdate()
        {
            if (!_bound || _vehicle == null) return;
            if (Mathf.Abs(Time.fixedTime - _lastPostFixedTime) > 0.0001f)
            {
                ApplyStepperPhysics(Time.fixedDeltaTime);
            }
        }

        [HideFromIl2Cpp]
        internal void OnPostVehicleFixedUpdate()
        {
            if (!_bound || _vehicle == null) return;
            _lastPostFixedTime = Time.fixedTime;
            ApplyStepperPhysics(Time.fixedDeltaTime);
        }

        [HideFromIl2Cpp]
        private void ApplyStepperPhysics(float fdt)
        {
            var rb = _vehicle.m_rigidbody;
            if (rb == null) return;

            // Keep 2D physics heading locked without disturbing the 3D isometric Vehicle root rotation
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.angularVelocity = 0f;
            if (Mathf.Abs(rb.rotation) > 0.01f) rb.rotation = 0f;
            if (_vehicle.vehicleData != null && Mathf.Abs(_vehicle.vehicleData.eularAngleZ) > 0.01f)
            {
                _vehicle.vehicleData.eularAngleZ = 0f;
                try { _vehicle.SetVehicleEularZ(0f); } catch { }
            }

            // Multiplayer puppet/remote replicas: yield position/velocity exclusively to NetVehicleSync.DrivePuppetVehicle
            if (IsRemotePuppetInMultiplayer())
            {
                _vehicle.lastSanePosition = _vehicle.transform.position;
                _vehicle.physicsAnomalyStreak = 0;
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            bool isLocalDriver = IsLocalPlayerDriver(player);
            Vector2 targetV = (isLocalDriver && IsEngineRunning && !TitanMechManager.IsBlockingUIOpen() && !TitanAudioSettingsUI.IsOpen) ? _desiredMoveVel : Vector2.zero;
            _currentMoveVel = Vector2.Lerp(_currentMoveVel, targetV, Mathf.Clamp01(fdt * 15f));
            rb.velocity = _currentMoveVel;
            _vehicle.realVelocity = new Vector3(_currentMoveVel.x, _currentMoveVel.y, 0f);

            _vehicle.lastSanePosition = _vehicle.transform.position;
            _vehicle.physicsAnomalyStreak = 0;
        }

        [HideFromIl2Cpp]
        internal bool TryGetActivePushVelocity(out Vector2 pushVel)
        {
            pushVel = Vector2.zero;
            if (!_bound || _vehicle == null || !IsEngineRunning) return false;
            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            if (!IsLocalPlayerDriver(player) || TitanMechManager.IsBlockingUIOpen() || TitanAudioSettingsUI.IsOpen)
                return false;

            if (_ramChargeTimer > 0f && _ramDirWorld2D.sqrMagnitude > 0.01f)
            {
                pushVel = _ramDirWorld2D.normalized * 10.5f;
                return true;
            }
            if (_desiredMoveVel.sqrMagnitude > 0.25f)
            {
                pushVel = _desiredMoveVel;
                return true;
            }
            if (_currentMoveVel.sqrMagnitude > 0.45f)
            {
                pushVel = _currentMoveVel;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal bool HasHeavyRamChassis()
        {
            if (_ramChargeTimer > 0f) return true;
            if (Loadout == null) return false;
            return string.Equals(Loadout.TorsoId, "torso_fortress", StringComparison.Ordinal) ||
                   string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal);
        }

        [HideFromIl2Cpp]
        internal void OnCrushedTerrainObstacle(bool isTree)
        {
            try { CameraControl.instance?.SetCameraShake(isTree ? 0.14f : 0.08f); } catch { }
            try
            {
                var rb = _vehicle != null ? _vehicle.m_rigidbody : null;
                if (rb != null && _desiredMoveVel.sqrMagnitude > 0.25f)
                {
                    _currentMoveVel = _desiredMoveVel;
                    rb.velocity = _desiredMoveVel;
                    _vehicle.realVelocity = new Vector3(_desiredMoveVel.x, _desiredMoveVel.y, 0f);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void UpdateReactorHumAudio(float dt, bool isLocalDriver, bool uiBlocked, HumanCharacterController player)
        {
            if (_reactorAudio == null) return;
            float rScale = ZedTitanMechPlugin.GetReactorVolumeScale();
            if (!IsEngineRunning || rScale <= 0.001f)
            {
                if (_reactorAudio.isPlaying) _reactorAudio.Stop();
                _reactorAudio.volume = 0f;
                return;
            }

            bool isFusionCore = Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal);
            AudioClip desiredClip = isFusionCore
                ? (TitanAudioSynth.ClipCoreFusionLoop ?? TitanAudioSynth.ClipReactorHum)
                : TitanAudioSynth.ClipReactorHum;
            if (desiredClip != null && _reactorAudio.clip != desiredClip)
            {
                _reactorAudio.Stop();
                _reactorAudio.clip = desiredClip;
                _reactorAudio.Play();
            }
            else if (!_reactorAudio.isPlaying && desiredClip != null)
            {
                _reactorAudio.clip = desiredClip;
                _reactorAudio.Play();
            }

            float targetVol = 0f;
            float targetPitch = 0.96f;

            if (isLocalDriver)
            {
                if (_desiredMoveVel.sqrMagnitude > 0.25f)
                {
                    targetVol = uiBlocked ? 0.30f : 0.72f;
                    targetPitch = SpeedGear == 3 ? 1.20f : (SpeedGear == 1 ? 1.08f : 1.14f);
                }
                else if (_gaitAmp > 0.15f)
                {
                    targetVol = uiBlocked ? 0.28f : 0.66f;
                    targetPitch = 1.06f;
                }
                else
                {
                    targetVol = uiBlocked ? 0.26f : 0.60f;
                    targetPitch = 1.00f;
                }
            }
            else if (player != null && _vehicle != null)
            {
                bool sameFloor = true;
                try
                {
                    sameFloor = _vehicle.ZLevel == ZedZone.Net.NetZLayers.LocalZLevel();
                }
                catch { sameFloor = true; }

                if (sameFloor)
                {
                    float dist = Vector2.Distance((Vector2)_vehicle.transform.position, (Vector2)player.transform.position);
                    if (dist < 14.0f)
                    {
                        targetVol = (uiBlocked ? 0.45f : 1.0f) * Mathf.Lerp(0.36f, 0f, Mathf.InverseLerp(2.4f, 14.0f, dist));
                    }
                }
                targetPitch = 0.96f;
            }

            targetVol *= rScale;
            _reactorAudio.volume = Mathf.MoveTowards(_reactorAudio.volume, targetVol, dt * 2.2f);
            _reactorAudio.pitch = Mathf.MoveTowards(_reactorAudio.pitch, targetPitch, dt * 0.85f);
        }

        [HideFromIl2Cpp]
        private void UpdateServoWhirAudio(float dt, bool isLocalDriver, bool uiBlocked)
        {
            if (_servoAudio == null) return;
            float sScale = ZedTitanMechPlugin.GetServoVolumeScale();
            if (sScale <= 0.001f)
            {
                _servoLoad = 0f;
                _servoAudio.volume = 0f;
                if (_servoAudio.isPlaying) _servoAudio.Stop();
                return;
            }
            if (!_servoAudio.isPlaying && TitanAudioSynth.ClipServoWhir != null)
            {
                _servoAudio.clip = TitanAudioSynth.ClipServoWhir;
                _servoAudio.Play();
            }
            if (!_servoTrackingPrimed)
            {
                _prevTorsoDir2D = _torsoDirWorld2D;
                _prevLegYawDeg = _legYawDeg;
                _servoTrackingPrimed = true;
                _servoAudio.volume = 0f;
                return;
            }

            if (IsEngineRunning && isLocalDriver && !uiBlocked && dt > 0.0001f)
            {
                float torsoDegPerSec = Vector2.Angle(_prevTorsoDir2D, _torsoDirWorld2D) / dt;
                float legDegPerSec = Mathf.Abs(Mathf.DeltaAngle(_prevLegYawDeg, _legYawDeg)) / dt;
                _prevTorsoDir2D = _torsoDirWorld2D;
                _prevLegYawDeg = _legYawDeg;

                float torsoLoad = torsoDegPerSec > 7f ? Mathf.Clamp01((torsoDegPerSec - 7f) / 195f) : 0f;
                float legLoad = legDegPerSec > 3.5f ? Mathf.Clamp01((legDegPerSec - 3.5f) / 75f) : 0f;
                float combined = Mathf.Clamp01(Mathf.Max(torsoLoad, legLoad * 1.05f) + 0.22f * Mathf.Min(torsoLoad, legLoad));

                _servoLoad = Mathf.MoveTowards(_servoLoad, combined, dt * (combined > _servoLoad ? 14f : 7.5f));
                _servoChassisBias = Mathf.MoveTowards(_servoChassisBias, legLoad > torsoLoad ? 1f : 0f, dt * 6f);
                _servoAudio.volume = _servoLoad * 0.56f * sScale;
                _servoAudio.pitch = Mathf.Lerp(0.88f, 1.20f, _servoLoad) + Mathf.Lerp(0.03f, -0.06f, _servoChassisBias);
            }
            else
            {
                _prevTorsoDir2D = _torsoDirWorld2D;
                _prevLegYawDeg = _legYawDeg;
                _servoLoad = Mathf.MoveTowards(_servoLoad, 0f, dt * 9f);
                _servoAudio.volume = _servoLoad * 0.56f * sScale;
            }
        }

        [HideFromIl2Cpp]
        private void UpdateTrackRollAudio(float dt, bool isLocalDriver, bool uiBlocked)
        {
            if (_trackRollAudio == null) return;
            float mScale = ZedTitanMechPlugin.GetMovementVolumeScale();
            if (mScale <= 0.001f)
            {
                _trackRollAudio.volume = 0f;
                if (_trackRollAudio.isPlaying) _trackRollAudio.Stop();
                return;
            }
            if (!_trackRollAudio.isPlaying && TitanAudioSynth.ClipTrackRoll != null)
            {
                _trackRollAudio.clip = TitanAudioSynth.ClipTrackRoll;
                _trackRollAudio.Play();
            }

            bool isTracked = Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal);
            float targetVol = 0f;
            float targetPitch = 0.85f;
            if (IsEngineRunning && isTracked && isLocalDriver && !uiBlocked)
            {
                float spd = _currentMoveVel.magnitude;
                bool turning = Mathf.Abs(_trackThrottleSign) == 0 && _gaitAmp > 0.1f;
                if (_ramChargeTimer > 0f)
                {
                    targetVol = 0.64f;
                    targetPitch = 1.18f;
                }
                else if (spd > 0.35f)
                {
                    float u = Mathf.Clamp01(spd / 6.8f);
                    targetVol = Mathf.Lerp(0.24f, 0.52f, u);
                    targetPitch = Mathf.Lerp(0.76f, 1.06f, u);
                }
                else if (turning)
                {
                    targetVol = 0.24f;
                    targetPitch = 0.74f;
                }
            }

            targetVol *= mScale;
            _trackRollAudio.volume = Mathf.MoveTowards(_trackRollAudio.volume, targetVol, dt * 3.8f);
            _trackRollAudio.pitch = Mathf.MoveTowards(_trackRollAudio.pitch, targetPitch, dt * 1.8f);
        }

        [HideFromIl2Cpp]
        private void UpdateSpecialLoopAudios(float dt, bool isLocalDriver, bool uiBlocked)
        {
            float wScale = ZedTitanMechPlugin.GetWeaponVolumeScale();

            if (_railgunChargeAudio != null)
            {
                if (wScale > 0.001f && IsEngineRunning && RailgunCharging && isLocalDriver && !uiBlocked)
                {
                    var rcClip = TitanAudioSynth.ClipRailgunChargeLoop;
                    if (rcClip != null && _railgunChargeAudio.clip != rcClip)
                    {
                        _railgunChargeAudio.clip = rcClip;
                        _railgunChargeAudio.Play();
                    }
                    else if (!_railgunChargeAudio.isPlaying && rcClip != null)
                    {
                        _railgunChargeAudio.Play();
                    }
                    float cNorm = Mathf.Clamp01(_railgunHoldTime / RailgunChargeMaxTime);
                    bool overWarn = _railgunHoldTime > RailgunChargeMaxTime;
                    float targetVol = Mathf.Lerp(0.28f, 0.70f, cNorm) * wScale;
                    float targetPitch = overWarn
                        ? 1.40f + Mathf.Sin(Time.unscaledTime * 32f) * 0.08f
                        : Mathf.Lerp(0.72f, 1.38f, cNorm);
                    _railgunChargeAudio.volume = Mathf.MoveTowards(_railgunChargeAudio.volume, targetVol, dt * 8f);
                    _railgunChargeAudio.pitch = targetPitch;
                }
                else
                {
                    _railgunChargeAudio.volume = wScale <= 0.001f ? 0f : Mathf.MoveTowards(_railgunChargeAudio.volume, 0f, dt * 14f);
                    if (_railgunChargeAudio.isPlaying && _railgunChargeAudio.volume <= 0.01f)
                        _railgunChargeAudio.Stop();
                }
            }

            if (_flamerLoopAudio != null)
            {
                if (wScale > 0.001f && IsEngineRunning && _flamerFiringActive && _flamerStopHoldTimer > 0f && isLocalDriver && !uiBlocked)
                {
                    _flamerStopHoldTimer = Mathf.Max(0f, _flamerStopHoldTimer - dt);
                    var fClip = TitanAudioSynth.ClipFlamerLoop;
                    if (fClip != null && _flamerLoopAudio.clip != fClip)
                    {
                        _flamerLoopAudio.clip = fClip;
                        _flamerLoopAudio.Play();
                    }
                    else if (!_flamerLoopAudio.isPlaying && fClip != null)
                    {
                        _flamerLoopAudio.Play();
                    }
                    _flamerLoopAudio.volume = Mathf.MoveTowards(_flamerLoopAudio.volume, 0.72f * wScale, dt * 10f);
                    _flamerLoopAudio.pitch = 1.0f;
                }
                else
                {
                    _flamerFiringActive = false;
                    _flamerLoopAudio.volume = wScale <= 0.001f ? 0f : Mathf.MoveTowards(_flamerLoopAudio.volume, 0f, dt * 9f);
                    if (_flamerLoopAudio.isPlaying && _flamerLoopAudio.volume <= 0.01f)
                        _flamerLoopAudio.Stop();
                }
            }

            if (_empShieldAudio != null)
            {
                if (wScale > 0.001f && IsEngineRunning && _empShieldTimer > 0f && !uiBlocked)
                {
                    var eClip = TitanAudioSynth.ClipEmpShieldHum;
                    if (eClip != null && _empShieldAudio.clip != eClip)
                    {
                        _empShieldAudio.clip = eClip;
                        _empShieldAudio.Play();
                    }
                    else if (!_empShieldAudio.isPlaying && eClip != null)
                    {
                        _empShieldAudio.Play();
                    }
                    _empShieldAudio.volume = Mathf.MoveTowards(_empShieldAudio.volume, 0.34f * wScale, dt * 3.5f);
                }
                else
                {
                    _empShieldAudio.volume = wScale <= 0.001f ? 0f : Mathf.MoveTowards(_empShieldAudio.volume, 0f, dt * 4.5f);
                    if (_empShieldAudio.isPlaying && _empShieldAudio.volume <= 0.01f)
                        _empShieldAudio.Stop();
                }
            }
        }

        [HideFromIl2Cpp]
        private void UpdateHeadingChevron(bool show)
        {
            if (!show || _vehicle == null)
            {
                if (_headingChevronGo != null && _headingChevronGo.activeSelf)
                    _headingChevronGo.SetActive(false);
                return;
            }
            if (_headingChevronGo == null)
            {
                _headingChevronGo = new GameObject("TitanHeadingChevron");
                _headingChevronGo.hideFlags = HideFlags.HideAndDontSave;
                _headingChevronLr = _headingChevronGo.AddComponent<LineRenderer>();
                _headingChevronLr.useWorldSpace = true;
                _headingChevronLr.loop = false;
                _headingChevronLr.positionCount = 5;
                _headingChevronLr.startWidth = 0.07f;
                _headingChevronLr.endWidth = 0.07f;
                var mat = GetOrCreateLineMaterial();
                if (mat != null) _headingChevronLr.sharedMaterial = mat;
                _headingChevronLr.sortingOrder = 420;
                Color c = new Color(0.95f, 0.62f, 0.18f, 0.72f);
                _headingChevronLr.startColor = c;
                _headingChevronLr.endColor = c;
            }
            if (!_headingChevronGo.activeSelf) _headingChevronGo.SetActive(true);
            SyncRendererBelowMech(_headingChevronLr, 1);

            Vector2 fwd = _legDirWorld2D.sqrMagnitude > 1e-4f ? _legDirWorld2D.normalized : Vector2.right;
            Vector2 right = new Vector2(fwd.y, -fwd.x);
            Vector2 cPos = GetFootGroundCenterWorld2D() + fwd * 1.15f;
            float wz = _vehicle.transform.position.z;

            Vector2 tip = cPos + fwd * 0.44f;
            Vector2 wingL = cPos - fwd * 0.14f - right * 0.42f;
            Vector2 inner = cPos + fwd * 0.06f;
            Vector2 wingR = cPos - fwd * 0.14f + right * 0.42f;

            _headingChevronLr.SetPosition(0, new Vector3(wingL.x, wingL.y, wz));
            _headingChevronLr.SetPosition(1, new Vector3(tip.x, tip.y, wz));
            _headingChevronLr.SetPosition(2, new Vector3(wingR.x, wingR.y, wz));
            _headingChevronLr.SetPosition(3, new Vector3(inner.x, inner.y, wz));
            _headingChevronLr.SetPosition(4, new Vector3(wingL.x, wingL.y, wz));
        }

        [HideFromIl2Cpp]
        private void TickPlayerCombatInputs(float dt, GameController gc, HumanCharacterController player)
        {
            bool uiModalOpen = TitanMechManager.IsBlockingUIOpen() || TitanAudioSettingsUI.IsOpen;
            bool blocked = uiModalOpen || TitanMechManager.IsPointerOverBlockingUI();

            // Aim torso smoothly toward mouse cursor from chest/gun pivot so right-arm gatling barrel aligns straight with cursor
            if (!uiModalOpen)
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                // [K] Engine Toggle stays responsive even when engine is off (avoid Shift+K used by Altyn visor)
                if (!shiftHeld && Input.GetKeyDown(ZedTitanMechPlugin.CfgEngineKey.Value))
                {
                    ToggleEngine();
                }
                // [L] Chest Floodlight Toggle stays responsive even if hovering HUD or engine off (Shift+L falls through to NVG)
                if (!shiftHeld && !WasHeadlightToggledThisFrame() && Input.GetKeyDown(ZedTitanMechPlugin.CfgHeadlightKey.Value))
                {
                    ToggleHeadlightsFromHotkey();
                }

                if (IsEngineRunning && TryGetMouseWorld2D(out Vector2 mouseW2D))
                {
                    SyncTorsoPoseImmediate();
                    Vector2 chestCenter = GetChestCenterWorld2D();
                    Vector2 gunPivot = GetPrimaryGunPivotWorld2D();
                    float distToChest = (mouseW2D - chestCenter).magnitude;
                    float w = Mathf.Clamp01((distToChest - 1.40f) / 1.00f);
                    Vector2 aimOrigin = Vector2.Lerp(chestCenter, gunPivot, w);
                    Vector2 delta = mouseW2D - aimOrigin;
                    if (delta.sqrMagnitude > 0.04f)
                    {
                        float turnSpeed = (Loadout != null && string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal))
                            ? 960f
                            : 720f;
                        _torsoDirWorld2D = RotateToward2D(_torsoDirWorld2D, delta.normalized, turnSpeed * dt);
                    }
                }
            }

            if (!IsEngineRunning)
            {
                TickChainsawWeapon(dt, gc, player, false, false);
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
                _flamerFiringActive = false;
                _flamerStopHoldTimer = 0f;
                if (!blocked && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetKeyDown(ZedTitanMechPlugin.CfgStompKey.Value)))
                {
                    WarnEngineOffThrottled();
                }
                return;
            }

            if (_pendingSalvoShots > 0)
            {
                TickPendingSalvo(dt, gc, player);
            }

            string rArm = Loadout?.RightArmId ?? "";
            bool holdingFire = !blocked && Input.GetMouseButton(0);
            bool justPressedFire = !blocked && Input.GetMouseButtonDown(0);
            if (rArm == "arm_blade")
            {
                TickChainsawWeapon(dt, gc, player, !blocked, holdingFire);
            }
            else
            {
                TickChainsawWeapon(dt, gc, player, false, false);
            }

            if (rArm == "arm_railgun")
            {
                TickRailgunWeapon(dt, gc, player, !blocked, holdingFire, justPressedFire);
            }
            else
            {
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
            }
            if (rArm != "arm_flamer" || blocked || !Input.GetMouseButton(0))
            {
                if (_flamerFiringActive && _flamerStopHoldTimer <= 0f)
                    _flamerFiringActive = false;
            }

            if (blocked) return;

            // [Left-Click] Modular Right-Arm Primary Weapon (Consumes real Ammo / Core Energy)
            if (Input.GetMouseButton(0))
            {
                float rateMul = (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal)) ? 0.8333f : 1.0f;

                if (rArm == "arm_vulcan")
                {
                    _isFiringUiTimer = 0.22f;
                    _mgSpinDeg = (_mgSpinDeg + 1320f * dt) % 360f;
                    if (_fireCooldown <= 0f)
                    {
                        _fireCooldown = 0.058f * rateMul;
                        if (TryConsumeAmmo("ammo_30mm_box", 1))
                        {
                            FireVulcanRound(gc, player);
                        }
                    }
                }
                else if (rArm == "arm_railgun")
                {
                    // Handled by TickRailgunWeapon above (two-layer charge + overheat lock)
                }
                else if (rArm == "arm_flamer")
                {
                    _isFiringUiTimer = 0.22f;
                    if (_fireCooldown <= 0f)
                    {
                        _fireCooldown = 0.10f * rateMul;
                        if (TryConsumeAmmo("ammo_thermite_tank", 1))
                        {
                            FireFlamerTick(gc, player);
                        }
                    }
                }
                else if (rArm == "arm_blade")
                {
                    // Handled continuously by TickChainsawWeapon above
                }
                else if (Input.GetMouseButtonDown(0))
                {
                    ShowWarnToastThrottled("右臂武器槽为空！请在【总装龙门架】装配主武器后再开火。");
                }
            }

            // [Right-Click] Modular Left-Shoulder Tactical Skill
            if (Input.GetMouseButtonDown(1))
            {
                Vector2 targetPos = TryGetMouseWorld2D(out Vector2 mPos)
                    ? mPos
                    : (Vector2)_vehicle.transform.position + _torsoDirWorld2D * 10f;
                TryActivateLeftShoulderSkill(gc, player, targetPos);
            }

            // [Space] Modular Leg Tactical Mobility / Stomp Skill
            if (Input.GetKeyDown(ZedTitanMechPlugin.CfgStompKey.Value))
            {
                TryActivateLegSkill(player);
            }
        }

        [HideFromIl2Cpp]
        private bool TryActivateLeftShoulderSkill(GameController gc, HumanCharacterController player, Vector2 targetPos)
        {
            if (_vehicle == null || GrenadeCooldown > 0f || _pendingSalvoShots > 0) return false;
            string lId = Loadout?.LeftShoulderId ?? "";
            if (string.IsNullOrEmpty(lId))
            {
                ShowWarnToastThrottled("左肩战术挂架为空！请在龙门架装配副武器或护盾模块。");
                return false;
            }

            if (lId == "left_grenade")
            {
                int avail = GetAvailableAmmoIncludingTrunk("ammo_60mm_ordnance");
                if (avail <= 0)
                {
                    ShowWarnToastThrottled("60mm重型弹药耗尽！请在【弹药仓】装填 [60mm重型榴弹/火箭组]。");
                    return false;
                }
                int count = Mathf.Min(6, avail);
                if (!TryConsumeAmmo("ammo_60mm_ordnance", count)) return false;
                GrenadeCooldown = 8.0f;
                _pendingSalvoKind = "left_grenade";
                _pendingSalvoVisualOnly = false;
                _pendingSalvoTotal = count;
                _pendingSalvoShots = count;
                _salvoShotTimer = 0f;
                _salvoAimWorld2D = targetPos;
                TitanNetSync.BroadcastAction(this, "left_grenade", targetPos.x, targetPos.y, count);
                return true;
            }

            if (lId == "left_acid_mortar")
            {
                int avail = GetAvailableAmmoIncludingTrunk("ammo_60mm_ordnance");
                if (avail <= 0)
                {
                    ShowWarnToastThrottled("60mm重型弹药耗尽！强酸迫击炮无法发射。");
                    return false;
                }
                int count = Mathf.Min(4, avail);
                if (!TryConsumeAmmo("ammo_60mm_ordnance", count)) return false;
                GrenadeCooldown = 10.0f;
                _pendingSalvoKind = "left_acid_mortar";
                _pendingSalvoVisualOnly = false;
                _pendingSalvoTotal = count;
                _pendingSalvoShots = count;
                _salvoShotTimer = 0f;
                _salvoAimWorld2D = targetPos;
                TitanNetSync.BroadcastAction(this, "left_acid_mortar", targetPos.x, targetPos.y, count);
                return true;
            }

            if (lId == "left_swarm")
            {
                int avail = GetAvailableAmmoIncludingTrunk("ammo_60mm_ordnance");
                if (avail <= 0)
                {
                    ShowWarnToastThrottled("60mm重型弹药耗尽！蜂群微飞弹无法发射。");
                    return false;
                }
                int shotUnits = Mathf.Min(6, avail);
                if (!TryConsumeAmmo("ammo_60mm_ordnance", shotUnits)) return false;
                int missiles = shotUnits * 2;
                GrenadeCooldown = 11.0f;
                _pendingSalvoKind = "left_swarm";
                _pendingSalvoVisualOnly = false;
                _pendingSalvoTotal = missiles;
                _pendingSalvoShots = missiles;
                _salvoShotTimer = 0f;
                _salvoAimWorld2D = targetPos;
                TitanNetSync.BroadcastAction(this, "left_swarm", targetPos.x, targetPos.y, missiles);
                return true;
            }

            if (lId == "left_emp_shield")
            {
                if (!TryConsumeCoreEnergy(32f)) return false;
                GrenadeCooldown = 12.0f;
                TriggerEmpShieldSkill(gc, player, false);
                TitanNetSync.BroadcastAction(this, "emp");
                return true;
            }

            return false;
        }

        [HideFromIl2Cpp]
        private bool TryActivateLegSkill(HumanCharacterController player)
        {
            if (_vehicle == null || StompCooldown > 0f || _stompPhase > 0.001f || _ramChargeTimer > 0f || _jetLeapTimer > 0f)
                return false;

            string gId = Loadout?.LegsId ?? "";
            if (gId == "legs_tracked")
            {
                if (!TryConsumeCoreEnergy(25f)) return false;
                StompCooldown = 9.0f;
                _ramChargeTimer = 1.35f;
                _ramDirWorld2D = _legDirWorld2D.sqrMagnitude > 0.01f ? _legDirWorld2D : _torsoDirWorld2D;
                _ramHitCooldowns.Clear();
                _jetTrailTick = 0f;
                PlayClip(TitanAudioSynth.ClipRhinoCharge ?? TitanAudioSynth.ClipShockwaveStomp, 0.88f, UnityEngine.Random.Range(0.97f, 1.03f));
                TitanNetSync.BroadcastAction(this, "rhino_charge", _ramDirWorld2D.x, _ramDirWorld2D.y, 1.35f, 0f, 0f);
                return true;
            }

            if (gId == "legs_thruster")
            {
                if (!TryConsumeCoreEnergy(18f)) return false;
                StompCooldown = 6.5f;
                Vector2 leapDir = _torsoDirWorld2D;
                if (TryGetMouseWorld2D(out Vector2 mousePos))
                {
                    Vector2 d = mousePos - (Vector2)_vehicle.transform.position;
                    if (d.sqrMagnitude > 0.1f) leapDir = d.normalized;
                }
                _jetLeapDir = leapDir;
                _jetLeapTimer = 0.55f;
                _jetTrailTick = 0f;
                PlayClip(TitanAudioSynth.ClipThrusterLeap ?? TitanAudioSynth.ClipGrenadeLaunch, 0.90f, UnityEngine.Random.Range(0.97f, 1.04f));
                TitanNetSync.BroadcastAction(this, "jet_leap", _jetLeapDir.x, _jetLeapDir.y, 0.55f, 0f, 0f);
                return true;
            }

            // Default Hydraulic Stomp
            if (!TryConsumeCoreEnergy(20f)) return false;
            StompCooldown = 7.0f;
            _stompPhase = 0.02f;
            _stompTriggeredImpact = false;
            PlayClip(TitanAudioSynth.GetStepClip(0), 0.76f, 0.88f);
            return true;
        }

        [HideFromIl2Cpp]
        private void TickPendingSalvo(float dt, GameController gc, HumanCharacterController player)
        {
            _salvoShotTimer -= dt;
            while (_pendingSalvoShots > 0 && _salvoShotTimer <= 0f)
            {
                int idx = Mathf.Max(0, _pendingSalvoTotal - _pendingSalvoShots);
                if (_pendingSalvoKind == "left_swarm")
                {
                    _salvoShotTimer += 0.05f;
                    LaunchSingleSwarmMissile(gc, player, idx, _pendingSalvoVisualOnly);
                }
                else
                {
                    _salvoShotTimer += 0.06f;
                    LaunchSingleGrenade(gc, player, idx, _pendingSalvoKind == "left_acid_mortar", _pendingSalvoVisualOnly);
                }
                _pendingSalvoShots--;
            }
        }

        [HideFromIl2Cpp]
        internal static bool TryGetTitanBulletOwner(IntPtr bulletPtr, out BasicVehicle ownerVeh)
        {
            if (bulletPtr != IntPtr.Zero && ActiveTitanBullets.TryGetValue(bulletPtr, out ownerVeh))
            {
                if (ownerVeh != null) return true;
                ActiveTitanBullets.Remove(bulletPtr);
            }
            ownerVeh = null;
            return false;
        }

        [HideFromIl2Cpp]
        internal static void UnregisterTitanBullet(IntPtr bulletPtr)
        {
            if (bulletPtr != IntPtr.Zero) ActiveTitanBullets.Remove(bulletPtr);
        }

        [HideFromIl2Cpp]
        private static void PruneActiveTitanBullets()
        {
            if (ActiveTitanBullets.Count <= 256) return;
            var stale = new List<IntPtr>(ActiveTitanBullets.Count);
            foreach (var kv in ActiveTitanBullets)
            {
                if (kv.Value == null) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++) ActiveTitanBullets.Remove(stale[i]);
            if (ActiveTitanBullets.Count > 320) ActiveTitanBullets.Clear();
        }

        [HideFromIl2Cpp]
        internal static GameObject GetCachedHeavyBulletPrefab()
        {
            if (_searchedHeavyBulletPrefab && _cachedHeavyBulletPrefab != null) return _cachedHeavyBulletPrefab;
            _searchedHeavyBulletPrefab = true;

            try { _cachedHeavyBulletPrefab = DeployableItem_Turret.LoadBulletPrefab("50BMGBullet"); } catch { }
            if (_cachedHeavyBulletPrefab == null)
            {
                try { _cachedHeavyBulletPrefab = Resources.Load<GameObject>("Bullets/50BMGBullet"); } catch { }
            }
            if (_cachedHeavyBulletPrefab == null)
            {
                try { _cachedHeavyBulletPrefab = DeployableItem_Turret.LoadBulletPrefab("7.62mmBullet"); } catch { }
            }
            if (_cachedHeavyBulletPrefab == null)
            {
                try { _cachedHeavyBulletPrefab = Resources.Load<GameObject>("Bullets/7.62mmBullet"); } catch { }
            }
            if (_cachedHeavyBulletPrefab == null)
            {
                try
                {
                    var rw = TryFindVanillaRifleTemplate();
                    if (rw != null && rw.bulletPrefab != null) _cachedHeavyBulletPrefab = rw.bulletPrefab;
                }
                catch { }
            }
            if (_cachedHeavyBulletPrefab == null)
            {
                try
                {
                    var all = Resources.FindObjectsOfTypeAll<BasicBullet>();
                    if (all != null)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            var b = all[i];
                            if (b == null) continue;
                            if (string.Equals(b.name, "50BMGBullet", StringComparison.OrdinalIgnoreCase))
                            {
                                _cachedHeavyBulletPrefab = b.gameObject;
                                break;
                            }
                            if (_cachedHeavyBulletPrefab == null &&
                                string.Equals(b.name, "7.62mmBullet", StringComparison.OrdinalIgnoreCase))
                            {
                                _cachedHeavyBulletPrefab = b.gameObject;
                            }
                        }
                    }
                }
                catch { }
            }
            return _cachedHeavyBulletPrefab;
        }

        [HideFromIl2Cpp]
        private void FireVulcanRound(GameController gc, HumanCharacterController player)
        {
            _recoilOffset = 0.11f;

            Vector2 muzzle = GetVulcanMuzzleWorld2D();
            Vector2 aimDir = ResolvePrimaryFireDir(muzzle);

            float spreadDeg = UnityEngine.Random.Range(-1.1f, 1.1f);
            float rad = spreadDeg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            Vector2 dir = new Vector2(aimDir.x * cs - aimDir.y * sn, aimDir.x * sn + aimDir.y * cs).normalized;

            Vector2 spawnPos = muzzle;
            Vector2 vehCenter = _vehicle.transform.position;
            if ((spawnPos - vehCenter).sqrMagnitude < 1.48f * 1.48f)
            {
                float push = Mathf.Max(0.05f, 1.50f - Vector2.Dot(spawnPos - vehCenter, dir));
                spawnPos += dir * push;
            }

            float dmg = ZedTitanMechPlugin.CfgVulcanDamage.Value;
            float critChance = (Loadout != null && string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal)) ? 0.42f : 0.22f;
            float wz = _vehicle.transform.position.z;
            bool spawnedRealBullet = false;

            try
            {
                var bulletPref = GetCachedHeavyBulletPrefab();
                if (bulletPref != null)
                {
                    PruneActiveTitanBullets();
                    float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    Transform parentTf = (gc != null && gc.bulletParent != null) ? gc.bulletParent : null;
                    Vector3 worldSpawn = new Vector3(spawnPos.x, spawnPos.y, wz);
                    Quaternion worldRot = Quaternion.Euler(0f, 0f, angDeg);
                    GameObject bGo = parentTf != null
                        ? Instantiate(bulletPref, worldSpawn, worldRot, parentTf)
                        : Instantiate(bulletPref, worldSpawn, worldRot);
                    if (bGo != null)
                    {
                        if (!bGo.activeSelf) bGo.SetActive(true);
                        var bb = bGo.GetComponent<BasicBullet>();
                        if (bb != null)
                        {
                            bb.fireWeapon = null;
                            bb.fireCharacter = player;
                            bb.playerSideDeviceSource = true;
                            bb.bulletDamage = dmg;
                            bb.bulletSpeed = 760f;
                            bb.bulletRange = 46f;
                            bb.bulletForce = 260f;
                            bb.critHitFlag = UnityEngine.Random.value < critChance;
                            bb.bounceTime = 0;
                            bb.penetrateTime = 4;
                            bb.trailStyle = BulletTrailStyle.Heavy;
                            bb.bulletTrailDistanceInterval = 0.95f;
                            bb.shooterStandVz = player != null ? player.standVz : (int)_vehicle.ZLevel;
                            bb.startPos = worldSpawn;
                            ActiveTitanBullets[bb.Pointer] = _vehicle;

                            bb.Init();
                            RegisterOwnCollidersOnBullet(bb);

                            bb.penetrateTime = 4;
                            bb.bounceTime = 0;
                            bb.bulletDamage = dmg;
                            bb.bulletTrailDistanceInterval = 0.95f;
                            spawnedRealBullet = true;
                        }
                        else
                        {
                            Destroy(bGo);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 生成原版实体火神炮弹失败，切回兜底射线: " + ex.Message);
            }

            if (spawnedRealBullet)
            {
                EmitVulcanMuzzleAndImpactVfx(muzzle, dir, spawnPos, false);
            }
            else
            {
                float range = 27f;
                Vector2 endPoint = muzzle + dir * range;
                bool hitAnything = false;

                try
                {
                    var hits = Physics2D.RaycastAll(muzzle, dir, range);
                    if (hits != null && hits.Length > 0)
                    {
                        var sorted = new List<RaycastHit2D>(hits.Length);
                        for (int i = 0; i < hits.Length; i++) sorted.Add(hits[i]);
                        sorted.Sort((a, b) => a.distance.CompareTo(b.distance));

                        var hitChars = new HashSet<IntPtr>();
                        int pierceLeft = 4;
                        float rayDmg = dmg;
                        bool stopped = false;

                        for (int i = 0; i < sorted.Count && !stopped; i++)
                        {
                            var h = sorted[i];
                            var col = h.collider;
                            if (col == null || col.isTrigger) continue;

                            var veh = ResolveVehicleFromCollider(col);
                            if (veh != null && veh == _vehicle) continue;

                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null)
                            {
                                if (!IsHostileTarget(ch, player)) continue;
                                if (!hitChars.Add(ch.Pointer)) continue;

                                var bp = col.GetComponent<CharacterBodyPart>();
                                if (bp == null)
                                    bp = PickTitanBodyPart(ch, Vector2.Distance(muzzle, h.point), 12f, 0.15f);
                                float fDmg = GetFinalOutgoingDamage(rayDmg, ch, out bool fCrit);
                                bool wasDead = ch.deadFlag;
                                bool dealt = false;
                                try
                                {
                                    ch.OnDirectedHit(fDmg, h.point, dir * 560f, bp, fCrit ? 1.8f : 1.4f, true, true, true, true, 5);
                                    dealt = true;
                                }
                                catch { }
                                if (dealt)
                                {
                                    bool diedThisTick = !wasDead && ch.deadFlag;
                                    DispatchVanillaHitFeedback(player, ch, h.point, dir * 560f, fDmg, fCrit, diedThisTick, false);
                                }

                                var qMrRay = GetQuadMeshRenderer();
                                int rayLayer = qMrRay != null ? qMrRay.gameObject.layer : 0;
                                int raySort = qMrRay != null ? qMrRay.sortingLayerID : 195132465;
                                int rayOrd = qMrRay != null ? qMrRay.sortingOrder : 100;
                                TitanMechVfx.EmitGunImpactSparks(h.point, wz, -dir, rayLayer, raySort, rayOrd + 5);

                                pierceLeft--;
                                rayDmg *= 0.85f;
                                endPoint = h.point;
                                hitAnything = true;
                                if (pierceLeft <= 0) stopped = true;
                                continue;
                            }

                            var to = col.GetComponentInParent<TerrainObject>();
                            if (to != null)
                            {
                                if (!TitanMechPatches.IsProtectedPlayerOrBaseBuilding(to))
                                {
                                    try { to.OnHit(42f, dir * 140f, h.point, 0.35f, 0); } catch { }
                                }
                                endPoint = h.point;
                                hitAnything = true;
                                stopped = true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 火神炮射线异常: " + ex.Message);
                }

                try
                {
                    FactoryMechEffects.Tracer(muzzle, endPoint, _vehicle.ZLevel);
                }
                catch { }

                EmitVulcanMuzzleAndImpactVfx(muzzle, dir, endPoint, hitAnything);
            }

            PlayVulcanShotClip(TitanAudioSynth.NextVulcanClip(), 0.90f, UnityEngine.Random.Range(0.97f, 1.03f));
            TitanNetSync.BroadcastAction(this, "vulcan", muzzle.x, muzzle.y, dir.x, dir.y);
            try
            {
                if (gc != null && player != null)
                {
                    gc.PlayerNoise(muzzle, 24f, false, true, _vehicle.ZLevel, player);
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Real Ammo & Core Energy Consumption + Modular Weapons / Skills
        // ---------------------------------------------------------------------

        [HideFromIl2Cpp]
        private void ShowWarnToastThrottled(string msg)
        {
            float now = Time.unscaledTime;
            if (now - _lastWarnToastAt < 1.6f) return;
            _lastWarnToastAt = now;
            TitanMechManager.ShowToast(msg);
        }

        [HideFromIl2Cpp]
        private bool HasCoreEnergy(float baseCost)
        {
            float cost = (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal))
                ? baseCost * 0.5f
                : baseCost;
            return CoreEnergy >= cost;
        }

        [HideFromIl2Cpp]
        private bool TryConsumeCoreEnergy(float baseCost)
        {
            float cost = (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal))
                ? baseCost * 0.5f
                : baseCost;
            if (CoreEnergy < cost)
            {
                ShowWarnToastThrottled(TitanL10n.L2($"动力炉心能量不足 ({CoreEnergy:F0}/{cost:F0})！请稍候回充。", $"Insufficient Core Energy ({CoreEnergy:F0}/{cost:F0})! Recharging..."));
                return false;
            }
            CoreEnergy -= cost;
            return true;
        }

        [HideFromIl2Cpp]
        private int GetAvailableAmmoIncludingTrunk(string ammoId)
        {
            if (Loadout == null || string.IsNullOrEmpty(ammoId)) return 0;
            int total = Loadout.GetTotalAmmo(ammoId);
            if (string.Equals(Loadout.CoreId, "core_autoloader", StringComparison.Ordinal) &&
                TitanModularCatalog.AmmosById.TryGetValue(ammoId, out var adef) && adef != null)
            {
                var trunk = _vehicle?.vehicleData?.inventoryData;
                if (trunk != null && trunk.itemList != null)
                {
                    for (int i = 0; i < trunk.itemList.Count; i++)
                    {
                        var it = trunk.itemList[i];
                        if (it != null && it.itemId == adef.RuntimeItemId)
                            total += TitanModularCatalog.GetCrateAmmoRemaining(it);
                    }
                }
            }
            return total;
        }

        [HideFromIl2Cpp]
        private bool HasAmmoAvailable(string ammoId, int req)
        {
            if (GetAvailableAmmoIncludingTrunk(ammoId) >= req) return true;
            string nm = TitanModularCatalog.AmmosById.TryGetValue(ammoId, out var ad) ? TitanModularCatalog.GetAmmoDisplayName(ad) : ammoId;
            ShowWarnToastThrottled(TitanL10n.L2($"【{nm}】余量不足！请按界面【弹药仓】按钮装入弹药箱。", $"[{nm}] Low ammo! Open [Ammo Bay] on HUD to load crates."));
            return false;
        }

        [HideFromIl2Cpp]
        private bool TryConsumeAmmo(string ammoId, int req)
        {
            if (Loadout == null || string.IsNullOrEmpty(ammoId) || req <= 0) return false;

            bool isAutoloader = string.Equals(Loadout.CoreId, "core_autoloader", StringComparison.Ordinal);

            // Auto-pull matching crate from mech trunk into AmmoRack if rack has insufficient rounds
            if (isAutoloader && Loadout.GetTotalAmmo(ammoId) < req &&
                TitanModularCatalog.AmmosById.TryGetValue(ammoId, out var adef) && adef != null)
            {
                var trunk = _vehicle?.vehicleData?.inventoryData;
                if (trunk != null && trunk.itemList != null)
                {
                    int capSlots = Loadout.MaxAmmoCrateSlots;
                    for (int i = trunk.itemList.Count - 1; i >= 0 && Loadout.AmmoRack.Count < capSlots && Loadout.GetTotalAmmo(ammoId) < req; i--)
                    {
                        var it = trunk.itemList[i];
                        if (it == null || it.itemId != adef.RuntimeItemId) continue;
                        int rem = TitanModularCatalog.GetCrateAmmoRemaining(it);
                        if (rem <= 0) continue;
                        trunk.RemoveItem(it, true);
                        Loadout.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = ammoId, Remaining = rem });
                        _ammoDirty = true;
                    }
                }
            }

            if (Loadout.GetTotalAmmo(ammoId) < req)
            {
                string nm = TitanModularCatalog.AmmosById.TryGetValue(ammoId, out var ad) ? TitanModularCatalog.GetAmmoDisplayName(ad) : ammoId;
                ShowWarnToastThrottled(TitanL10n.L2($"【{nm}】耗尽！请点击驾驶面板【弹药仓】装入弹药箱。", $"[{nm}] Depleted! Open [Ammo Bay] on HUD to load crates."));
                return false;
            }

            // Autoloader passive: 25% chance to fire for free
            if (isAutoloader && UnityEngine.Random.value < 0.25f)
            {
                if (Time.unscaledTime - _lastNaniteRepairSfxAt >= 0.85f)
                {
                    _lastNaniteRepairSfxAt = Time.unscaledTime;
                    PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.36f, 1.14f);
                }
                return true;
            }

            int left = req;
            for (int i = 0; i < Loadout.AmmoRack.Count && left > 0;)
            {
                var e = Loadout.AmmoRack[i];
                if (e == null || !string.Equals(e.AmmoId, ammoId, StringComparison.Ordinal) || e.Remaining <= 0)
                {
                    i++;
                    continue;
                }
                int take = Mathf.Min(left, e.Remaining);
                e.Remaining -= take;
                left -= take;
                if (e.Remaining <= 0) Loadout.AmmoRack.RemoveAt(i);
                else i++;
            }

            _ammoDirty = true;
            _nextAmmoPersistAt = Mathf.Min(_nextAmmoPersistAt > 0f ? _nextAmmoPersistAt : float.MaxValue, Time.unscaledTime + 1.5f);
            return left == 0;
        }

        [HideFromIl2Cpp]
        internal float GetFinalOutgoingDamage(float baseDmg, BasicCharacterController target, out bool isCrit)
        {
            float dmg = baseDmg;
            if (target != null && _acidMeltUntilByCharPtr.TryGetValue(target.Pointer, out float until) && Time.unscaledTime <= until)
            {
                dmg *= 1.45f; // +45% acid armor melt amplification
            }
            isCrit = Loadout != null && string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal) && UnityEngine.Random.value < 0.20f;
            if (isCrit)
            {
                dmg *= 1.35f;
                if (Time.unscaledTime - _lastReconCritSfxAt >= 0.50f)
                {
                    _lastReconCritSfxAt = Time.unscaledTime;
                    PlayClip(TitanAudioSynth.ClipReconCritLock, 0.40f, UnityEngine.Random.Range(0.98f, 1.05f));
                }
            }
            return dmg;
        }

        [HideFromIl2Cpp]
        private static CharacterBodyPart PickTitanBodyPart(BasicCharacterController ch, float dist, float headSweepDist, float headSweepChance)
        {
            if (ch == null) return null;
            try
            {
                var all = ch.characterBodyParts;
                if (all == null || all.Length == 0) return null;

                IntPtr headPtr = ch.headTransform != null ? ch.headTransform.Pointer : IntPtr.Zero;
                IntPtr torsePtr = ch.torseTransform != null ? ch.torseTransform.Pointer : IntPtr.Zero;

                CharacterBodyPart headPart = null;
                CharacterBodyPart torsoPart = null;
                CharacterBodyPart bestBodyPart = null;
                CharacterBodyPart fallback = null;
                float bestScore = -1f;

                for (int i = 0; i < all.Length; i++)
                {
                    var bp = all[i];
                    if (bp == null || bp.IsClothingBodyPart) continue;
                    if (fallback == null) fallback = bp;

                    IntPtr trPtr = IntPtr.Zero;
                    try { if (bp.transform != null) trPtr = bp.transform.Pointer; } catch { }

                    float dmgMult = 1f;
                    try { dmgMult = bp.damageFloat; } catch { }

                    bool isHead = (headPtr != IntPtr.Zero && trPtr == headPtr) || (headPart == null && dmgMult >= 1.45f);
                    if (isHead)
                    {
                        if (headPart == null) headPart = bp;
                        continue;
                    }

                    if (torsePtr != IntPtr.Zero && trPtr == torsePtr && torsoPart == null)
                        torsoPart = bp;

                    float score = dmgMult >= 0.95f ? dmgMult + 10f : dmgMult;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestBodyPart = bp;
                    }
                }

                if (headPart != null && headSweepChance > 0f && dist <= headSweepDist && UnityEngine.Random.Range(0f, 1f) < headSweepChance)
                    return headPart;

                if (torsoPart != null) return torsoPart;
                if (bestBodyPart != null) return bestBodyPart;
                if (fallback != null) return fallback;
                return all[0];
            }
            catch { }
            return null;
        }

        [HideFromIl2Cpp]
        private static bool SafeRollMeleeCrit(HumanCharacterController player)
        {
            if (player == null) return false;
            try { return player.RollMeleeCrit(); }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private float ComputeChainsawDamage(HumanCharacterController player, BasicCharacterController target, out bool isCrit)
        {
            float dmg = 320f;

            float rawMelee = 1f;
            var cd = player != null ? player.characterData : null;
            if (cd != null)
            {
                try { rawMelee *= Mathf.Clamp(1f + cd.perk_meleeWeaponDamageGain, 0.5f, 4.0f); } catch { }
                try
                {
                    if (cd.skillProperty_meleeDamageFloat > 0.05f)
                        rawMelee *= Mathf.Clamp(cd.skillProperty_meleeDamageFloat, 0.5f, 5.0f);
                }
                catch { }
                try
                {
                    if (cd.meleeAttackDamageGain > 0.05f)
                        rawMelee *= Mathf.Clamp(cd.meleeAttackDamageGain, 0.5f, 5.0f);
                }
                catch { }
            }
            if (player != null)
            {
                try
                {
                    if (player.buffMeleeAttackMultiplier > 0.05f)
                        rawMelee *= Mathf.Clamp(player.buffMeleeAttackMultiplier, 0.5f, 4.0f);
                }
                catch { }
            }
            float globalMelee = 1.25f;
            try
            {
                if (GameConfigs.playerMeleeWeaponDamageFloat > 0.1f)
                    globalMelee = Mathf.Clamp(GameConfigs.playerMeleeWeaponDamageFloat, 0.5f, 3.0f);
            }
            catch { }
            rawMelee *= globalMelee;

            float pilotSync = Mathf.Clamp(1f + (rawMelee - 1f) * 0.45f, 1.0f, 2.0f);
            dmg *= pilotSync;

            float heatRatio = ChainsawTemp > 40f ? Mathf.Clamp01((ChainsawTemp - 40f) / 60f) : 0f;
            if (heatRatio > 0f)
            {
                dmg *= (1f + 0.25f * heatRatio);
            }

            if (target != null && _acidMeltUntilByCharPtr.TryGetValue(target.Pointer, out float until) && Time.unscaledTime <= until)
            {
                dmg *= 1.45f;
            }

            bool isRecon = Loadout != null && string.Equals(Loadout.TorsoId, "torso_recon", StringComparison.Ordinal);
            float critChance = 0.15f + (isRecon ? 0.20f : 0f) + 0.10f * heatRatio;
            isCrit = UnityEngine.Random.value < critChance || SafeRollMeleeCrit(player);
            if (isCrit)
            {
                dmg *= 1.8f;
            }

            return Mathf.Max(60f, dmg);
        }

        [HideFromIl2Cpp]
        private static void DispatchVanillaHitFeedback(
            HumanCharacterController player,
            BasicCharacterController ch,
            Vector3 hitPt,
            Vector2 pushForce,
            float dmg,
            bool isCrit,
            bool diedThisTick,
            bool isMelee)
        {
            if (player == null || ch == null) return;
            try { ch.OnHitByCharacter(player, dmg, pushForce); } catch { }
            try { HitMarkerFX.OnCharacterHit(player, ch, (Vector2)hitPt, isCrit, diedThisTick, dmg); } catch { }
            if (isMelee && (diedThisTick || isCrit))
            {
                try { player.OnMeleeVictimHit(ch, isCrit, diedThisTick); } catch { }
            }
        }

        [HideFromIl2Cpp]
        private void MarkTargetAcidMelted(BasicCharacterController ch, float durationSec = 6.5f)
        {
            if (ch == null) return;
            _acidMeltUntilByCharPtr[ch.Pointer] = Time.unscaledTime + durationSec;
        }

        [HideFromIl2Cpp]
        internal static bool HasAcidMeltDebuff(BasicCharacterController ch)
        {
            if (ch == null) return false;
            var all = GetAllActiveMechs();
            float now = Time.unscaledTime;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i]._acidMeltUntilByCharPtr.TryGetValue(ch.Pointer, out float until) && now <= until)
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void TickRailgunWeapon(float dt, GameController gc, HumanCharacterController player, bool canOperate, bool holdFire, bool justPressed)
        {
            if (!canOperate)
            {
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
                return;
            }

            if (RailgunOverheated)
            {
                RailgunCharging = false;
                _railgunHoldTime = 0f;
                _railgunFullLockPlayed = false;
                if (justPressed && Time.unscaledTime - _lastRailgunWarnToastAt > 1.2f)
                {
                    _lastRailgunWarnToastAt = Time.unscaledTime;
                    PlayClip(TitanAudioSynth.ClipUiSwitch, 0.72f, 0.68f);
                    TitanMechManager.ShowToast(TitanL10n.L2($"105mm 电磁重炮过热瘫痪冷却中（剩余 {_railgunOverheatTimer:F1} 秒）！", $"105mm Railgun overheated! Cooling ({_railgunOverheatTimer:F1}s left)..."));
                }
                return;
            }

            if (!RailgunCharging)
            {
                if (holdFire && _fireCooldown <= 0f)
                {
                    if (GetAvailableAmmoIncludingTrunk("ammo_105mm_apfsds") < 1)
                    {
                        if (justPressed) HasAmmoAvailable("ammo_105mm_apfsds", 1);
                        return;
                    }
                    if (!HasCoreEnergy(6f))
                    {
                        if (justPressed) ShowWarnToastThrottled(TitanL10n.L2($"动力炉心能量不足 ({CoreEnergy:F0}/6)！无法启动电磁重炮蓄力。", $"Insufficient Core Energy ({CoreEnergy:F0}/6) to charge Railgun!"));
                        return;
                    }
                    RailgunCharging = true;
                    _railgunHoldTime = 0f;
                    _railgunFullLockPlayed = false;
                    _isFiringUiTimer = 0.25f;
                    PlayClip(TitanAudioSynth.ClipUiSwitch, 0.50f, 1.22f);
                }
                return;
            }

            if (holdFire)
            {
                _railgunHoldTime += dt;
                _isFiringUiTimer = 0.25f;

                if (!_railgunFullLockPlayed && _railgunHoldTime >= RailgunChargeMaxTime)
                {
                    _railgunFullLockPlayed = true;
                    PlayClip(TitanAudioSynth.ClipRailgunFullLock ?? TitanAudioSynth.ClipUiSwitch, 0.74f, 1.0f);
                }

                if (_railgunHoldTime >= RailgunOverloadMaxTime)
                {
                    RailgunCharging = false;
                    _railgunHoldTime = 0f;
                    _railgunFullLockPlayed = false;
                    _railgunOverheatTimer = RailgunOverheatLockSec;
                    _fireCooldown = 0.8f;

                    if (_railgunChargeAudio != null && _railgunChargeAudio.isPlaying)
                    {
                        _railgunChargeAudio.volume = 0f;
                        _railgunChargeAudio.Stop();
                    }

                    var qMr = GetQuadMeshRenderer();
                    int layer = qMr != null ? qMr.gameObject.layer : 0;
                    int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
                    int baseOrd = qMr != null ? qMr.sortingOrder : 100;
                    float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;
                    TitanMechVfx.EmitChainsawOverheatSteam(GetVulcanMuzzleWorld2D(), wz, layer, sortId, baseOrd);
                    PlayClip(TitanAudioSynth.ClipRailgunOverheat ?? TitanAudioSynth.ClipGrenadeLaunch, 0.92f, 1.0f);
                    _lastRailgunWarnToastAt = Time.unscaledTime;
                    TitanMechManager.ShowToast("警告！105mm 电磁重炮蓄力超时过热瘫痪，锁死冷却 10 秒！");
                }
                return;
            }

            // Mouse released -> fire with linear charge scaling (0~2.0s: 30%->100% dmg, 2->10 pierce)
            float chargeRatio = Mathf.Clamp01(_railgunHoldTime / RailgunChargeMaxTime);
            RailgunCharging = false;
            _railgunHoldTime = 0f;
            _railgunFullLockPlayed = false;
            if (_railgunChargeAudio != null && _railgunChargeAudio.isPlaying)
            {
                _railgunChargeAudio.volume = 0f;
                _railgunChargeAudio.Stop();
            }

            float energyCost = Mathf.Lerp(6f, 14f, chargeRatio);
            if (!HasAmmoAvailable("ammo_105mm_apfsds", 1) || !HasCoreEnergy(energyCost))
            {
                if (!HasCoreEnergy(energyCost))
                    ShowWarnToastThrottled(TitanL10n.L2($"动力炉心能量不足 ({CoreEnergy:F0}/{energyCost:F0})！", $"Insufficient Core Energy ({CoreEnergy:F0}/{energyCost:F0})!"));
                return;
            }

            if (!TryConsumeAmmo("ammo_105mm_apfsds", 1)) return;
            if (!TryConsumeCoreEnergy(energyCost)) return;

            float rateMul = (Loadout != null && string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal)) ? 0.8333f : 1.0f;
            _fireCooldown = 0.65f * rateMul;
            _isFiringUiTimer = 0.45f;
            FireRailgunShot(gc, player, chargeRatio);
        }

        [HideFromIl2Cpp]
        private void FireRailgunShot(GameController gc, HumanCharacterController player, float chargeRatio = 1f)
        {
            chargeRatio = Mathf.Clamp01(chargeRatio);
            _recoilOffset = Mathf.Lerp(0.11f, 0.24f, chargeRatio);
            Vector2 muzzle = GetVulcanMuzzleWorld2D();
            Vector2 dir = ResolvePrimaryFireDir(muzzle);
            Vector2 start = muzzle + dir * 0.25f;
            float beamLen = Mathf.Lerp(26f, 46f, chargeRatio);
            Vector2 end = start + dir * beamLen;

            // Thick rail beam piercing corridor: uncharged 30% (1,440 / 2 pierce) -> 2s full charge 100% (4,800 / 10 pierce)
            float baseDmg = Mathf.Lerp(1440f, 4800f, chargeRatio);
            try
            {
                var cols = Physics2D.OverlapAreaAll(
                    new Vector2(Mathf.Min(start.x, end.x) - 1.2f, Mathf.Min(start.y, end.y) - 1.2f),
                    new Vector2(Mathf.Max(start.x, end.x) + 1.2f, Mathf.Max(start.y, end.y) + 1.2f));
                if (cols != null)
                {
                    var hits = new List<(float along, BasicCharacterController ch, Vector2 pos)>(16);
                    var hitSet = new HashSet<IntPtr>();
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || !hitSet.Add(ch.Pointer)) continue;
                        if (!IsHostileTarget(ch, player)) continue;

                        Vector2 p = ch.transform.position;
                        float along = Vector2.Dot(p - start, dir);
                        if (along < -0.5f || along > beamLen + 0.6f) continue;
                        float perpSq = (p - (start + dir * along)).sqrMagnitude;
                        if (perpSq > 0.98f * 0.98f) continue;
                        hits.Add((along, ch, p));
                    }
                    hits.Sort((a, b) => a.along.CompareTo(b.along));
                    int maxPierce = Mathf.Max(2, Mathf.RoundToInt(Mathf.Lerp(2f, 10f, chargeRatio)));
                    float kdSec = Mathf.Lerp(0.6f, 1.8f, chargeRatio);
                    float impactForce = Mathf.Lerp(520f, 1150f, chargeRatio);
                    for (int i = 0; i < hits.Count && i < maxPierce; i++)
                    {
                        var item = hits[i];
                        var part = PickTitanBodyPart(item.ch, item.along, beamLen, 0.18f);
                        float dmg = GetFinalOutgoingDamage(baseDmg, item.ch, out bool isCrit);
                        bool wasDead = item.ch.deadFlag;
                        bool dealt = false;
                        try
                        {
                            item.ch.OnDirectedHit(dmg, item.pos, dir * impactForce, part, isCrit ? 2.6f : 2.0f, true, true, true, true, 6);
                            dealt = true;
                            if (!item.ch.deadFlag) item.ch.TryEnterKnockdown(BasicCharacterController.KnockdownCause.Impact, kdSec);
                        }
                        catch { }
                        if (dealt)
                        {
                            bool diedThisTick = !wasDead && item.ch.deadFlag;
                            DispatchVanillaHitFeedback(player, item.ch, item.pos, dir * impactForce, dmg, isCrit, diedThisTick, false);
                        }
                    }
                }
            }
            catch { }

            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            TitanMechVfx.SpawnRailgunBeamFx(this.Pointer, start, end, _vehicle.transform.position.z, layer, sortId, baseOrd, sortId);
            EmitVulcanMuzzleAndImpactVfx(start, dir, end, false);
            AudioClip railFireClip;
            float railVol;
            if (chargeRatio < 0.35f)
            {
                railFireClip = TitanAudioSynth.ClipRailgunFireLow ?? TitanAudioSynth.ClipRailgunShot ?? TitanAudioSynth.ClipGrenadeBlast;
                railVol = 0.78f;
            }
            else if (chargeRatio < 0.85f)
            {
                railFireClip = TitanAudioSynth.ClipRailgunFireMid ?? TitanAudioSynth.ClipRailgunShot ?? TitanAudioSynth.ClipGrenadeBlast;
                railVol = 0.88f;
            }
            else
            {
                railFireClip = TitanAudioSynth.ClipRailgunFireMax ?? TitanAudioSynth.ClipRailgunShot ?? TitanAudioSynth.ClipGrenadeBlast;
                railVol = 1.00f;
            }
            PlayClip(railFireClip, railVol, UnityEngine.Random.Range(0.97f, 1.03f));
            TitanNetSync.BroadcastAction(this, "railgun", start.x, start.y, dir.x, dir.y, chargeRatio);
            try
            {
                GameObject rw = gc?.SonarWaveEffect(start + dir * 2.0f, 3.2f, -18f, 5.0f, Mathf.Lerp(0.008f, 0.015f, chargeRatio), 0.26f, true);
                if (rw != null) ArmDistortionShield(rw, 0.30f);
                CameraControl.instance?.SetCameraShake(Mathf.Lerp(0.18f, 0.38f, chargeRatio));
                if (gc != null && player != null) gc.PlayerNoise(start, Mathf.Lerp(24f, 38f, chargeRatio), false, true, _vehicle.ZLevel, player);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void FireFlamerTick(GameController gc, HumanCharacterController player)
        {
            _recoilOffset = 0.05f;
            Vector2 muzzle = GetVulcanMuzzleWorld2D();
            Vector2 dir = ResolvePrimaryFireDir(muzzle);

            float range = 9.5f;
            float cosHalf = Mathf.Cos(24f * Mathf.Deg2Rad);
            try
            {
                var cols = Physics2D.OverlapCircleAll(muzzle + dir * (range * 0.45f), range * 0.70f);
                if (cols != null)
                {
                    var hitSet = new HashSet<IntPtr>();
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || !hitSet.Add(ch.Pointer)) continue;
                        if (!IsHostileTarget(ch, player)) continue;

                        Vector2 toEnemy = (Vector2)ch.transform.position - muzzle;
                        float d = toEnemy.magnitude;
                        if (d > range || d < 0.05f) continue;
                        if (Vector2.Dot(toEnemy / d, dir) < cosHalf) continue;

                        _flamerHitCounter++;
                        var part = PickTitanBodyPart(ch, d, 0f, 0f);
                        float dmg = GetFinalOutgoingDamage(145f, ch, out bool isCrit);
                        bool showPanel = isCrit || ((_flamerHitCounter % 4) == 0);
                        bool wasDead = ch.deadFlag;
                        bool dealt = false;
                        try
                        {
                            // Armor-ignoring continuous thermite heat wave
                            ch.OnDirectedHit(dmg, ch.transform.position, dir * 180f, part, isCrit ? 0.65f : 0.45f, false, showPanel, false, false, 6);
                            dealt = true;
                        }
                        catch { }
                        if (dealt)
                        {
                            bool diedThisTick = !wasDead && ch.deadFlag;
                            DispatchVanillaHitFeedback(player, ch, ch.transform.position, dir * 180f, dmg, isCrit, diedThisTick, false);
                        }
                    }
                }
            }
            catch { }

            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            TitanMechVfx.SpawnFlamerStreamFx(this.Pointer, muzzle, dir, range, _vehicle.transform.position.z, layer, sortId, baseOrd, sortId);
            if (!_flamerFiringActive)
            {
                _flamerFiringActive = true;
                PlayClip(TitanAudioSynth.ClipFlamerIgnite ?? TitanAudioSynth.ClipFlamerLoop, 0.84f, UnityEngine.Random.Range(0.96f, 1.04f));
            }
            _flamerStopHoldTimer = 0.16f;
            if (Time.unscaledTime >= _nextNetFlamerActAt)
            {
                _nextNetFlamerActAt = Time.unscaledTime + 0.12f;
                TitanNetSync.BroadcastAction(this, "flamer", muzzle.x, muzzle.y, dir.x, dir.y);
            }
        }

        [HideFromIl2Cpp]
        private void TickChainsawWeapon(float dt, GameController gc, HumanCharacterController player, bool canOperate, bool holdFire)
        {
            bool hasBlade = Loadout != null && string.Equals(Loadout.RightArmId, "arm_blade", StringComparison.Ordinal);
            if (!hasBlade)
            {
                IsChainsawSawing = false;
                TitanChainsawAudio.UpdateAudio(_vehicle != null ? _vehicle.transform : null, false, false, true);
                return;
            }

            bool isFusion = string.Equals(Loadout.CoreId, "core_fusion", StringComparison.Ordinal);
            float heatMul = isFusion ? 0.75f : 1.0f;
            float coolMul = isFusion ? 1.40f : 1.0f;
            float nowUnscaled = Time.unscaledTime;
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            // 1. Overheat lock & rapid thermal cooldown
            if (ChainsawOverheated)
            {
                IsChainsawSawing = false;
                ChainsawTemp = Mathf.Max(0f, ChainsawTemp - 16.0f * coolMul * dt);
                TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, false, !canOperate);

                if (canOperate && nowUnscaled >= _nextOverheatSmokeAt)
                {
                    _nextOverheatSmokeAt = nowUnscaled + 0.22f;
                    TitanMechVfx.EmitChainsawOverheatSteam(GetVulcanMuzzleWorld2D(), wz, layer, sortId, baseOrd);
                }

                if (holdFire && nowUnscaled - _lastSawOverheatToastAt > 2.2f)
                {
                    _lastSawOverheatToastAt = nowUnscaled;
                    TitanMechManager.ShowToast(TitanL10n.L2($"高频热能链锯战刃过热冷却中（当前 {ChainsawTemp:0}%，需降至 35% 以下）！", $"Thermal Chainsaw cooling down ({ChainsawTemp:0}%, needs <35%)!"));
                }

                if (ChainsawTemp <= 35f)
                {
                    ChainsawOverheated = false;
                    TitanMechManager.ShowToast("高频热能链锯战刃已冷却就绪！", true);
                }
                return;
            }

            // 2. Idle trigger off: purr gently & cool down
            if (!canOperate || !holdFire)
            {
                IsChainsawSawing = false;
                if (ChainsawTemp > 0.001f)
                {
                    ChainsawTemp = Mathf.Max(0f, ChainsawTemp - 18.0f * coolMul * dt);
                }
                TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, false, !canOperate);
                return;
            }

            // 3. Trigger held down -> active high-RPM continuous sawing
            float heatRate = (nowUnscaled <= _sawCutLoadUntil ? 12.5f : 7.5f) * heatMul;
            ChainsawTemp = Mathf.Min(100f, ChainsawTemp + heatRate * dt);
            if (ChainsawTemp >= 100f)
            {
                ChainsawTemp = 100f;
                ChainsawOverheated = true;
                IsChainsawSawing = false;
                TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, false, false);
                TitanMechVfx.EmitChainsawOverheatSteam(GetVulcanMuzzleWorld2D(), wz, layer, sortId, baseOrd);
                _lastSawOverheatToastAt = nowUnscaled;
                TitanMechManager.ShowToast("高频热能链锯战刃过热停机！请等待冷却至 35% 以下后再启动。");
                return;
            }

            bool justStarted = !IsChainsawSawing;
            IsChainsawSawing = true;
            _isFiringUiTimer = 0.16f;
            if (justStarted)
                TitanChainsawAudio.NotifyStartRev(_vehicle.transform);
            TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, true, false);

            if (nowUnscaled < _nextSawTickAt) return;
            _nextSawTickAt = nowUnscaled + 0.090f;

            SyncTorsoPoseImmediate();
            Vector2 bladeTip = GetVulcanMuzzleWorld2D();
            Vector2 aimDir = ResolvePrimaryFireDir(bladeTip);
            Vector2 mechCenter = (Vector2)_vehicle.transform.position;
            Vector2 bladeBase = bladeTip - aimDir * 1.45f;
            Vector2 nearCenter = mechCenter + aimDir * 1.35f;
            Vector2 farCenter = Vector2.Lerp(nearCenter, bladeTip + aimDir * 0.45f, 0.72f);

            bool hitEnemy = false;
            bool hitWood = false;
            bool killedEnemy = false;
            var hitChars = new HashSet<IntPtr>();
            var hitProps = new HashSet<IntPtr>();
            sbyte mechZ = _vehicle.ZLevel;

            ScanSawCircle(farCenter, 1.38f, gc, player, mechCenter, bladeTip, aimDir, farCenter, mechZ, hitChars, hitProps, ref hitEnemy, ref hitWood, ref killedEnemy);
            ScanSawCircle(nearCenter, 1.12f, gc, player, mechCenter, bladeTip, aimDir, farCenter, mechZ, hitChars, hitProps, ref hitEnemy, ref hitWood, ref killedEnemy);

            if (hitEnemy || hitWood)
            {
                _sawCutLoadUntil = nowUnscaled + 0.25f;
                TitanChainsawAudio.NotifyCutContact(hitEnemy, hitWood);
                TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, true, false);
                _sawHitCounter++;
                if ((_sawHitCounter % 4) == 0 && CoreEnergy > 1f)
                {
                    TryConsumeCoreEnergy(0.75f);
                }
            }

            TitanMechVfx.EmitChainsawCutVfx(this.Pointer, bladeBase, bladeTip, aimDir, wz, hitEnemy, hitWood, layer, sortId, baseOrd, sortId);

            if (nowUnscaled >= _nextSawNoiseAt)
            {
                _nextSawNoiseAt = nowUnscaled + 0.45f;
                try
                {
                    gc?.PlayerNoise(mechCenter, (hitEnemy || hitWood) ? 26f : 20f, false, true, mechZ, player);
                }
                catch { }
            }

            float shake = killedEnemy ? 0.090f : (hitEnemy ? 0.068f : (hitWood ? 0.052f : 0.018f));
            try { CameraControl.instance?.SetCameraShake(shake); } catch { }
        }

        [HideFromIl2Cpp]
        private void ScanSawCircle(
            Vector2 circleCenter,
            float radius,
            GameController gc,
            HumanCharacterController player,
            Vector2 mechCenter,
            Vector2 bladeTip,
            Vector2 aimDir,
            Vector2 farCenter,
            sbyte mechZ,
            HashSet<IntPtr> hitChars,
            HashSet<IntPtr> hitProps,
            ref bool hitEnemy,
            ref bool hitWood,
            ref bool killedEnemy)
        {
            Collider2D[] cols = null;
            try { cols = Physics2D.OverlapCircleAll(circleCenter, radius); }
            catch { return; }
            if (cols == null) return;

            for (int i = 0; i < cols.Length; i++)
            {
                var col = cols[i];
                if (col == null) continue;

                var ch = col.GetComponentInParent<BasicCharacterController>();
                if (ch != null && hitChars.Add(ch.Pointer) && IsHostileTarget(ch, player) && !ch.deadFlag)
                {
                    Vector2 delta = (Vector2)ch.transform.position - mechCenter;
                    float dist = delta.magnitude;
                    if (dist <= 4.35f && (dist <= 1.25f || Vector2.Dot(delta / Mathf.Max(dist, 0.001f), aimDir) >= -0.05f))
                    {
                        var part = PickTitanBodyPart(ch, dist, 2.35f, 0.24f);
                        float dmg = ComputeChainsawDamage(player, ch, out bool isCrit);
                        bool showPanel = isCrit || ((_sawHitCounter % 4) == 0);
                        Vector3 hitPt = col.ClosestPoint(farCenter);
                        Vector2 pinPush = aimDir * (dist < 1.6f ? 38f : 26f);
                        bool wasDead = ch.deadFlag;
                        bool dealt = false;
                        try
                        {
                            ch.OnDirectedHit(dmg, hitPt, pinPush, part, isCrit ? 2.2f : 1.7f, true, showPanel, true, true, 6);
                            dealt = true;
                        }
                        catch { }
                        if (dealt)
                        {
                            hitEnemy = true;
                            bool diedThisTick = !wasDead && ch.deadFlag;
                            if (!showPanel)
                            {
                                try { ch.EmitBloodMistBurst(hitPt, 2); } catch { }
                            }
                            DispatchVanillaHitFeedback(player, ch, hitPt, pinPush, dmg, isCrit, diedThisTick, true);
                            if (diedThisTick) killedEnemy = true;
                        }
                    }
                    continue;
                }

                var to = col.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || !to.isInUse || to.isDestroyed || to.destroyedFlag) continue;
                if (!hitProps.Add(to.Pointer)) continue;
                if (to.objectData.zLayer != mechZ) continue;
                if (TitanMechPatches.IsProtectedPlayerOrBaseBuilding(to)) continue;
                int aid = to.objectData.objectAttrId;
                if (TitanFactoryManager.IsFactoryAttrId(aid)) continue;

                bool isOre = false;
                try { isOre = to.TryCast<TerrainObject_Ore>() != null || to.GetComponent<TerrainObject_Ore>() != null; } catch { }
                if (isOre) continue;

                Vector2 toDelta = (Vector2)to.transform.position - mechCenter;
                if (toDelta.sqrMagnitude > 1.25f && Vector2.Dot(toDelta.normalized, aimDir) < -0.05f) continue;

                bool isTree = false;
                try { isTree = to.TryCast<TerrainObject_Tree>() != null || to.GetComponent<TerrainObject_Tree>() != null; } catch { }

                TerrainObjectAttr attr = to.attr;
                if (attr == null)
                {
                    try { attr = gc?.GetTerrainObjectAttrById(aid); } catch { }
                }
                if (attr != null && !attr.destructible) continue;

                float curHp = Mathf.Max(0f, to.objectData.hp);
                if (curHp <= 0.05f) continue;
                float maxHp = attr != null && attr.defaultHP > 10f ? attr.defaultHP : 180f;
                if (curHp > maxHp) maxHp = curHp;

                float dmgFrac = isTree ? 0.12f : 0.22f;
                float sawDmg = Mathf.Min(Mathf.Max(26f, maxHp * dmgFrac), curHp);
                try
                {
                    to.OnHit(sawDmg, aimDir * 35f, (Vector3)bladeTip, 1f, 0);
                    hitWood = true;
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private void LaunchSingleGrenade(GameController gc, HumanCharacterController player, int tubeIdx, bool isAcidMortar, bool visualOnly = false)
        {
            SyncTorsoPoseImmediate();
            Vector2 startPos = GetTorsoLocalPointWorld2D(TitanBlueprintLoader.GrenadeMuzzleInTorsoLocal, _torsoDirWorld2D * 0.9f);
            float ang = (tubeIdx * 72f + UnityEngine.Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
            float r = UnityEngine.Random.Range(0.45f, isAcidMortar ? 1.85f : 1.35f);
            Vector2 targetPos = _salvoAimWorld2D + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r);

            Vector2 toTarget = targetPos - startPos;
            if (toTarget.magnitude > 28f)
                targetPos = startPos + toTarget.normalized * 28f;

            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 20;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            var gGo = new GameObject("TitanGrenadeFx_" + tubeIdx);
            gGo.hideFlags = HideFlags.HideAndDontSave;
            gGo.layer = layer;
            var lr = gGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 8;
            lr.startWidth = 0.06f;
            lr.endWidth = 0.22f;
            lr.startColor = isAcidMortar ? new Color(0.32f, 0.90f, 0.20f, 0.25f) : new Color(0.98f, 0.42f, 0.14f, 0.25f);
            lr.endColor = isAcidMortar ? new Color(0.75f, 1.00f, 0.36f, 1.00f) : new Color(1.00f, 0.94f, 0.48f, 1.00f);
            var mat = GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortId;
            lr.sortingOrder = aboveOrd;
            for (int k = 0; k < 8; k++)
                lr.SetPosition(k, new Vector3(startPos.x, startPos.y, wz));

            GameObject headGo = null;
            var glowSp = GetOrCreateProjectileGlowSprite();
            if (glowSp != null)
            {
                headGo = new GameObject("TitanGrenadeHead_" + tubeIdx);
                headGo.hideFlags = HideFlags.HideAndDontSave;
                headGo.layer = layer;
                headGo.transform.position = new Vector3(startPos.x, startPos.y, wz);
                float hScale = isAcidMortar ? 0.85f : 0.78f;
                headGo.transform.localScale = new Vector3(hScale, hScale, 1f);
                var hsr = headGo.AddComponent<SpriteRenderer>();
                hsr.sprite = glowSp;
                hsr.color = isAcidMortar ? new Color(0.65f, 1.00f, 0.30f, 0.98f) : new Color(1.00f, 0.86f, 0.32f, 0.98f);
                hsr.sortingLayerID = sortId;
                hsr.sortingOrder = aboveOrd + 2;
            }

            _activeGrenades.Add(new TitanGrenadeProjectile
            {
                StartPos = startPos,
                TargetPos = targetPos,
                Elapsed = 0f,
                Duration = (isAcidMortar ? 0.42f : 0.34f) + tubeIdx * 0.02f,
                ZLevel = _vehicle.ZLevel,
                VisualGo = gGo,
                Trail = lr,
                HeadGo = headGo,
                IsAcidMortar = isAcidMortar,
                VisualOnly = visualOnly,
                RenderLayer = layer,
                SortLayerId = sortId,
                AboveOrder = aboveOrd,
                WorldZ = wz,
            });

            var launchClip = isAcidMortar ? (TitanAudioSynth.ClipAcidMortarLaunch ?? TitanAudioSynth.ClipGrenadeLaunch) : TitanAudioSynth.ClipGrenadeLaunch;
            PlayClip(launchClip, visualOnly ? 0.72f : 0.88f, UnityEngine.Random.Range(0.95f, 1.05f));
            if (!visualOnly)
            {
                try { if (gc != null && player != null) gc.PlayerNoise(startPos, 28f, false, true, _vehicle.ZLevel, player); } catch { }
            }
        }

        [HideFromIl2Cpp]
        private void TickGrenades(float dt)
        {
            if (_activeGrenades.Count == 0) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;

            for (int i = _activeGrenades.Count - 1; i >= 0; i--)
            {
                var g = _activeGrenades[i];
                g.Elapsed += dt;
                float t = Mathf.Clamp01(g.Elapsed / g.Duration);
                float arcHeight = g.IsAcidMortar ? 2.5f : 1.95f;
                float arcY = Mathf.Sin(t * Mathf.PI) * arcHeight;
                Vector2 head = Vector2.Lerp(g.StartPos, g.TargetPos, t) + new Vector2(0f, arcY);

                if (g.Trail != null)
                {
                    int segs = g.Trail.positionCount;
                    if (segs < 2) segs = 2;
                    float tailSpan = 0.26f;
                    for (int k = 0; k < segs; k++)
                    {
                        float u = (float)k / (segs - 1);
                        float ptT = Mathf.Max(0f, t - (1f - u) * tailSpan);
                        Vector2 pt = Vector2.Lerp(g.StartPos, g.TargetPos, ptT) + new Vector2(0f, Mathf.Sin(ptT * Mathf.PI) * arcHeight);
                        g.Trail.SetPosition(k, new Vector3(pt.x, pt.y, g.WorldZ));
                    }
                }
                if (g.HeadGo != null)
                {
                    g.HeadGo.transform.position = new Vector3(head.x, head.y, g.WorldZ);
                }
                if ((Time.frameCount + i) % 2 == 0)
                {
                    Vector2 flightDir = g.TargetPos - g.StartPos;
                    if (flightDir.sqrMagnitude > 0.01f)
                        TitanMechVfx.EmitMissileExhaust(head, g.WorldZ, flightDir.normalized * 12f, g.RenderLayer, g.SortLayerId, g.AboveOrder);
                }

                if (t >= 1f)
                {
                    DetonateGrenade(gc, player, g.TargetPos, g.ZLevel, g.IsAcidMortar, g.VisualOnly);
                    if (g.VisualGo != null) Destroy(g.VisualGo);
                    if (g.HeadGo != null) Destroy(g.HeadGo);
                    _activeGrenades.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private void DetonateGrenade(GameController gc, HumanCharacterController player, Vector2 pos, SByte zLevel, bool isAcidMortar, bool visualOnly = false)
        {
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 2;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 3;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            if (isAcidMortar)
            {
                SpawnAcidPool(pos, zLevel, player, layer, sortId, belowOrd, aboveOrd, wz, visualOnly);
                PlayClip(TitanAudioSynth.ClipAcidSplash ?? TitanAudioSynth.ClipGrenadeBlast, visualOnly ? 0.65f : 0.84f, UnityEngine.Random.Range(0.95f, 1.06f));
                if (!visualOnly)
                    ApplyHostileAoEDamage(player, pos, 3.6f, 240f, 0.8f, true);
                return;
            }

            if (visualOnly)
            {
                TitanMechVfx.SpawnSwarmExplosionFx(this.Pointer, pos, wz, zLevel, null, null, layer, sortId, belowOrd, aboveOrd, sortId);
            }
            else
            {
                try
                {
                    var expPref = GetCachedExplosionPrefab();
                    if (expPref != null)
                    {
                        FactoryMechEffects.Explosion(expPref, pos, player, 0.95f, zLevel, true, true, 0f, 0.1f, false);
                    }
                }
                catch { }
            }

            TitanMechVfx.SpawnStompCraterAndDust(this.Pointer, pos, wz, layer, sortId, belowOrd, aboveOrd);

            GameObject gw = null;
            try { gw = gc?.SonarWaveEffect(pos, 4.2f, -28f, 4.5f, 0.018f, 0.32f, true); } catch { }
            if (gw != null && _vehicle != null && (pos - (Vector2)_vehicle.transform.position).sqrMagnitude < 72f)
            {
                ArmDistortionShield(gw, 0.38f);
            }
            if (!visualOnly)
            {
                try { CameraControl.instance?.SetCameraShake(0.28f); } catch { }
            }

            PlayClip(TitanAudioSynth.ClipGrenadeBlast, visualOnly ? 0.72f : 0.95f, UnityEngine.Random.Range(0.94f, 1.05f));
            if (!visualOnly)
                ApplyHostileAoEDamage(player, pos, 4.4f, ZedTitanMechPlugin.CfgGrenadeDamage.Value, 1.8f);
        }

        [HideFromIl2Cpp]
        private void SpawnAcidPool(Vector2 center, SByte zLevel, HumanCharacterController player, int layer, int sortId, int belowOrd, int aboveOrd, float wz, bool visualOnly = false)
        {
            TitanMechVfx.SpawnAcidSplashAndPool(this.Pointer, center, 3.1f, wz, layer, sortId, belowOrd, aboveOrd, sortId);
            _activeAcidPools.Add(new TitanAcidPool
            {
                Center = center,
                Remaining = 6.5f,
                TickTimer = 0.1f,
                ZLevel = zLevel,
                VisualOnly = visualOnly,
                VisualGo = null,
                RingLr = null,
            });
        }

        [HideFromIl2Cpp]
        private void TickAcidPools(float dt, GameController gc, HumanCharacterController player)
        {
            for (int i = _activeAcidPools.Count - 1; i >= 0; i--)
            {
                var p = _activeAcidPools[i];
                p.Remaining -= dt;
                p.TickTimer -= dt;
                if (p.TickTimer <= 0f)
                {
                    p.TickTimer = 0.5f;
                    if (!p.VisualOnly)
                        ApplyHostileAoEDamage(player, p.Center, 3.4f, 55f, 0f, true);
                }
                if (p.Remaining <= 0f)
                {
                    if (p.VisualGo != null) Destroy(p.VisualGo);
                    _activeAcidPools.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private void LaunchSingleSwarmMissile(GameController gc, HumanCharacterController player, int idx, bool visualOnly = false)
        {
            SyncTorsoPoseImmediate();
            Vector2 startPos = GetTorsoLocalPointWorld2D(TitanBlueprintLoader.GrenadeMuzzleInTorsoLocal, _torsoDirWorld2D * 0.8f);
            BasicCharacterController target = visualOnly ? null : FindSwarmTargetNear(_salvoAimWorld2D, 22f, player, idx);

            float spreadAng = ((idx - 5.5f) * 8.5f) * Mathf.Deg2Rad;
            Vector2 baseDir = (_salvoAimWorld2D - startPos);
            if (baseDir.sqrMagnitude < 0.1f) baseDir = _torsoDirWorld2D;
            baseDir.Normalize();
            float c = Mathf.Cos(spreadAng);
            float s = Mathf.Sin(spreadAng);
            Vector2 initDir = new Vector2(baseDir.x * c - baseDir.y * s, baseDir.x * s + baseDir.y * c);

            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 20;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            var go = new GameObject("TitanSwarmMissile_" + idx);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 10;
            lr.startWidth = 0.05f;
            lr.endWidth = 0.18f;
            lr.startColor = new Color(0.35f, 0.88f, 1.00f, 0.18f);
            lr.endColor = new Color(1.00f, 0.78f, 0.25f, 1.00f);
            var mat = GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortId;
            lr.sortingOrder = aboveOrd;

            var trailPts = new List<Vector2>(10);
            for (int k = 0; k < 10; k++)
            {
                trailPts.Add(startPos);
                lr.SetPosition(k, new Vector3(startPos.x, startPos.y, wz));
            }

            GameObject headGo = null;
            var glowSp = GetOrCreateProjectileGlowSprite();
            if (glowSp != null)
            {
                headGo = new GameObject("TitanSwarmHead_" + idx);
                headGo.hideFlags = HideFlags.HideAndDontSave;
                headGo.layer = layer;
                headGo.transform.position = new Vector3(startPos.x, startPos.y, wz);
                headGo.transform.localScale = new Vector3(0.68f, 0.68f, 1f);
                var hsr = headGo.AddComponent<SpriteRenderer>();
                hsr.sprite = glowSp;
                hsr.color = new Color(1.00f, 0.85f, 0.40f, 0.98f);
                hsr.sortingLayerID = sortId;
                hsr.sortingOrder = aboveOrd + 2;
            }

            _activeSwarmMissiles.Add(new TitanSwarmMissile
            {
                Pos = startPos,
                Vel = initDir * 14f,
                Remaining = 1.65f,
                Speed = 16.5f,
                Target = target,
                ZLevel = _vehicle.ZLevel,
                VisualOnly = visualOnly,
                VisualGo = go,
                Trail = lr,
                HeadGo = headGo,
                TrailPts = trailPts,
                RenderLayer = layer,
                SortLayerId = sortId,
                AboveOrder = aboveOrd,
                WorldZ = wz,
            });
            PlayClip(TitanAudioSynth.ClipSwarmLaunch ?? TitanAudioSynth.ClipGrenadeLaunch, visualOnly ? 0.45f : 0.60f, UnityEngine.Random.Range(0.94f, 1.12f));
        }

        [HideFromIl2Cpp]
        private BasicCharacterController FindSwarmTargetNear(Vector2 center, float radius, HumanCharacterController player, int nth)
        {
            try
            {
                var cols = Physics2D.OverlapCircleAll(center, radius);
                if (cols == null || cols.Length == 0) return null;
                var candidates = new List<BasicCharacterController>(16);
                var seen = new HashSet<IntPtr>();
                for (int i = 0; i < cols.Length; i++)
                {
                    var ch = cols[i] != null ? cols[i].GetComponentInParent<BasicCharacterController>() : null;
                    if (ch == null || !seen.Add(ch.Pointer)) continue;
                    if (!IsHostileTarget(ch, player) || ch.deadFlag) continue;
                    candidates.Add(ch);
                }
                if (candidates.Count == 0) return null;
                return candidates[nth % candidates.Count];
            }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        private void TickSwarmMissiles(float dt, GameController gc, HumanCharacterController player)
        {
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 2;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 4;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            for (int i = _activeSwarmMissiles.Count - 1; i >= 0; i--)
            {
                var m = _activeSwarmMissiles[i];
                m.Remaining -= dt;
                Vector2 aimPt = _salvoAimWorld2D;
                if (m.Target != null && !m.Target.deadFlag)
                    aimPt = m.Target.transform.position;

                Vector2 toAim = aimPt - m.Pos;
                float dist = toAim.magnitude;
                if (dist > 0.05f)
                {
                    Vector2 des = (toAim / dist) * m.Speed;
                    m.Vel = Vector2.Lerp(m.Vel, des, Mathf.Clamp01(dt * 9.5f));
                }
                m.Pos += m.Vel * dt;

                if (m.TrailPts != null)
                {
                    m.TrailPts.Add(m.Pos);
                    while (m.TrailPts.Count > 10) m.TrailPts.RemoveAt(0);
                    if (m.Trail != null && m.TrailPts.Count > 0)
                    {
                        int n = m.Trail.positionCount;
                        for (int k = 0; k < n; k++)
                        {
                            int srcIdx = Mathf.Clamp(Mathf.RoundToInt((float)k / Mathf.Max(1, n - 1) * (m.TrailPts.Count - 1)), 0, m.TrailPts.Count - 1);
                            Vector2 pt = m.TrailPts[srcIdx];
                            m.Trail.SetPosition(k, new Vector3(pt.x, pt.y, m.WorldZ));
                        }
                    }
                }
                else if (m.Trail != null)
                {
                    Vector2 tail = m.Pos - m.Vel.normalized * Mathf.Min(0.85f, m.Vel.magnitude * 0.05f);
                    m.Trail.SetPosition(0, new Vector3(tail.x, tail.y, m.WorldZ));
                    m.Trail.SetPosition(1, new Vector3(m.Pos.x, m.Pos.y, m.WorldZ));
                }

                if (m.HeadGo != null)
                {
                    m.HeadGo.transform.position = new Vector3(m.Pos.x, m.Pos.y, m.WorldZ);
                }

                if ((Time.frameCount + i) % 2 == 0)
                {
                    TitanMechVfx.EmitMissileExhaust(m.Pos, wz, m.Vel, m.RenderLayer, m.SortLayerId, m.AboveOrder);
                }

                if (dist <= 0.72f || m.Remaining <= 0f)
                {
                    if (!m.VisualOnly)
                    {
                        ApplyHostileAoEDamage(player, m.Pos, 2.35f, 980f, 0.85f);
                        var expPref = GetCachedExplosionPrefab();
                        TitanMechVfx.SpawnSwarmExplosionFx(this.Pointer, m.Pos, wz, m.ZLevel, expPref, player, layer, sortId, belowOrd, aboveOrd, sortId);
                    }
                    else
                    {
                        TitanMechVfx.SpawnSwarmExplosionFx(this.Pointer, m.Pos, wz, m.ZLevel, null, null, layer, sortId, belowOrd, aboveOrd, sortId);
                    }
                    PlayClip(TitanAudioSynth.ClipSwarmImpact ?? TitanAudioSynth.ClipGrenadeBlast, m.VisualOnly ? 0.42f : 0.56f, UnityEngine.Random.Range(0.98f, 1.15f));
                    if (m.VisualGo != null) Destroy(m.VisualGo);
                    if (m.HeadGo != null) Destroy(m.HeadGo);
                    _activeSwarmMissiles.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private void TriggerEmpShieldSkill(GameController gc, HumanCharacterController player, bool visualOnly = false)
        {
            _empShieldTimer = 5.0f;
            Vector2 center = GetFootGroundCenterWorld2D();
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 2;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 4;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            var hitPts = new List<Vector2>(8);
            try
            {
                var cols = Physics2D.OverlapCircleAll(center, 7.5f);
                if (cols != null)
                {
                    var seen = new HashSet<IntPtr>();
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var ch = cols[i] != null ? cols[i].GetComponentInParent<BasicCharacterController>() : null;
                        if (ch == null || !seen.Add(ch.Pointer) || !IsHostileTarget(ch, player)) continue;
                        hitPts.Add(ch.transform.position);
                    }
                }
            }
            catch { }

            try
            {
                GameObject w = gc?.SonarWaveEffect(center, 7.2f, -35f, 5.2f, 0.020f, 0.40f, true);
                if (w != null) ArmDistortionShield(w, 0.50f);
                if (!visualOnly) CameraControl.instance?.SetCameraShake(0.32f);
            }
            catch { }

            TitanMechVfx.SpawnEmpBurstFx(this.Pointer, center, hitPts, 7.5f, wz, layer, sortId, belowOrd, aboveOrd, sortId);
            PlayClip(TitanAudioSynth.ClipEmpBurst ?? TitanAudioSynth.ClipShockwaveStomp, visualOnly ? 0.72f : 0.92f, 1.04f);
            if (!visualOnly)
            {
                ApplyHostileAoEDamage(player, center, 7.5f, 950f, 2.2f);
                TitanMechManager.ShowToast("高能电磁护盾展开 (减伤80% · 5秒) + 950 伤 EMP 冲击脉冲！");
            }
        }

        [HideFromIl2Cpp]
        private void UpdateEmpShieldRing()
        {
            if (_vehicle == null) return;
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 4;
            Vector2 c = (Vector2)_vehicle.transform.position + new Vector2(0f, 0.45f);
            TitanMechVfx.UpdateEmpShieldVisuals(this.Pointer, _empShieldTimer > 0f, c, _vehicle.transform.position.z, layer, sortId, aboveOrd);
        }

        [HideFromIl2Cpp]
        private void ApplyRhinoRamImpact(HumanCharacterController player)
        {
            if (_vehicle == null) return;
            Vector2 center = (Vector2)_vehicle.transform.position + _ramDirWorld2D * 1.2f;
            float now = Time.unscaledTime;
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            float wz = _vehicle.transform.position.z;
            try
            {
                var cols = Physics2D.OverlapCircleAll(center, 2.25f);
                if (cols == null) return;
                for (int i = 0; i < cols.Length; i++)
                {
                    var ch = cols[i] != null ? cols[i].GetComponentInParent<BasicCharacterController>() : null;
                    if (ch == null || !IsHostileTarget(ch, player)) continue;
                    if (_ramHitCooldowns.TryGetValue(ch.Pointer, out float readyAt) && now < readyAt) continue;
                    _ramHitCooldowns[ch.Pointer] = now + 0.45f;
                    var part = PickTitanBodyPart(ch, 1.5f, 0f, 0f);
                    float dmg = GetFinalOutgoingDamage(750f, ch, out bool isCrit);
                    Vector2 ramPush = _ramDirWorld2D * 950f;
                    bool wasDead = ch.deadFlag;
                    bool dealt = false;
                    try
                    {
                        ch.OnDirectedHit(dmg, ch.transform.position, ramPush, part, isCrit ? 2.4f : 2.0f, true, true, true, true, 6);
                        dealt = true;
                        if (!ch.deadFlag) ch.TryEnterKnockdown(BasicCharacterController.KnockdownCause.Impact, 2.0f);
                        TitanMechVfx.EmitGunImpactSparks(ch.transform.position, wz, -_ramDirWorld2D, layer, sortId, baseOrd + 5);
                    }
                    catch { }
                    if (dealt)
                    {
                        bool diedThisTick = !wasDead && ch.deadFlag;
                        DispatchVanillaHitFeedback(player, ch, ch.transform.position, ramPush, dmg, isCrit, diedThisTick, true);
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SpawnSmokeTrailPuff(Vector2 pos, Vector2 vel, Color col, float radius, float lifeSec)
        {
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;
            TitanMechVfx.EmitTrackedDust(pos, wz, vel.sqrMagnitude > 1e-4f ? -vel.normalized : Vector2.right, layer, sortId, baseOrd - 1);
        }

        [HideFromIl2Cpp]
        private void SpawnFadeLineFX(Vector2 start, Vector2 end, float startW, float endW, Color startCol, Color endCol, float duration)
        {
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 18;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;

            var go = new GameObject("TitanFadeFX");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = startW;
            lr.endWidth = endW;
            lr.startColor = startCol;
            lr.endColor = endCol;
            var mat = GetOrCreateLineMaterial();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortId;
            lr.sortingOrder = aboveOrd;
            lr.SetPosition(0, new Vector3(start.x, start.y, wz));
            lr.SetPosition(1, new Vector3(end.x, end.y, wz));

            _activeFadeLines.Add(new TitanFadeLineFX
            {
                Remaining = duration,
                Duration = duration,
                StartCol = startCol,
                EndCol = endCol,
                Go = go,
                Lr = lr,
            });
        }

        [HideFromIl2Cpp]
        private void TickFadeLines(float dt)
        {
            for (int i = _activeFadeLines.Count - 1; i >= 0; i--)
            {
                var fx = _activeFadeLines[i];
                fx.Remaining -= dt;
                if (fx.Remaining <= 0f)
                {
                    if (fx.Go != null) Destroy(fx.Go);
                    _activeFadeLines.RemoveAt(i);
                    continue;
                }
                if (fx.Lr != null)
                {
                    float u = Mathf.Clamp01(fx.Remaining / Mathf.Max(0.01f, fx.Duration));
                    var c0 = fx.StartCol; c0.a *= u;
                    var c1 = fx.EndCol; c1.a *= u;
                    fx.Lr.startColor = c0;
                    fx.Lr.endColor = c1;
                }
            }
        }

        [HideFromIl2Cpp]
        private void ExecuteShockwaveImpact(GameController gc, HumanCharacterController player)
        {
            Vector2 stompPos = GetStompFootWorld2D();

            TriggerStompDistortionShockwave(gc, stompPos);
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 2;
            int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 3;
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;
            TitanMechVfx.SpawnStompCraterAndDust(this.Pointer, stompPos, wz, layer, sortId, belowOrd, aboveOrd);

            try { CameraControl.instance?.SetCameraShake(0.65f); } catch { }
            try { if (gc != null && player != null) gc.PlayerNoise(stompPos, 32f, false, true, _vehicle.ZLevel, player); } catch { }

            PlayClip(TitanAudioSynth.ClipShockwaveStomp, 1.00f, 1.0f);
            TitanNetSync.BroadcastAction(this, "stomp_fx", stompPos.x, stompPos.y);
            ApplyHostileAoEDamage(player, stompPos, 5.2f, ZedTitanMechPlugin.CfgStompDamage.Value, 2.6f);
        }

        [HideFromIl2Cpp]
        private void DoFootTrample(HumanCharacterController player)
        {
            if (_vehicle == null) return;
            float mul = (Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal)) ? 2.0f : 1.0f;
            ApplyHostileAoEDamage(player, GetFootGroundCenterWorld2D(), 1.75f, ZedTitanMechPlugin.CfgTrampleDamage.Value * mul, 1.4f);
        }

        [HideFromIl2Cpp]
        private void ApplyHostileAoEDamage(HumanCharacterController player, Vector2 center, float radius, float maxDamage, float knockdownSec, bool markAcidMelt = false)
        {
            try
            {
                var cols = Physics2D.OverlapCircleAll(center, radius);
                if (cols == null || cols.Length == 0) return;

                var hitSet = new HashSet<IntPtr>();
                for (int i = 0; i < cols.Length; i++)
                {
                    var col = cols[i];
                    if (col == null) continue;
                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch == null || !hitSet.Add(ch.Pointer)) continue;
                    if (!IsHostileTarget(ch, player)) continue;

                    Vector2 cPos = ch.transform.position;
                    float dist = Vector2.Distance(center, cPos);
                    float falloff = Mathf.Lerp(1.0f, 0.48f, Mathf.Clamp01(dist / radius));
                    Vector2 pushDir = (cPos - center);
                    if (pushDir.sqrMagnitude < 1e-4f) pushDir = Vector2.up;
                    pushDir.Normalize();

                    var part = PickTitanBodyPart(ch, dist, 0f, 0f);
                    float dmg = GetFinalOutgoingDamage(maxDamage * falloff, ch, out bool isCrit);
                    if (markAcidMelt) MarkTargetAcidMelted(ch, 6.5f);

                    Vector2 aoePush = pushDir * 640f;
                    bool wasDead = ch.deadFlag;
                    bool dealt = false;
                    try
                    {
                        ch.OnDirectedHit(dmg, cPos, aoePush, part, isCrit ? 1.75f : 1.35f, true, true, true, true, 6);
                        dealt = true;
                        if (!ch.deadFlag && knockdownSec > 0f)
                        {
                            ch.TryEnterKnockdown(BasicCharacterController.KnockdownCause.Impact, knockdownSec);
                        }
                    }
                    catch { }
                    if (dealt)
                    {
                        bool diedThisTick = !wasDead && ch.deadFlag;
                        DispatchVanillaHitFeedback(player, ch, cPos, aoePush, dmg, isCrit, diedThisTick, false);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 范围伤害结算异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal void ExecuteTitanfallLandingImpact(Vector2 dropPos, bool visualOnly = false)
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;

                if (!visualOnly)
                {
                    ApplyHostileAoEDamage(player, dropPos, 6.2f, 1650f, 3.2f);
                    if (TitanNetSync.IsOnline())
                        TitanNetSync.BroadcastAction(this, "titanfall_fx", dropPos.x, dropPos.y, 0f, 0f, 0f);
                }
                TriggerStompDistortionShockwave(gc, dropPos);
                if (gc != null)
                {
                    try { gc.SonarWaveEffect(dropPos, 7.6f, -38f, 6.2f, 0.028f, 0.56f, true); } catch { }
                }

                bool onGroundFloor = _vehicle == null || _vehicle.vehicleData == null || _vehicle.vehicleData.zLevel == 0;
                if (onGroundFloor)
                {
                    try { TerrainGrassController._instance?.PressGrass(dropPos, 4.5f, 1.4f); } catch { }
                    try { SnowTrailController.Stamp(dropPos, 2.6f, 1.0f); } catch { }
                    try { SnowTrailController.Clear(dropPos, 4.2f, 0.85f); } catch { }
                }

                var qMr = GetQuadMeshRenderer();
                int layer = qMr != null ? qMr.gameObject.layer : 0;
                int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
                int belowOrd = (qMr != null ? qMr.sortingOrder : 100) - 2;
                int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 4;
                TitanMechVfx.SpawnTitanfallImpactPlume(this.Pointer, dropPos, _vehicle != null ? _vehicle.transform.position.z : 0f,
                    layer, sortId, belowOrd, aboveOrd, sortId);

                try { CameraControl.instance?.SetCameraShake(0.85f); } catch { }
                PlayClip(TitanAudioSynth.ClipShockwaveStomp, 1.0f, 0.76f);
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 泰坦陨落砸地冲击异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void TriggerStompDistortionShockwave(GameController gc, Vector2 stompPos)
        {
            GameObject w0 = null;
            if (gc != null)
            {
                try { w0 = gc.SonarWaveEffect(stompPos, 5.8f, -32f, 4.5f, 0.022f, 0.44f, true); } catch { }
                try
                {
                    GameObject w1 = gc.SonarWaveEffect(stompPos, 2.05f, -7.5f, 6.0f, 0.018f, 0.36f, false);
                    if (w0 == null) w0 = w1;
                }
                catch { }
            }
            ArmDistortionShield(w0, 0.64f);

            bool onGroundFloor = _vehicle == null || _vehicle.vehicleData == null || _vehicle.vehicleData.zLevel == 0;
            if (onGroundFloor)
            {
                try { TerrainGrassController._instance?.PressGrass(stompPos, 5.0f, 1.45f); } catch { }
                try { SnowTrailController.Stamp(stompPos, 1.8f, 0.85f); } catch { }
                try { SnowTrailController.Clear(stompPos, 3.6f, 0.75f); } catch { }
            }

            try
            {
                EnsureCombatVfxSystems();
                if (_vulcanSmokePs != null && _vulcanMuzzleRigGo != null &&
                    _vulcanSmokePs.gameObject.name == "TitanVulcanSmoke")
                {
                    float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;
                    SyncRendererBelowMech(_vulcanSmokePsRenderer, 1);
                    for (int i = 0; i < 5; i++)
                    {
                        float ang = (i / 5f) * 2f * Mathf.PI + UnityEngine.Random.Range(-0.25f, 0.25f);
                        Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.65f);
                        var ep = new ParticleSystem.EmitParams();
                        ep.applyShapeToPosition = false;
                        ep.position = new Vector3(stompPos.x + dir.x * 0.45f, stompPos.y + dir.y * 0.45f, wz);
                        ep.velocity = new Vector3(dir.x * UnityEngine.Random.Range(1.4f, 2.8f), dir.y * UnityEngine.Random.Range(1.4f, 2.8f), 0f);
                        ep.startSize = UnityEngine.Random.Range(0.45f, 0.75f);
                        ep.startLifetime = UnityEngine.Random.Range(0.32f, 0.52f);
                        ep.startColor = new Color32(225, 220, 212, 72);
                        _vulcanSmokePs.Emit(ep, 1);
                    }
                }
            }
            catch { }

            _stompRippleCenter = stompPos;
            _stompRippleElapsed = 0f;
            _stompRippleStage = 1;
            _stompRippleSeedDeg = UnityEngine.Random.Range(0f, 60f);
        }

        [HideFromIl2Cpp]
        private void TickStompDistortionRipples(float dt, GameController gc)
        {
            if (_stompRippleStage == 0) return;
            _stompRippleElapsed += dt;

            if (_stompRippleStage == 1 && _stompRippleElapsed >= 0.055f)
            {
                _stompRippleStage = 2;
                if (gc != null)
                {
                    EmitStompRippleRing(gc, _stompRippleCenter, 2.05f, 6, 0f, 1.55f, 3.2f, 6.2f, 0.016f, 0.44f);
                }
            }

            if (_stompRippleStage == 2 && _stompRippleElapsed >= 0.125f)
            {
                _stompRippleStage = 0;
                if (gc != null)
                {
                    EmitStompRippleRing(gc, _stompRippleCenter, 3.85f, 8, 22.5f, 1.45f, 2.8f, 5.6f, 0.013f, 0.42f);
                }
            }
        }

        [HideFromIl2Cpp]
        private void EmitStompRippleRing(
            GameController gc,
            Vector2 center,
            float ringRadius,
            int count,
            float phaseOffsetDeg,
            float rippleRadius,
            float minSpeed,
            float maxSpeed,
            float strength,
            float duration)
        {
            GameObject firstWave = null;
            for (int i = 0; i < count; i++)
            {
                float deg = _stompRippleSeedDeg + phaseOffsetDeg + (360f / count) * i + UnityEngine.Random.Range(-8f, 8f);
                float rad = deg * Mathf.Deg2Rad;
                Vector2 p = new Vector2(
                    center.x + Mathf.Cos(rad) * ringRadius,
                    center.y + Mathf.Sin(rad) * ringRadius * 0.68f);
                float spd = -UnityEngine.Random.Range(minSpeed, maxSpeed);
                try
                {
                    GameObject w = gc.SonarWaveEffect(p, rippleRadius, spd, 6.0f, strength, duration, false);
                    if (firstWave == null) firstWave = w;
                }
                catch { }
            }
            if (firstWave != null)
            {
                ArmDistortionShield(firstWave, 0.48f);
            }
        }

        [HideFromIl2Cpp]
        private Texture ResolveManualBlitTexture(GameObject sampleWaveGo)
        {
            if (_cachedManualBlitTex != null) return _cachedManualBlitTex;
            try
            {
                Texture globalTex = Shader.GetGlobalTexture("_ManualBlitTexture");
                if (globalTex != null) { _cachedManualBlitTex = globalTex; return _cachedManualBlitTex; }
            }
            catch { }
            try
            {
                if (sampleWaveGo != null)
                {
                    var swe = sampleWaveGo.GetComponent<SonarWaveEffect>();
                    if (swe != null && swe.material != null && swe.material.HasProperty("_ManualBlitTexture"))
                    {
                        var t = swe.material.GetTexture("_ManualBlitTexture");
                        if (t != null) { _cachedManualBlitTex = t; return _cachedManualBlitTex; }
                    }
                    var ren = sampleWaveGo.GetComponent<Renderer>();
                    if (ren != null && ren.sharedMaterial != null && ren.sharedMaterial.HasProperty("_ManualBlitTexture"))
                    {
                        var t = ren.sharedMaterial.GetTexture("_ManualBlitTexture");
                        if (t != null) { _cachedManualBlitTex = t; return _cachedManualBlitTex; }
                    }
                }
            }
            catch { }
            try
            {
                var pref = GameController.instance?.sonarWaveEffectPrefab;
                if (pref != null)
                {
                    var swe = pref.GetComponent<SonarWaveEffect>();
                    if (swe != null && swe.material != null && swe.material.HasProperty("_ManualBlitTexture"))
                    {
                        var t = swe.material.GetTexture("_ManualBlitTexture");
                        if (t != null) { _cachedManualBlitTex = t; return _cachedManualBlitTex; }
                    }
                    var ren = pref.GetComponent<Renderer>();
                    if (ren != null && ren.sharedMaterial != null && ren.sharedMaterial.HasProperty("_ManualBlitTexture"))
                    {
                        var t = ren.sharedMaterial.GetTexture("_ManualBlitTexture");
                        if (t != null) { _cachedManualBlitTex = t; return _cachedManualBlitTex; }
                    }
                }
            }
            catch { }
            try
            {
                var rt = Resources.Load<RenderTexture>("ManualBlitTexture");
                if (rt != null) { _cachedManualBlitTex = rt; return _cachedManualBlitTex; }
            }
            catch { }
            try
            {
                var allRt = Resources.FindObjectsOfTypeAll<RenderTexture>();
                if (allRt != null)
                {
                    for (int i = 0; i < allRt.Length; i++)
                    {
                        var rt = allRt[i];
                        if (rt != null && string.Equals(rt.name, "ManualBlitTexture", StringComparison.OrdinalIgnoreCase))
                        {
                            _cachedManualBlitTex = rt;
                            return _cachedManualBlitTex;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        [HideFromIl2Cpp]
        private void EnsureDistortionShield(GameObject sampleWaveGo)
        {
            if (_distortionShieldGo != null || _shieldParts.Count == 0) return;

            Texture manualTex = ResolveManualBlitTexture(sampleWaveGo);
            if (manualTex == null) return;

            Shader sh = Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            if (sh == null) return;

            Renderer sampleRen = sampleWaveGo != null
                ? sampleWaveGo.GetComponent<Renderer>()
                : GameController.instance?.sonarWaveEffectPrefab?.GetComponent<Renderer>();

            _distortionShieldMat = new Material(sh)
            {
                name = "ZedTitanDistortionShieldMat",
                hideFlags = HideFlags.HideAndDontSave,
                mainTexture = manualTex,
                renderQueue = 3050,
            };
            if (_distortionShieldMat.HasProperty("_Color")) _distortionShieldMat.color = Color.white;

            int totalVerts = 0;
            int totalTris = 0;
            for (int i = 0; i < _shieldParts.Count; i++)
            {
                totalVerts += _shieldParts[i].LocalVerts.Length;
                totalTris += _shieldParts[i].LocalTris.Length;
            }
            if (totalVerts <= 0 || totalTris <= 0) return;

            var tris = new int[totalTris];
            int vOff = 0;
            int tOff = 0;
            for (int i = 0; i < _shieldParts.Count; i++)
            {
                var part = _shieldParts[i];
                var lt = part.LocalTris;
                for (int j = 0; j < lt.Length; j++)
                {
                    tris[tOff++] = lt[j] + vOff;
                }
                vOff += part.LocalVerts.Length;
            }

            _shieldTotalVerts = totalVerts;
            _shieldVertBuffer = new Il2CppStructArray<Vector3>(_shieldTotalVerts);
            _shieldUvBuffer = new Il2CppStructArray<Vector2>(_shieldTotalVerts);

            _distortionShieldMesh = new Mesh();
            _distortionShieldMesh.name = "ZedTitanDistortionShieldMesh";
            _distortionShieldMesh.hideFlags = HideFlags.HideAndDontSave;
            _distortionShieldMesh.MarkDynamic();
            _distortionShieldMesh.SetVertices(_shieldVertBuffer);
            _distortionShieldMesh.SetUVs(0, _shieldUvBuffer);
            _distortionShieldMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);

            _distortionShieldGo = new GameObject("ZedTitanDistortionShield");
            _distortionShieldGo.hideFlags = HideFlags.HideAndDontSave;
            _distortionShieldGo.layer = sampleWaveGo != null ? sampleWaveGo.layer : 1;
            _distortionShieldGo.transform.position = new Vector3(0f, 0f, -0.05f);
            _distortionShieldGo.transform.rotation = Quaternion.identity;
            _distortionShieldGo.transform.localScale = Vector3.one;

            _distortionShieldMf = _distortionShieldGo.AddComponent<MeshFilter>();
            _distortionShieldMf.sharedMesh = _distortionShieldMesh;

            _distortionShieldMr = _distortionShieldGo.AddComponent<MeshRenderer>();
            _distortionShieldMr.sharedMaterial = _distortionShieldMat;
            _distortionShieldMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _distortionShieldMr.receiveShadows = false;
            if (sampleRen != null)
            {
                _distortionShieldMr.sortingLayerID = sampleRen.sortingLayerID;
                _distortionShieldMr.sortingOrder = sampleRen.sortingOrder + 500;
            }
            else
            {
                _distortionShieldMr.sortingOrder = 500;
            }
            _distortionShieldGo.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void ArmDistortionShield(GameObject sampleWaveGo, float durationSec)
        {
            EnsureDistortionShield(sampleWaveGo);
            if (_distortionShieldGo != null)
            {
                _distortionShieldTimer = Mathf.Max(_distortionShieldTimer, durationSec);
            }
        }

        [HideFromIl2Cpp]
        private void UpdateDistortionShield(float dt)
        {
            if (_distortionShieldTimer <= 0f)
            {
                if (_distortionShieldGo != null && _distortionShieldGo.activeSelf)
                    _distortionShieldGo.SetActive(false);
                return;
            }

            _distortionShieldTimer = Mathf.Max(0f, _distortionShieldTimer - dt);
            if (_distortionShieldGo == null || _distortionShieldMesh == null || _distortionShieldMat == null ||
                _vehicle == null || _vehicle.vehicleCamera == null || _vehicle.vehicleQuadObj == null ||
                _shieldVertBuffer == null || _shieldTotalVerts <= 0)
            {
                return;
            }

            try
            {
                Texture liveTex = Shader.GetGlobalTexture("_ManualBlitTexture");
                if (liveTex != null && _distortionShieldMat.mainTexture != liveTex)
                    _distortionShieldMat.mainTexture = liveTex;
            }
            catch { }

            var camTf = _vehicle.vehicleCamera.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;

            Vector2 qR = new Vector2(quadTf.right.x, quadTf.right.y);
            Vector2 qU = new Vector2(quadTf.up.x, quadTf.up.y);
            if (qR.sqrMagnitude < 1e-6f) qR = Vector2.right; else qR.Normalize();
            if (qU.sqrMagnitude < 1e-6f) qU = Vector2.up; else qU.Normalize();

            float sx = quadTf.localScale.x < 0f ? -Mathf.Abs(_targetQuadScale.x) : Mathf.Abs(_targetQuadScale.x);
            float sy = quadTf.localScale.y < 0f ? -Mathf.Abs(_targetQuadScale.y) : Mathf.Abs(_targetQuadScale.y);
            if (sx < 0.01f && sx > -0.01f) sx = quadTf.localScale.x;
            if (sy < 0.01f && sy > -0.01f) sy = quadTf.localScale.y;

            float span = Mathf.Max(1.0f, 2f * _targetOrtho);
            float mulX = sx / span;
            float mulY = sy / span;
            Vector2 qPos = quadTf.position;
            Vector3 camOrigin = _vehicle.transform.TransformPoint(_targetCamLocalPos);
            Vector3 cR = camTf.right;
            Vector3 cU = camTf.up;

            Vector3 gradX = cR * (qR.x * mulX) + cU * (qU.x * mulY);
            Vector3 gradY = cR * (qR.y * mulX) + cU * (qU.y * mulY);

            int outIdx = 0;
            for (int p = 0; p < _shieldParts.Count; p++)
            {
                var part = _shieldParts[p];
                var lv = part.LocalVerts;
                if (part.Node == null)
                {
                    for (int k = 0; k < lv.Length; k++) _shieldVertBuffer[outIdx++] = Vector3.zero;
                    continue;
                }
                Matrix4x4 l2w = part.Node.localToWorldMatrix;
                for (int k = 0; k < lv.Length; k++)
                {
                    Vector3 v = lv[k];
                    float w3x = l2w.m00 * v.x + l2w.m01 * v.y + l2w.m02 * v.z + l2w.m03 - camOrigin.x;
                    float w3y = l2w.m10 * v.x + l2w.m11 * v.y + l2w.m12 * v.z + l2w.m13 - camOrigin.y;
                    float w3z = l2w.m20 * v.x + l2w.m21 * v.y + l2w.m22 * v.z + l2w.m23 - camOrigin.z;
                    float wx = qPos.x + w3x * gradX.x + w3y * gradX.y + w3z * gradX.z;
                    float wy = qPos.y + w3x * gradY.x + w3y * gradY.y + w3z * gradY.z;
                    _shieldVertBuffer[outIdx++] = new Vector3(wx, wy, 0f);
                }
            }

            _distortionShieldMesh.SetVertices(_shieldVertBuffer);
            _distortionShieldMesh.RecalculateBounds();
            if (!_distortionShieldGo.activeSelf) _distortionShieldGo.SetActive(true);
            SyncDistortionShieldScreenUVs();
        }

        [HideFromIl2Cpp]
        internal void SyncDistortionShieldScreenUVs()
        {
            if (_distortionShieldTimer <= 0f || _distortionShieldGo == null || !_distortionShieldGo.activeSelf ||
                _distortionShieldMesh == null || _shieldVertBuffer == null || _shieldUvBuffer == null || _shieldTotalVerts <= 0)
                return;

            Camera mainCam = null;
            try { mainCam = CameraControl.mainCam; } catch { }
            if (mainCam == null) mainCam = Camera.main;
            if (mainCam == null) return;

            Matrix4x4 vp = mainCam.projectionMatrix * mainCam.worldToCameraMatrix;
            for (int i = 0; i < _shieldTotalVerts; i++)
            {
                Vector3 p = _shieldVertBuffer[i];
                float clipX = vp.m00 * p.x + vp.m01 * p.y + vp.m03;
                float clipY = vp.m10 * p.x + vp.m11 * p.y + vp.m13;
                float clipW = vp.m30 * p.x + vp.m31 * p.y + vp.m33;
                float invW = Mathf.Abs(clipW) > 1e-5f ? (1f / clipW) : 1f;
                float u = (clipX * invW) * 0.5f + 0.5f;
                float v = (clipY * invW) * 0.5f + 0.5f;
                _shieldUvBuffer[i] = new Vector2(u, v);
            }
            _distortionShieldMesh.SetUVs(0, _shieldUvBuffer);
        }

        [HideFromIl2Cpp]
        internal static void SyncAllActiveDistortionShields()
        {
            if (ActiveByVehiclePtr.Count == 0) return;
            foreach (var kv in ActiveByVehiclePtr)
            {
                var att = kv.Value;
                if (att != null && att._distortionShieldTimer > 0f)
                {
                    att.SyncDistortionShieldScreenUVs();
                }
            }
        }

        public void LateUpdate()
        {
            if (!_bound || _vehicle == null) return;
            if (_audioRigGo != null)
            {
                _audioRigGo.transform.position = _vehicle.transform.position;
            }
            bool needsActiveVisual = _vehicle.isInScreen ||
                                     _vehicle.driverCharacterController != null ||
                                     !_hasRenderedInitialFrame ||
                                     _distortionShieldTimer > 0f ||
                                     _isFiringUiTimer > 0f ||
                                     _muzzleLightTimer > 0f;
            if (!needsActiveVisual)
            {
                var sleepCam = _vehicle.vehicleCamera;
                if (sleepCam != null && sleepCam.enabled) sleepCam.enabled = false;
                if (_vehicle.vehicleCameraRenderFrames > 0) _vehicle.vehicleCameraRenderFrames = 0;
                if (!_offscreenSleeping)
                {
                    UpdateDistortionShield(0f);
                    SyncHeadlightTransforms();
                }
                _offscreenSleeping = true;
                return;
            }
            if (_offscreenSleeping)
            {
                _offscreenSleeping = false;
                _forceRenderDirty = true;
            }
            _hasRenderedInitialFrame = true;
            EnforceRendererState();
            ApplyPoseAndMarkDirty();
            UpdateDistortionShield(Time.timeScale > 0.001f ? Time.deltaTime : 0f);
            SyncHeadlightTransforms();
            if (_vulcanMuzzleRigGo != null && (_isFiringUiTimer > 0f || _muzzleLightTimer > 0f))
            {
                float wz = _vehicle.transform.position.z;
                Vector2 muz = GetVulcanMuzzleWorld2D();
                _vulcanMuzzleRigGo.transform.position = new Vector3(muz.x, muz.y, wz);
            }
        }

        [HideFromIl2Cpp]
        internal void ApplyPoseAndMarkDirty()
        {
            if (_mechRoot == null || _vehicle.vehicleCamera == null || _vehicle.vehicleQuadObj == null) return;

            _mechRoot.localPosition = Vector3.zero;
            _mechRoot.localRotation = Quaternion.identity;
            _mechRoot.localScale = _mechValidScale;

            var camTf = _vehicle.vehicleCamera.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;

            Vector3 legFwd3D = WorldDir2DToMechGround3D(_legDirWorld2D, camTf, quadTf, _mechRoot);
            Quaternion rLeg = Quaternion.LookRotation(legFwd3D, Vector3.up);

            // Walk / stomp articulated inverse-kinematics pose (exact mirror of v2.2 renderer)
            float lLift = 0f, rLift = 0f;
            float lThighP = 0f, rThighP = 0f;
            float lShinP = 0f, rShinP = 0f;
            float lFootP = 0f, rFootP = 0f;
            float lStride = 0f, rStride = 0f;
            float bodyBob = 0f;

            if (_stompPhase > 0.001f)
            {
                if (_stompPhase < 0.55f)
                {
                    float k = Mathf.Sin((_stompPhase / 0.55f) * Mathf.PI * 0.5f);
                    rLift = 0.78f * k;
                    rThighP = 34f * k;
                    rShinP = -48f * k;
                    rFootP = 14f * k;
                    bodyBob = 0.08f * k;
                }
                else if (_stompPhase < 0.78f)
                {
                    float k = 1f - (_stompPhase - 0.55f) / 0.23f;
                    rLift = 0.78f * k * k;
                    rThighP = 34f * k;
                    rShinP = -48f * k;
                    rFootP = 14f * k;
                    bodyBob = -0.13f * (1f - k);
                }
                else
                {
                    float k = 1f - (_stompPhase - 0.78f) / 0.22f;
                    bodyBob = -0.13f * k;
                }
            }
            else if (_gaitAmp > 0.005f)
            {
                bool isTracked = Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal);
                float a = _gaitAmp;
                if (isTracked)
                {
                    // Smooth armored crawler glide: zero lifting/stepping legs, only subtle drive pitch & crawler micro-vibration
                    lLift = 0f;
                    rLift = 0f;
                    lStride = 0f;
                    rStride = 0f;
                    lFootP = 0f;
                    rFootP = 0f;

                    float tilt = _ramChargeTimer > 0f ? 7.5f : (_trackThrottleSign > 0 ? 3.5f : (_trackThrottleSign < 0 ? -2.8f : 0f));
                    lThighP = tilt * a;
                    rThighP = tilt * a;
                    lShinP = -tilt * a;
                    rShinP = -tilt * a;
                    bodyBob = (_trackThrottleSign != 0 || _ramChargeTimer > 0f)
                        ? Mathf.Abs(Mathf.Sin(Time.time * 28f)) * 0.011f * a
                        : 0f;
                }
                else
                {
                    float wSin = Mathf.Sin(_walkPhase * 2f * Mathf.PI);
                    float wCos = Mathf.Cos(_walkPhase * 2f * Mathf.PI);
                    lLift = Mathf.Max(0f, wSin) * 0.34f * a;
                    rLift = Mathf.Max(0f, -wSin) * 0.34f * a;
                    lThighP = 22f * wCos * a;
                    rThighP = -22f * wCos * a;
                    lShinP = (-28f * Mathf.Max(0f, wSin) - 8f * Mathf.Max(0f, -wCos)) * a;
                    rShinP = (-28f * Mathf.Max(0f, -wSin) - 8f * Mathf.Max(0f, wCos)) * a;
                    lFootP = -lThighP - lShinP;
                    rFootP = -rThighP - rShinP;
                    lStride = -0.34f * wCos * a;
                    rStride = 0.34f * wCos * a;
                    bodyBob = (0.07f * Mathf.Abs(wCos) - 0.04f) * a;
                }
            }

            if (_jetLeapTimer > 0f)
            {
                float lt = 1f - Mathf.Clamp01(_jetLeapTimer / 0.55f);
                bodyBob += Mathf.Sin(lt * Mathf.PI) * 0.65f;
            }

            _pelvisNode.localPosition = new Vector3(0f, bodyBob, 0f);
            _pelvisNode.localRotation = rLeg;

            PoseLeg(_legL, rLeg, TitanBlueprintLoader.HipLeftLocal.x, lThighP, lShinP, lFootP, lLift, lStride, bodyBob);
            PoseLeg(_legR, rLeg, TitanBlueprintLoader.HipRightLocal.x, rThighP, rShinP, rFootP, rLift, rStride, bodyBob);

            _torsoNode.localPosition = new Vector3(0f, TitanBlueprintLoader.WaistPivotLocal.y + bodyBob, 0f);
            SyncTorsoPoseImmediate();

            if (_vehicle.isInScreen || (_vehicle.driverCharacterController != null))
            {
                float now = Time.unscaledTime;
                bool activeAction = _isFiringUiTimer > 0f || IsChainsawSawing || RailgunCharging || _ramChargeTimer > 0f ||
                                    _jetLeapTimer > 0f || _empShieldTimer > 0f || _stompPhase > 0.001f || _recoilOffset > 0.002f;
                bool poseChanged = _forceRenderDirty || activeAction ||
                                   Mathf.Abs(_legYawDeg - _lastRenderLegYaw) > 0.05f ||
                                   (_torsoDirWorld2D - _lastRenderTorsoDir).sqrMagnitude > 0.00001f ||
                                   Mathf.Abs(_walkPhase - _lastRenderWalkPhase) > 0.002f ||
                                   Mathf.Abs(_gaitAmp - _lastRenderGaitAmp) > 0.002f ||
                                   Mathf.Abs(_stompPhase - _lastRenderStompPhase) > 0.002f ||
                                   Mathf.Abs(_recoilOffset - _lastRenderRecoil) > 0.002f ||
                                   Mathf.Abs(_mgSpinDeg - _lastRenderMgSpin) > 0.1f;

                if (poseChanged || (_vehicle.driverCharacterController != null && (now - _lastRenderDirtyTime) >= 0.35f))
                {
                    _forceRenderDirty = false;
                    _lastRenderDirtyTime = now;
                    _lastRenderLegYaw = _legYawDeg;
                    _lastRenderTorsoDir = _torsoDirWorld2D;
                    _lastRenderWalkPhase = _walkPhase;
                    _lastRenderGaitAmp = _gaitAmp;
                    _lastRenderStompPhase = _stompPhase;
                    _lastRenderRecoil = _recoilOffset;
                    _lastRenderMgSpin = _mgSpinDeg;
                    _vehicle.MarkVehicleVisualDirty(4);
                }
            }
        }

        [HideFromIl2Cpp]
        private void SyncTorsoPoseImmediate()
        {
            if (_mechRoot == null || _torsoNode == null || _vehicle == null ||
                _vehicle.vehicleCamera == null || _vehicle.vehicleQuadObj == null)
                return;

            var camTf = _vehicle.vehicleCamera.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;
            Vector3 torsoFwd3D = WorldDir2DToMechGround3D(_torsoDirWorld2D, camTf, quadTf, _mechRoot);
            Quaternion rTorso = Quaternion.LookRotation(torsoFwd3D, Vector3.up);
            float pitchKick = _recoilOffset > 0.02f ? -2.0f : (IsChainsawSawing ? -3.2f : 0f);
            float sawJitterRot = IsChainsawSawing ? Mathf.Sin(Time.time * 108f) * 2.4f : 0f;
            float sawSurgeZ = IsChainsawSawing ? Mathf.Sin(Time.time * 54f) * 0.045f : 0f;
            float sawBuzzX = IsChainsawSawing ? Mathf.Sin(Time.time * 98f) * 0.025f : 0f;

            _torsoNode.localRotation = rTorso * Quaternion.Euler(pitchKick, sawJitterRot * 0.45f, 0f);

            if (_rightMgBodyNode != null)
            {
                _rightMgBodyNode.localPosition = IsChainsawSawing
                    ? new Vector3(sawBuzzX, 0f, 0.14f + sawSurgeZ)
                    : new Vector3(0f, 0f, -_recoilOffset);
                _rightMgBodyNode.localRotation = IsChainsawSawing
                    ? Quaternion.Euler(-6f, 0f, sawJitterRot)
                    : Quaternion.identity;
            }
            if (_rightMgBarrelsPivot != null)
            {
                _rightMgBarrelsPivot.localPosition = TitanBlueprintLoader.MgBarrelPivotLocal +
                    (IsChainsawSawing ? new Vector3(sawBuzzX, 0f, 0.14f + sawSurgeZ) : new Vector3(0f, 0f, -_recoilOffset));
                _rightMgBarrelsPivot.localRotation = Quaternion.Euler(0f, 0f, _mgSpinDeg);
            }
        }

        [HideFromIl2Cpp]
        private Vector2 GetChestCenterWorld2D()
        {
            Vector2 vehPos = _vehicle != null ? (Vector2)_vehicle.transform.position : Vector2.zero;
            Vector2 fb = vehPos + new Vector2(0f, 1.85f);
            if (_torsoNode != null)
            {
                return ProjectMechWorld3DToMap2D(
                    _torsoNode.TransformPoint(new Vector3(0f, TitanBlueprintLoader.MgBarrelPivotLocal.y, 0f)),
                    fb);
            }
            return fb;
        }

        [HideFromIl2Cpp]
        private Vector2 GetPrimaryGunPivotWorld2D()
        {
            Vector2 chestFb = GetChestCenterWorld2D();
            if (_rightMgBarrelsPivot != null)
            {
                return ProjectMechWorld3DToMap2D(_rightMgBarrelsPivot.position, chestFb);
            }
            return chestFb;
        }

        [HideFromIl2Cpp]
        private Vector2 ResolvePrimaryFireDir(Vector2 muzzle)
        {
            Vector2 gunPivot = GetPrimaryGunPivotWorld2D();
            Vector2 barrelVec = muzzle - gunPivot;
            Vector2 barrelDir = barrelVec.sqrMagnitude > 0.04f ? barrelVec.normalized : _torsoDirWorld2D;
            if (barrelDir.sqrMagnitude < 1e-4f) barrelDir = Vector2.up;
            else barrelDir.Normalize();

            if (TryGetMouseWorld2D(out Vector2 mPos))
            {
                Vector2 toMouseVec = mPos - muzzle;
                if (toMouseVec.sqrMagnitude > 0.36f)
                {
                    Vector2 toMouse = toMouseVec.normalized;
                    if (Vector2.Angle(barrelDir, toMouse) <= 16f)
                        return toMouse;
                    return RotateToward2D(barrelDir, toMouse, 12f);
                }
            }
            return barrelDir;
        }

        [HideFromIl2Cpp]
        private Vector2 GetVulcanMuzzleWorld2D()
        {
            SyncTorsoPoseImmediate();
            Vector2 fb = _vehicle != null ? (Vector2)_vehicle.transform.position + _torsoDirWorld2D * 1.6f : _torsoDirWorld2D * 1.6f;
            if (_rightMgBarrelsPivot != null)
            {
                return ProjectMechWorld3DToMap2D(_rightMgBarrelsPivot.TransformPoint(new Vector3(0f, 0f, 1.38f)), fb);
            }
            if (_torsoNode != null)
            {
                return ProjectMechWorld3DToMap2D(_torsoNode.TransformPoint(TitanBlueprintLoader.VulcanMuzzleInTorsoLocal), fb);
            }
            return fb;
        }

        [HideFromIl2Cpp]
        private static void PoseLeg(
            LegRig leg,
            Quaternion rLegYaw,
            float hipX,
            float thighP,
            float shinP,
            float footP,
            float liftY,
            float strideZ,
            float bodyBob)
        {
            Vector3 hipLocal = new Vector3(0f, bodyBob, 0f) + (rLegYaw * new Vector3(hipX, TitanBlueprintLoader.HipLeftLocal.y, -strideZ * 0.25f));

            Quaternion rThigh = rLegYaw * Quaternion.Euler(-thighP, 0f, 0f);
            Vector3 kneePos = hipLocal + (rThigh * TitanBlueprintLoader.ThighToKneeLocal);

            Quaternion rShin = rLegYaw * Quaternion.Euler(-(thighP + shinP), 0f, 0f);
            Vector3 anklePos = kneePos + (rShin * TitanBlueprintLoader.ShinToAnkleLocal);

            float dz = (0.38f + liftY) - anklePos.y;
            if (dz > -0.15f)
            {
                hipLocal.y += dz;
            }

            leg.Thigh.localPosition = hipLocal;
            leg.Thigh.localRotation = rThigh;

            leg.Shin.localPosition = TitanBlueprintLoader.ThighToKneeLocal;
            leg.Shin.localRotation = Quaternion.Euler(-shinP, 0f, 0f);

            leg.Foot.localPosition = TitanBlueprintLoader.ShinToAnkleLocal;
            leg.Foot.localRotation = Quaternion.Euler(-footP, 0f, 0f);
        }

        [HideFromIl2Cpp]
        internal void SyncHeadlightTransforms()
        {
            SuppressHostVehicleHeadlights();
            bool on = IsHeadlightsOn();
            if (!on)
            {
                if (_spotGoL != null && _spotGoL.activeSelf) _spotGoL.SetActive(false);
                if (_spotGoR != null && _spotGoR.activeSelf) _spotGoR.SetActive(false);
                return;
            }

            EnsureCustomSpotlights();
            if (_vehicle == null) return;

            float angleDeg = Mathf.Atan2(_torsoDirWorld2D.y, _torsoDirWorld2D.x) * Mathf.Rad2Deg - 90f;
            Quaternion lightRot = Quaternion.Euler(0f, 0f, angleDeg);
            float wz = _vehicle.transform.position.z;
            float dayScale = GetVanillaLightDayScale();
            float curInt = _headlightBaseIntensity * dayScale;

            GetActiveTorsoChestLampLocalSpec(out Vector3 lampL, out Vector3 lampR, out _, out _, out _);
            Vector3 spotLocalL = new Vector3(lampL.x * 0.72f, lampL.y, lampL.z - 0.18f);
            Vector3 spotLocalR = new Vector3(lampR.x * 0.72f, lampR.y, lampR.z - 0.18f);
            SyncSingleChestSpotlight(ref _spotGoL, ref _spotL, spotLocalL, lightRot, wz, curInt);
            SyncSingleChestSpotlight(ref _spotGoR, ref _spotR, spotLocalR, lightRot, wz, curInt);
        }

        [HideFromIl2Cpp]
        private void SyncSingleChestSpotlight(
            ref GameObject spotGo,
            ref Light2D spotL,
            Vector3 localOffsetInTorso,
            Quaternion lightRot,
            float wz,
            float curInt)
        {
            if (spotGo == null) return;
            if (!TitanMechVfx.HasValidSortingLayers(spotL))
            {
                spotGo.SetActive(false);
                Destroy(spotGo);
                spotGo = null;
                spotL = null;
                return;
            }

            bool wasInactive = !spotGo.activeSelf;
            Vector2 p = GetTorsoLocalPointWorld2D(localOffsetInTorso, Vector2.zero);
            spotGo.transform.position = new Vector3(p.x, p.y, wz);
            spotGo.transform.rotation = lightRot;
            spotL.intensity = curInt;

            if (wasInactive)
            {
                spotL.enabled = true;
                TitanMechVfx.RebuildLight2DGeometry(spotL);
                spotGo.SetActive(true);
            }
        }

        [HideFromIl2Cpp]
        private Vector2 GetTorsoLocalPointWorld2D(Vector3 localInTorso, Vector2 fallbackOffset)
        {
            Vector2 fb = _vehicle != null ? (Vector2)_vehicle.transform.position + fallbackOffset : fallbackOffset;
            if (_torsoNode == null) return fb;
            return ProjectMechWorld3DToMap2D(_torsoNode.TransformPoint(localInTorso), fb);
        }

        [HideFromIl2Cpp]
        private Vector2 ProjectMechWorld3DToMap2D(Vector3 w3, Vector2 fallback)
        {
            try
            {
                if (_vehicle == null) return fallback;
                var cam = _vehicle.vehicleCamera;
                var quad = _vehicle.vehicleQuadObj;
                if (cam != null && quad != null)
                {
                    var camTf = cam.transform;
                    var quadTf = quad.transform;
                    Vector3 camOrigin = camTf.position;
                    Vector3 rel = w3 - camOrigin;
                    float span = Mathf.Max(1.0f, 2f * _targetOrtho);
                    float nx = Vector3.Dot(rel, camTf.right) / span;
                    float ny = Vector3.Dot(rel, camTf.up) / span;

                    Vector2 qR = new Vector2(quadTf.right.x, quadTf.right.y);
                    Vector2 qU = new Vector2(quadTf.up.x, quadTf.up.y);
                    if (qR.sqrMagnitude < 1e-6f) qR = Vector2.right; else qR.Normalize();
                    if (qU.sqrMagnitude < 1e-6f) qU = Vector2.up; else qU.Normalize();

                    float sx = quadTf.localScale.x < 0f ? -Mathf.Abs(_targetQuadScale.x) : Mathf.Abs(_targetQuadScale.x);
                    float sy = quadTf.localScale.y < 0f ? -Mathf.Abs(_targetQuadScale.y) : Mathf.Abs(_targetQuadScale.y);
                    if (sx < 0.01f && sx > -0.01f) sx = quadTf.localScale.x;
                    if (sy < 0.01f && sy > -0.01f) sy = quadTf.localScale.y;

                    return (Vector2)quadTf.position + qR * (nx * sx) + qU * (ny * sy);
                }
            }
            catch { }
            return fallback;
        }

        [HideFromIl2Cpp]
        private Vector2 GetFootGroundCenterWorld2D()
        {
            Vector2 fb = _vehicle != null ? (Vector2)_vehicle.transform.position + new Vector2(0f, -1.1f) : Vector2.zero;
            if (_mechRoot == null) return fb;
            return ProjectMechWorld3DToMap2D(_mechRoot.TransformPoint(Vector3.zero), fb);
        }

        [HideFromIl2Cpp]
        private Vector2 GetStompFootWorld2D()
        {
            Vector2 fb = GetFootGroundCenterWorld2D() + _legDirWorld2D * 0.25f;
            if (_mechRoot == null) return fb;
            Quaternion pelvisRot = _pelvisNode != null ? _pelvisNode.localRotation : Quaternion.identity;
            Vector3 footFrontLocal = pelvisRot * new Vector3(0f, 0f, 0.24f);
            return ProjectMechWorld3DToMap2D(_mechRoot.TransformPoint(footFrontLocal), fb);
        }

        [HideFromIl2Cpp]
        private void SyncRendererBelowMech(Renderer r, int deltaOrder)
        {
            if (r == null) return;
            var qMr = GetQuadMeshRenderer();
            if (qMr != null)
            {
                if (r.sortingLayerID != qMr.sortingLayerID) r.sortingLayerID = qMr.sortingLayerID;
                r.sortingOrder = qMr.sortingOrder - deltaOrder;
                r.gameObject.layer = qMr.gameObject.layer;
            }
        }

        [HideFromIl2Cpp]
        private void SyncRendererAboveMech(Renderer r, int deltaOrder)
        {
            if (r == null) return;
            var qMr = GetQuadMeshRenderer();
            if (qMr != null)
            {
                if (r.sortingLayerID != qMr.sortingLayerID) r.sortingLayerID = qMr.sortingLayerID;
                r.sortingOrder = qMr.sortingOrder + deltaOrder;
                r.gameObject.layer = qMr.gameObject.layer;
            }
        }

        [HideFromIl2Cpp]
        private void EnsureFallbackPuffMaterial()
        {
            if (_fallbackPuffTex == null)
            {
                const int sz = 16;
                _fallbackPuffTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                _fallbackPuffTex.filterMode = FilterMode.Point;
                _fallbackPuffTex.wrapMode = TextureWrapMode.Clamp;
                _fallbackPuffTex.hideFlags = HideFlags.HideAndDontSave;
                var cols = new Color[sz * sz];
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1f - d);
                        a = a * a;
                        cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                _fallbackPuffTex.SetPixels((Il2CppStructArray<Color>)cols);
                _fallbackPuffTex.Apply(false, false);
            }
            if (_fallbackPuffMat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _fallbackPuffMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                    _fallbackPuffMat.mainTexture = _fallbackPuffTex;
                }
            }
        }

        [HideFromIl2Cpp]
        private static BasicRangedWeapon TryFindVanillaRifleTemplate()
        {
            BasicRangedWeapon fallback = null;
            try
            {
                var dic = GameController.instance?.characterAttachmentPrefabDic;
                if (dic != null)
                {
                    var parts = (CharacterAttachmentBodyPart[])Enum.GetValues(typeof(CharacterAttachmentBodyPart));
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (!dic.TryGetValue(parts[i], out var list) || list == null) continue;
                        for (int j = 0; j < list.Count; j++)
                        {
                            var go = list[j];
                            if (go == null) continue;
                            var w = go.GetComponentInChildren<BasicRangedWeapon>(true);
                            if (w == null || w.gunPoint == null || w.fireFlameParticle == null ||
                                w.smokeParticle == null || w.gunLight_ground == null || w.isContinuousBeamWeapon)
                                continue;
                            if (w.gunPoint.localPosition.x >= 0.30f) return w;
                            fallback ??= w;
                        }
                    }
                }
            }
            catch { }

            if (fallback != null) return fallback;
            try
            {
                var all = Resources.FindObjectsOfTypeAll<BasicRangedWeapon>();
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        var w = all[i];
                        if (w == null || w.gunPoint == null || w.fireFlameParticle == null ||
                            w.smokeParticle == null || w.gunLight_ground == null || w.isContinuousBeamWeapon)
                            continue;
                        if (w.gunPoint.localPosition.x >= 0.30f) return w;
                        fallback ??= w;
                    }
                }
            }
            catch { }
            return fallback;
        }

        [HideFromIl2Cpp]
        private static void StripClonedNonVisualScripts(GameObject root, bool keepLight2D)
        {
            if (root == null) return;
            var comps = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                var c = comps[i];
                if (c == null) continue;
                if (c.TryCast<Transform>() != null) continue;
                if (c.TryCast<ParticleSystem>() != null) continue;
                if (c.TryCast<ParticleSystemRenderer>() != null) continue;
                if (c.TryCast<SpriteRenderer>() != null) continue;
                if (keepLight2D && c.TryCast<Light2D>() != null) continue;
                Destroy(c);
            }
        }

        [HideFromIl2Cpp]
        private static void ConfigureVanillaParticleNode(
            GameObject nodeGo,
            List<ParticleSystem> sysList,
            List<ParticleSystemRenderer> renList)
        {
            if (nodeGo == null) return;
            var systems = nodeGo.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                bool isSpark = ps.gameObject.name.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0;
                main.simulationSpace = (isSpark || main.simulationSpace != ParticleSystemSimulationSpace.Local)
                    ? ParticleSystemSimulationSpace.World
                    : ParticleSystemSimulationSpace.Local;
                main.loop = false;
                main.playOnAwake = false;
                main.maxParticles = Math.Max(main.maxParticles, 256);
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                if (psr != null) psr.enabled = true;
                sysList.Add(ps);
                renList.Add(psr);
            }
        }

        [HideFromIl2Cpp]
        private static void FilterExcludeSortingLayer(Light2D l2d, int excludeLayerId)
        {
            if (l2d == null) return;
            try
            {
                l2d.m_ApplyToSortingLayers = TitanMechVfx.BuildSafeSortingLayers(l2d.m_ApplyToSortingLayers, excludeLayerId);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private (ParticleSystem, ParticleSystemRenderer) CreateWorldParticleEmitter(
            string goName, ParticleSystem templateSrc, Transform parent, bool fadeExpandSmoke)
        {
            GameObject go;
            if (templateSrc != null)
            {
                go = Instantiate(templateSrc.gameObject);
                go.name = goName;
            }
            else
            {
                go = new GameObject(goName);
                go.AddComponent<ParticleSystem>();
            }
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = Math.Max(main.maxParticles, 256);

            var em = ps.emission;
            em.enabled = false;

            if (templateSrc == null)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new GradientColorKey[]
                    {
                        new GradientColorKey(Color.white, 0f),
                        new GradientColorKey(Color.white, 1f)
                    },
                    new GradientAlphaKey[]
                    {
                        new GradientAlphaKey(1f, 0f),
                        new GradientAlphaKey(0.65f, 0.35f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(grad);

                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                var curve = fadeExpandSmoke
                    ? AnimationCurve.Linear(0f, 0.75f, 1f, 1.55f)
                    : AnimationCurve.Linear(0f, 1.0f, 1f, 0.25f);
                sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
            }

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.enabled = true;
                if (psr.sharedMaterial == null && _fallbackPuffMat != null)
                {
                    psr.sharedMaterial = _fallbackPuffMat;
                }
            }
            return (ps, psr);
        }

        [HideFromIl2Cpp]
        private void EnsureCombatVfxSystems()
        {
            if (_vulcanFxRootGo != null) return;
            EnsureFallbackPuffMaterial();

            _vulcanFlameSystems.Clear();
            _vulcanFlameRenderers.Clear();
            _vulcanImpactSystems.Clear();
            _vulcanImpactRenderers.Clear();

            _vulcanFxRootGo = new GameObject("ZedTitanCombatVfxRoot");
            _vulcanFxRootGo.hideFlags = HideFlags.HideAndDontSave;

            _vulcanMuzzleRigGo = new GameObject("ZedTitanVulcanMuzzleRig");
            _vulcanMuzzleRigGo.hideFlags = HideFlags.HideAndDontSave;
            _vulcanMuzzleRigGo.transform.SetParent(_vulcanFxRootGo.transform, false);
            _vulcanMuzzleRigGo.transform.localPosition = Vector3.zero;
            _vulcanMuzzleRigGo.transform.localRotation = Quaternion.identity;

            var qMr = GetQuadMeshRenderer();
            int quadLayerId = qMr != null ? qMr.sortingLayerID : 195132465;

            var w = TryFindVanillaRifleTemplate();
            if (w != null)
            {
                try
                {
                    if (w.fireFlameParticle != null)
                    {
                        var flameGo = Instantiate(w.fireFlameParticle.gameObject);
                        flameGo.name = "TitanVulcanFlame";
                        flameGo.hideFlags = HideFlags.HideAndDontSave;
                        flameGo.transform.SetParent(_vulcanMuzzleRigGo.transform, false);
                        flameGo.transform.localPosition = Vector3.zero;
                        flameGo.transform.localRotation = w.fireFlameParticle.transform.localRotation;
                        flameGo.transform.localScale = w.fireFlameParticle.transform.localScale * 1.30f;
                        StripClonedNonVisualScripts(flameGo, false);
                        flameGo.SetActive(true);
                        ConfigureVanillaParticleNode(flameGo, _vulcanFlameSystems, _vulcanFlameRenderers);
                    }
                    if (w.fireSparkParticle != null &&
                        (w.fireFlameParticle == null || !w.fireSparkParticle.transform.IsChildOf(w.fireFlameParticle.transform)))
                    {
                        var sparkGo = Instantiate(w.fireSparkParticle.gameObject);
                        sparkGo.name = "TitanVulcanSpark";
                        sparkGo.hideFlags = HideFlags.HideAndDontSave;
                        sparkGo.transform.SetParent(_vulcanMuzzleRigGo.transform, false);
                        sparkGo.transform.localPosition = Vector3.zero;
                        sparkGo.transform.localRotation = w.fireSparkParticle.transform.localRotation;
                        sparkGo.transform.localScale = w.fireSparkParticle.transform.localScale;
                        StripClonedNonVisualScripts(sparkGo, false);
                        sparkGo.SetActive(true);
                        ConfigureVanillaParticleNode(sparkGo, _vulcanFlameSystems, _vulcanFlameRenderers);
                    }
                }
                catch { }

                try
                {
                    if (w.smokeParticle != null)
                    {
                        var smokeGo = Instantiate(w.smokeParticle.gameObject);
                        smokeGo.name = "TitanVulcanSmoke";
                        smokeGo.hideFlags = HideFlags.HideAndDontSave;
                        smokeGo.transform.SetParent(_vulcanMuzzleRigGo.transform, false);
                        smokeGo.transform.localPosition = Vector3.zero;
                        smokeGo.transform.localRotation = w.smokeParticle.transform.localRotation;
                        smokeGo.transform.localScale = w.smokeParticle.transform.localScale;
                        StripClonedNonVisualScripts(smokeGo, false);
                        smokeGo.SetActive(true);
                        _vulcanSmokePs = smokeGo.GetComponent<ParticleSystem>();
                        if (_vulcanSmokePs != null)
                        {
                            _vulcanSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            var main = _vulcanSmokePs.main;
                            main.simulationSpace = ParticleSystemSimulationSpace.World;
                            main.loop = false;
                            main.playOnAwake = false;
                            main.maxParticles = Math.Max(main.maxParticles, 256);
                        }
                        _vulcanSmokePsRenderer = smokeGo.GetComponent<ParticleSystemRenderer>();
                        if (_vulcanSmokePsRenderer != null) _vulcanSmokePsRenderer.enabled = true;
                    }
                }
                catch { }

                try
                {
                    if (w.gunLight_ground != null)
                    {
                        var lightGo = Instantiate(w.gunLight_ground.gameObject);
                        if (lightGo != null)
                        {
                            lightGo.SetActive(false);
                            lightGo.name = "TitanVulcanMuzzleLight";
                            lightGo.hideFlags = HideFlags.HideAndDontSave;
                            lightGo.transform.SetParent(_vulcanMuzzleRigGo.transform, false);
                            lightGo.transform.localPosition = Vector3.zero;
                            lightGo.transform.localRotation = Quaternion.identity;
                            lightGo.transform.localScale = Vector3.one;
                            StripClonedNonVisualScripts(lightGo, true);
                            _vulcanMuzzleLight = lightGo.GetComponent<Light2D>();
                            if (_vulcanMuzzleLight != null)
                            {
                                FilterExcludeSortingLayer(_vulcanMuzzleLight, quadLayerId);
                                if (!TitanMechVfx.HasValidSortingLayers(_vulcanMuzzleLight))
                                {
                                    Destroy(lightGo);
                                    _vulcanMuzzleLight = null;
                                }
                                else
                                {
                                    _vulcanMuzzleLight.shadowsEnabled = false;
                                    _vulcanMuzzleLight.shadowIntensity = 0f;
                                    _vulcanMuzzleLight.volumetricEnabled = false;
                                    _vulcanMuzzleLight.volumeIntensityEnabled = false;
                                    _vulcanMuzzleLight.volumeIntensity = 0f;
                                    float rawGroundInt = _vulcanMuzzleLight.intensity;
                                    float rawPeak = w.gunLightPeakIntensity > 0.05f
                                        ? w.gunLightPeakIntensity
                                        : (rawGroundInt > 0.05f ? rawGroundInt : 1.60f);
                                    _baseGunLightIntensity = Mathf.Clamp(rawPeak * 0.45f, 0.45f, 0.95f);
                                    _gunLightFadeDuration = Mathf.Min(w.gunLightFadeTime > 0.03f ? w.gunLightFadeTime : 0.12f, 0.085f);
                                    _vulcanMuzzleLight.intensity = 0f;
                                    _vulcanMuzzleLight.enabled = false;
                                    TitanMechVfx.RebuildLight2DGeometry(_vulcanMuzzleLight);
                                    lightGo.SetActive(true);
                                }
                            }
                            else
                            {
                                Destroy(lightGo);
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    var bb = w.bulletPrefab != null ? w.bulletPrefab.GetComponent<BasicBullet>() : null;
                    if (bb != null && bb.hitEffectPrefab != null)
                    {
                        _vulcanImpactRigGo = Instantiate(bb.hitEffectPrefab);
                        _vulcanImpactRigGo.name = "TitanVulcanImpactRig";
                        _vulcanImpactRigGo.hideFlags = HideFlags.HideAndDontSave;
                        _vulcanImpactRigGo.transform.SetParent(_vulcanFxRootGo.transform, false);
                        StripClonedNonVisualScripts(_vulcanImpactRigGo, false);
                        _vulcanImpactRigGo.SetActive(true);
                        ConfigureVanillaParticleNode(_vulcanImpactRigGo, _vulcanImpactSystems, _vulcanImpactRenderers);
                    }
                }
                catch { }
            }

            if (_vulcanSmokePs == null)
            {
                (_vulcanSmokePs, _vulcanSmokePsRenderer) = CreateWorldParticleEmitter("TitanVulcanSmokeFallback", null, _vulcanMuzzleRigGo.transform, true);
            }
            if (_vulcanFlameSystems.Count == 0)
            {
                var (ps, psr) = CreateWorldParticleEmitter("TitanVulcanFlameFallback", null, _vulcanMuzzleRigGo.transform, false);
                _vulcanFlameSystems.Add(ps);
                _vulcanFlameRenderers.Add(psr);
            }
            if (_vulcanImpactSystems.Count == 0)
            {
                (_fallbackImpactSparkPs, _fallbackImpactSparkPsRenderer) = CreateWorldParticleEmitter("TitanVulcanImpactFallback", null, _vulcanFxRootGo.transform, false);
            }
            if (_vulcanMuzzleLight == null)
            {
                var fbLight = TitanMechVfx.InstantiateSafePointLight2D(
                    _vehicle, "TitanVulcanMuzzleLightFallback", out var lightGo, out _, preferVehicleHeadlight: false);
                if (lightGo != null && fbLight != null)
                {
                    lightGo.transform.SetParent(_vulcanMuzzleRigGo.transform, false);
                    lightGo.transform.localPosition = Vector3.zero;
                    lightGo.transform.localRotation = Quaternion.identity;
                    lightGo.transform.localScale = Vector3.one;
                    FilterExcludeSortingLayer(fbLight, quadLayerId);
                    if (!TitanMechVfx.HasValidSortingLayers(fbLight))
                    {
                        Destroy(lightGo);
                    }
                    else
                    {
                        fbLight.lightCookieSprite = null;
                        fbLight.shadowsEnabled = false;
                        fbLight.shadowIntensity = 0f;
                        fbLight.volumetricEnabled = false;
                        fbLight.volumeIntensityEnabled = false;
                        fbLight.volumeIntensity = 0f;
                        fbLight.lightType = Light2D.LightType.Point;
                        fbLight.pointLightInnerRadius = 1.0f;
                        fbLight.pointLightOuterRadius = 28.0f;
                        fbLight.pointLightInnerAngle = 360f;
                        fbLight.pointLightOuterAngle = 360f;
                        fbLight.falloffIntensity = 0.80f;
                        fbLight.color = new Color(0.7925f, 0.5500f, 0.2143f, 1f);
                        _baseGunLightIntensity = 0.80f;
                        _gunLightFadeDuration = 0.15f;
                        fbLight.intensity = 0f;
                        fbLight.enabled = false;
                        TitanMechVfx.RebuildLight2DGeometry(fbLight);
                        lightGo.SetActive(true);
                        _vulcanMuzzleLight = fbLight;
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private static Vector2 RotateVec2Deg(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            return new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
        }

        [HideFromIl2Cpp]
        private void EmitVulcanMuzzleAndImpactVfx(Vector2 muzzle, Vector2 dir, Vector2 endPoint, bool spawnManualImpact)
        {
            EnsureCombatVfxSystems();
            float wz = _vehicle != null ? _vehicle.transform.position.z : 0f;
            float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

            if (_vulcanMuzzleRigGo != null)
            {
                _vulcanMuzzleRigGo.transform.position = new Vector3(muzzle.x, muzzle.y, wz);
                _vulcanMuzzleRigGo.transform.rotation = Quaternion.Euler(0f, 0f, angDeg);
            }

            // 1. 1:1 Vanilla GunLight_Ground pulse (strictly excludes mech layer 195132465)
            if (_vulcanMuzzleLight != null && TitanMechVfx.HasValidSortingLayers(_vulcanMuzzleLight))
            {
                _currentGunLightPeak = _baseGunLightIntensity * Mathf.Clamp(GetVanillaLightDayScale(), 0.04f, 1.0f) * UnityEngine.Random.Range(0.82f, 1.06f);
                _vulcanMuzzleLight.intensity = _currentGunLightPeak;
                if (!_vulcanMuzzleLight.enabled) _vulcanMuzzleLight.enabled = true;
                _muzzleLightTimer = _gunLightFadeDuration;
            }

            // 2. 1:1 Vanilla FireFlameParticle (pure alpha GunFireFlame) + SparkParticle
            for (int i = 0; i < _vulcanFlameSystems.Count; i++)
            {
                var ps = _vulcanFlameSystems[i];
                if (ps == null) continue;
                SyncRendererAboveMech(_vulcanFlameRenderers[i], 4);
                bool isSpark = ps.gameObject.name.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0;
                ps.Emit(isSpark ? 4 : 2);
            }

            // 3. 1:1 Vanilla SmokeParticle
            if (_vulcanSmokePs != null)
            {
                SyncRendererAboveMech(_vulcanSmokePsRenderer, 3);
                _vulcanSmokePs.Emit(2);
            }

            // 4. Fallback impact sparks only when real BasicBullet could not be spawned
            if (spawnManualImpact)
            {
                if (_vulcanImpactRigGo != null && _vulcanImpactSystems.Count > 0)
                {
                    _vulcanImpactRigGo.transform.position = new Vector3(endPoint.x, endPoint.y, wz);
                    _vulcanImpactRigGo.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dir.y, -dir.x) * Mathf.Rad2Deg);
                    if (!_vulcanImpactRigGo.activeSelf) _vulcanImpactRigGo.SetActive(true);
                    for (int i = 0; i < _vulcanImpactSystems.Count; i++)
                    {
                        var ps = _vulcanImpactSystems[i];
                        if (ps == null) continue;
                        SyncRendererAboveMech(_vulcanImpactRenderers[i], 4);
                        ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                        ps.Play(false);
                    }
                }
                else if (_fallbackImpactSparkPs != null)
                {
                    SyncRendererAboveMech(_fallbackImpactSparkPsRenderer, 4);
                    Vector2 backDir = -dir;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 rDir = RotateVec2Deg(backDir, UnityEngine.Random.Range(-50f, 50f));
                        var ep = new ParticleSystem.EmitParams();
                        ep.applyShapeToPosition = false;
                        ep.position = new Vector3(endPoint.x, endPoint.y, wz);
                        ep.velocity = (Vector3)(rDir * UnityEngine.Random.Range(5f, 10f));
                        ep.startSize = UnityEngine.Random.Range(0.08f, 0.13f);
                        ep.startLifetime = UnityEngine.Random.Range(0.10f, 0.18f);
                        ep.startColor = new Color32(255, 200, 95, 255);
                        _fallbackImpactSparkPs.Emit(ep, 1);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private static Vector3 WorldDir2DToMechGround3D(Vector2 dir2D, Transform camTf, Transform quadTf, Transform mechRoot)
        {
            Vector2 qR = new Vector2(quadTf.right.x, quadTf.right.y);
            Vector2 qU = new Vector2(quadTf.up.x, quadTf.up.y);
            if (qR.sqrMagnitude < 1e-6f) qR = Vector2.right; else qR.Normalize();
            if (qU.sqrMagnitude < 1e-6f) qU = Vector2.up; else qU.Normalize();

            float sx = quadTf.localScale.x < 0f ? -1f : 1f;
            float sy = quadTf.localScale.y < 0f ? -1f : 1f;
            float u = Vector2.Dot(dir2D, qR) * sx;
            float v = Vector2.Dot(dir2D, qU) * sy;

            Vector3 camR = mechRoot.InverseTransformDirection(camTf.right);
            Vector3 camU = mechRoot.InverseTransformDirection(camTf.up);

            float det = camR.x * camU.z - camR.z * camU.x;
            if (Mathf.Abs(det) > 1e-4f)
            {
                float lx = (u * camU.z - v * camR.z) / det;
                float lz = (camR.x * v - camU.x * u) / det;
                Vector3 res = new Vector3(lx, 0f, lz);
                if (res.sqrMagnitude > 1e-6f) return res.normalized;
            }
            return Vector3.forward;
        }

        [HideFromIl2Cpp]
        private static Vector2 ScreenDirToWorld2D(Vector2 screenDir)
        {
            Camera cam = null;
            try { cam = CameraControl.mainCam; } catch { }
            if (cam == null) cam = Camera.main;
            if (cam == null) return screenDir.normalized;

            Vector2 r = new Vector2(cam.transform.right.x, cam.transform.right.y);
            Vector2 u = new Vector2(cam.transform.up.x, cam.transform.up.y);
            Vector2 comb = r * screenDir.x + u * screenDir.y;
            return comb.sqrMagnitude > 1e-6f ? comb.normalized : screenDir.normalized;
        }

        [HideFromIl2Cpp]
        private static bool TryGetMouseWorld2D(out Vector2 world2D)
        {
            Camera cam = null;
            try { cam = CameraControl.mainCam; } catch { }
            if (cam == null) cam = Camera.main;
            if (cam == null)
            {
                world2D = Vector2.zero;
                return false;
            }
            Vector3 mp = Input.mousePosition;
            mp.z = Mathf.Abs(cam.transform.position.z);
            Vector3 wp = cam.ScreenToWorldPoint(mp);
            world2D = new Vector2(wp.x, wp.y);
            return true;
        }

        [HideFromIl2Cpp]
        private static Vector2 RotateToward2D(Vector2 current, Vector2 target, float maxDeg)
        {
            float curA = Mathf.Atan2(current.y, current.x) * Mathf.Rad2Deg;
            float tgtA = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
            float nextA = Mathf.MoveTowardsAngle(curA, tgtA, maxDeg) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(nextA), Mathf.Sin(nextA));
        }

        [HideFromIl2Cpp]
        internal static bool IsHostileTarget(BasicCharacterController ch, HumanCharacterController player)
        {
            if (ch == null || ch.deadFlag || ch == player || ch.isPlayer) return false;
            try
            {
                if (player != null && Mathf.Abs(ch.standVz - player.standVz) > 1) return false;
                if (player != null && BasicCharacterController.IsSameSideForDamage(player, ch)) return false;
            }
            catch { }
            try
            {
                if (ch.isVehicleZombie) return true;
                if (ch.characterData != null && BasicCharacterController.IsHostileCamp(ch.characterData)) return true;
            }
            catch { }
            return ch.TryCast<ZombieController>() != null || ch.TryCast<HordeZombieController>() != null;
        }

        [HideFromIl2Cpp]
        private static GameObject GetCachedExplosionPrefab()
        {
            if (_searchedExplosionPrefab && _cachedExplosionPrefab != null) return _cachedExplosionPrefab;
            if (!_searchedExplosionPrefab)
            {
                _searchedExplosionPrefab = true;
                try
                {
                    var allExp = Resources.FindObjectsOfTypeAll<BasicExplosion>();
                    if (allExp != null)
                    {
                        for (int i = 0; i < allExp.Length; i++)
                        {
                            var be = allExp[i];
                            if (be == null) continue;
                            if (be.name.IndexOf("Grenade", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                be.name.IndexOf("Explos", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _cachedExplosionPrefab = be.gameObject;
                                break;
                            }
                        }
                        if (_cachedExplosionPrefab == null && allExp.Length > 0 && allExp[0] != null)
                            _cachedExplosionPrefab = allExp[0].gameObject;
                    }
                }
                catch { }
            }
            return _cachedExplosionPrefab;
        }

        [HideFromIl2Cpp]
        private static Material GetOrCreateLineMaterial()
        {
            if (_cachedTracerMat != null) return _cachedTracerMat;
            if (_cachedTracerWhiteTex == null)
            {
                _cachedTracerWhiteTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                _cachedTracerWhiteTex.hideFlags = HideFlags.HideAndDontSave;
                _cachedTracerWhiteTex.SetPixels32(new Color32[]
                {
                    new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255)
                });
                _cachedTracerWhiteTex.Apply(false, false);
            }
            var sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                _cachedTracerMat = new Material(sh);
                _cachedTracerMat.mainTexture = _cachedTracerWhiteTex;
                _cachedTracerMat.hideFlags = HideFlags.HideAndDontSave;
            }
            return _cachedTracerMat;
        }

        [HideFromIl2Cpp]
        private static Sprite GetOrCreateProjectileGlowSprite()
        {
            if (_projectileGlowSprite != null) return _projectileGlowSprite;
            try
            {
                const int sz = 32;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var cols = new Color32[sz * sz];
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Pow(Mathf.Clamp01(1f - r), 1.55f);
                        cols[y * sz + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                    }
                }
                tex.SetPixels32(cols);
                tex.Apply(false, false);
                _projectileGlowSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 64f);
                _projectileGlowSprite.hideFlags = HideFlags.HideAndDontSave;
            }
            catch { }
            return _projectileGlowSprite;
        }

        [HideFromIl2Cpp]
        internal void PlayClip(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || _mechAudio == null) return;
            try
            {
                float scale = ZedTitanMechPlugin.ClassifyClipVolumeScale(clip);
                float finalVol = Mathf.Clamp01(volume * scale);
                if (finalVol <= 0.0005f) return;
                _mechAudio.pitch = pitch;
                _mechAudio.PlayOneShot(clip, finalVol);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void PlayVulcanShotClip(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;
            if (_vulcanVoices.Count == 0)
            {
                PlayClip(clip, volume, pitch);
                return;
            }
            try
            {
                float finalVol = Mathf.Clamp01(volume * ZedTitanMechPlugin.GetWeaponVolumeScale());
                if (finalVol <= 0.0005f) return;
                var src = _vulcanVoices[_vulcanVoiceCursor % _vulcanVoices.Count];
                _vulcanVoiceCursor = (_vulcanVoiceCursor + 1) % _vulcanVoices.Count;
                if (src != null)
                {
                    src.Stop();
                    src.clip = clip;
                    src.volume = finalVol;
                    src.pitch = pitch;
                    src.Play();
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private bool EnsureLiveHitSilhouetteProjected()
        {
            if (_hitParts.Count == 0 || _vehicle == null || _vehicle.vehicleCamera == null || _vehicle.vehicleQuadObj == null)
                return false;
            if (_hitProjCacheFrame == Time.frameCount)
                return true;

            var camTf = _vehicle.vehicleCamera.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;

            Vector2 qR = new Vector2(quadTf.right.x, quadTf.right.y);
            Vector2 qU = new Vector2(quadTf.up.x, quadTf.up.y);
            if (qR.sqrMagnitude < 1e-6f) qR = Vector2.right; else qR.Normalize();
            if (qU.sqrMagnitude < 1e-6f) qU = Vector2.up; else qU.Normalize();

            float sx = quadTf.localScale.x < 0f ? -Mathf.Abs(_targetQuadScale.x) : Mathf.Abs(_targetQuadScale.x);
            float sy = quadTf.localScale.y < 0f ? -Mathf.Abs(_targetQuadScale.y) : Mathf.Abs(_targetQuadScale.y);
            if (sx < 0.01f && sx > -0.01f) sx = quadTf.localScale.x;
            if (sy < 0.01f && sy > -0.01f) sy = quadTf.localScale.y;

            float span = Mathf.Max(1.0f, 2f * _targetOrtho);
            float mulX = sx / span;
            float mulY = sy / span;
            Vector2 qPos = quadTf.position;
            Vector3 camOrigin = _vehicle.transform.TransformPoint(_targetCamLocalPos);
            Vector3 cR = camTf.right;
            Vector3 cU = camTf.up;

            Vector3 gradX = cR * (qR.x * mulX) + cU * (qU.x * mulY);
            Vector3 gradY = cR * (qR.y * mulX) + cU * (qU.y * mulY);

            float gMinX = float.MaxValue, gMaxX = float.MinValue;
            float gMinY = float.MaxValue, gMaxY = float.MinValue;
            bool anyValid = false;

            for (int p = 0; p < _hitParts.Count; p++)
            {
                var part = _hitParts[p];
                var lv = part.LocalVerts;
                var p2 = part.Projected2D;
                if (part.Node == null || lv == null || p2 == null || lv.Length == 0)
                {
                    part.MinX = part.MaxX = part.MinY = part.MaxY = 0f;
                    continue;
                }

                Matrix4x4 l2w = part.Node.localToWorldMatrix;
                float nMinX = float.MaxValue, nMaxX = float.MinValue;
                float nMinY = float.MaxValue, nMaxY = float.MinValue;
                for (int k = 0; k < lv.Length; k++)
                {
                    Vector3 v = lv[k];
                    float w3x = l2w.m00 * v.x + l2w.m01 * v.y + l2w.m02 * v.z + l2w.m03 - camOrigin.x;
                    float w3y = l2w.m10 * v.x + l2w.m11 * v.y + l2w.m12 * v.z + l2w.m13 - camOrigin.y;
                    float w3z = l2w.m20 * v.x + l2w.m21 * v.y + l2w.m22 * v.z + l2w.m23 - camOrigin.z;
                    float wx = qPos.x + w3x * gradX.x + w3y * gradX.y + w3z * gradX.z;
                    float wy = qPos.y + w3x * gradY.x + w3y * gradY.y + w3z * gradY.z;
                    p2[k] = new Vector2(wx, wy);
                    if (wx < nMinX) nMinX = wx;
                    if (wx > nMaxX) nMaxX = wx;
                    if (wy < nMinY) nMinY = wy;
                    if (wy > nMaxY) nMaxY = wy;
                }
                part.MinX = nMinX;
                part.MaxX = nMaxX;
                part.MinY = nMinY;
                part.MaxY = nMaxY;

                if (nMinX < gMinX) gMinX = nMinX;
                if (nMaxX > gMaxX) gMaxX = nMaxX;
                if (nMinY < gMinY) gMinY = nMinY;
                if (nMaxY > gMaxY) gMaxY = nMaxY;
                anyValid = true;
            }

            if (!anyValid)
            {
                _hitAabbMinX = _hitAabbMaxX = _hitAabbMinY = _hitAabbMaxY = 0f;
                return false;
            }

            _hitAabbMinX = gMinX;
            _hitAabbMaxX = gMaxX;
            _hitAabbMinY = gMinY;
            _hitAabbMaxY = gMaxY;
            _hitProjCacheFrame = Time.frameCount;
            return true;
        }

        [HideFromIl2Cpp]
        private void SyncDynamicBroadphaseCollider(bool force)
        {
            if (_ballisticHitCollider == null || !_bound) return;
            if (!force && Time.unscaledTime - _lastBroadphaseSyncTime < 0.15f) return;
            if (!EnsureLiveHitSilhouetteProjected()) return;
            _lastBroadphaseSyncTime = Time.unscaledTime;

            Transform colTf = _ballisticHitCollider.transform;
            float wz = colTf.position.z;
            Vector3 c0 = colTf.InverseTransformPoint(new Vector3(_hitAabbMinX, _hitAabbMinY, wz));
            Vector3 c1 = colTf.InverseTransformPoint(new Vector3(_hitAabbMaxX, _hitAabbMinY, wz));
            Vector3 c2 = colTf.InverseTransformPoint(new Vector3(_hitAabbMinX, _hitAabbMaxY, wz));
            Vector3 c3 = colTf.InverseTransformPoint(new Vector3(_hitAabbMaxX, _hitAabbMaxY, wz));

            float lMinX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x));
            float lMaxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x));
            float lMinY = Mathf.Min(Mathf.Min(c0.y, c1.y), Mathf.Min(c2.y, c3.y));
            float lMaxY = Mathf.Max(Mathf.Max(c0.y, c1.y), Mathf.Max(c2.y, c3.y));

            float wantW = Mathf.Clamp((lMaxX - lMinX) + 0.24f, 1.30f, 4.60f);
            float wantH = Mathf.Clamp((lMaxY - lMinY) + 0.24f, 1.90f, 5.20f);
            var wantSize = new Vector2(wantW, wantH);
            var wantOff = new Vector2((lMinX + lMaxX) * 0.5f, (lMinY + lMaxY) * 0.5f);
            var wantDir = (wantW > wantH + 0.05f) ? CapsuleDirection2D.Horizontal : CapsuleDirection2D.Vertical;

            if ((_ballisticHitCollider.size - wantSize).sqrMagnitude > 0.0004f)
                _ballisticHitCollider.size = wantSize;
            if ((_ballisticHitCollider.offset - wantOff).sqrMagnitude > 0.0004f)
                _ballisticHitCollider.offset = wantOff;
            if (_lastBroadphaseDir != wantDir)
            {
                _lastBroadphaseDir = wantDir;
                _ballisticHitCollider.direction = wantDir;
            }
        }

        [HideFromIl2Cpp]
        internal bool TryRayHitLiveSilhouette2D(BasicBullet bullet, RaycastHit2D rawHit, out Vector2 exactHitPoint, out Vector2 hitNormal)
        {
            exactHitPoint = rawHit.point;
            hitNormal = rawHit.normal;

            if (_hitParts.Count == 0 || !EnsureLiveHitSilhouetteProjected())
                return true;

            Vector2 rawPt = rawHit.point;
            Vector2 rayDir = Vector2.zero;
            if (bullet != null)
            {
                Vector2 stepDelta = rawPt - (Vector2)bullet.positionTemp;
                if (stepDelta.sqrMagnitude > 1e-4f)
                    rayDir = stepDelta.normalized;
                else if (bullet.transform != null && ((Vector2)bullet.transform.right).sqrMagnitude > 1e-4f)
                    rayDir = ((Vector2)bullet.transform.right).normalized;
                else
                {
                    Vector2 fromStart = rawPt - (Vector2)bullet.startPos;
                    if (fromStart.sqrMagnitude > 1e-4f) rayDir = fromStart.normalized;
                }
            }
            if (rayDir.sqrMagnitude < 1e-5f)
                return true;

            Vector2 origin = rawPt - rayDir * 0.03f;
            float traveled = bullet != null ? Vector2.Distance((Vector2)bullet.startPos, rawPt) : 0f;
            float remRange = (bullet != null && bullet.bulletRange > 0.5f)
                ? Mathf.Max(0.25f, bullet.bulletRange - traveled + 0.05f)
                : 6.5f;
            float maxLen = Mathf.Min(remRange, 6.5f);

            if (!RayIntersectsAabb2D(origin, rayDir, _hitAabbMinX, _hitAabbMaxX, _hitAabbMinY, _hitAabbMaxY, maxLen))
                return false;

            float bestT = maxLen;
            Vector2 bestNormal = -rayDir;
            bool hitAny = false;

            for (int p = 0; p < _hitParts.Count; p++)
            {
                var part = _hitParts[p];
                var p2 = part.Projected2D;
                var tris = part.SingleTris;
                if (part.Node == null || p2 == null || tris == null || tris.Length < 3) continue;
                if (!RayIntersectsAabb2D(origin, rayDir, part.MinX, part.MaxX, part.MinY, part.MaxY, bestT)) continue;

                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    Vector2 a = p2[tris[t]];
                    Vector2 b = p2[tris[t + 1]];
                    Vector2 c = p2[tris[t + 2]];

                    float triMinX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                    float triMaxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                    float triMinY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                    float triMaxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                    if (!RayIntersectsAabb2D(origin, rayDir, triMinX, triMaxX, triMinY, triMaxY, bestT)) continue;

                    if (PointInTriangle2D(origin, a, b, c))
                    {
                        exactHitPoint = rawPt;
                        hitNormal = -rayDir;
                        return true;
                    }

                    if (TryRayIntersectSegment2D(origin, rayDir, a, b, bestT, out float t0, out Vector2 n0))
                    {
                        bestT = t0; bestNormal = n0; hitAny = true;
                    }
                    if (TryRayIntersectSegment2D(origin, rayDir, b, c, bestT, out float t1, out Vector2 n1))
                    {
                        bestT = t1; bestNormal = n1; hitAny = true;
                    }
                    if (TryRayIntersectSegment2D(origin, rayDir, c, a, bestT, out float t2, out Vector2 n2))
                    {
                        bestT = t2; bestNormal = n2; hitAny = true;
                    }
                }
            }

            if (hitAny)
            {
                exactHitPoint = origin + rayDir * bestT;
                hitNormal = bestNormal.sqrMagnitude > 1e-4f ? bestNormal : -rayDir;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool RayIntersectsAabb2D(Vector2 origin, Vector2 dir, float minX, float maxX, float minY, float maxY, float maxT)
        {
            float tMin = 0f;
            float tMax = maxT;
            if (Mathf.Abs(dir.x) < 1e-6f)
            {
                if (origin.x < minX || origin.x > maxX) return false;
            }
            else
            {
                float invX = 1f / dir.x;
                float t1 = (minX - origin.x) * invX;
                float t2 = (maxX - origin.x) * invX;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tMin) tMin = t1;
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }
            if (Mathf.Abs(dir.y) < 1e-6f)
            {
                if (origin.y < minY || origin.y > maxY) return false;
            }
            else
            {
                float invY = 1f / dir.y;
                float t1 = (minY - origin.y) * invY;
                float t2 = (maxY - origin.y) * invY;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tMin) tMin = t1;
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }
            return tMax >= 0f && tMin <= maxT;
        }

        [HideFromIl2Cpp]
        private static bool PointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool hasNeg = (d1 < -1e-6f) || (d2 < -1e-6f) || (d3 < -1e-6f);
            bool hasPos = (d1 > 1e-6f) || (d2 > 1e-6f) || (d3 > 1e-6f);
            if (hasNeg && hasPos) return false;
            float area2 = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            return area2 > 1e-6f;
        }

        [HideFromIl2Cpp]
        private static bool TryRayIntersectSegment2D(Vector2 origin, Vector2 dir, Vector2 p0, Vector2 p1, float maxT, out float tHit, out Vector2 hitNormal)
        {
            Vector2 s = p1 - p0;
            float denom = dir.x * s.y - dir.y * s.x;
            if (Mathf.Abs(denom) < 1e-6f)
            {
                tHit = 0f;
                hitNormal = -dir;
                return false;
            }
            Vector2 r = p0 - origin;
            float t = (r.x * s.y - r.y * s.x) / denom;
            float u = (r.x * dir.y - r.y * dir.x) / denom;
            if (t >= 0f && t < maxT && u >= -1e-4f && u <= 1.0001f)
            {
                tHit = t;
                Vector2 n = new Vector2(-s.y, s.x);
                if (n.sqrMagnitude > 1e-8f)
                {
                    n.Normalize();
                    if (Vector2.Dot(n, dir) > 0f) n = -n;
                }
                else
                {
                    n = -dir;
                }
                hitNormal = n;
                return true;
            }
            tHit = 0f;
            hitNormal = -dir;
            return false;
        }

        [HideFromIl2Cpp]
        internal static BasicVehicle ResolveVehicleFromCollider(Collider2D col)
        {
            if (col == null) return null;
            var vch = col.GetComponent<VehicleCollisionHandler>();
            if (vch != null && vch.vehicle != null) return vch.vehicle;
            vch = col.GetComponentInParent<VehicleCollisionHandler>();
            if (vch != null && vch.vehicle != null) return vch.vehicle;
            return col.GetComponentInParent<BasicVehicle>();
        }

        [HideFromIl2Cpp]
        internal void RegisterOwnCollidersOnBullet(BasicBullet bb)
        {
            if (bb == null) return;
            try
            {
                var hitSet = bb.m_hitTargetIdSet;
                if (hitSet == null) return;
                if (_vehicle != null)
                {
                    if (_vehicle.vehicleCollider2D != null)
                        hitSet.Add(_vehicle.vehicleCollider2D.GetInstanceID());
                    if (_vehicle.vehicleCollisionHandler != null)
                        hitSet.Add(_vehicle.vehicleCollisionHandler.gameObject.GetInstanceID());
                    hitSet.Add(_vehicle.gameObject.GetInstanceID());
                }
                if (_ballisticHitCollider != null)
                {
                    hitSet.Add(_ballisticHitCollider.GetInstanceID());
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void MaintainStandingGrassOcclusion()
        {
            if (!_bound || _vehicle == null) return;
            if (_vehicle.layerHiddenFlag || _vehicle.isLayerHidden) return;
            if (_vehicle.vehicleData != null && _vehicle.vehicleData.zLevel != 0) return;
            if (!_vehicle.isInScreen && _vehicle.driverCharacterController == null) return;

            // BasicVehicle.Update already called PressGrass(pos, 2.4f, 1.1f) when isInScreen && realVelocity.sqrMagnitude > 0.25f
            if (_vehicle.isInScreen && _vehicle.realVelocity.sqrMagnitude > 0.25f) return;

            var tgc = TerrainGrassController._instance;
            if (tgc != null)
            {
                tgc.PressGrass(_vehicle.transform.position, 2.4f, 1.1f);
            }
        }

        [HideFromIl2Cpp]
        internal void OnEnemyBulletArmorImpact(Vector2 hitPoint, float appliedDamage)
        {
            if (_vehicle == null) return;
            _vehicle.inVehicleCharacterDamageTakenFloat = 0f;
            if (Time.unscaledTime - _lastArmorImpactJoltTime >= 0.12f)
            {
                _lastArmorImpactJoltTime = Time.unscaledTime;
                try { _vehicle.ApplyRunOverJolt(hitPoint, 1.25f, true); } catch { }
            }
        }

        public void OnDestroy()
        {
            if (_ammoDirty)
            {
                MarkLoadoutDirtyAndPersist();
            }
            if (_vehicle != null)
            {
                ActiveByVehiclePtr.Remove(_vehicle.Pointer);
            }
            IsChainsawSawing = false;
            TitanChainsawAudio.StopImmediate();
            TitanMechVfx.DisposeOwner(this.Pointer);
            _acidMeltUntilByCharPtr.Clear();
            for (int i = 0; i < _activeAcidPools.Count; i++)
            {
                if (_activeAcidPools[i].VisualGo != null) Destroy(_activeAcidPools[i].VisualGo);
            }
            _activeAcidPools.Clear();
            for (int i = 0; i < _activeSwarmMissiles.Count; i++)
            {
                if (_activeSwarmMissiles[i].VisualGo != null) Destroy(_activeSwarmMissiles[i].VisualGo);
                if (_activeSwarmMissiles[i].HeadGo != null) Destroy(_activeSwarmMissiles[i].HeadGo);
            }
            _activeSwarmMissiles.Clear();
            for (int i = 0; i < _activeFadeLines.Count; i++)
            {
                if (_activeFadeLines[i].Go != null) Destroy(_activeFadeLines[i].Go);
            }
            _activeFadeLines.Clear();
            if (_ballisticHitCollider != null)
            {
                Destroy(_ballisticHitCollider);
                _ballisticHitCollider = null;
            }
            if (_vulcanAudioBankGo != null)
            {
                Destroy(_vulcanAudioBankGo);
                _vulcanAudioBankGo = null;
            }
            _vulcanVoices.Clear();
            if (_audioRigGo != null)
            {
                Destroy(_audioRigGo);
                _audioRigGo = null;
                _mechAudio = null;
                _reactorAudio = null;
                _servoAudio = null;
                _trackRollAudio = null;
                _railgunChargeAudio = null;
                _flamerLoopAudio = null;
                _empShieldAudio = null;
            }
            if (_mechRoot != null)
            {
                Destroy(_mechRoot.gameObject);
                _mechRoot = null;
                _chestLamp3dL = null;
                _chestLamp3dR = null;
            }
            if (_chestLampOnMat != null)
            {
                Destroy(_chestLampOnMat);
                _chestLampOnMat = null;
            }
            if (_chestLampDiscMesh != null)
            {
                Destroy(_chestLampDiscMesh);
                _chestLampDiscMesh = null;
            }
            if (_mechMat != null)
            {
                Destroy(_mechMat);
                _mechMat = null;
            }
            foreach (var kv in _hdPartMaterials)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _hdPartMaterials.Clear();
            foreach (var kv in _customPartMatOff)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _customPartMatOff.Clear();
            foreach (var kv in _customPartMatOn)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _customPartMatOn.Clear();
            foreach (var kv in _customPartTexOff)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _customPartTexOff.Clear();
            foreach (var kv in _customPartTexOn)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _customPartTexOn.Clear();
            _customPartLayers.Clear();
            _attemptedDiskPaintParts.Clear();
            _activeNodeGeoms.Clear();
            if (_vehicle != null)
            {
                try
                {
                    var cam = _vehicle.vehicleCamera;
                    if (cam != null && _mechRt != null && cam.targetTexture == _mechRt)
                    {
                        cam.enabled = false;
                        cam.targetTexture = null;
                    }
                }
                catch { }
                try
                {
                    var qMr = GetQuadMeshRenderer();
                    if (qMr != null) qMr.enabled = false;
                }
                catch { }
                try
                {
                    if (_vehicle.vehicleQuadObj != null) _vehicle.vehicleQuadObj.SetActive(false);
                }
                catch { }
            }
            if (_quadMat != null)
            {
                Destroy(_quadMat);
                _quadMat = null;
            }
            if (_mechRt != null)
            {
                Destroy(_mechRt);
                _mechRt = null;
            }
            _stompRippleStage = 0;
            _distortionShieldTimer = 0f;
            _shieldParts.Clear();
            _hitParts.Clear();
            if (_distortionShieldGo != null)
            {
                Destroy(_distortionShieldGo);
                _distortionShieldGo = null;
                _distortionShieldMf = null;
                _distortionShieldMr = null;
            }
            if (_distortionShieldMesh != null)
            {
                Destroy(_distortionShieldMesh);
                _distortionShieldMesh = null;
            }
            if (_distortionShieldMat != null)
            {
                Destroy(_distortionShieldMat);
                _distortionShieldMat = null;
            }
            _cachedManualBlitTex = null;
            _shieldVertBuffer = null;
            _shieldUvBuffer = null;
            _shieldTotalVerts = 0;
            if (_headingChevronGo != null)
            {
                Destroy(_headingChevronGo);
                _headingChevronGo = null;
            }
            if (_vulcanFxRootGo != null)
            {
                Destroy(_vulcanFxRootGo);
                _vulcanFxRootGo = null;
                _vulcanMuzzleRigGo = null;
                _vulcanSmokePs = null;
                _vulcanImpactRigGo = null;
                _fallbackImpactSparkPs = null;
                _vulcanMuzzleLight = null;
                _vulcanFlameSystems.Clear();
                _vulcanFlameRenderers.Clear();
                _vulcanImpactSystems.Clear();
                _vulcanImpactRenderers.Clear();
            }
            if (_fallbackPuffMat != null)
            {
                Destroy(_fallbackPuffMat);
                _fallbackPuffMat = null;
            }
            if (_fallbackPuffTex != null)
            {
                Destroy(_fallbackPuffTex);
                _fallbackPuffTex = null;
            }
            if (_spotGoL != null)
            {
                Destroy(_spotGoL);
                _spotGoL = null;
            }
            if (_spotGoR != null)
            {
                Destroy(_spotGoR);
                _spotGoR = null;
            }
            for (int i = 0; i < _activeGrenades.Count; i++)
            {
                if (_activeGrenades[i].VisualGo != null) Destroy(_activeGrenades[i].VisualGo);
                if (_activeGrenades[i].HeadGo != null) Destroy(_activeGrenades[i].HeadGo);
            }
            _activeGrenades.Clear();
        }

        // ---------------------------------------------------------------------
        // Stage 2B-34: Multiplayer Synchronization & Localization Support
        // ---------------------------------------------------------------------

        [HideFromIl2Cpp]
        internal bool IsLocalPlayerDrivenNow()
        {
            if (!_bound || _vehicle == null) return false;
            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            return IsLocalPlayerDriver(player);
        }

        [HideFromIl2Cpp]
        internal bool IsRemotePuppetInMultiplayer()
        {
            if (!_bound || _vehicle == null || !TitanNetSync.IsOnline()) return false;
            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            if (IsLocalPlayerDriver(player)) return false;

            if (TitanNetSync.IsClientOnly())
                return true;

            try
            {
                var drv = _vehicle.driverCharacterController;
                if (drv != null)
                {
                    var drvHuman = drv.TryCast<HumanCharacterController>();
                    if (drvHuman != null && ZedZone.Net.NetVehicleSync.IsRemoteSeatedDriver(_vehicle, drvHuman))
                        return true;
                    return drv != player;
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        internal void GetNetStateSnapshot(
            out string serializedLoadout,
            out float hullHp,
            out float maxHullHp,
            out float reactorFuel,
            out bool engineOn,
            out bool headlightOn,
            out int gear,
            out float legYawDeg,
            out Vector2 torsoDir)
        {
            if (Loadout != null) Loadout.ReactorFuel = _reactorFuel;
            serializedLoadout = TitanModularCatalog.SerializeInventoryId(Loadout);
            hullHp = CurrentHullHp;
            maxHullHp = MaxHullHp;
            reactorFuel = _reactorFuel;
            engineOn = IsEngineRunning;
            headlightOn = _mechHeadlightsOn;
            gear = SpeedGear;
            legYawDeg = _legYawDeg;
            torsoDir = _torsoDirWorld2D;
        }

        [HideFromIl2Cpp]
        internal void ApplyNetFullState(
            TitanLoadoutState st,
            float hullHp,
            float maxHullHp,
            float reactorFuel,
            bool engineOn,
            bool headlightOn,
            int gear,
            float legYawDeg,
            Vector2 torsoDir,
            bool updateAmmoRack = true)
        {
            if (!_bound || _vehicle == null || st == null) return;
            _applyingNetState = true;
            try
            {
                bool meshDirty = Loadout == null ||
                    !string.Equals(Loadout.TorsoId, st.TorsoId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.RightArmId, st.RightArmId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.LeftShoulderId, st.LeftShoulderId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.LegsId, st.LegsId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.CoreId, st.CoreId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.LiveryId, st.LiveryId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.CustomThemeId, st.CustomThemeId, StringComparison.Ordinal) ||
                    !string.Equals(Loadout.PaintUid, st.PaintUid, StringComparison.Ordinal) ||
                    Loadout.PaintRealisticShade != st.PaintRealisticShade;

                if (meshDirty)
                {
                    if (!updateAmmoRack && Loadout != null)
                    {
                        st.AmmoRack.Clear();
                        for (int i = 0; i < Loadout.AmmoRack.Count; i++)
                        {
                            var e = Loadout.AmmoRack[i];
                            if (e != null && !string.IsNullOrEmpty(e.AmmoId) && e.Remaining > 0)
                                st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = e.AmmoId, Remaining = e.Remaining });
                        }
                    }
                    float r = maxHullHp > 1f ? Mathf.Clamp01(hullHp / maxHullHp) : 1f;
                    ApplyLoadoutAndRebuild3D(st, r, skipPersist: !TitanNetSync.IsHost());
                }
                else if (updateAmmoRack && Loadout != null)
                {
                    Loadout.AmmoRack.Clear();
                    for (int i = 0; i < st.AmmoRack.Count; i++)
                        Loadout.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = st.AmmoRack[i].AmmoId, Remaining = st.AmmoRack[i].Remaining });
                }

                float nextMax = MaxHullHp;
                float clampedHp = Mathf.Clamp(hullHp, ArmorDisableHpFloor, nextMax);
                if (_vehicle.bodyworkData != null)
                {
                    _vehicle.bodyworkData.maxhp = nextMax;
                    _vehicle.bodyworkData.hp = clampedHp;
                }
                _vehicle.vehicleBodyWorkHP = clampedHp;
                _wasArmorDisabled = IsArmorDisabled;

                _reactorFuel = Mathf.Clamp(reactorFuel, 0f, MaxReactorFuel);
                if (Loadout != null) Loadout.ReactorFuel = _reactorFuel;
                _fuelInitializedFromLoadout = true;
                SyncHostFuelTankReadout();

                SpeedGear = Mathf.Clamp(gear, 1, 3);
                if (IsEngineRunning != engineOn)
                    SetEngineRunning(engineOn, false);
                if (_mechHeadlightsOn != headlightOn)
                    SyncHeadlightState(headlightOn);

                if (!float.IsNaN(legYawDeg) && !IsLocalPlayerDrivenNow())
                {
                    _legYawDeg = legYawDeg;
                    _remoteLegYawDeg = legYawDeg;
                    _legDirWorld2D = ScreenDirToWorld2D(new Vector2(Mathf.Cos(_legYawDeg * Mathf.Deg2Rad), Mathf.Sin(_legYawDeg * Mathf.Deg2Rad)));
                }
                if (torsoDir.sqrMagnitude > 0.01f && !IsLocalPlayerDrivenNow())
                {
                    _torsoDirWorld2D = torsoDir.normalized;
                    _remoteTorsoDir2D = _torsoDirWorld2D;
                }

                if (TitanNetSync.IsHost())
                    MarkLoadoutDirtyAndPersist();
                else if (_vehicle.vehicleData?.inventoryData != null)
                    RefreshLocalizedTexts();

                _forceRenderDirty = true;
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal void ApplyNetAmmoRack(List<TitanAmmoRackEntry> rack)
        {
            if (!_bound || Loadout == null || rack == null) return;
            _applyingNetState = true;
            try
            {
                Loadout.AmmoRack.Clear();
                int cap = Loadout.MaxAmmoCrateSlots;
                for (int i = 0; i < rack.Count && Loadout.AmmoRack.Count < cap; i++)
                {
                    var e = rack[i];
                    if (e == null || string.IsNullOrEmpty(e.AmmoId) || e.Remaining <= 0) continue;
                    Loadout.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = e.AmmoId, Remaining = e.Remaining });
                }
                SyncDynamicCargoSize(false);
                if (TitanNetSync.IsHost())
                    MarkLoadoutDirtyAndPersist();
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal void ApplyRemotePaintMeta(string paintUid, string customThemeId, bool realisticShade)
        {
            if (!_bound || Loadout == null) return;
            _applyingNetState = true;
            try
            {
                string cleanUid = string.IsNullOrEmpty(paintUid) ? "" : TitanPaintPersistence.SanitizeSegment(paintUid, "");
                bool uidChanged = !string.Equals(Loadout.PaintUid ?? "", cleanUid, StringComparison.Ordinal);
                Loadout.PaintUid = cleanUid;
                if (uidChanged)
                {
                    _loadedCustomPaintUid = "";
                    _customPartLayers.Clear();
                    _attemptedDiskPaintParts.Clear();
                }

                string normTheme = TitanPaintThemes.NormalizeId(customThemeId);
                if (string.Equals(normTheme, "obsidian_guard", StringComparison.Ordinal))
                {
                    Loadout.LiveryId = "obsidian_guard";
                    Loadout.CustomThemeId = "";
                }
                else if (string.Equals(normTheme, "default", StringComparison.Ordinal))
                {
                    Loadout.LiveryId = "wasteland_olive";
                    Loadout.CustomThemeId = "";
                }
                else
                {
                    Loadout.LiveryId = "wasteland_olive";
                    Loadout.CustomThemeId = normTheme;
                }
                _liveryId = Loadout.LiveryId;
                Loadout.PaintRealisticShade = realisticShade;

                EnsureCustomPaintLayersLoadedFromDisk(uidChanged);
                RebuildCustomPaintTexturesForCurrentLoadout();
                RefreshAtlasTexture();
                RefreshLocalizedTexts();
                if (TitanNetSync.IsHost())
                    MarkLoadoutDirtyAndPersist();
                _forceRenderDirty = true;
                _vehicle?.MarkVehicleVisualDirty(4);
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal void ApplyRemoteNetPose(
            float legYawDeg,
            Vector2 torsoDir,
            float walkPhase,
            float gaitAmp,
            float stompPhase,
            float recoilOffset,
            float mgSpinDeg,
            int flagsBitmask)
        {
            _hasRemoteNetPose = true;
            _lastRemotePoseRxTime = Time.unscaledTime;
            _remoteLegYawDeg = legYawDeg;
            if (torsoDir.sqrMagnitude > 0.001f)
                _remoteTorsoDir2D = torsoDir.normalized;
            _remoteWalkPhase = walkPhase;
            _remoteGaitAmp = gaitAmp;
            _remoteStompPhase = stompPhase;
            _remoteRecoilOffset = recoilOffset;
            _remoteMgSpinDeg = mgSpinDeg;
            _remoteFlagsBitmask = flagsBitmask;
        }

        [HideFromIl2Cpp]
        private void MaybeBroadcastNetPose()
        {
            if (!TitanNetSync.IsOnline() || _vehicle == null) return;
            float now = Time.unscaledTime;
            if (now < _nextNetPoseSendAt) return;

            int flags =
                (IsEngineRunning ? 1 : 0) |
                (_mechHeadlightsOn ? 2 : 0) |
                (RailgunCharging ? 4 : 0) |
                (IsChainsawSawing ? 8 : 0) |
                (_empShieldTimer > 0f ? 16 : 0) |
                (_ramChargeTimer > 0f ? 32 : 0) |
                (_jetLeapTimer > 0f ? 64 : 0) |
                ((Mathf.Clamp(SpeedGear, 1, 3) & 3) << 8) |
                ((Mathf.Clamp(_trackThrottleSign + 1, 0, 2) & 3) << 10) |
                (_isFiringUiTimer > 0f ? 4096 : 0);

            bool changed =
                Mathf.Abs(Mathf.DeltaAngle(_legYawDeg, _lastSentLegYaw)) > 1.2f ||
                (_torsoDirWorld2D - _lastSentTorsoDir).sqrMagnitude > 0.002f ||
                Mathf.Abs(_walkPhase - _lastSentWalkPhase) > 0.04f ||
                Mathf.Abs(_gaitAmp - _lastSentGaitAmp) > 0.05f ||
                Mathf.Abs(_stompPhase - _lastSentStompPhase) > 0.04f ||
                flags != _lastSentFlags;

            if (!changed && (now - _lastSentNetPoseAt) < 1.20f)
                return;

            _nextNetPoseSendAt = now + 0.065f;
            _lastSentNetPoseAt = now;
            _lastSentLegYaw = _legYawDeg;
            _lastSentTorsoDir = _torsoDirWorld2D;
            _lastSentWalkPhase = _walkPhase;
            _lastSentGaitAmp = _gaitAmp;
            _lastSentStompPhase = _stompPhase;
            _lastSentFlags = flags;

            TitanNetSync.BroadcastPose(
                this,
                _legYawDeg,
                _torsoDirWorld2D,
                _walkPhase,
                _gaitAmp,
                _stompPhase,
                _recoilOffset,
                _mgSpinDeg,
                flags);
        }

        [HideFromIl2Cpp]
        private void TickRemotePuppetPresentation(float dt, GameController gc, HumanCharacterController player)
        {
            _applyingNetState = true;
            try
            {
                bool engOn = (_remoteFlagsBitmask & 1) != 0;
                bool headOn = (_remoteFlagsBitmask & 2) != 0;
                RailgunCharging = (_remoteFlagsBitmask & 4) != 0;
                bool sawing = (_remoteFlagsBitmask & 8) != 0;
                bool empOn = (_remoteFlagsBitmask & 16) != 0;
                bool ramOn = (_remoteFlagsBitmask & 32) != 0;
                bool jetOn = (_remoteFlagsBitmask & 64) != 0;
                SpeedGear = Mathf.Clamp((_remoteFlagsBitmask >> 8) & 3, 1, 3);
                _trackThrottleSign = Mathf.Clamp(((_remoteFlagsBitmask >> 10) & 3) - 1, -1, 1);
                bool firing = (_remoteFlagsBitmask & 4096) != 0;

                if (IsEngineRunning != engOn) SetEngineRunning(engOn, false);
                if (_mechHeadlightsOn != headOn) SyncHeadlightState(headOn);

                float yawDelta = Mathf.DeltaAngle(_legYawDeg, _remoteLegYawDeg);
                _legYawDeg = Mathf.Repeat(_legYawDeg + yawDelta * Mathf.Clamp01(dt * 14f), 360f);
                _legDirWorld2D = ScreenDirToWorld2D(new Vector2(Mathf.Cos(_legYawDeg * Mathf.Deg2Rad), Mathf.Sin(_legYawDeg * Mathf.Deg2Rad)));
                _torsoDirWorld2D = RotateToward2D(_torsoDirWorld2D, _remoteTorsoDir2D, 900f * dt);

                _walkPhase = _remoteWalkPhase;
                _gaitAmp = Mathf.MoveTowards(_gaitAmp, _remoteGaitAmp, dt * 10f);
                _stompPhase = _remoteStompPhase;
                _recoilOffset = Mathf.Max(_recoilOffset, _remoteRecoilOffset);
                _mgSpinDeg = _remoteMgSpinDeg;
                if (firing) _isFiringUiTimer = Mathf.Max(_isFiringUiTimer, 0.14f);
                _empShieldTimer = empOn ? Mathf.Max(_empShieldTimer, 0.35f) : 0f;
                _ramChargeTimer = ramOn ? Mathf.Max(_ramChargeTimer, 0.25f) : 0f;
                _jetLeapTimer = jetOn ? Mathf.Max(_jetLeapTimer, 0.25f) : 0f;

                bool hasBlade = Loadout != null && string.Equals(Loadout.RightArmId, "arm_blade", StringComparison.Ordinal);
                IsChainsawSawing = hasBlade && sawing && IsEngineRunning;
                if (IsChainsawSawing && !_remotePrevSawing)
                    TitanChainsawAudio.NotifyStartRev(_vehicle.transform);
                _remotePrevSawing = IsChainsawSawing;
                if (hasBlade)
                    TitanChainsawAudio.UpdateAudio(_vehicle.transform, true, IsChainsawSawing, !IsEngineRunning);

                bool isTracked = Loadout != null && string.Equals(Loadout.LegsId, "legs_tracked", StringComparison.Ordinal);
                if (isTracked && _gaitAmp > 0.15f && (_trackThrottleSign != 0 || ramOn))
                {
                    EmitTrackedMotionMarks(_legDirWorld2D * (_trackThrottleSign != 0 ? _trackThrottleSign : 1), ramOn);
                }
                else if (!isTracked && _gaitAmp > 0.25f)
                {
                    int half = _walkPhase < 0.5f ? 0 : 1;
                    if (_remotePrevStepHalf != half)
                    {
                        _remotePrevStepHalf = half;
                        bool isThruster = Loadout != null && string.Equals(Loadout.LegsId, "legs_thruster", StringComparison.Ordinal);
                        var stepClip = isThruster ? (TitanAudioSynth.ClipThrusterStep ?? TitanAudioSynth.GetStepClip(half)) : TitanAudioSynth.GetStepClip(half);
                        PlayClip(stepClip, 0.52f, UnityEngine.Random.Range(0.96f, 1.04f));
                    }
                }
                else
                {
                    _remotePrevStepHalf = -1;
                }

                if (jetOn)
                {
                    _remoteJetTrailTick -= dt;
                    if (_remoteJetTrailTick <= 0f)
                    {
                        _remoteJetTrailTick = 0.045f;
                        var qMr = GetQuadMeshRenderer();
                        int layer = qMr != null ? qMr.gameObject.layer : 0;
                        int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
                        int aboveOrd = (qMr != null ? qMr.sortingOrder : 100) + 2;
                        Vector2 rear = GetFootGroundCenterWorld2D() - _legDirWorld2D * 0.55f;
                        TitanMechVfx.EmitJetLeapPlume(this.Pointer, rear, _vehicle.transform.position.z, _legDirWorld2D, layer, sortId, aboveOrd, sortId);
                    }
                }

                MoveStateLabel = engOn ? "远程联机同步" : "引擎已熄火";
                _forceRenderDirty = true;
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal void PlayRemoteCombatAction(string actKind, float p1, float p2, float p3, float p4, float p5)
        {
            if (!_bound || _vehicle == null || string.IsNullOrEmpty(actKind)) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var qMr = GetQuadMeshRenderer();
            int layer = qMr != null ? qMr.gameObject.layer : 0;
            int sortId = qMr != null ? qMr.sortingLayerID : 195132465;
            int baseOrd = qMr != null ? qMr.sortingOrder : 100;
            float wz = _vehicle.transform.position.z;

            if (actKind == "vulcan")
            {
                Vector2 muzzle = new Vector2(p1, p2);
                Vector2 dir = new Vector2(p3, p4);
                if (dir.sqrMagnitude < 1e-4f) dir = _torsoDirWorld2D;
                dir.Normalize();
                _recoilOffset = 0.11f;
                _isFiringUiTimer = 0.14f;
                try { FactoryMechEffects.Tracer(muzzle, muzzle + dir * 24f, _vehicle.ZLevel); } catch { }
                EmitVulcanMuzzleAndImpactVfx(muzzle, dir, muzzle + dir * 24f, false);
                PlayVulcanShotClip(TitanAudioSynth.NextVulcanClip(), 0.70f, UnityEngine.Random.Range(0.97f, 1.03f));
                return;
            }

            if (actKind == "railgun")
            {
                Vector2 start = new Vector2(p1, p2);
                Vector2 dir = new Vector2(p3, p4);
                if (dir.sqrMagnitude < 1e-4f) dir = _torsoDirWorld2D;
                dir.Normalize();
                float cr = Mathf.Clamp01(p5);
                Vector2 end = start + dir * Mathf.Lerp(26f, 46f, cr);
                _recoilOffset = Mathf.Lerp(0.11f, 0.24f, cr);
                _isFiringUiTimer = 0.22f;
                TitanMechVfx.SpawnRailgunBeamFx(this.Pointer, start, end, wz, layer, sortId, baseOrd, sortId);
                EmitVulcanMuzzleAndImpactVfx(start, dir, end, false);
                AudioClip railClip = cr < 0.35f
                    ? (TitanAudioSynth.ClipRailgunFireLow ?? TitanAudioSynth.ClipRailgunShot)
                    : (cr < 0.85f ? (TitanAudioSynth.ClipRailgunFireMid ?? TitanAudioSynth.ClipRailgunShot) : (TitanAudioSynth.ClipRailgunFireMax ?? TitanAudioSynth.ClipRailgunShot));
                PlayClip(railClip ?? TitanAudioSynth.ClipGrenadeBlast, 0.74f, UnityEngine.Random.Range(0.97f, 1.03f));
                return;
            }

            if (actKind == "flamer")
            {
                Vector2 muzzle = new Vector2(p1, p2);
                Vector2 dir = new Vector2(p3, p4);
                if (dir.sqrMagnitude < 1e-4f) dir = _torsoDirWorld2D;
                dir.Normalize();
                _recoilOffset = 0.05f;
                _isFiringUiTimer = 0.16f;
                TitanMechVfx.SpawnFlamerStreamFx(this.Pointer, muzzle, dir, 9.5f, wz, layer, sortId, baseOrd, sortId);
                if (!_flamerFiringActive)
                {
                    _flamerFiringActive = true;
                    PlayClip(TitanAudioSynth.ClipFlamerIgnite ?? TitanAudioSynth.ClipFlamerLoop, 0.65f, UnityEngine.Random.Range(0.96f, 1.04f));
                }
                _flamerStopHoldTimer = 0.20f;
                return;
            }

            if (actKind == "left_grenade" || actKind == "left_acid_mortar" || actKind == "left_swarm")
            {
                int count = Mathf.Clamp(Mathf.RoundToInt(p3), 1, 16);
                _salvoAimWorld2D = new Vector2(p1, p2);
                _pendingSalvoKind = actKind;
                _pendingSalvoVisualOnly = true;
                _pendingSalvoTotal = count;
                _pendingSalvoShots = count;
                _salvoShotTimer = 0f;
                return;
            }

            if (actKind == "emp")
            {
                TriggerEmpShieldSkill(gc, player, visualOnly: true);
                return;
            }

            if (actKind == "stomp_fx")
            {
                Vector2 stompPos = new Vector2(p1, p2);
                TriggerStompDistortionShockwave(gc, stompPos);
                TitanMechVfx.SpawnStompCraterAndDust(this.Pointer, stompPos, wz, layer, sortId, baseOrd - 2, baseOrd + 3);
                PlayClip(TitanAudioSynth.ClipShockwaveStomp, 0.78f, 1.0f);
                return;
            }

            if (actKind == "rhino_charge")
            {
                Vector2 stompPos = _vehicle.transform.position;
                TitanMechVfx.SpawnStompCraterAndDust(this.Pointer, stompPos, wz, layer, sortId, baseOrd - 2, baseOrd + 3);
                PlayClip(TitanAudioSynth.ClipRhinoCharge ?? TitanAudioSynth.ClipShockwaveStomp, 0.82f, 1.0f);
                return;
            }

            if (actKind == "jet_leap")
            {
                Vector2 dir = new Vector2(p1, p2);
                if (dir.sqrMagnitude < 1e-4f) dir = _legDirWorld2D;
                Vector2 rear = GetFootGroundCenterWorld2D() - dir.normalized * 0.55f;
                TitanMechVfx.EmitJetLeapPlume(this.Pointer, rear, wz, dir.normalized, layer, sortId, baseOrd + 4, sortId);
                PlayClip(TitanAudioSynth.ClipThrusterLeap ?? TitanAudioSynth.ClipGrenadeLaunch, 0.84f, 1.0f);
                return;
            }

            if (actKind == "titanfall_fx")
            {
                ExecuteTitanfallLandingImpact(new Vector2(p1, p2), visualOnly: true);
                return;
            }
        }

        [HideFromIl2Cpp]
        internal void ApplyRemoteTeleportSnap(Vector2 pos, int zLevel)
        {
            if (!_bound || _vehicle == null) return;
            _applyingNetState = true;
            try
            {
                if (_vehicle.vehicleCollisionHandler != null)
                {
                    var hTf = _vehicle.vehicleCollisionHandler.transform;
                    hTf.position = new Vector3(pos.x, pos.y, hTf.position.z);
                    _vehicle.vehicleCollisionHandler.m_lastTickPosValid = false;
                }
                if (_vehicle.m_rigidbody != null)
                {
                    _vehicle.m_rigidbody.position = pos;
                    _vehicle.m_rigidbody.rotation = 0f;
                    _vehicle.m_rigidbody.velocity = Vector2.zero;
                    _vehicle.m_rigidbody.angularVelocity = 0f;
                }
                _vehicle.transform.position = new Vector3(pos.x, pos.y, _vehicle.transform.position.z);
                if (_vehicle.vehicleQuadObj != null)
                {
                    var qTf = _vehicle.vehicleQuadObj.transform;
                    qTf.position = new Vector3(pos.x, pos.y, qTf.position.z);
                }
                _vehicle.lastSanePosition = _vehicle.transform.position;
                _vehicle.lastStepSpeed = 0f;
                _vehicle.physicsAnomalyStreak = 0;
                if (_vehicle.vehicleData != null)
                {
                    _vehicle.vehicleData.coordinateX = pos.x;
                    _vehicle.vehicleData.coordinateY = pos.y;
                    _vehicle.vehicleData.eularAngleZ = 0f;
                    _vehicle.vehicleData.zLevel = (sbyte)zLevel;
                }
                try { _vehicle.SetVehicleChunk(); } catch { }
                try { _vehicle.ApplyLayerVisibility(); } catch { }
                try { _vehicle.MarkVehicleVisualDirty(4); } catch { }
                _forceRenderDirty = true;
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal bool ApplyRemoteCustomPaintPartPng(string paintUid, string partId, byte[] pngBytes, bool removeLayer)
        {
            if (!_bound || Loadout == null || string.IsNullOrEmpty(partId)) return false;
            _applyingNetState = true;
            try
            {
                if (!string.IsNullOrEmpty(paintUid))
                {
                    Loadout.PaintUid = TitanPaintPersistence.SanitizeSegment(paintUid, Loadout.PaintUid ?? "net");
                    _loadedCustomPaintUid = "";
                }
                string uid = Loadout.PaintUid ?? "";
                if (removeLayer || pngBytes == null || pngBytes.Length < 16)
                {
                    _customPartLayers.Remove(partId);
                    _attemptedDiskPaintParts.Remove(partId);
                    if (!string.IsNullOrEmpty(uid))
                        TitanPaintPersistence.DeletePartLayerPng(uid, partId);
                }
                else
                {
                    if (string.IsNullOrEmpty(uid))
                    {
                        uid = TitanPaintPersistence.GeneratePaintUid();
                        Loadout.PaintUid = uid;
                    }
                    string path = TitanPaintPersistence.GetPartPaintFilePath(uid, partId, createDir: true);
                    if (string.IsNullOrEmpty(path)) return false;
                    string tmp = path + ".tmp";
                    System.IO.File.WriteAllBytes(tmp, pngBytes);
                    System.IO.File.Copy(tmp, path, true);
                    System.IO.File.Delete(tmp);
                    _customPartLayers.Remove(partId);
                    _attemptedDiskPaintParts.Remove(partId);
                }

                EnsureCustomPaintLayersLoadedFromDisk();
                RebuildCustomPaintTexturesForCurrentLoadout();
                RefreshAtlasTexture();
                if (TitanNetSync.IsHost())
                    MarkLoadoutDirtyAndPersist();
                _forceRenderDirty = true;
                _vehicle?.MarkVehicleVisualDirty(4);
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning($"[TitanNetSync] 应用远端自定义涂装图层失败 ({partId}): {ex.Message}");
                return false;
            }
            finally
            {
                _applyingNetState = false;
            }
        }

        [HideFromIl2Cpp]
        internal void RefreshLocalizedTexts()
        {
            if (Loadout != null && _vehicle?.vehicleData?.inventoryData != null)
            {
                _vehicle.vehicleData.inventoryData.inventoryTitleName = TitanModularCatalog.BuildMechCargoTitle(Loadout);
            }
        }
    }
}
