using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    public sealed class RvVehicleAttachment : MonoBehaviour
    {
        private static readonly Dictionary<IntPtr, RvVehicleAttachment> ActiveByVehiclePtr = new Dictionary<IntPtr, RvVehicleAttachment>();

        private BasicVehicle _vehicle;
        private RvKind _kind;
        private string _uid;
        private bool _bound;

        private readonly List<Renderer> _origCarRenderers = new List<Renderer>(16);
        private Rv3DMeshRig _rig;
        private RenderTexture _rvRt;
        private Material _quadMat;
        private float _origOrtho = 2.6f;
        private float _targetOrtho = 3.8f;
        private Vector3 _origQuadScale = Vector3.one;
        private Vector3 _targetQuadScale = Vector3.one;
        private Vector3 _origCamLocalPos = Vector3.zero;
        private Vector3 _targetCamLocalPos = new Vector3(10f, 10f, 0f);
        private int _rvRenderLayer = 19;
        private Transform _modelTf;
        private bool _chassisScaledApplied;
        private bool _lastRigHeadlightsOn;
        private Vector2 _lastWheelWorldPos;
        private bool _hasLastWheelWorldPos;

        private float _lastSolarSaveTime;
        private string _lastObservedVdCustomName = "";
        private RectInt _lastSnapshotBounds;
        private bool _hasSnapshotBounds;
        private bool _snapshotInProgress;
        private readonly Dictionary<int, RvDirectionalSpriteSet> _ownedOfficialSpraySets = new Dictionary<int, RvDirectionalSpriteSet>(4);
        private Color32[] _diy3DLayerPixels;
        private int _diy3DTexWidth;
        private int _diy3DTexHeight;
        private bool _diy3DLoadedFromDisk;
        private Texture2D _ownedDiyTexOff;
        private Texture2D _ownedDiyTexOn;
        private Texture2D _ownedDiyOverlayTex;
        private Color32[] _diyCompositeScratch;
        private string _lastDiyCompositedPaintId = "";
        private bool _lastDiyCompositedShade = true;
        private bool _diyTexturesDirty;
        private bool _diyOverlayDirty = true;

        private bool _diyTurretLoadedFromDisk;
        private Color32[] _diyTurretLayerPixels;
        private int _diyTurretTexWidth;
        private int _diyTurretTexHeight;
        private Texture2D _ownedTurretTex;
        private Color32[] _diyTurretBaseScratch;
        private Color32[] _diyTurretCompScratch;
        private string _lastTurretPaintId = "";
        private bool _lastTurretShade = true;
        private bool _diyTurretDirty;

        private struct IsolatedMeshEntry
        {
            public RvVehicleAttachment Rv;
            public MeshRenderer Mr;
        }
        private static readonly List<IsolatedMeshEntry> _isoHiddenRenderers = new List<IsolatedMeshEntry>(32);

        internal bool IsRemoteAutopilotActive;
        internal bool IsManualRcDrivingActive;
        internal float RcThrottle;
        internal float RcSteer;
        internal bool RcHandbrake;
        internal string RemoteAutopilotGoalLabel = "";
        private float _savedDriverlessSpeedCeiling = -1f;
        private float _rcIdleSince = -1f;
        private float _nextRemoteEngineRetryAt = -10f;
        private float _nextPersistPosSyncAt = -10f;
        private float _lastHornAt = -10f;
        private float _quadAlpha = 1f;
        private bool _autopilotConfigured;

        private GameObject _hullColGo;
        private BoxCollider2D _hullBoxCol;
        private GameObject _slideColLeftGo;
        private BoxCollider2D _slideColLeft;
        private GameObject _slideColRightGo;
        private BoxCollider2D _slideColRight;
        private bool _hasSavedOrigQuadSort;
        private int _origQuadSortOrder;
        private int _origQuadSortLayerId;
        private bool _origCapRecorded;
        private Vector2 _origCapSize;
        private Vector2 _origCapOffset;
        private bool _origCapHoriz;
        private Vector2 _origVehicleSize;
        private bool _lastAppliedCapExt;
        private Vector2 _lastSyncedHullCenter;
        private float _lastSyncedHullAngleDeg;
        private Vector2 _lastSyncedHullSize;
        private Vector2 _lastSyncedSlideLCenter;
        private float _lastSyncedSlideLAngleDeg;
        private Vector2 _lastSyncedSlideLSize;
        private Vector2 _lastSyncedSlideRCenter;
        private float _lastSyncedSlideRAngleDeg;
        private Vector2 _lastSyncedSlideRSize;
        private bool _hullIgnoredForLocalPlayer;
        private Collider2D _lastIgnoredPlayerCol;
        private Collider2D[] _cachedVehicleCols;
        private readonly HashSet<Collider2D> _ignoredAllyCols = new HashSet<Collider2D>();
        private float _nextAllyColSyncAt = -10f;
        private static readonly HashSet<Collider2D> _allyColDesiredScratch = new HashSet<Collider2D>();
        private static readonly List<Collider2D> _allyColRemoveScratch = new List<Collider2D>(16);

        private int _rvVisualDirtyFrames = 8;
        private Vector3 _lastRenderVehiclePos;
        private float _lastRenderVehicleRotZ;
        private float _lastRenderSlideProgress = -1f;
        private float _lastRenderDoorDeg = -1f;
        private bool _hasRenderBaseline;
        private bool _lastHadDriver;
        private float _nextStaticEnforceAt;

        private bool _extPowerLowBattPaused;
        private int _extPendingDeviceCount;
        private float _extPendingRatedWatts;
        private float _extPendingDrainWatts;
        internal int ExternalExportDeviceCount;
        internal float ExternalExportRatedWatts;

        internal bool IsBaseGridCharging;
        internal float CurrentGridChargeWatts;
        internal bool IsEmergencyFuelGenActive;
        internal float CurrentFuelGenWatts;
        internal float TotalGenerationWatts
        {
            [HideFromIl2Cpp]
            get => CurrentSolarWatts + CurrentGridChargeWatts + CurrentFuelGenWatts;
        }
        private float _nextGridProbeAt = -10f;
        private bool _cachedHasLiveBaseGrid;
        private float _cachedBaseGridMaxW;

        private float _nextZombieGuardAt = -10f;

        private float _plowZeroDamageUntil = -10f;
        private float _nextPlowSweepAt = -10f;
        private float _nextPlowIdClearAt = -10f;
        private float _lastPlowBrokenToastAt = -99f;
        private readonly HashSet<int> _recentlyPlowedToIds = new HashSet<int>();
        private static Il2CppReferenceArray<Collider2D> _plowColliderIlBuf;
        private readonly List<(TerrainObject To, Vector2 Dir)> _deferredPlowQueue = new List<(TerrainObject, Vector2)>(8);

        internal static RvVehicleAttachment ActiveArcFurnacePanelRv;

        private InventoryData _arcFurnaceInputInv;
        private InventoryData _arcFurnaceOutputInv;
        private bool _arcInvsLoaded;
        private float _arcLastInGameTime = -1f;
        private float _arcLastSaveTime = -10f;
        private float _arcNextTitleRefreshAt = -1f;
        private bool _arcOutputFullNotified;
        private GameObject _arcCraftStationGo;
        internal bool IsArcFurnaceActiveNow;
        internal bool IsArcFurnaceLowBattPaused;

        [HideFromIl2Cpp]
        internal float GetArcFurnaceDrainWatts() =>
            IsArcFurnaceActiveNow
                ? RvCatalogAndAssets.GetArcFurnaceRatedWatts(Record != null ? Record.ArcFurnaceTier : 0)
                : 0f;
        internal float ExternalExportBatteryDrainWatts;

        public RvPersistentRecord Record
        {
            [HideFromIl2Cpp]
            get;
            [HideFromIl2Cpp]
            private set;
        }

        public BasicVehicle Vehicle
        {
            [HideFromIl2Cpp]
            get => _vehicle;
        }

        public RvKind Kind
        {
            [HideFromIl2Cpp]
            get => _kind;
        }

        public string Uid
        {
            [HideFromIl2Cpp]
            get => _uid;
        }

        internal Rv3DMeshRig Rig
        {
            [HideFromIl2Cpp]
            get => _rig;
        }

        internal RenderTexture RvRenderTexture
        {
            [HideFromIl2Cpp]
            get => _rvRt;
        }

        internal Rv3DCabinController CabinCtrl
        {
            [HideFromIl2Cpp]
            get;
            [HideFromIl2Cpp]
            private set;
        }

        internal Rv3DFurnitureManager FurnitureMgr
        {
            [HideFromIl2Cpp]
            get;
            [HideFromIl2Cpp]
            private set;
        }

        internal string RvUid
        {
            [HideFromIl2Cpp]
            get => _uid;
        }

        [HideFromIl2Cpp]
        internal MeshRenderer GetQuadMeshRendererPublic() => GetQuadMeshRenderer();

        internal float EffectiveMaxBatteryWh
        {
            [HideFromIl2Cpp]
            get
            {
                if (Record == null) return 0f;
                float bonus = FurnitureMgr != null ? FurnitureMgr.CountInverterCabinets() * 300f : 0f;
                return Record.MaxBatteryWh + bonus;
            }
        }

        internal static void RefreshAllRvsLocalization()
        {
            foreach (var rv in ActiveByVehiclePtr.Values)
            {
                if (rv == null || rv._vehicle == null) continue;
                try
                {
                    var vd = rv._vehicle.vehicleData;
                    if (vd != null && vd.inventoryData != null && !rv.HasCustomName)
                    {
                        vd.inventoryData.inventoryTitleName = rv.GetDisplayTitle();
                    }
                    rv.FurnitureMgr?.SyncAllVisualsAndAnchors(rv.CabinCtrl != null && rv.CabinCtrl.IsLocalInsideOrRoof);
                }
                catch { }
            }
        }

        public RvParkedEnclosure Enclosure
        {
            [HideFromIl2Cpp]
            get => null;
        }

        public bool IsParked
        {
            [HideFromIl2Cpp]
            get => false;
        }

        public float CurrentSolarWatts
        {
            [HideFromIl2Cpp]
            get;
            [HideFromIl2Cpp]
            private set;
        }

        public RvVehicleAttachment(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static bool TryGet(BasicVehicle v, out RvVehicleAttachment att)
        {
            att = null;
            if (v == null) return false;
            if (ActiveByVehiclePtr.TryGetValue(v.Pointer, out att) && att != null && att.gameObject != null)
                return true;
            att = null;
            return false;
        }

        [HideFromIl2Cpp]
        internal static void PruneAndCollect(List<RvVehicleAttachment> results)
        {
            results.Clear();
            List<IntPtr> dead = null;
            foreach (var kv in ActiveByVehiclePtr)
            {
                var att = kv.Value;
                if (att == null || att.gameObject == null || att._vehicle == null || att._vehicle.gameObject == null)
                {
                    dead ??= new List<IntPtr>();
                    dead.Add(kv.Key);
                    continue;
                }
                results.Add(att);
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++) ActiveByVehiclePtr.Remove(dead[i]);
            }
        }

        [HideFromIl2Cpp]
        internal void BindVehicle(BasicVehicle vehicle, string uid, RvKind kind, bool wreckedDefault = false)
        {
            if (_bound && _vehicle == vehicle) return;

            _vehicle = vehicle;
            _uid = uid;
            _kind = kind;
            ActiveByVehiclePtr[vehicle.Pointer] = this;

            RvStatePersistence.EnsureLoadedForCurrentWorld();
            Record = RvStatePersistence.GetOrCreateRecord(uid, kind, wreckedDefault);
            Record.KindInt = (int)kind;
            Record.RecalculateCapacities();
            RvStatePersistence.MigrateLegacyV1RecordIfNeeded(Record, _vehicle);

            // Bidirectional sync between persisted CustomName and host VehicleData.customName
            var initVd = _vehicle.vehicleData;
            if (initVd != null)
            {
                string recName = (Record.CustomName ?? "").Trim();
                string vdName = (initVd.customName ?? "").Trim();
                if (!string.IsNullOrEmpty(recName))
                {
                    if (!string.Equals(vdName, recName, StringComparison.Ordinal))
                        initVd.customName = recName;
                }
                else if (!string.IsNullOrEmpty(vdName))
                {
                    Record.CustomName = vdName;
                }
                _lastObservedVdCustomName = initVd.customName ?? "";
            }

            ConfigureVehicleMetaAndTrunk(wreckedDefault);
            if (_vehicle?.vehicleData?.inventoryData != null)
            {
                RvCatalogAndAssets.EnsureRemoteItemGridSafety(_vehicle.vehicleData.inventoryData, GameController.instance?.playerCharacter);
            }
            EnsureNativeAutopilotConfigured();
            Build3DRvAndFrameCamera();

            CabinCtrl = new Rv3DCabinController(this);
            FurnitureMgr = new Rv3DFurnitureManager(this);
            FurnitureMgr.RebuildAllFromRecord();

            EnforceRendererState();

            _bound = true;
            _lastSolarSaveTime = Time.unscaledTime;

            try
            {
                if (_vehicle.vehicleData != null && VehiclePaintRenderer.HasAnyPaint(_vehicle.vehicleData))
                {
                    _vehicle.RefreshVehiclePaint();
                    SyncOfficialVehiclePaint();
                }
            }
            catch { }

            SyncTelemetrySnapshotToRecord();
            _vehicle.MarkVehicleVisualDirty(6);
        }

        [HideFromIl2Cpp]
        internal void MarkRvCameraDirty(int frames = 6)
        {
            if (frames > _rvVisualDirtyFrames) _rvVisualDirtyFrames = frames;
            try { _vehicle?.MarkVehicleVisualDirty(frames); } catch { }
        }

        public void Update()
        {
            try
            {
                if (!_bound || _vehicle == null || Record == null) return;

                TickRemoteDrivingSafety();
                TickTelemetrySnapshotSync(force: false);
                if (_vehicle.isInScreen)
                {
                    float slideProg = CabinCtrl != null ? CabinCtrl.SlideOutProgress : 0f;
                    float doorDeg = CabinCtrl != null ? CabinCtrl.DoorCurrentDeg : 0f;
                    bool dualLayerNow = CabinCtrl != null && CabinCtrl.ShouldUseDualLayerNow;
                    Vector3 curPos = _vehicle.transform.position;
                    float curRotZ = _vehicle.transform.eulerAngles.z;

                    bool hasDriver = _vehicle.driverCharacterController != null;
                    bool driverChanged = hasDriver != _lastHadDriver;
                    bool driverActivelyControlling = hasDriver && (Mathf.Abs(_vehicle.accelerationFloat) > 0.01f || Mathf.Abs(_vehicle.steeringFloat) > 0.01f);

                    bool needsLiveRender =
                        !_hasRenderBaseline ||
                        _rvVisualDirtyFrames > 0 ||
                        _vehicle.vehicleCameraRenderFrames > 0 ||
                        driverChanged ||
                        driverActivelyControlling ||
                        IsRemoteAutopilotActive ||
                        IsManualRcDrivingActive ||
                        Mathf.Abs(_vehicle.speedFloat) > 0.05f ||
                        _vehicle.realVelocity.sqrMagnitude > 0.002f ||
                        (curPos - _lastRenderVehiclePos).sqrMagnitude > 0.0001f ||
                        Mathf.Abs(Mathf.DeltaAngle(curRotZ, _lastRenderVehicleRotZ)) > 0.05f ||
                        IsVehicleHeadlightsOn() != _lastRigHeadlightsOn ||
                        dualLayerNow ||
                        Mathf.Abs(slideProg - _lastRenderSlideProgress) > 0.002f ||
                        Mathf.Abs(doorDeg - _lastRenderDoorDeg) > 0.05f ||
                        RvRoofTurretSystem.IsLocalInTurretOf(this);

                    if (needsLiveRender)
                    {
                        EnforceRendererState(true);
                        _lastRenderVehiclePos = curPos;
                        _lastRenderVehicleRotZ = curRotZ;
                        _lastRenderSlideProgress = slideProg;
                        _lastRenderDoorDeg = doorDeg;
                        _lastHadDriver = hasDriver;
                        _hasRenderBaseline = true;
                        if (_rvVisualDirtyFrames > 0) _rvVisualDirtyFrames--;
                    }
                    else
                    {
                        _lastHadDriver = hasDriver;
                        var cam = _vehicle.vehicleCamera;
                        bool camNeedsSleep = cam != null && cam.enabled && !dualLayerNow && _vehicle.vehicleCameraRenderFrames <= 0;
                        float nowUnscaled = Time.unscaledTime;
                        if (camNeedsSleep || nowUnscaled >= _nextStaticEnforceAt)
                        {
                            EnforceRendererState(false);
                            _nextStaticEnforceAt = nowUnscaled + 0.75f;
                        }
                    }
                }
                else
                {
                    bool dualLayerNow = CabinCtrl != null && CabinCtrl.ShouldUseDualLayerNow;
                    var cam = _vehicle.vehicleCamera;
                    if (cam != null && cam.enabled && !dualLayerNow &&
                        _vehicle.driverCharacterController == null &&
                        !IsRemoteAutopilotActive && !IsManualRcDrivingActive)
                    {
                        cam.enabled = false;
                    }
                }
                UpdateRigWheels(Time.deltaTime);

                if (FurnitureMgr != null && FurnitureMgr.HasPendingSpawns)
                    FurnitureMgr.TickIncrementalSpawn(3);

                var player = GameController.instance?.playerCharacter;
                bool blocking = Time.timeScale <= 0.001f || RvManager.IsVanillaBlockingUIOpen();
                CabinCtrl?.TickUpdate(Time.deltaTime, player, blocking);
                FurnitureMgr?.Tick(Time.deltaTime, player, CabinCtrl != null && CabinCtrl.IsLocalInsideCabin);
                UpdateDrivingQuadOcclusion();

                TickZombieAntiIntrusion();
                TickFrontPlowSweep();
                TickArcFurnace(Time.deltaTime);
                TickWaterAndSolar(Time.deltaTime);

                // Sync back if player renamed RV via vanilla LootInventoryPanel header pencil
                if (_vehicle.vehicleData != null)
                {
                    string curVdName = _vehicle.vehicleData.customName ?? "";
                    if (!string.Equals(curVdName, _lastObservedVdCustomName, StringComparison.Ordinal))
                    {
                        _lastObservedVdCustomName = curVdName;
                        string trimmed = curVdName.Trim();
                        Record.CustomName = trimmed;
                        if (_vehicle.vehicleData.inventoryData != null)
                            _vehicle.vehicleData.inventoryData.inventoryTitleName = GetDisplayTitle();
                        FurnitureMgr?.SyncAllVisualsAndAnchors(CabinCtrl != null && CabinCtrl.IsLocalInsideOrRoof);
                        RvStatePersistence.SaveCurrentWorld();
                    }
                }
            }
            catch { }
        }

        public void LateUpdate()
        {
            try
            {
                if (!_bound || _vehicle == null || Record == null) return;
                EnsureAndSyncExteriorHullColliders();
                var player = GameController.instance?.playerCharacter;
                CabinCtrl?.TickLateUpdate(player);
                RvRoofTurretSystem.TickLateUpdateWorldSync(this);
            }
            catch { }
        }

        public void OnDestroy()
        {
            try
            {
                SyncTelemetrySnapshotToRecord();
                RvRoofTurretSystem.OnVehicleDisposed(this);
                DisposeOwnedOfficialSpraySets();
                DisposeOwnedDiy3DTextures();
                DisposeOwnedDiyTurretTexture();
                if (_vehicle != null) ActiveByVehiclePtr.Remove(_vehicle.Pointer);
                FurnitureMgr?.FlushAllRuntimeInventoriesToRecord();
                FlushArcFurnaceToRecord();
                if (ActiveArcFurnacePanelRv == this)
                {
                    ActiveArcFurnacePanelRv = null;
                    DisableCustomArcPickers();
                }
                if (_arcCraftStationGo != null) Destroy(_arcCraftStationGo);
                _arcCraftStationGo = null;
                FurnitureMgr?.Dispose();
                FurnitureMgr = null;
                CabinCtrl?.Dispose();
                CabinCtrl = null;
                ClearAllExteriorHullAllyIgnores();
                _rig?.Dispose();
                _rig = null;
                if (_hullColGo != null) Destroy(_hullColGo);
                if (_slideColLeftGo != null) Destroy(_slideColLeftGo);
                if (_slideColRightGo != null) Destroy(_slideColRightGo);
                _hullColGo = null;
                _hullBoxCol = null;
                _slideColLeftGo = null;
                _slideColLeft = null;
                _slideColRightGo = null;
                _slideColRight = null;
                if (_rvRt != null) Destroy(_rvRt);
                if (_quadMat != null) Destroy(_quadMat);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void ConfigureVehicleMetaAndTrunk(bool wreckedDefault)
        {
            var vd = _vehicle.vehicleData;
            if (vd == null) return;

            string titleCn = GetDisplayTitle();
            if (vd.inventoryData != null)
            {
                vd.inventoryData.inventoryId = RvStatePersistence.MakeInventoryId(_uid, _kind);
                vd.inventoryData.inventoryTitleName = titleCn;
                int wantW = _kind == RvKind.HeavyExpandable ? 26 : 20;
                int wantH = _kind == RvKind.HeavyExpandable ? 36 : 28;
                if (vd.inventoryData.inventorySizeX < wantW) vd.inventoryData.inventorySizeX = wantW;
                if (vd.inventoryData.inventorySizeY < wantH) vd.inventoryData.inventorySizeY = wantH;
                vd.inventoryData.SetOccupyDataDirty();

                // Ship every non-wrecked RV with a physical Remote Control item in trunk if player doesn't carry one yet
                if (!wreckedDefault)
                {
                    try
                    {
                        RvCatalogAndAssets.EnsureRemoteItemRegistered();
                        var player = GameController.instance?.playerCharacter;
                        if (!RvCatalogAndAssets.InventoryContainsRemote(vd.inventoryData) &&
                            !RvCatalogAndAssets.PlayerHasRemoteItem(player))
                        {
                            var im = ItemManager.instance;
                            var attr = im != null ? im.FindItemAttrById(RvCatalogAndAssets.REMOTE_ITEM_ID) : null;
                            if (attr != null)
                            {
                                var remote = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                                remote.itemId = RvCatalogAndAssets.REMOTE_ITEM_ID;
                                remote.itemNumberFloat = 1f;
                                remote.durability = 100f;
                                vd.inventoryData.AddItem(remote, false);
                                vd.inventoryData.SetOccupyDataDirty();
                            }
                        }
                    }
                    catch { }
                }
            }

            float maxHp = _kind == RvKind.HeavyExpandable ? 3600f : 2200f;
            float maxFuel = _kind == RvKind.HeavyExpandable ? 160f : 100f;
            vd.vehicleFuelTankSize = Mathf.Max(vd.vehicleFuelTankSize, maxFuel);
            _vehicle.vehicleFuelTankSize = vd.vehicleFuelTankSize;
            if (!wreckedDefault && _vehicle.fuelTankData != null && _vehicle.fuelTankData.fuel < 5f)
            {
                _vehicle.fuelTankData.fuel = _vehicle.vehicleFuelTankSize * 0.85f;
            }

            if (_vehicle.bodyworkData != null)
            {
                _vehicle.bodyworkData.maxhp = maxHp;
                if (wreckedDefault && _vehicle.bodyworkData.hp > maxHp * 0.45f)
                    _vehicle.bodyworkData.hp = maxHp * (_kind == RvKind.HeavyExpandable ? 0.22f : 0.36f);
                else if (!wreckedDefault && _vehicle.bodyworkData.hp <= 0f)
                    _vehicle.bodyworkData.hp = maxHp;
                _vehicle.vehicleBodyWorkHP = _vehicle.bodyworkData.hp;
            }
        }

        [HideFromIl2Cpp]
        internal string GetDefaultModelTitle() => RvPaintThemes.GetDefaultModelTitle(_kind);

        [HideFromIl2Cpp]
        internal string GetShortModelTitle() => RvPaintThemes.GetShortModelTitle(_kind);

        [HideFromIl2Cpp]
        internal string GetCustomName()
        {
            string rn = Record?.CustomName;
            if (!string.IsNullOrWhiteSpace(rn)) return rn.Trim();
            string vn = _vehicle?.vehicleData?.customName;
            if (!string.IsNullOrWhiteSpace(vn)) return vn.Trim();
            return "";
        }

        internal bool HasCustomName
        {
            [HideFromIl2Cpp]
            get => !string.IsNullOrWhiteSpace(GetCustomName());
        }

        [HideFromIl2Cpp]
        internal string GetDisplayTitle()
        {
            string cn = GetCustomName();
            return !string.IsNullOrEmpty(cn) ? cn : GetDefaultModelTitle();
        }

        [HideFromIl2Cpp]
        internal string GetShortDisplayTitle()
        {
            string cn = GetCustomName();
            return !string.IsNullOrEmpty(cn) ? cn : GetShortModelTitle();
        }

        [HideFromIl2Cpp]
        internal string GetCurrentPaintId() => RvPaintThemes.NormalizeId(Record?.PaintId);

        [HideFromIl2Cpp]
        internal bool SetCustomName(string rawName, out string msg)
        {
            msg = "";
            if (!_bound || Record == null || _vehicle == null)
            {
                msg = RvL10n.L("房车尚未就绪，暂时无法改名", "房車尚未就緒，暫時無法改名", "RV not ready to rename");
                return false;
            }

            string cleaned = (rawName ?? "").Replace("\r", "").Replace("\n", "").Replace("\t", "").Trim();
            if (cleaned.Length > 16)
                cleaned = cleaned.Substring(0, 16);

            Record.CustomName = cleaned;
            _lastObservedVdCustomName = cleaned;

            var vd = _vehicle.vehicleData;
            if (vd != null)
            {
                vd.customName = cleaned;
                if (vd.inventoryData != null)
                    vd.inventoryData.inventoryTitleName = GetDisplayTitle();
            }

            FurnitureMgr?.SyncAllVisualsAndAnchors(CabinCtrl != null && CabinCtrl.IsLocalInsideOrRoof);
            RvStatePersistence.SaveCurrentWorld();

            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.switchClickClip != null) ac.Play(ac.switchClickClip);
            }
            catch { }

            msg = string.IsNullOrEmpty(cleaned)
                ? RvL10n.L($"已恢复爱车默认名称：{GetDefaultModelTitle()}", $"已恢復愛車預設名稱：{GetDefaultModelTitle()}", $"Restored default RV name: {GetDefaultModelTitle()}")
                : RvL10n.L($"爱车已正式更名为「{cleaned}」！", $"愛車已正式更名為「{cleaned}」！", $"RV renamed to [{cleaned}]!");
            return true;
        }

        [HideFromIl2Cpp]
        internal bool SetPaintTheme(string paintId, out string msg)
        {
            msg = "";
            if (!_bound || Record == null || _vehicle == null)
            {
                msg = RvL10n.L("房车尚未就绪，暂时无法喷涂", "房車尚未就緒，暫時無法噴塗", "RV not ready for paint");
                return false;
            }

            string norm = RvPaintThemes.NormalizeId(paintId);
            var theme = RvPaintThemes.GetById(norm);
            Record.PaintId = theme.Id;

            SyncRigPaintState(theme.Id);
            try
            {
                if (_vehicle.vehicleData != null && VehiclePaintRenderer.HasAnyPaint(_vehicle.vehicleData))
                    _vehicle.RefreshVehiclePaint();
            }
            catch { }
            SyncOfficialVehiclePaint();
            RvStatePersistence.SaveCurrentWorld();
            RvPaintNetSync.BroadcastMetaOnly(this);

            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.switchClickClip != null) ac.Play(ac.switchClickClip);
            }
            catch { }

            msg = RvL10n.L(
                $"已为「{GetDisplayTitle()}」喷涂【{theme.GetName()}】涂装！（3D 车身漆面已实时换新）",
                $"已為「{GetDisplayTitle()}」噴塗【{theme.GetName()}】塗裝！（3D 車身漆面已即時換新）",
                $"Painted [{GetDisplayTitle()}] with [{theme.GetName()}]! (3D chassis updated)");
            return true;
        }

        [HideFromIl2Cpp]
        private void DisposeOwnedDiy3DTextures()
        {
            if (_ownedDiyTexOff != null) { Destroy(_ownedDiyTexOff); _ownedDiyTexOff = null; }
            if (_ownedDiyTexOn != null) { Destroy(_ownedDiyTexOn); _ownedDiyTexOn = null; }
            if (_ownedDiyOverlayTex != null) { Destroy(_ownedDiyOverlayTex); _ownedDiyOverlayTex = null; }
            _diyTexturesDirty = true;
            _diyOverlayDirty = true;
        }

        [HideFromIl2Cpp]
        private void DisposeOwnedDiyTurretTexture()
        {
            if (_ownedTurretTex != null) { Destroy(_ownedTurretTex); _ownedTurretTex = null; }
            _diyTurretDirty = true;
        }

        [HideFromIl2Cpp]
        private void EnsureDiyTurretLayerLoadedFromRecord()
        {
            if (_diyTurretLoadedFromDisk) return;
            _diyTurretLoadedFromDisk = true;
            _diyTurretLayerPixels = null;
            _diyTurretTexWidth = 0;
            _diyTurretTexHeight = 0;

            if (Record == null || string.IsNullOrEmpty(Record.Custom3DTurretPaintFile)) return;
            var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
            if (tb == null || tb.TexWidth <= 0 || tb.TexHeight <= 0) return;

            if (RvStatePersistence.LoadCustom3DPaintPng(Record.Custom3DTurretPaintFile, tb.TexWidth, tb.TexHeight, out var px) &&
                HasAnyNonZeroAlpha(px))
            {
                _diyTurretLayerPixels = px;
                _diyTurretTexWidth = tb.TexWidth;
                _diyTurretTexHeight = tb.TexHeight;
                _diyTurretDirty = true;
            }
        }

        [HideFromIl2Cpp]
        internal bool HasCustom3DTurretPaint()
        {
            EnsureDiyTurretLayerLoadedFromRecord();
            return _diyTurretLayerPixels != null && HasAnyNonZeroAlpha(_diyTurretLayerPixels);
        }

        [HideFromIl2Cpp]
        internal Color32[] CloneOrCreateDiyTurretLayerPixels(out int width, out int height)
        {
            EnsureDiyTurretLayerLoadedFromRecord();
            var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
            if (tb == null || tb.TexWidth <= 0 || tb.TexHeight <= 0)
            {
                width = 0;
                height = 0;
                return null;
            }
            width = tb.TexWidth;
            height = tb.TexHeight;
            int total = width * height;
            var copy = new Color32[total];
            if (_diyTurretLayerPixels != null && _diyTurretLayerPixels.Length == total)
                Array.Copy(_diyTurretLayerPixels, copy, total);
            return copy;
        }

        [HideFromIl2Cpp]
        internal bool ApplyAndPersistDiyTurretLayer(Color32[] layerPixels, int width, int height, bool realisticShading)
        {
            if (!_bound || Record == null) return false;
            var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
            if (tb == null || width != tb.TexWidth || height != tb.TexHeight) return false;

            _diyTurretLoadedFromDisk = true;
            Record.Custom3DPaintRealisticShade = realisticShading;

            if (!HasAnyNonZeroAlpha(layerPixels))
            {
                if (!string.IsNullOrEmpty(Record.Custom3DTurretPaintFile))
                {
                    RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DTurretPaintFile);
                    Record.Custom3DTurretPaintFile = "";
                }
                _diyTurretLayerPixels = null;
                _diyTurretTexWidth = 0;
                _diyTurretTexHeight = 0;
                DisposeOwnedDiyTurretTexture();
                SyncRigPaintState(GetCurrentPaintId(), false);
                MarkRvCameraDirty(6);
                RvStatePersistence.SaveCurrentWorld();
                return true;
            }

            string fileName = string.IsNullOrEmpty(Record.Custom3DTurretPaintFile)
                ? RvStatePersistence.MakeCustom3DTurretPaintFileName(_uid)
                : Record.Custom3DTurretPaintFile;
            if (!RvStatePersistence.SaveCustom3DPaintPng(fileName, layerPixels, width, height))
                return false;

            Record.Custom3DTurretPaintFile = fileName;
            _diyTurretLayerPixels = new Color32[layerPixels.Length];
            Array.Copy(layerPixels, _diyTurretLayerPixels, layerPixels.Length);
            _diyTurretTexWidth = width;
            _diyTurretTexHeight = height;
            _diyTurretDirty = true;

            SyncRigPaintState(GetCurrentPaintId(), false);
            MarkRvCameraDirty(6);
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        private void RebuildOwnedTurretTextureIfNeeded(string paintId)
        {
            var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
            if (tb == null || tb.DefaultPixels == null || tb.TexWidth <= 0 || tb.TexHeight <= 0) return;

            string normPaint = RvPaintThemes.NormalizeId(paintId);
            bool shade = Record == null || Record.Custom3DPaintRealisticShade;
            if (!_diyTurretDirty &&
                _ownedTurretTex != null &&
                string.Equals(_lastTurretPaintId, normPaint, StringComparison.Ordinal) &&
                _lastTurretShade == shade)
            {
                return;
            }

            int total = tb.TexWidth * tb.TexHeight;
            if (_diyTurretBaseScratch == null || _diyTurretBaseScratch.Length != total)
                _diyTurretBaseScratch = new Color32[total];
            if (_diyTurretCompScratch == null || _diyTurretCompScratch.Length != total)
                _diyTurretCompScratch = new Color32[total];

            bool isHeavy = _kind == RvKind.HeavyExpandable;
            Rv3DMeshBuilder.ComputeTurretThemeBasePixels(tb, isHeavy, normPaint, _diyTurretBaseScratch);
            Rv3DMeshBuilder.CompositeTurretDiyRegion(
                _diyTurretBaseScratch,
                _diyTurretLayerPixels,
                shade,
                _diyTurretCompScratch,
                tb.TexWidth,
                tb.TexHeight,
                0,
                0,
                tb.TexWidth - 1,
                tb.TexHeight - 1);

            if (_ownedTurretTex == null || _ownedTurretTex.width != tb.TexWidth || _ownedTurretTex.height != tb.TexHeight)
            {
                if (_ownedTurretTex != null) Destroy(_ownedTurretTex);
                _ownedTurretTex = new Texture2D(tb.TexWidth, tb.TexHeight, TextureFormat.RGBA32, false);
                _ownedTurretTex.name = $"ZedRV_TurretDIY_{_uid}";
                _ownedTurretTex.filterMode = FilterMode.Bilinear;
                _ownedTurretTex.wrapMode = TextureWrapMode.Clamp;
                _ownedTurretTex.hideFlags = HideFlags.HideAndDontSave;
            }

            _ownedTurretTex.SetPixels32((Il2CppStructArray<Color32>)_diyTurretCompScratch);
            _ownedTurretTex.Apply(false, false);
            _lastTurretPaintId = normPaint;
            _lastTurretShade = shade;
            _diyTurretDirty = false;
        }

        [HideFromIl2Cpp]
        private void EnsureDiy3DLayerLoadedFromRecord()
        {
            if (_diy3DLoadedFromDisk) return;
            _diy3DLoadedFromDisk = true;
            _diy3DLayerPixels = null;
            _diy3DTexWidth = 0;
            _diy3DTexHeight = 0;

            if (Record == null || string.IsNullOrEmpty(Record.Custom3DPaintFile)) return;
            var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
            if (bundle == null || bundle.TexWidth <= 0 || bundle.TexHeight <= 0) return;

            if (RvStatePersistence.LoadCustom3DPaintPng(Record.Custom3DPaintFile, bundle.TexWidth, bundle.TexHeight, out var px) &&
                HasAnyNonZeroAlpha(px))
            {
                _diy3DLayerPixels = px;
                _diy3DTexWidth = bundle.TexWidth;
                _diy3DTexHeight = bundle.TexHeight;
                _diyTexturesDirty = true;
                _diyOverlayDirty = true;
            }
        }

        [HideFromIl2Cpp]
        private static bool HasAnyNonZeroAlpha(Color32[] pixels)
        {
            if (pixels == null) return false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > 0) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal bool HasCustom3DPaint()
        {
            EnsureDiy3DLayerLoadedFromRecord();
            return _diy3DLayerPixels != null && HasAnyNonZeroAlpha(_diy3DLayerPixels);
        }

        [HideFromIl2Cpp]
        internal Color32[] CloneOrCreateDiy3DLayerPixels(out int width, out int height)
        {
            EnsureDiy3DLayerLoadedFromRecord();
            var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
            if (bundle == null || bundle.TexWidth <= 0 || bundle.TexHeight <= 0)
            {
                width = 0;
                height = 0;
                return null;
            }
            width = bundle.TexWidth;
            height = bundle.TexHeight;
            int total = width * height;
            var copy = new Color32[total];
            if (_diy3DLayerPixels != null && _diy3DLayerPixels.Length == total)
                Array.Copy(_diy3DLayerPixels, copy, total);
            return copy;
        }

        [HideFromIl2Cpp]
        internal bool ApplyAndPersistDiy3DLayer(Color32[] layerPixels, int width, int height, bool realisticShading)
        {
            if (!_bound || Record == null) return false;
            var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
            if (bundle == null || width != bundle.TexWidth || height != bundle.TexHeight) return false;

            _diy3DLoadedFromDisk = true;
            Record.Custom3DPaintRealisticShade = realisticShading;

            if (!HasAnyNonZeroAlpha(layerPixels))
            {
                if (!string.IsNullOrEmpty(Record.Custom3DPaintFile))
                {
                    RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DPaintFile);
                    Record.Custom3DPaintFile = "";
                }
                _diy3DLayerPixels = null;
                _diy3DTexWidth = 0;
                _diy3DTexHeight = 0;
                DisposeOwnedDiy3DTextures();
                SyncRigPaintState(GetCurrentPaintId(), true);
                MarkRvCameraDirty(6);
                RvStatePersistence.SaveCurrentWorld();
                return true;
            }

            string fileName = string.IsNullOrEmpty(Record.Custom3DPaintFile)
                ? RvStatePersistence.MakeCustom3DPaintFileName(_uid)
                : Record.Custom3DPaintFile;
            if (!RvStatePersistence.SaveCustom3DPaintPng(fileName, layerPixels, width, height))
                return false;

            Record.Custom3DPaintFile = fileName;
            _diy3DLayerPixels = new Color32[layerPixels.Length];
            Array.Copy(layerPixels, _diy3DLayerPixels, layerPixels.Length);
            _diy3DTexWidth = width;
            _diy3DTexHeight = height;
            _diyTexturesDirty = true;
            _diyOverlayDirty = true;

            SyncRigPaintState(GetCurrentPaintId(), true);
            MarkRvCameraDirty(6);
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        private void SyncRigInteriorPaintOverlay()
        {
            if (_rig == null) return;
            if (_diy3DLayerPixels == null || (!_rig.InteriorWallActive && !_rig.InteriorFloorActive))
            {
                _rig.ApplyInteriorPaintOverlay(null);
                return;
            }

            var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
            if (bundle == null || bundle.TexWidth <= 0 || bundle.TexHeight <= 0 ||
                _diy3DLayerPixels.Length != bundle.TexWidth * bundle.TexHeight)
            {
                _rig.ApplyInteriorPaintOverlay(null);
                return;
            }

            if (_diyOverlayDirty ||
                _ownedDiyOverlayTex == null ||
                _ownedDiyOverlayTex.width != bundle.TexWidth ||
                _ownedDiyOverlayTex.height != bundle.TexHeight)
            {
                if (_ownedDiyOverlayTex == null ||
                    _ownedDiyOverlayTex.width != bundle.TexWidth ||
                    _ownedDiyOverlayTex.height != bundle.TexHeight)
                {
                    if (_ownedDiyOverlayTex != null) Destroy(_ownedDiyOverlayTex);
                    _ownedDiyOverlayTex = new Texture2D(bundle.TexWidth, bundle.TexHeight, TextureFormat.RGBA32, false);
                    _ownedDiyOverlayTex.name = $"ZedRV_DIY3DOv_{_uid}";
                    _ownedDiyOverlayTex.filterMode = bundle.FilterMode;
                    _ownedDiyOverlayTex.wrapMode = TextureWrapMode.Clamp;
                    _ownedDiyOverlayTex.hideFlags = HideFlags.HideAndDontSave;
                }
                _ownedDiyOverlayTex.SetPixels32((Il2CppStructArray<Color32>)_diy3DLayerPixels);
                _ownedDiyOverlayTex.Apply(false, false);
                _diyOverlayDirty = false;
            }

            _rig.ApplyInteriorPaintOverlay(_ownedDiyOverlayTex);
        }

        [HideFromIl2Cpp]
        internal void SyncInteriorSurfaces()
        {
            if (_rig == null || Record == null) return;
            Texture2D wallTex = RvInteriorSurfaces.ResolveTexture(Record.InteriorWallTex, false);
            Texture2D floorTex = RvInteriorSurfaces.ResolveTexture(Record.InteriorFloorTex, true);
            _rig.ApplyInteriorSurfaces(
                wallTex,
                RvInteriorSurfaces.ClampTile(Record.InteriorWallTile, false),
                floorTex,
                RvInteriorSurfaces.ClampTile(Record.InteriorFloorTile, true));
            SyncRigInteriorPaintOverlay();
            MarkRvCameraDirty(6);
        }

        [HideFromIl2Cpp]
        internal void ApplyAndPersistInteriorSurfaces(string wallKey, float wallTile, string floorKey, float floorTile)
        {
            if (!_bound || Record == null) return;
            Record.InteriorWallTex = RvInteriorSurfaces.NormalizeKey(wallKey);
            Record.InteriorFloorTex = RvInteriorSurfaces.NormalizeKey(floorKey);
            Record.InteriorWallTile = RvInteriorSurfaces.ClampTile(wallTile, false);
            Record.InteriorFloorTile = RvInteriorSurfaces.ClampTile(floorTile, true);
            SyncInteriorSurfaces();
            RvStatePersistence.SaveCurrentWorld();
            CabinCtrl?.BroadcastCabinState(GameController.instance?.playerCharacter);
        }

        [HideFromIl2Cpp]
        private void RebuildOwnedDiyTexturesIfNeeded(string paintId)
        {
            var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
            if (bundle == null || _diy3DLayerPixels == null) return;
            string normPaint = RvPaintThemes.NormalizeId(paintId);
            bool shade = Record == null || Record.Custom3DPaintRealisticShade;
            if (!_diyTexturesDirty &&
                _ownedDiyTexOff != null &&
                _ownedDiyTexOn != null &&
                string.Equals(_lastDiyCompositedPaintId, normPaint, StringComparison.Ordinal) &&
                _lastDiyCompositedShade == shade)
            {
                return;
            }

            int total = bundle.TexWidth * bundle.TexHeight;
            if (_diy3DLayerPixels.Length != total || total <= 0) return;
            if (_diyCompositeScratch == null || _diyCompositeScratch.Length != total)
                _diyCompositeScratch = new Color32[total];

            bool isHeavy = _kind == RvKind.HeavyExpandable;
            _ownedDiyTexOff = CreateOrUpdateDiyAtlasTexture(_ownedDiyTexOff, "off", false, bundle, isHeavy, normPaint, shade);
            _ownedDiyTexOn = CreateOrUpdateDiyAtlasTexture(_ownedDiyTexOn, "on", true, bundle, isHeavy, normPaint, shade);
            _lastDiyCompositedPaintId = normPaint;
            _lastDiyCompositedShade = shade;
            _diyTexturesDirty = false;
        }

        [HideFromIl2Cpp]
        private Texture2D CreateOrUpdateDiyAtlasTexture(
            Texture2D existing,
            string suffix,
            bool lightOn,
            Rv3DMeshBuilder.RvHdModelBundle bundle,
            bool isHeavy,
            string normPaint,
            bool shade)
        {
            if (existing == null || existing.width != bundle.TexWidth || existing.height != bundle.TexHeight)
            {
                if (existing != null) Destroy(existing);
                existing = new Texture2D(bundle.TexWidth, bundle.TexHeight, TextureFormat.RGBA32, false);
                existing.name = $"ZedRV_DIY3D_{_uid}_{suffix}";
                existing.filterMode = bundle.FilterMode;
                existing.wrapMode = TextureWrapMode.Clamp;
                existing.hideFlags = HideFlags.HideAndDontSave;
            }
            Rv3DMeshBuilder.CompositeCustomDiyOntoPixels(bundle, isHeavy, normPaint, lightOn, _diy3DLayerPixels, shade, _diyCompositeScratch);
            existing.SetPixels32((Il2CppStructArray<Color32>)_diyCompositeScratch);
            existing.Apply(false, false);
            return existing;
        }

        [HideFromIl2Cpp]
        private void DisposeOwnedOfficialSpraySets()
        {
            if (_ownedOfficialSpraySets.Count == 0) return;
            foreach (var kv in _ownedOfficialSpraySets)
            {
                RvFacing f = kv.Key == 1 ? RvFacing.North : (kv.Key == 2 ? RvFacing.South : RvFacing.East);
                var shared = RvCatalogAndAssets.GetPaintedSpriteSet(_kind, f, GetCurrentPaintId());
                RvPaintThemes.DisposeOwnedSpriteSet(kv.Value, shared);
            }
            _ownedOfficialSpraySets.Clear();
        }

        [HideFromIl2Cpp]
        internal bool HasOfficialSprayPaint()
        {
            if (HasCustom3DPaint() || HasCustom3DTurretPaint()) return true;
            try
            {
                return _vehicle?.vehicleData != null && VehiclePaintRenderer.HasAnyPaint(_vehicle.vehicleData);
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        internal string GetOfficialSpraySummaryCn()
        {
            string intTag = Record != null ? RvInteriorSurfaces.GetSummaryLabel(Record.InteriorWallTex, Record.InteriorFloorTex) : "";
            string intSuffix = !string.IsNullOrEmpty(intTag) ? " · " + intTag : "";
            bool has3d = HasCustom3DPaint() || HasCustom3DTurretPaint();
            var vd = _vehicle?.vehicleData;
            bool hasBase = vd != null && !string.IsNullOrEmpty(vd.paintTextureDataID);
            int decalCount = vd != null && vd.decalDataList != null ? vd.decalDataList.Count : 0;
            if (has3d && !hasBase && decalCount <= 0)
            {
                return RvL10n.L("已启用 3D 定制喷漆涂装", "已啟用 3D 訂製噴漆塗裝", "Custom 3D Livery Active") + intSuffix;
            }
            if (has3d)
            {
                return RvL10n.L("已启用 3D 定制喷漆 + 贴纸", "已啟用 3D 訂製噴漆 + 貼紙", "Custom 3D Livery + Decals") + intSuffix;
            }
            if (vd == null || (!hasBase && decalCount <= 0))
            {
                if (!string.IsNullOrEmpty(intTag))
                    return RvL10n.L("原厂车漆 · ", "原廠車漆 · ", "Factory Paint · ") + intTag;
                return RvL10n.L("尚未喷涂 3D 定制图案", "尚未噴塗 3D 訂製圖案", "No 3D DIY spray yet");
            }

            string baseDesc = "";
            if (hasBase)
            {
                try
                {
                    var ptd = PaintTextureDataManager.instance?.LoadPaintTextureData(vd.paintTextureDataID);
                    if (ptd != null && !string.IsNullOrEmpty(ptd.textureName))
                    {
                        string tn = ptd.textureName.Length > 10
                            ? ptd.textureName.Substring(0, 9) + "…"
                            : ptd.textureName;
                        baseDesc = RvL10n.L($"底漆[{tn}]", $"底漆[{tn}]", $"Coat[{tn}]");
                    }
                    else
                    {
                        baseDesc = RvL10n.L("自定义底漆", "自訂底漆", "Custom Coat");
                    }
                }
                catch
                {
                    baseDesc = RvL10n.L("自定义底漆", "自訂底漆", "Custom Coat");
                }
            }
            if (hasBase && decalCount > 0) return RvL10n.L($"已喷涂：{baseDesc} + {decalCount} 张贴纸", $"已噴塗：{baseDesc} + {decalCount} 張貼紙", $"DIY: {baseDesc} + {decalCount} decals");
            if (hasBase) return RvL10n.L($"已喷涂：{baseDesc}", $"已噴塗：{baseDesc}", $"DIY: {baseDesc}");
            return RvL10n.L($"已喷涂：{decalCount} 张自由贴纸", $"已噴塗：{decalCount} 張自由貼紙", $"DIY: {decalCount} decals");
        }

        [HideFromIl2Cpp]
        internal void ClearOfficialSprayPaint(out string msg)
        {
            msg = "";
            if (!_bound || _vehicle == null || _vehicle.vehicleData == null)
            {
                msg = RvL10n.L("房车尚未就绪", "房車尚未就緒", "RV not ready");
                return;
            }
            if (Record != null && !string.IsNullOrEmpty(Record.Custom3DPaintFile))
            {
                RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DPaintFile);
                Record.Custom3DPaintFile = "";
            }
            _diy3DLayerPixels = null;
            _diy3DTexWidth = 0;
            _diy3DTexHeight = 0;
            _diy3DLoadedFromDisk = true;
            DisposeOwnedDiy3DTextures();

            if (Record != null && !string.IsNullOrEmpty(Record.Custom3DTurretPaintFile))
            {
                RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DTurretPaintFile);
                Record.Custom3DTurretPaintFile = "";
            }
            _diyTurretLayerPixels = null;
            _diyTurretTexWidth = 0;
            _diyTurretTexHeight = 0;
            _diyTurretLoadedFromDisk = true;
            DisposeOwnedDiyTurretTexture();

            _vehicle.vehicleData.paintTextureDataID = "";
            if (_vehicle.vehicleData.decalDataList != null)
                _vehicle.vehicleData.decalDataList.Clear();

            try { _vehicle.RefreshVehiclePaint(); } catch { }
            SyncOfficialVehiclePaint();
            SyncRigPaintState(GetCurrentPaintId(), true);
            RvStatePersistence.SaveCurrentWorld();
            RvPaintNetSync.BroadcastMetaOnly(this, alsoSendClearBody: true, alsoSendClearTurret: true);
            msg = RvL10n.L(
                $"已清除「{GetDisplayTitle()}」的 3D 定制喷漆与贴纸，恢复干净漆面！",
                $"已清除「{GetDisplayTitle()}」的 3D 訂製噴漆與貼紙，恢復乾淨漆面！",
                $"Cleared all 3D DIY spray & decals from [{GetDisplayTitle()}]!");
        }

        [HideFromIl2Cpp]
        internal void PrepareForCanonicalSnapshot(out float prevEnabled, out Texture prevLayerTex)
        {
            _snapshotInProgress = true;
            prevEnabled = 0f;
            prevLayerTex = null;
            _rig?.TemporarilySuspendOfficialPaint(out prevEnabled, out prevLayerTex);
            if (_rig != null)
            {
                for (int i = 0; i < _rig.AllRenderers.Count; i++)
                {
                    var mr = _rig.AllRenderers[i];
                    if (mr == null) continue;
                    if (mr.gameObject.layer != _rvRenderLayer) mr.gameObject.layer = _rvRenderLayer;
                    if (!mr.enabled) mr.enabled = true;
                    try { if (mr.forceRenderingOff) mr.forceRenderingOff = false; } catch { }
                }
            }
            if (_vehicle?.vehicleCamera != null)
            {
                var cam = _vehicle.vehicleCamera;
                cam.enabled = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.cullingMask |= (1 << _rvRenderLayer);
                cam.orthographicSize = _targetOrtho;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 120f;
            }
        }

        [HideFromIl2Cpp]
        internal void FinishCanonicalSnapshot(float prevEnabled, Texture prevLayerTex, Il2CppStructArray<Color> capturedPixels)
        {
            _snapshotInProgress = false;
            _rig?.RestoreOfficialPaint(prevEnabled, prevLayerTex);
            if (capturedPixels != null)
            {
                int dim = VehiclePaintRenderer.CANVAS_SIZE;
                if (capturedPixels.Length >= dim * dim)
                {
                    int minX = dim, minY = dim, maxX = -1, maxY = -1;
                    for (int y = 0; y < dim; y++)
                    {
                        int row = y * dim;
                        for (int x = 0; x < dim; x++)
                        {
                            if (capturedPixels[row + x].a > 0.08f)
                            {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }
                    if (maxX - minX >= 16 && maxY - minY >= 16)
                    {
                        _lastSnapshotBounds = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
                        _hasSnapshotBounds = true;
                    }
                }
            }
            EnforceRendererState();
        }

        [HideFromIl2Cpp]
        internal void SyncOfficialVehiclePaint()
        {
            DisposeOwnedOfficialSpraySets();

            bool hasOfficial = HasOfficialSprayPaint();
            if (_rig != null)
            {
                var mat = _vehicle != null ? _vehicle.paintedBodyMat : null;
                var layerTex = _vehicle != null ? _vehicle.paintLayerTexture : null;
                if (hasOfficial && _rig.SupportsOfficialPaint && layerTex != null && _modelTf != null && _rig.OrientTf != null)
                {
                    float lossy = Mathf.Max(0.1f, Mathf.Abs(_modelTf.lossyScale.x));
                    float fallbackSize = (_targetOrtho * 2f) / lossy;
                    float regSize = (mat != null && mat.HasProperty("_PaintRegionSize"))
                        ? mat.GetFloat("_PaintRegionSize")
                        : fallbackSize;
                    if (regSize < 0.25f) regSize = fallbackSize;

                    Vector4 regCenter = (mat != null && mat.HasProperty("_PaintRegionCenter"))
                        ? mat.GetVector("_PaintRegionCenter")
                        : Vector4.zero;
                    Matrix4x4 rvToModel = _modelTf.worldToLocalMatrix * _rig.OrientTf.localToWorldMatrix;
                    _rig.SetOfficialPaintEnabled(true, layerTex, rvToModel, regSize, regCenter);
                }
                else
                {
                    _rig.SetOfficialPaintEnabled(false, null, Matrix4x4.identity, 1f, Vector4.zero);
                }
            }

            MarkRvCameraDirty(6);
        }

        [HideFromIl2Cpp]
        internal RvDirectionalSpriteSet ResolveParkedSpriteSet(RvFacing facing)
        {
            var themeSet = RvCatalogAndAssets.GetPaintedSpriteSet(_kind, facing, GetCurrentPaintId());
            if (!HasOfficialSprayPaint())
                return themeSet;

            if (_vehicle != null && _vehicle.paintLayerTexture == null)
            {
                try { _vehicle.RefreshVehiclePaint(); } catch { }
            }

            var layerTex = _vehicle != null ? _vehicle.paintLayerTexture : null;
            if (layerTex == null || themeSet == null)
                return themeSet;

            int orientBucket = (facing == RvFacing.North) ? 1 : ((facing == RvFacing.South) ? 2 : 0);
            if (_ownedOfficialSpraySets.TryGetValue(orientBucket, out var cached) && cached != null && cached.Base != null)
                return cached;

            try
            {
                int lw = layerTex.width;
                int lh = layerTex.height;
                Color32[] layerPx = layerTex.GetPixels32();
                if (layerPx == null || lw <= 0 || lh <= 0 || layerPx.Length < lw * lh)
                    return themeSet;

                RectInt bounds = _hasSnapshotBounds
                    ? _lastSnapshotBounds
                    : new RectInt(Mathf.RoundToInt(lw * 0.12f), Mathf.RoundToInt(lh * 0.25f), Mathf.RoundToInt(lw * 0.76f), Mathf.RoundToInt(lh * 0.50f));

                var custom = new RvDirectionalSpriteSet
                {
                    Base = RvPaintThemes.OverlayOfficialPaintLayer(themeSet.Base, _kind, facing, RvSpriteRole.Base, layerPx, lw, lh, bounds),
                    FrontWall = RvPaintThemes.OverlayOfficialPaintLayer(themeSet.FrontWall, _kind, facing, RvSpriteRole.FrontWall, layerPx, lw, lh, bounds),
                    Roof = RvPaintThemes.OverlayOfficialPaintLayer(themeSet.Roof, _kind, facing, RvSpriteRole.Roof, layerPx, lw, lh, bounds),
                    DoorClosed = RvPaintThemes.OverlayOfficialPaintLayer(themeSet.DoorClosed, _kind, facing, RvSpriteRole.Door, layerPx, lw, lh, bounds),
                    DoorOpen = RvPaintThemes.OverlayOfficialPaintLayer(themeSet.DoorOpen, _kind, facing, RvSpriteRole.Door, layerPx, lw, lh, bounds),
                    Awning = themeSet.Awning,
                    RoofSolar = themeSet.RoofSolar,
                    RoofRailBack = themeSet.RoofRailBack,
                    RoofRailFront = themeSet.RoofRailFront,
                };
                _ownedOfficialSpraySets[orientBucket] = custom;
                return custom;
            }
            catch
            {
                return themeSet;
            }
        }

        [HideFromIl2Cpp]
        private int ResolveVehicleRenderLayer()
        {
            var cam = _vehicle != null ? _vehicle.vehicleCamera : null;
            if (cam != null)
            {
                int mask = cam.cullingMask;
                if ((mask & (1 << 19)) != 0) return 19;
                for (int b = 0; b < 32; b++)
                {
                    if ((mask & (1 << b)) != 0 && b != 2) return b;
                }
            }
            return _modelTf != null ? _modelTf.gameObject.layer : 19;
        }

        [HideFromIl2Cpp]
        private void ApplyChassisScaleOnce()
        {
            if (_chassisScaledApplied || _vehicle == null) return;
            _chassisScaledApplied = true;

            SyncPrimaryVehicleColliderIfNeeded(force: true);

            float lightScale = Rv3DMeshBuilder.GetDrivingModelScale(_kind);
            try
            {
                if (_vehicle.headLightLocalOffset.sqrMagnitude > 0.01f)
                    _vehicle.headLightLocalOffset = new Vector2(_vehicle.headLightLocalOffset.x * lightScale, _vehicle.headLightLocalOffset.y * lightScale);

                if (_vehicle.headlight_Left != null)
                {
                    Vector3 lp = _vehicle.headlight_Left.transform.localPosition;
                    _vehicle.headlight_Left.transform.localPosition = new Vector3(lp.x * lightScale, lp.y * lightScale, lp.z);
                }
                if (_vehicle.headlight_Right != null)
                {
                    Vector3 rp = _vehicle.headlight_Right.transform.localPosition;
                    _vehicle.headlight_Right.transform.localPosition = new Vector3(rp.x * lightScale, rp.y * lightScale, rp.z);
                }
                _vehicle.RefreshHeadLightDisplay();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SyncPrimaryVehicleColliderIfNeeded(bool force)
        {
            if (_vehicle == null) return;
            bool hasFrontExt = Record != null && (Record.HasBullbar || Record.HasFrontSpikes);
            if (!force && _origCapRecorded && hasFrontExt == _lastAppliedCapExt) return;

            try
            {
                var cap = _vehicle.vehicleCollider2D;
                if (!_origCapRecorded)
                {
                    _origCapRecorded = true;
                    _origVehicleSize = _vehicle.vehicleSize;
                    if (cap != null)
                    {
                        _origCapSize = cap.size;
                        _origCapOffset = cap.offset;
                        _origCapHoriz = _origCapSize.x >= _origCapSize.y;
                    }
                }
                _lastAppliedCapExt = hasFrontExt;

                // 轻/重房车实际 3D 建模相对原版车体底盘的稳定扩宽/加长倍率（仅在初始化或装卸护杠尖刺时更新一次，行驶中绝不改动，彻底消除 Box2D 震荡）
                float wScale = _kind == RvKind.HeavyExpandable ? 1.80f : 1.48f;
                float lScale = _kind == RvKind.HeavyExpandable ? 1.92f : 1.56f;
                if (hasFrontExt) lScale += 0.08f;

                if (_origVehicleSize.x > 0.1f && _origVehicleSize.y > 0.1f)
                    _vehicle.vehicleSize = new Vector2(_origVehicleSize.x * wScale, _origVehicleSize.y * lScale);

                if (cap != null && _origCapSize.x > 0.1f && _origCapSize.y > 0.1f)
                {
                    float nw = (_origCapHoriz ? _origCapSize.y : _origCapSize.x) * wScale;
                    float nl = (_origCapHoriz ? _origCapSize.x : _origCapSize.y) * lScale;
                    cap.size = _origCapHoriz ? new Vector2(nl, nw) : new Vector2(nw, nl);
                    cap.offset = _origCapOffset;
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void Build3DRvAndFrameCamera()
        {
            _modelTf = _vehicle.vehicleModel != null
                ? _vehicle.vehicleModel.transform
                : (_vehicle.vehicleBody != null ? _vehicle.vehicleBody.transform : _vehicle.transform);
            _rvRenderLayer = ResolveVehicleRenderLayer();

            Vector3 fwdLocal = Vector3.forward;
            Vector3 boundsSize = new Vector3(2.2f, 1.8f, 4.4f);
            Material fallbackMat = _vehicle.originalBodySharedMat;

            try
            {
                var mrs = _modelTf.gameObject.GetComponentsInChildren<Renderer>(true);
                bool hasBounds = false;
                Bounds combined = default;
                _origCarRenderers.Clear();

                for (int i = 0; i < mrs.Length; i++)
                {
                    var r = mrs[i];
                    if (r == null) continue;
                    if (_rig != null && _rig.RootGo != null && (r.gameObject == _rig.RootGo || r.transform.IsChildOf(_rig.RootGo.transform))) continue;
                    _origCarRenderers.Add(r);
                    if (fallbackMat == null) fallbackMat = r.sharedMaterial;

                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        var lb = mf.sharedMesh.bounds;
                        Vector3 lc = _modelTf.InverseTransformPoint(r.transform.TransformPoint(lb.center));
                        Vector3 ls = Vector3.Scale(lb.size, r.transform.lossyScale);
                        if (!hasBounds)
                        {
                            combined = new Bounds(lc, ls);
                            hasBounds = true;
                        }
                        else
                        {
                            combined.Encapsulate(new Bounds(lc, ls));
                        }
                    }

                    r.enabled = false;
                    try { r.forceRenderingOff = true; } catch { }
                    if (mf != null) mf.sharedMesh = null;
                    if (r.gameObject != _modelTf.gameObject && r.gameObject.layer == _rvRenderLayer)
                        r.gameObject.layer = 2;
                }

                if (hasBounds)
                {
                    boundsSize = combined.size;
                    fwdLocal = boundsSize.z >= boundsSize.x ? Vector3.forward : Vector3.right;
                }

                if (_vehicle.steeringTireList != null && _vehicle.steeringTireList.Count > 0 && _vehicle.steeringTireList[0] != null)
                {
                    Vector3 tirePos = _modelTf.InverseTransformPoint(_vehicle.steeringTireList[0].transform.position);
                    if (Mathf.Abs(tirePos.z) > Mathf.Abs(tirePos.x) && Mathf.Abs(tirePos.z) > 0.2f)
                        fwdLocal = tirePos.z >= 0f ? Vector3.forward : Vector3.back;
                    else if (Mathf.Abs(tirePos.x) > 0.2f)
                        fwdLocal = tirePos.x >= 0f ? Vector3.right : Vector3.left;
                }
            }
            catch { }

            _rig?.Dispose();
            bool hasTurret = Record != null && Record.HasRoofTurret;
            _rig = Rv3DMeshBuilder.BuildForVehicle(_modelTf, fwdLocal, boundsSize, _kind, fallbackMat, _rvRenderLayer, includeTurret: hasTurret);
            _rig.SyncUpgrades(Record);
            SyncRigPaintState(GetCurrentPaintId());
            SyncInteriorSurfaces();

            // Frame vehicle offscreen camera cleanly matching TitanMech pattern so driving RV renders sharp at 1:1 scale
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
                        ? _origCamLocalPos.normalized * Mathf.Max(_origCamLocalPos.magnitude * 4.0f, 28f)
                        : new Vector3(19.8f, 19.8f, 0f);
                    float baseOrtho = _kind == RvKind.HeavyExpandable ? 12.40f : 8.80f;
                    float multOrtho = _kind == RvKind.HeavyExpandable ? 4.10f : 2.95f;
                    _targetOrtho = Mathf.Max(_origOrtho * multOrtho, baseOrtho);
                    float ratio = _targetOrtho / _origOrtho;
                    _targetQuadScale = new Vector3(_origQuadScale.x * ratio, _origQuadScale.y * ratio, _origQuadScale.z);

                    cam.transform.localPosition = _targetCamLocalPos;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    cam.cullingMask |= (1 << _rvRenderLayer);
                    cam.orthographicSize = _targetOrtho;
                    cam.nearClipPlane = 0.1f;
                    cam.farClipPlane = 120f;
                    quad.transform.localScale = _targetQuadScale;

                    int rtDim = _kind == RvKind.HeavyExpandable ? 1024 : 768;
                    if (_rvRt == null || _rvRt.width != rtDim)
                    {
                        if (_rvRt != null) Destroy(_rvRt);
                        _rvRt = new RenderTexture(rtDim, rtDim, 24, RenderTextureFormat.ARGB32);
                        _rvRt.filterMode = FilterMode.Point;
                        _rvRt.antiAliasing = 1;
                        _rvRt.hideFlags = HideFlags.HideAndDontSave;
                        _rvRt.Create();
                    }
                    cam.targetTexture = _rvRt;
                    try { cam.ResetAspect(); } catch { }
                    _vehicle.vehicleRenderTexture = _rvRt;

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
                                    name = "ZedRVQuadMat",
                                    hideFlags = HideFlags.HideAndDontSave,
                                };
                            }
                            _quadMat.mainTexture = _rvRt;
                            if (_quadMat.HasProperty("_BaseMap")) _quadMat.SetTexture("_BaseMap", _rvRt);
                            qMr.sharedMaterial = _quadMat;
                            _vehicle.vehicleMat = _quadMat;
                        }
                    }

                    ApplyChassisScaleOnce();
                    ZedRVPlugin.LogInfo($"RV 3D挂接完成 [{_kind}]: layer={_rvRenderLayer}, scale={Rv3DMeshBuilder.GetDrivingModelScale(_kind):F2}, rt={rtDim}, ortho={_targetOrtho:F2}, camPos={_targetCamLocalPos}, meshes={_rig.AllRenderers.Count}");
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private MeshRenderer GetQuadMeshRenderer()
        {
            if (_vehicle == null) return null;
            if (_vehicle.vehicleQuadRenderer != null) return _vehicle.vehicleQuadRenderer;
            return _vehicle.vehicleQuadObj != null ? _vehicle.vehicleQuadObj.GetComponent<MeshRenderer>() : null;
        }

        [HideFromIl2Cpp]
        private void SetQuadOcclusionAlpha(float alpha)
        {
            if (_quadMat == null) return;
            try
            {
                var col = new Color(1f, 1f, 1f, alpha);
                if (_quadMat.HasProperty("_BaseColor")) _quadMat.SetColor("_BaseColor", col);
                if (_quadMat.HasProperty("_Color")) _quadMat.SetColor("_Color", col);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private int ResolveVehiclePhysicsLayer()
        {
            if (_vehicle != null)
            {
                if (_vehicle.vehicleCollider2D != null) return _vehicle.vehicleCollider2D.gameObject.layer;
                return _vehicle.gameObject.layer;
            }
            return 0;
        }

        [HideFromIl2Cpp]
        private GameObject MakeExteriorColChild(string objName, out BoxCollider2D box)
        {
            var go = new GameObject(objName);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = 0; // Layer 0 Default：独立于车辆 Rigidbody2D，仅在停稳熄火时阻挡步行绕行，绝不干预载具驾驶物理与惯量
            box = go.AddComponent<BoxCollider2D>();
            box.isTrigger = false;
            return go;
        }

        [HideFromIl2Cpp]
        private void AlignExteriorColToBpRect(
            GameObject go,
            BoxCollider2D box,
            float xMin,
            float xMax,
            float yFront,
            float yRear,
            bool skipIfNearIdentical,
            ref Vector2 lastCenter,
            ref float lastAngleDeg,
            ref Vector2 lastSize)
        {
            if (go == null || box == null) return;
            float cxBp = 0.5f * (xMin + xMax);
            float cyBp = 0.5f * (yFront + yRear);
            Vector2 wFront = CabinCtrl.CabinBpToWorld2D(new Vector3(cxBp, yFront, 0f), 0);
            Vector2 wRear = CabinCtrl.CabinBpToWorld2D(new Vector3(cxBp, yRear, 0f), 0);
            Vector2 wLeft = CabinCtrl.CabinBpToWorld2D(new Vector3(xMax, cyBp, 0f), 0);
            Vector2 wRight = CabinCtrl.CabinBpToWorld2D(new Vector3(xMin, cyBp, 0f), 0);

            Vector2 center = 0.5f * (wFront + wRear);
            Vector2 fwdVec = wFront - wRear;
            float realLen = fwdVec.magnitude;
            float realWid = Vector2.Distance(wLeft, wRight);
            if (realLen <= 0.4f || realWid <= 0.4f) return;

            float angDeg = Mathf.Atan2(fwdVec.y, fwdVec.x) * Mathf.Rad2Deg - 90f;
            Vector2 newSize = new Vector2(realWid, realLen);
            if (skipIfNearIdentical &&
                Vector2.Distance(center, lastCenter) < 0.02f &&
                Mathf.Abs(Mathf.DeltaAngle(angDeg, lastAngleDeg)) < 0.25f &&
                Vector2.Distance(newSize, lastSize) < 0.02f)
            {
                return;
            }
            if (skipIfNearIdentical)
            {
                lastCenter = center;
                lastAngleDeg = angDeg;
                lastSize = newSize;
            }

            go.transform.position = new Vector3(center.x, center.y, _vehicle.transform.position.z);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angDeg);
            go.transform.localScale = Vector3.one;

            box.size = newSize;
            box.offset = Vector2.zero;
        }

        [HideFromIl2Cpp]
        internal bool IsExteriorHullCollider(Collider2D col)
        {
            if (col == null) return false;
            IntPtr p = col.Pointer;
            if (_hullBoxCol != null && _hullBoxCol.Pointer == p) return true;
            if (_slideColLeft != null && _slideColLeft.Pointer == p) return true;
            if (_slideColRight != null && _slideColRight.Pointer == p) return true;
            return false;
        }

        [HideFromIl2Cpp]
        internal void AddExteriorCollidersToBulletIgnore(Il2CppSystem.Collections.Generic.HashSet<int> hitSet)
        {
            if (hitSet == null) return;
            if (_hullBoxCol != null) hitSet.Add(_hullBoxCol.GetInstanceID());
            if (_slideColLeft != null) hitSet.Add(_slideColLeft.GetInstanceID());
            if (_slideColRight != null) hitSet.Add(_slideColRight.GetInstanceID());
        }

        [HideFromIl2Cpp]
        internal void SetExteriorHullIgnoreForCollider(Collider2D col, bool ignore)
        {
            if (col == null) return;
            try { if (_hullBoxCol != null) Physics2D.IgnoreCollision(col, _hullBoxCol, ignore); } catch { }
            try { if (_slideColLeft != null) Physics2D.IgnoreCollision(col, _slideColLeft, ignore); } catch { }
            try { if (_slideColRight != null) Physics2D.IgnoreCollision(col, _slideColRight, ignore); } catch { }
            try { if (_vehicle != null && _vehicle.vehicleCollider2D != null) Physics2D.IgnoreCollision(col, _vehicle.vehicleCollider2D, ignore); } catch { }
            if (_vehicle != null)
            {
                try
                {
                    if (_cachedVehicleCols == null)
                        _cachedVehicleCols = _vehicle.GetComponentsInChildren<Collider2D>(true);
                    var vCols = _cachedVehicleCols;
                    if (vCols != null)
                    {
                        for (int i = 0; i < vCols.Length; i++)
                        {
                            var vc = vCols[i];
                            if (vc != null && !vc.isTrigger)
                            {
                                try { Physics2D.IgnoreCollision(col, vc, ignore); } catch { }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        internal void SetExteriorHullIgnoreForPlayer(HumanCharacterController player, bool ignore)
        {
            var pCol = player?.physicalCollider;
            if (_hullIgnoredForLocalPlayer == ignore && (!ignore || (pCol != null && pCol == _lastIgnoredPlayerCol)))
                return;

            if (pCol == null && !ignore) pCol = _lastIgnoredPlayerCol;
            if (pCol != null)
            {
                SetExteriorHullIgnoreForCollider(pCol, ignore);
            }
            if (ignore)
            {
                if (pCol != null) _lastIgnoredPlayerCol = pCol;
                _hullIgnoredForLocalPlayer = true;
            }
            else
            {
                _hullIgnoredForLocalPlayer = false;
            }
        }

        [HideFromIl2Cpp]
        internal void ClearAllExteriorHullAllyIgnores()
        {
            if (_ignoredAllyCols.Count == 0) return;
            foreach (var col in _ignoredAllyCols)
            {
                if (col != null)
                    SetExteriorHullIgnoreForCollider(col, false);
            }
            _ignoredAllyCols.Clear();
        }

        [HideFromIl2Cpp]
        internal void SyncExteriorHullIgnoreForTeammates(HumanCharacterController localPlayer, bool force = false)
        {
            if (_vehicle == null) return;
            if (!force && Time.unscaledTime < _nextAllyColSyncAt) return;
            _nextAllyColSyncAt = Time.unscaledTime + 0.20f;

            _allyColDesiredScratch.Clear();
            try
            {
                bool localOnThisRv = (localPlayer != null && localPlayer.drivingVehicle != null && localPlayer.drivingVehicle.Pointer == _vehicle.Pointer)
                    || (CabinCtrl != null && CabinCtrl.IsLocalInsideOrRoof)
                    || RvRoofTurretSystem.IsLocalInTurretOf(this);

                var npcMgr = GOAPNPCManager.instance;
                var teammates = npcMgr != null ? npcMgr.teammateNPCs : null;
                if (teammates != null && teammates.Count > 0)
                {
                    Vector2 rvPos = _vehicle.transform.position;
                    foreach (var npcData in teammates)
                    {
                        var agent = Rv3DCabinController.ResolveLiveTeammateAgent(npcData, npcMgr);
                        if (agent == null) continue;
                        var h = agent.humanCharacter;
                        if (h == null || h.deadFlag) continue;
                        if (localPlayer != null && agent.leaderCharacter != localPlayer && !agent.IsPlayerTeammate())
                            continue;
                        var pCol = h.physicalCollider;
                        if (pCol == null) continue;

                        bool boarded = CabinCtrl != null && CabinCtrl.IsTeammateBoarded(agent);
                        if (!boarded)
                        {
                            if (!localOnThisRv && (Record == null || !Record.DoorOpen)) continue;
                            Vector2 hp = h.transform.position;
                            if ((hp - rvPos).sqrMagnitude > 256f) continue;
                        }
                        _allyColDesiredScratch.Add(pCol);
                    }
                }
            }
            catch { }

            if (_ignoredAllyCols.Count > 0)
            {
                _allyColRemoveScratch.Clear();
                foreach (var oldCol in _ignoredAllyCols)
                {
                    if (oldCol == null || !_allyColDesiredScratch.Contains(oldCol))
                        _allyColRemoveScratch.Add(oldCol);
                }
                for (int i = 0; i < _allyColRemoveScratch.Count; i++)
                {
                    var rem = _allyColRemoveScratch[i];
                    if (rem != null) SetExteriorHullIgnoreForCollider(rem, false);
                    _ignoredAllyCols.Remove(rem);
                }
            }

            foreach (var addCol in _allyColDesiredScratch)
            {
                if (addCol == null) continue;
                if (_ignoredAllyCols.Add(addCol) || force)
                {
                    SetExteriorHullIgnoreForCollider(addCol, true);
                }
            }
            _allyColDesiredScratch.Clear();
        }

        [HideFromIl2Cpp]
        private void EnsureAndSyncExteriorHullColliders()
        {
            if (_vehicle == null || _rig == null || CabinCtrl == null) return;

            var localPlayer = GameController.instance?.playerCharacter;
            bool isInAnySeat = localPlayer != null && localPlayer.drivingVehicle != null && localPlayer.drivingVehicle.Pointer == _vehicle.Pointer;
            bool playerImmuneToHull = isInAnySeat || CabinCtrl.IsLocalInsideOrRoof || RvRoofTurretSystem.IsLocalInTurretOf(this);
            if (playerImmuneToHull)
            {
                SetExteriorHullIgnoreForPlayer(localPlayer, true);
            }
            else if (_hullIgnoredForLocalPlayer)
            {
                SetExteriorHullIgnoreForPlayer(localPlayer, false);
            }

            bool layerHidden = false;
            try { layerHidden = _vehicle.isLayerHidden || _vehicle.layerHiddenFlag; } catch { }

            bool engineRunning = false;
            try { engineRunning = _vehicle.engine != null && _vehicle.engine.engineRunningFlag; } catch { }
            bool isVehicleActiveOrMoving = _vehicle.driverCharacterController != null ||
                                           IsRemoteAutopilotActive ||
                                           IsManualRcDrivingActive ||
                                           engineRunning ||
                                           Mathf.Abs(_vehicle.speedFloat) > 0.15f;

            if (_hullColGo == null)
            {
                if (layerHidden || isVehicleActiveOrMoving)
                {
                    SyncExteriorHullIgnoreForTeammates(localPlayer, false);
                    return;
                }
                _hullColGo = MakeExteriorColChild("ZedRV_ExteriorHullCol", out _hullBoxCol);
                _slideColLeftGo = MakeExteriorColChild("ZedRV_SlideColL", out _slideColLeft);
                _slideColRightGo = MakeExteriorColChild("ZedRV_SlideColR", out _slideColRight);
                _slideColLeftGo.SetActive(false);
                _slideColRightGo.SetActive(false);
                if (playerImmuneToHull)
                    SetExteriorHullIgnoreForPlayer(localPlayer, true);
                SyncExteriorHullIgnoreForTeammates(localPlayer, true);
            }
            else
            {
                SyncExteriorHullIgnoreForTeammates(localPlayer, false);
            }

            // 车辆被驾驶、引擎运转中、移动中或隐藏层时禁用独立步兵外框，仅依靠稳固主胶囊碰撞体参与原版物理与撞树破障
            if (layerHidden || isVehicleActiveOrMoving)
            {
                if (_hullColGo != null && _hullColGo.activeSelf) _hullColGo.SetActive(false);
                if (_slideColLeftGo != null && _slideColLeftGo.activeSelf) _slideColLeftGo.SetActive(false);
                if (_slideColRightGo != null && _slideColRightGo.activeSelf) _slideColRightGo.SetActive(false);
                return;
            }
            if (_hullColGo != null && !_hullColGo.activeSelf) _hullColGo.SetActive(true);

            bool hasFrontExt = Record != null && (Record.HasBullbar || Record.HasFrontSpikes);
            float hx = _kind == RvKind.HeavyExpandable ? 1.24f : 1.04f;
            float yFrontMain = _kind == RvKind.HeavyExpandable ? (hasFrontExt ? -3.44f : -3.26f) : (hasFrontExt ? -2.72f : -2.56f);
            float yRearMain = _kind == RvKind.HeavyExpandable ? +3.24f : +2.52f;
            AlignExteriorColToBpRect(_hullColGo, _hullBoxCol, -hx, hx, yFrontMain, yRearMain, true, ref _lastSyncedHullCenter, ref _lastSyncedHullAngleDeg, ref _lastSyncedHullSize);

            bool showSlideCols = _kind == RvKind.HeavyExpandable && CabinCtrl.SlideOutProgress > 0.12f;
            if (showSlideCols)
            {
                float travel = CabinCtrl.GetMeta().SlideOutTravelX * CabinCtrl.SlideOutProgress;
                if (_slideColLeftGo != null && !_slideColLeftGo.activeSelf) _slideColLeftGo.SetActive(true);
                if (_slideColRightGo != null && !_slideColRightGo.activeSelf) _slideColRightGo.SetActive(true);
                AlignExteriorColToBpRect(_slideColLeftGo, _slideColLeft, 1.18f, 1.26f + travel, -0.42f, +1.26f, true, ref _lastSyncedSlideLCenter, ref _lastSyncedSlideLAngleDeg, ref _lastSyncedSlideLSize);
                AlignExteriorColToBpRect(_slideColRightGo, _slideColRight, -1.26f - travel, -1.18f, -0.42f, +1.26f, true, ref _lastSyncedSlideRCenter, ref _lastSyncedSlideRAngleDeg, ref _lastSyncedSlideRSize);
            }
            else
            {
                if (_slideColLeftGo != null && _slideColLeftGo.activeSelf) _slideColLeftGo.SetActive(false);
                if (_slideColRightGo != null && _slideColRightGo.activeSelf) _slideColRightGo.SetActive(false);
            }
        }

        [HideFromIl2Cpp]
        private void RestoreOrigQuadSorting()
        {
            if (!_hasSavedOrigQuadSort) return;
            var qMr = GetQuadMeshRenderer();
            if (qMr != null)
            {
                if (qMr.sortingLayerID != _origQuadSortLayerId) qMr.sortingLayerID = _origQuadSortLayerId;
                if (qMr.sortingOrder != _origQuadSortOrder) qMr.sortingOrder = _origQuadSortOrder;
            }
        }

        [HideFromIl2Cpp]
        private void ResetDrivingQuadOcclusion()
        {
            RestoreOrigQuadSorting();
            try
            {
                var qMr = GetQuadMeshRenderer();
                if (qMr != null && CircleTransparencyHole.HasHoleMaterial(qMr))
                    CircleTransparencyHole.SetHole(qMr, false);
            }
            catch { }
            if (!Mathf.Approximately(_quadAlpha, 1f))
            {
                _quadAlpha = 1f;
                SetQuadOcclusionAlpha(1f);
            }
        }

        [HideFromIl2Cpp]
        private void UpdateDrivingQuadOcclusion()
        {
            if (CabinCtrl != null && CabinCtrl.ShouldUseDualLayerNow)
            {
                ResetDrivingQuadOcclusion();
                return;
            }
            var qMr = GetQuadMeshRenderer();
            if (qMr == null || !qMr.enabled || _vehicle == null) return;

            if (!_hasSavedOrigQuadSort)
            {
                _hasSavedOrigQuadSort = true;
                _origQuadSortOrder = qMr.sortingOrder;
                _origQuadSortLayerId = qMr.sortingLayerID;
            }

            var player = GameController.instance?.playerCharacter;
            if (player == null)
            {
                ResetDrivingQuadOcclusion();
                return;
            }

            int pSortLayer = player.foot1SR != null ? player.foot1SR.sortingLayerID : _origQuadSortLayerId;
            if (RvRoofTurretSystem.IsLocalInTurretOf(this))
            {
                qMr.sortingLayerID = pSortLayer;
                qMr.sortingOrder = -25;
                try
                {
                    if (CircleTransparencyHole.HasHoleMaterial(qMr))
                        CircleTransparencyHole.SetHole(qMr, false);
                }
                catch { }
                if (!Mathf.Approximately(_quadAlpha, 1f))
                {
                    _quadAlpha = 1f;
                    SetQuadOcclusionAlpha(1f);
                }
                return;
            }

            if (player.isDriving || CabinCtrl == null ||
                Vector2.Distance((Vector2)player.transform.position, (Vector2)_vehicle.transform.position) > 11.5f)
            {
                ResetDrivingQuadOcclusion();
                return;
            }

            bool wantFade = false;
            Vector2 pPos = player.transform.position;

            if (CabinCtrl.TryWorld2DToCabinBp(pPos, 0f, 0, out Vector3 pBp))
            {
                float xMin = _kind == RvKind.HeavyExpandable ? -1.26f : -1.06f;
                float xMax = _kind == RvKind.HeavyExpandable ? +1.26f : +1.06f;
                float yMin = _kind == RvKind.HeavyExpandable ? -3.26f : -2.56f;
                float yMax = _kind == RvKind.HeavyExpandable ? +3.26f : +2.56f;

                if (_kind == RvKind.HeavyExpandable && CabinCtrl.SlideOutProgress > 0.05f &&
                    pBp.y >= -0.46f && pBp.y <= 1.30f)
                {
                    float travel = CabinCtrl.GetMeta().SlideOutTravelX * CabinCtrl.SlideOutProgress;
                    xMin -= travel;
                    xMax += travel;
                }

                float cx = Mathf.Clamp(pBp.x, xMin, xMax);
                float cy = Mathf.Clamp(pBp.y, yMin, yMax);
                float pDepth = CabinCtrl.GetCameraDepthForBp(new Vector3(pBp.x, pBp.y, 0f), 0);
                float cDepth = CabinCtrl.GetCameraDepthForBp(new Vector3(cx, cy, 0f), 0);

                if (pDepth > cDepth + 0.03f)
                {
                    qMr.sortingLayerID = pSortLayer;
                    qMr.sortingOrder = +18;
                    float distToEdge = Vector2.Distance(new Vector2(pBp.x, pBp.y), new Vector2(cx, cy));
                    wantFade = distToEdge <= 2.4f;
                }
                else
                {
                    qMr.sortingLayerID = pSortLayer;
                    qMr.sortingOrder = -18;
                    wantFade = false;
                }
            }
            else
            {
                RestoreOrigQuadSorting();
            }

            try
            {
                if (CircleTransparencyHole.HasHoleMaterial(qMr))
                {
                    CircleTransparencyHole.SetHole(qMr, wantFade);
                    if (!Mathf.Approximately(_quadAlpha, 1f))
                    {
                        _quadAlpha = 1f;
                        SetQuadOcclusionAlpha(1f);
                    }
                    return;
                }
            }
            catch { }

            float target = wantFade ? 0.44f : 1f;
            if (!Mathf.Approximately(_quadAlpha, target))
            {
                _quadAlpha = Mathf.MoveTowards(_quadAlpha, target, Time.unscaledDeltaTime * 7.5f);
                SetQuadOcclusionAlpha(_quadAlpha);
            }
        }

        [HideFromIl2Cpp]
        internal void EnforceRendererState(bool allowEnableCamera = true)
        {
            for (int i = 0; i < _origCarRenderers.Count; i++)
            {
                var r = _origCarRenderers[i];
                if (r == null) continue;
                if (r.enabled) r.enabled = false;
                try { if (!r.forceRenderingOff) r.forceRenderingOff = true; } catch { }
                if (_modelTf != null && r.gameObject != _modelTf.gameObject && r.gameObject.layer == _rvRenderLayer)
                    r.gameObject.layer = 2;
            }

            bool dualLayer = CabinCtrl != null && CabinCtrl.ShouldUseDualLayerNow && !_snapshotInProgress;
            if (_rig != null)
            {
                _rig.EnsureMaterialsValid(_kind);
                if (!dualLayer)
                {
                    for (int i = 0; i < _rig.AllRenderers.Count; i++)
                    {
                        var mr = _rig.AllRenderers[i];
                        if (mr == null) continue;
                        if (mr.gameObject.layer != _rvRenderLayer) mr.gameObject.layer = _rvRenderLayer;
                        if (mr == _rig.TurretMuzzleFlashL || mr == _rig.TurretMuzzleFlashR) continue;
                        if (!mr.enabled) mr.enabled = true;
                        try { if (mr.forceRenderingOff) mr.forceRenderingOff = false; } catch { }
                    }
                }
                else
                {
                    for (int i = 0; i < _rig.AllRenderers.Count; i++)
                    {
                        var mr = _rig.AllRenderers[i];
                        if (mr == null) continue;
                        if (mr.gameObject.layer != _rvRenderLayer) mr.gameObject.layer = _rvRenderLayer;
                        try { if (mr.forceRenderingOff) mr.forceRenderingOff = false; } catch { }
                    }
                }
                _rig.SyncUpgrades(Record);
                if (IsVehicleHeadlightsOn() != _lastRigHeadlightsOn)
                {
                    SyncRigPaintState(GetCurrentPaintId(), true);
                }
            }
            var qMr = GetQuadMeshRenderer();
            if (_vehicle?.vehicleQuadObj != null && !_vehicle.vehicleQuadObj.activeSelf)
                _vehicle.vehicleQuadObj.SetActive(true);
            if (qMr != null)
            {
                if (!dualLayer && !qMr.enabled) qMr.enabled = true;
                if (!dualLayer && _quadMat != null && _rvRt != null)
                {
                    if (_quadMat.mainTexture != _rvRt)
                    {
                        _quadMat.mainTexture = _rvRt;
                        if (_quadMat.HasProperty("_BaseMap")) _quadMat.SetTexture("_BaseMap", _rvRt);
                    }
                    if (qMr.sharedMaterial != _quadMat) qMr.sharedMaterial = _quadMat;
                }
            }
            if (_vehicle != null && _vehicle.vehicleCamera != null && _rvRt != null)
            {
                var cam = _vehicle.vehicleCamera;
                if (!dualLayer)
                {
                    if (allowEnableCamera)
                    {
                        if (!cam.enabled) cam.enabled = true;
                    }
                    else if (_vehicle.vehicleCameraRenderFrames <= 0 && cam.enabled)
                    {
                        cam.enabled = false;
                    }
                }
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                if ((cam.cullingMask & (1 << _rvRenderLayer)) == 0) cam.cullingMask |= (1 << _rvRenderLayer);
                if (Mathf.Abs(cam.orthographicSize - _targetOrtho) > 0.02f) cam.orthographicSize = _targetOrtho;
                if ((cam.transform.localPosition - _targetCamLocalPos).sqrMagnitude > 0.01f) cam.transform.localPosition = _targetCamLocalPos;
                if (!dualLayer && cam.targetTexture != _rvRt) { cam.targetTexture = _rvRt; try { cam.ResetAspect(); } catch { } }
                if (_vehicle.vehicleQuadObj != null && (_vehicle.vehicleQuadObj.transform.localScale - _targetQuadScale).sqrMagnitude > 0.01f)
                    _vehicle.vehicleQuadObj.transform.localScale = _targetQuadScale;
            }
        }

        [HideFromIl2Cpp]
        internal static void OnBeginAnyVehicleCameraRendering(Camera cam)
        {
            if (cam == null) return;
            try
            {
                if (_isoHiddenRenderers.Count > 0)
                    OnEndAnyVehicleCameraRendering(cam);

                RvVehicleAttachment ownerRv = null;
                IntPtr camPtr = cam.Pointer;
                foreach (var kv in ActiveByVehiclePtr)
                {
                    var att = kv.Value;
                    if (att == null || att._vehicle == null || att._vehicle.vehicleCamera == null) continue;
                    if (att._vehicle.vehicleCamera.Pointer == camPtr)
                    {
                        ownerRv = att;
                        break;
                    }
                }

                Vector2 camOrigin = ownerRv != null
                    ? (Vector2)ownerRv.transform.position
                    : (cam.transform.parent != null ? (Vector2)cam.transform.parent.position : (Vector2)cam.transform.position);

                foreach (var kv in ActiveByVehiclePtr)
                {
                    var att = kv.Value;
                    if (att == null || att == ownerRv || att.gameObject == null || att._rig == null) continue;
                    if (Vector2.Distance((Vector2)att.transform.position, camOrigin) > 28f) continue;

                    var rList = att._rig.AllRenderers;
                    for (int i = 0; i < rList.Count; i++)
                    {
                        var mr = rList[i];
                        if (mr != null && mr.enabled)
                        {
                            mr.enabled = false;
                            _isoHiddenRenderers.Add(new IsolatedMeshEntry { Rv = att, Mr = mr });
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void OnEndAnyVehicleCameraRendering(Camera cam)
        {
            try
            {
                for (int i = 0; i < _isoHiddenRenderers.Count; i++)
                {
                    var item = _isoHiddenRenderers[i];
                    if (item.Mr == null) continue;
                    if (item.Rv == null || !item.Rv.IsParked || item.Rv._snapshotInProgress)
                        item.Mr.enabled = true;
                }
                _isoHiddenRenderers.Clear();
            }
            catch
            {
                _isoHiddenRenderers.Clear();
            }
        }

        [HideFromIl2Cpp]
        internal void SyncUpgradesAndVisuals()
        {
            Record?.RecalculateCapacities();
            if (Record != null && Record.HasRoofTurret && _rig != null && _rig.TurretRootGo == null)
            {
                Rv3DMeshBuilder.EnsureRoofTurretBuiltForRig(_rig, _kind, _rvRenderLayer);
            }
            _rig?.SyncUpgrades(Record);
            SyncRigPaintState(GetCurrentPaintId());
            SyncPrimaryVehicleColliderIfNeeded(force: false);
            FurnitureMgr?.SyncAllVisualsAndAnchors(CabinCtrl != null && CabinCtrl.IsLocalInsideOrRoof);
            MarkRvCameraDirty(6);
            RvStatePersistence.SaveCurrentWorld();
        }

        [HideFromIl2Cpp]
        internal void MaintainStandingGrassOcclusion()
        {
            // Grass front overlap suppression is now handled per-frame inside RvManager.SuppressGrassFrontOverlapForActiveRvs
            // after TerrainGrassController.UploadPressers() so TerrainGrassCell.frontRenderer (+60) never covers the RV deck.
        }

        [HideFromIl2Cpp]
        internal float GetExternalPowerRadius()
        {
            return _kind == RvKind.HeavyExpandable ? 12.0f : 9.0f;
        }

        [HideFromIl2Cpp]
        internal float GetExternalPowerMaxRatedWatts()
        {
            return _kind == RvKind.HeavyExpandable ? 900f : 350f;
        }

        [HideFromIl2Cpp]
        internal bool IsStationaryForExternalPower()
        {
            if (!_bound || _vehicle == null || _vehicle.vehicleData == null) return false;
            if (IsRemoteAutopilotActive || IsManualRcDrivingActive) return false;
            if (_vehicle.driverCharacterController != null) return false;
            if (Mathf.Abs(_vehicle.speedFloat) > 0.25f) return false;
            if (_vehicle.realVelocity.sqrMagnitude > 0.04f) return false;
            return true;
        }

        [HideFromIl2Cpp]
        internal bool IsExternalPowerActiveNow()
        {
            return Record != null
                && Record.ExternalPowerExportOn
                && !_extPowerLowBattPaused
                && Record.BatteryWh > 2f
                && IsStationaryForExternalPower();
        }

        [HideFromIl2Cpp]
        internal void ResetExternalExportPending()
        {
            _extPendingDeviceCount = 0;
            _extPendingRatedWatts = 0f;
            _extPendingDrainWatts = 0f;
        }

        [HideFromIl2Cpp]
        internal bool CanAcceptExternalConsumer(float ratedWatts)
        {
            return _extPendingRatedWatts + Mathf.Max(0f, ratedWatts) <= GetExternalPowerMaxRatedWatts() + 0.1f;
        }

        [HideFromIl2Cpp]
        internal void AccumulateExternalConsumer(float ratedWatts)
        {
            _extPendingDeviceCount++;
            float r = Mathf.Max(10f, ratedWatts);
            _extPendingRatedWatts += r;
            _extPendingDrainWatts += r * 0.25f;
        }

        [HideFromIl2Cpp]
        internal void CommitExternalExportSnapshot()
        {
            if (!IsExternalPowerActiveNow())
            {
                ExternalExportDeviceCount = 0;
                ExternalExportRatedWatts = 0f;
                ExternalExportBatteryDrainWatts = 0f;
                return;
            }
            ExternalExportDeviceCount = _extPendingDeviceCount;
            ExternalExportRatedWatts = _extPendingRatedWatts;
            ExternalExportBatteryDrainWatts = _extPendingDrainWatts;
        }

        [HideFromIl2Cpp]
        internal void ClearExternalExportStatsAndMarkGridDirty()
        {
            _extPendingDeviceCount = 0;
            _extPendingRatedWatts = 0f;
            _extPendingDrainWatts = 0f;
            ExternalExportDeviceCount = 0;
            ExternalExportRatedWatts = 0f;
            ExternalExportBatteryDrainWatts = 0f;
            try { ProductionManager.MarkElectricGridDirty(); } catch { }
        }

        [HideFromIl2Cpp]
        internal bool ToggleExternalPowerExport(out string msg)
        {
            msg = "";
            if (Record == null)
            {
                msg = RvL10n.L("房车档案尚未初始化，请稍后再试。", "房車檔案尚未初始化，請稍後再試。", "RV record is not ready yet.");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string deny))
            {
                msg = deny;
                return false;
            }

            if (!Record.ExternalPowerExportOn)
            {
                if (!IsStationaryForExternalPower())
                {
                    msg = RvL10n.L(
                        "请先将房车完全停稳并离开驾驶座，再开启驻车对外供电！",
                        "請先將房車完全停穩並離開駕駛座，再開啟駐車對外供電！",
                        "Park the RV completely and leave the driver seat before enabling V2L power export!");
                    return false;
                }
                if (Record.BatteryWh <= 5f)
                {
                    msg = RvL10n.L(
                        "车载蓄电池电量过低（需 > 5Wh），请待太阳能或引擎充电后再开启对外供电！",
                        "車載蓄電池電量過低（需 > 5Wh），請待太陽能或引擎充電後再開啟對外供電！",
                        "RV battery too low (> 5Wh needed). Recharge via solar or engine first!");
                    return false;
                }

                Record.ExternalPowerExportOn = true;
                _extPowerLowBattPaused = false;
                _nextGridProbeAt = -10f;
                _cachedHasLiveBaseGrid = false;
                _cachedBaseGridMaxW = 0f;
                IsBaseGridCharging = false;
                CurrentGridChargeWatts = 0f;
                RvStatePersistence.SaveCurrentWorld();
                CabinCtrl?.BroadcastCabinState(GameController.instance?.playerCharacter);
                try { ProductionManager.MarkElectricGridDirty(); } catch { }

                msg = RvL10n.L(
                    $"已开启驻车对外供电（覆盖半径 {GetExternalPowerRadius():F0}m · 额定 {GetExternalPowerMaxRatedWatts():F0}W，挪车自动断开）",
                    $"已開啟駐車對外供電（覆蓋半徑 {GetExternalPowerRadius():F0}m · 額定 {GetExternalPowerMaxRatedWatts():F0}W，挪車自動斷開）",
                    $"Parked V2L power export ON ({GetExternalPowerRadius():F0}m radius · max {GetExternalPowerMaxRatedWatts():F0}W; auto-OFF on move)");
                return true;
            }
            else
            {
                Record.ExternalPowerExportOn = false;
                _extPowerLowBattPaused = false;
                _nextGridProbeAt = -10f;
                ClearExternalExportStatsAndMarkGridDirty();
                RvStatePersistence.SaveCurrentWorld();
                CabinCtrl?.BroadcastCabinState(GameController.instance?.playerCharacter);

                msg = RvL10n.L("已关闭驻车对外供电。", "已關閉駐車對外供電。", "Parked V2L external power export OFF.");
                return true;
            }
        }

        [HideFromIl2Cpp]
        internal bool ToggleGridCharge(out string msg)
        {
            msg = "";
            if (Record == null)
            {
                msg = RvL10n.L("房车档案尚未初始化，请稍后再试。", "房車檔案尚未初始化，請稍後再試。", "RV record is not ready yet.");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string deny))
            {
                msg = deny;
                return false;
            }

            Record.GridChargeEnabled = !Record.GridChargeEnabled;
            _nextGridProbeAt = -10f;
            if (Record.GridChargeEnabled && Record.ExternalPowerExportOn)
            {
                Record.ExternalPowerExportOn = false;
                _extPowerLowBattPaused = false;
                ClearExternalExportStatsAndMarkGridDirty();
                msg = RvL10n.L(
                    "已开启基地市电快充，并自动断开驻车对外供电（两者互斥）。",
                    "已開啟基地市電快充，並自動斷開駐車對外供電（兩者互斥）。",
                    "Base grid fast-charging ON (auto-disabled V2L export to prevent loop).");
            }
            else if (Record.GridChargeEnabled)
            {
                float maxGridW = _kind == RvKind.HeavyExpandable ? 1200f : 750f;
                msg = RvL10n.L(
                    $"已开启基地市电快充（停入基地供电范围自动以 +{maxGridW:F0}W 快充）。",
                    $"已開啟基地市電快充（停入基地供電範圍自動以 +{maxGridW:F0}W 快充）。",
                    $"Base grid fast-charging ON (auto +{maxGridW:F0}W when parked inside live base grid).");
            }
            else
            {
                _cachedHasLiveBaseGrid = false;
                _cachedBaseGridMaxW = 0f;
                IsBaseGridCharging = false;
                CurrentGridChargeWatts = 0f;
                msg = RvL10n.L("已关闭基地市电快充。", "已關閉基地市電快充。", "Base grid fast-charging OFF.");
            }
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        internal bool ToggleEmergencyFuelGen(out string msg)
        {
            msg = "";
            if (Record == null || _vehicle == null)
            {
                msg = RvL10n.L("房车档案尚未初始化，请稍后再试。", "房車檔案尚未初始化，請稍後再試。", "RV record is not ready yet.");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string deny))
            {
                msg = deny;
                return false;
            }

            if (!Record.EmergencyFuelGenOn)
            {
                if (!IsStationaryForExternalPower())
                {
                    msg = RvL10n.L(
                        "请先停稳车辆并离开驾驶座，再开启驻车燃油应急发电！",
                        "請先停穩車輛並離開駕駛座，再開啟駐車燃油應急發電！",
                        "Park completely and exit the driver seat before enabling fuel generator!");
                    return false;
                }
                if (!_vehicle.isElectric && _vehicle.fuelTankData != null && _vehicle.fuelTankData.fuel <= 0.25f)
                {
                    msg = RvL10n.L("车载油箱燃油不足，无法启动应急发电！", "車載油箱燃油不足，無法啟動應急發電！", "Insufficient fuel to start emergency generator!");
                    return false;
                }
                Record.EmergencyFuelGenOn = true;
                float genW = _kind == RvKind.HeavyExpandable ? 500f : 350f;
                msg = RvL10n.L(
                    $"已开启野外燃油应急发电（+{genW:F0}W · 接入基地市电或满电时自动休眠省油）。",
                    $"已開啟野外燃油應急發電（+{genW:F0}W · 接入基地市電或滿電時自動休眠省油）。",
                    $"Emergency fuel generator ON (+{genW:F0}W · auto-sleeps when full or on grid).");
            }
            else
            {
                Record.EmergencyFuelGenOn = false;
                IsEmergencyFuelGenActive = false;
                CurrentFuelGenWatts = 0f;
                msg = RvL10n.L("已关闭野外燃油应急发电。", "已關閉野外燃油應急發電。", "Emergency fuel generator OFF.");
            }
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        private void TickWaterAndSolar(float dt)
        {
            if (dt <= 0f || Record == null) return;
            var gc = GameController.instance;
            var gd = gc?.gameData ?? gc?._gameData;

            bool movingOrDriven = _vehicle == null
                || _vehicle.vehicleData == null
                || IsRemoteAutopilotActive
                || IsManualRcDrivingActive
                || _vehicle.driverCharacterController != null
                || Mathf.Abs(_vehicle.speedFloat) > 0.45f
                || _vehicle.realVelocity.sqrMagnitude > 0.16f;

            if (Record.ExternalPowerExportOn)
            {
                if (movingOrDriven)
                {
                    Record.ExternalPowerExportOn = false;
                    _extPowerLowBattPaused = false;
                    ClearExternalExportStatsAndMarkGridDirty();
                    RvStatePersistence.SaveCurrentWorld();
                    CabinCtrl?.BroadcastCabinState(gc?.playerCharacter);

                    var lp = gc?.playerCharacter;
                    bool shouldNotify = lp != null && (
                        (CabinCtrl != null && CabinCtrl.IsLocalInsideOrRoof)
                        || (_vehicle != null && lp.drivingVehicle == _vehicle)
                        || (_vehicle != null && ((Vector2)lp.transform.position - (Vector2)_vehicle.transform.position).sqrMagnitude <= 625f));
                    if (shouldNotify)
                    {
                        RvManager.ShowToast(RvL10n.L(
                            "房车移动或上车，已自动断开驻车对外供电。",
                            "房車移動或上車，已自動斷開駐車對外供電。",
                            "RV moved or entered driver seat — Parked V2L power export disconnected."), false);
                    }
                }
                else
                {
                    if (!_extPowerLowBattPaused && Record.BatteryWh <= 2f)
                    {
                        _extPowerLowBattPaused = true;
                        ClearExternalExportStatsAndMarkGridDirty();
                        var lp = gc?.playerCharacter;
                        bool shouldNotify = lp != null && _vehicle != null &&
                            ((Vector2)lp.transform.position - (Vector2)_vehicle.transform.position).sqrMagnitude <= 625f;
                        if (shouldNotify)
                        {
                            RvManager.ShowToast(RvL10n.L(
                                "车载蓄电池已耗尽，驻车对外供电暂停（补电至 15Wh 后自动恢复）。",
                                "車載蓄電池已耗盡，駐車對外供電暫停（補電至 15Wh 後自動恢復）。",
                                "RV battery depleted — Parked V2L paused (resumes at 15Wh)."), true);
                        }
                    }
                    else if (_extPowerLowBattPaused && Record.BatteryWh >= 15f)
                    {
                        _extPowerLowBattPaused = false;
                        try { ProductionManager.MarkElectricGridDirty(); } catch { }
                    }
                }
            }

            // 1. 基地电网驻车反向快充（每 0.6s 探测一次周边活电基地电网，与 V2L 互斥）
            if (!Record.GridChargeEnabled || Record.ExternalPowerExportOn || movingOrDriven)
            {
                _cachedHasLiveBaseGrid = false;
                _cachedBaseGridMaxW = 0f;
            }
            else if (Time.unscaledTime >= _nextGridProbeAt)
            {
                _nextGridProbeAt = Time.unscaledTime + 0.60f;
                _cachedBaseGridMaxW = RvManager.QueryBaseGridChargeWattsForRv(this, out _cachedHasLiveBaseGrid);
            }
            IsBaseGridCharging = _cachedHasLiveBaseGrid && _cachedBaseGridMaxW > 1f;
            CurrentGridChargeWatts = IsBaseGridCharging ? _cachedBaseGridMaxW : 0f;

            // 2. 太阳能 + 行驶引擎发电
            float dayFrac = gd != null ? (gd.inGameTime - Mathf.Floor(gd.inGameTime)) : 0.5f;
            float sunFactor = 0f;
            if (dayFrac >= 0.24f && dayFrac <= 0.78f)
            {
                float norm = (dayFrac - 0.24f) / 0.54f;
                sunFactor = Mathf.Sin(norm * Mathf.PI);
            }

            float baseWatts = _kind == RvKind.HeavyExpandable ? 180f : 80f;
            if (Record.HasSolarArray) baseWatts *= 2.0f;
            float solarW = baseWatts * sunFactor;
            if (gd != null && gd.isRaining) solarW *= 0.35f;

            float altW = (_vehicle.driverCharacterController != null && _vehicle.speedFloat > 0.5f) ? 65f : 0f;
            CurrentSolarWatts = solarW + altW;

            float lightDrainW = (CabinCtrl != null && CabinCtrl.IsCabinLightsActive) ? 12f : 0f;
            float extDrainW = IsExternalPowerActiveNow() ? ExternalExportBatteryDrainWatts : 0f;
            float arcDrainW = GetArcFurnaceDrainWatts();
            float maxCapWh = EffectiveMaxBatteryWh;

            // 3. 野外驻车燃油应急发电
            IsEmergencyFuelGenActive = false;
            CurrentFuelGenWatts = 0f;
            if (Record.EmergencyFuelGenOn)
            {
                if (movingOrDriven)
                {
                    Record.EmergencyFuelGenOn = false;
                    RvStatePersistence.SaveCurrentWorld();
                }
                else if (!IsBaseGridCharging)
                {
                    bool hasFuel = _vehicle.isElectric || _vehicle.fuelTankData == null || _vehicle.fuelTankData.fuel > 0.20f;
                    if (!hasFuel)
                    {
                        Record.EmergencyFuelGenOn = false;
                        RvStatePersistence.SaveCurrentWorld();
                        var lp = gc?.playerCharacter;
                        if (lp != null && _vehicle != null && ((Vector2)lp.transform.position - (Vector2)_vehicle.transform.position).sqrMagnitude <= 625f)
                        {
                            RvManager.ShowToast(RvL10n.L(
                                "房车燃油耗尽，野外应急发电已自动停止。",
                                "房車燃油耗盡，野外應急發電已自動停止。",
                                "Fuel depleted — RV emergency generator stopped."), true);
                        }
                    }
                    else
                    {
                        bool needsPower = Record.BatteryWh < maxCapWh - 2f || arcDrainW > 1f || extDrainW > 1f;
                        if (needsPower)
                        {
                            IsEmergencyFuelGenActive = true;
                            CurrentFuelGenWatts = _kind == RvKind.HeavyExpandable ? 500f : 350f;
                            if (!_vehicle.isElectric && _vehicle.fuelTankData != null)
                            {
                                float fuelRate = _kind == RvKind.HeavyExpandable ? 0.042f : 0.028f;
                                _vehicle.fuelTankData.fuel = Mathf.Max(0f, _vehicle.fuelTankData.fuel - fuelRate * dt);
                            }
                        }
                    }
                }
            }

            // Charge in Wh (scaled smoothly to real time: ~100W adds ~100 Wh per 60 real sec -> / 36f)
            float totalGenW = CurrentSolarWatts + CurrentGridChargeWatts + CurrentFuelGenWatts;
            float netWhPerSec = (totalGenW - lightDrainW - extDrainW - arcDrainW) / 36f;
            Record.BatteryWh = Mathf.Clamp(Record.BatteryWh + netWhPerSec * dt, 0f, maxCapWh);

            // Rainwater harvest when parked outdoors (or driving in rain)
            if (gd != null && gd.isRaining)
            {
                float rainRate = _kind == RvKind.HeavyExpandable ? 0.45f : 0.25f;
                Record.RawRainWaterLiters = Mathf.Min(Record.MaxWaterLiters, Record.RawRainWaterLiters + rainRate * dt);
            }

            // Electric onboard water purifier converts raw -> clean when battery > 12 Wh
            if (Record.RawRainWaterLiters > 0.01f && Record.CleanWaterLiters < Record.MaxWaterLiters && Record.BatteryWh > 12f)
            {
                float conv = Mathf.Min(Record.RawRainWaterLiters, Mathf.Min(Record.MaxWaterLiters - Record.CleanWaterLiters, 0.35f * dt));
                if (conv > 0f)
                {
                    Record.RawRainWaterLiters -= conv;
                    Record.CleanWaterLiters += conv;
                    Record.BatteryWh = Mathf.Max(0f, Record.BatteryWh - conv * 0.8f);
                }
            }

            if (Time.unscaledTime - _lastSolarSaveTime > 20f)
            {
                _lastSolarSaveTime = Time.unscaledTime;
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        [HideFromIl2Cpp]
        internal bool TryDrinkCleanWater(HumanCharacterController player, float liters, out string msg)
        {
            msg = "";
            if (player == null || player.characterData == null || player.characterData.characterStatusData == null)
            {
                msg = RvL10n.L("无法读取角色状态", "無法讀取角色狀態", "Cannot read player status");
                return false;
            }
            if (Record == null || Record.CleanWaterLiters < 0.2f)
            {
                msg = RvL10n.L(
                    "车载净水箱已空！等待雨天蓄水过滤或补给净水",
                    "車載淨水箱已空！等待雨天蓄水過濾或補給淨水",
                    "Clean water tank is empty! Wait for rain or refill water.");
                return false;
            }

            float used = Mathf.Min(liters, Record.CleanWaterLiters);
            Record.CleanWaterLiters = Mathf.Max(0f, Record.CleanWaterLiters - used);
            var st = player.characterData.characterStatusData;
            float maxT = Mathf.Max(100f, st.maxThirst);
            st.thirst = Mathf.Min(maxT, st.thirst + maxT * 0.40f);
            RvStatePersistence.SaveCurrentWorld();
            msg = RvL10n.L(
                $"已饮用车载过滤净水 {used:F1}L（解渴度大幅恢复 · 剩余 {Record.CleanWaterLiters:F1}L）",
                $"已飲用車載過濾淨水 {used:F1}L（解渴度大幅恢復 · 剩餘 {Record.CleanWaterLiters:F1}L）",
                $"Drank {used:F1}L filtered RV water (Thirst restored · {Record.CleanWaterLiters:F1}L left)");
            return true;
        }

        [HideFromIl2Cpp]
        internal static string GetFacingNameCn(RvFacing facing)
        {
            switch (facing)
            {
                case RvFacing.North: return RvL10n.L("朝北", "朝北", "North");
                case RvFacing.West: return RvL10n.L("朝西", "朝西", "West");
                case RvFacing.South: return RvL10n.L("朝南", "朝南", "South");
                default: return RvL10n.L("朝东", "朝東", "East");
            }
        }

        [HideFromIl2Cpp]
        internal static Vector2 FacingToUnitVec(RvFacing facing)
        {
            switch (facing)
            {
                case RvFacing.North: return Vector2.up;
                case RvFacing.West: return Vector2.left;
                case RvFacing.South: return Vector2.down;
                default: return Vector2.right;
            }
        }

        [HideFromIl2Cpp]
        internal Vector2 GetLiveWorldForward2D()
        {
            if (_vehicle == null) return Vector2.right;
            Vector2 origin = _vehicle.transform.position;
            try
            {
                if (_vehicle.headlight_Left != null && _vehicle.headlight_Right != null)
                {
                    Vector2 mid = ((Vector2)_vehicle.headlight_Left.transform.position +
                                   (Vector2)_vehicle.headlight_Right.transform.position) * 0.5f;
                    Vector2 d = mid - origin;
                    if (d.sqrMagnitude > 0.01f) return d.normalized;
                }
                if (_vehicle.headlight_Left != null)
                {
                    Vector2 d = (Vector2)_vehicle.headlight_Left.transform.position - origin;
                    if (d.sqrMagnitude > 0.01f) return d.normalized;
                }
                if (_vehicle.steeringTireList != null && _vehicle.steeringTireList.Count > 0 && _vehicle.steeringTireList[0] != null)
                {
                    Vector2 d = (Vector2)_vehicle.steeringTireList[0].transform.position - origin;
                    if (d.sqrMagnitude > 0.01f) return d.normalized;
                }
                Vector2 up = _vehicle.transform.up;
                if (up.sqrMagnitude > 0.01f) return up.normalized;
            }
            catch { }
            return Vector2.right;
        }

        [HideFromIl2Cpp]
        internal RvFacing DetectNearestCardinalFacing()
        {
            Vector2 fwd = GetLiveWorldForward2D();
            if (Mathf.Abs(fwd.x) >= Mathf.Abs(fwd.y))
                return fwd.x >= 0f ? RvFacing.East : RvFacing.West;
            return fwd.y >= 0f ? RvFacing.North : RvFacing.South;
        }

        [HideFromIl2Cpp]
        internal float ComputeCalibratedEulerZForFacing(RvFacing targetFacing)
        {
            if (_vehicle == null) return 0f;
            Vector2 curFwd = GetLiveWorldForward2D();
            Vector2 tgtFwd = FacingToUnitVec(targetFacing);
            float delta = Vector2.SignedAngle(curFwd, tgtFwd);
            float curZ = _vehicle.vehicleData != null ? _vehicle.vehicleData.eularAngleZ : _vehicle.transform.eulerAngles.z;
            return Mathf.Repeat(curZ + delta + 180f, 360f) - 180f;
        }

        [HideFromIl2Cpp]
        internal bool IsEngineRunning()
        {
            return _vehicle != null && _vehicle.engine != null && _vehicle.engine.engineRunningFlag;
        }

        [HideFromIl2Cpp]
        internal float GetFuelPercent()
        {
            if (_vehicle == null || _vehicle.fuelTankData == null || _vehicle.vehicleFuelTankSize <= 1f) return 0f;
            return Mathf.Clamp((_vehicle.fuelTankData.fuel / _vehicle.vehicleFuelTankSize) * 100f, 0f, 100f);
        }

        [HideFromIl2Cpp]
        internal float GetHullPercent()
        {
            if (_vehicle == null) return 0f;
            var bw = _vehicle.bodyworkData ?? _vehicle.vehicleData?.GetPartDataByPartType(VehiclePartType.BodyWork);
            if (bw != null && bw.maxhp > 0.1f)
                return Mathf.Clamp((bw.hp / bw.maxhp) * 100f, 0f, 100f);
            return _vehicle.vehicleBodyWorkHP > 0f ? 100f : 0f;
        }

        [HideFromIl2Cpp]
        private void TickTelemetrySnapshotSync(bool force)
        {
            if (!force && Time.unscaledTime < _nextPersistPosSyncAt) return;
            _nextPersistPosSyncAt = Time.unscaledTime + 2.0f;
            SyncTelemetrySnapshotToRecord();
        }

        [HideFromIl2Cpp]
        internal void SyncTelemetrySnapshotToRecord()
        {
            if (!_bound || _vehicle == null || Record == null) return;
            try
            {
                Vector3 pos = _vehicle.transform.position;
                Record.HasLastWorldPos = true;
                Record.LastWorldX = pos.x;
                Record.LastWorldY = pos.y;
                Record.LastZLevel = _vehicle.vehicleData != null ? (int)_vehicle.vehicleData.zLevel : 0;
                Record.LastFuelPct = GetFuelPercent();
                Record.LastHullPct = GetHullPercent();
                RvStatePersistence.StampRecordCurrentIsland(Record);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void TickRemoteDrivingSafety()
        {
            if (!IsRemoteAutopilotActive && !IsManualRcDrivingActive) return;
            if (_vehicle == null || _vehicle.vehicleBodyWorkHP <= 0f || IsParked)
            {
                StopAllRemoteDriving(false);
                return;
            }

            if (_savedDriverlessSpeedCeiling < 0f)
                _savedDriverlessSpeedCeiling = _vehicle.driverlessSpeedCeiling;
            if (_vehicle.driverlessSpeedCeiling < 900f)
                _vehicle.driverlessSpeedCeiling = 999f;

            var player = GameController.instance?.playerCharacter;
            if (IsManualRcDrivingActive && _vehicle.driverCharacterController != null)
            {
                // Player stepped into the driver seat manually
                StopAllRemoteDriving(false);
                return;
            }

            if (IsManualRcDrivingActive && player != null &&
                Vector2.Distance(player.transform.position, _vehicle.transform.position) > 95f)
            {
                StopAllRemoteDriving(true);
                RvManager.StopKeyboardRcCapture();
                RvManager.ShowToast(RvL10n.L(
                    "房车已超出手动遥控范围（95米），已自动刹停！",
                    "房車已超出手動遙控範圍（95公尺），已自動煞停！",
                    "RV exceeded manual RC range (95m) — auto-braked!"), true);
                return;
            }

            // 按钮松手且未开启键盘控车时，车速归零满 0.6s 自动释放 IsManualRcDrivingActive，
            // 避免长期挂着 "手动遥控挪车中" 并锁死重型拓展舱
            if (IsManualRcDrivingActive && !RvManager.IsRcKeyboardCaptureActive)
            {
                bool activeInput = Mathf.Abs(RcThrottle) > 0.05f || Mathf.Abs(RcSteer) > 0.05f || RcHandbrake;
                if (!activeInput)
                {
                    float spdSq = _vehicle.m_rigidbody != null ? _vehicle.m_rigidbody.velocity.sqrMagnitude : 0f;
                    if (_rcIdleSince < 0f) _rcIdleSince = Time.unscaledTime;
                    if (spdSq < 0.025f && Time.unscaledTime - _rcIdleSince >= 0.6f)
                    {
                        StopAllRemoteDriving(false);
                        return;
                    }
                }
                else
                {
                    _rcIdleSince = -1f;
                }
            }

            if (IsRemoteAutopilotActive)
            {
                var ap = _vehicle.autopilot;
                if (ap == null || ap.CurrentState == VehicleAutopilot.State.Off)
                {
                    StopAllRemoteDriving(false);
                }
                else if (ap.CurrentState == VehicleAutopilot.State.Failed)
                {
                    StopAllRemoteDriving(true);
                    RvManager.ShowToast(RvL10n.L(
                        "【房车自动驾驶】路径规划受阻或目标超出已加载区块，已原地刹停！",
                        "【房車自動駕駛】路徑規劃受阻或目標超出已載入區塊，已原地煞停！",
                        "[RV Autopilot] Path blocked or target outside loaded chunks — braked!"), true);
                }
                else if (ap.CurrentState == VehicleAutopilot.State.Arrived)
                {
                    OnRemoteAutopilotArrived();
                }
            }
        }

        [HideFromIl2Cpp]
        private bool TryEnsureStarterBatteryForRemote(out bool jumpStarted, out string failMsg)
        {
            jumpStarted = false;
            failMsg = "";
            if (_vehicle == null) return false;

            var bat = _vehicle.batteryData;
            if (bat == null || bat.hp <= 0f)
            {
                failMsg = RvL10n.L(
                    "房车启动电瓶缺失或已损毁，无法远程启动引擎！",
                    "房車啟動電瓶缺失或已損毀，無法遠端啟動引擎！",
                    "Starter battery is missing or destroyed; cannot remote-start engine!");
                return false;
            }

            if (bat.CanStartEngine()) return true;

            if (Record != null && Record.BatteryWh >= 12f)
            {
                try
                {
                    float cap = Mathf.Max(20f, bat.GetBatteryCapacity());
                    float cur = Mathf.Max(0f, bat.GetBatteryPower());
                    float target = Mathf.Min(cap, Mathf.Max(cur + 18f, cap * 0.25f));
                    bat.SetBatteryPower(target);
                    if (bat.CanStartEngine())
                    {
                        Record.BatteryWh = Mathf.Max(0f, Record.BatteryWh - 10f);
                        jumpStarted = true;
                        ZedRVPlugin.LogSource?.LogInfo($"[ZedRV] RC DC-DC jump-started starter battery for {Uid}: bat={target:F1}/{cap:F1}, cabinWh={Record.BatteryWh:F1}");
                        return true;
                    }
                }
                catch { }
            }

            failMsg = RvL10n.L(
                "启动电瓶亏电，且房车生活电池剩余不足（<12Wh）无法自动搭电，请先充电！",
                "啟動電瓶虧電，且房車生活電池剩餘不足（<12Wh）無法自動搭電，請先充電！",
                "Starter battery depleted and cabin battery (<12Wh) cannot jump-start. Recharge first!");
            return false;
        }

        [HideFromIl2Cpp]
        internal bool EnsureEngineRunningForRemote(out string failMsg, bool allowJumpStart = true)
        {
            failMsg = "";
            if (_vehicle == null || _vehicle.vehicleBodyWorkHP <= 0f)
            {
                failMsg = RvL10n.L(
                    "房车当前处于损坏不可驾驶状态，无法启动！",
                    "房車目前處於損壞不可駕駛狀態，無法啟動！",
                    "RV is too damaged to drive or remote-start!");
                return false;
            }

            var engPart = _vehicle.engine?.engineData ?? _vehicle.vehicleData?.GetPartDataByPartType(VehiclePartType.Engine);
            if (engPart != null && engPart.hp <= 0f)
            {
                failMsg = RvL10n.L(
                    "房车发动机已损坏（HP 归零），请先修复发动机后再远程启动！",
                    "房車發動機已損壞（HP 歸零），請先修復發動機後再遠端啟動！",
                    "RV engine is destroyed (0 HP). Repair the engine before remote-starting!");
                return false;
            }

            bool isElec = _vehicle.isElectric;
            if (!isElec)
            {
                try { isElec = GameController.instance != null && _vehicle.vehicleData != null && GameController.instance.IsElectricVehicleId(_vehicle.vehicleData.vehicleId); } catch { }
            }

            if (!isElec && _vehicle.fuelTankData != null && _vehicle.fuelTankData.fuel <= 0.05f)
            {
                failMsg = RvL10n.L(
                    "房车油箱已空，无法启动引擎或自动驾驶！请先加油。",
                    "房車油箱已空，無法啟動引擎或自動駕駛！請先加油。",
                    "Fuel tank is empty! Refuel before starting engine or Autopilot.");
                return false;
            }

            bool alreadyRunning = IsEngineRunning();
            bool jumpStarted = false;
            if (!alreadyRunning && allowJumpStart)
            {
                if (!TryEnsureStarterBatteryForRemote(out jumpStarted, out failMsg))
                    return false;
            }

            if (_vehicle.m_rigidbody != null)
            {
                if (_vehicle.m_rigidbody.bodyType != RigidbodyType2D.Dynamic)
                    _vehicle.m_rigidbody.bodyType = RigidbodyType2D.Dynamic;
                if (_vehicle.m_rigidbody.IsSleeping())
                    _vehicle.m_rigidbody.WakeUp();
            }
            _vehicle.handbrakeInputFrame = -999;

            if (!alreadyRunning)
            {
                var player = GameController.instance?.playerCharacter;
                bool tempSetDriver = false;
                if (_vehicle.driverCharacterController == null && player != null)
                {
                    _vehicle.driverCharacterController = player;
                    tempSetDriver = true;
                }
                try
                {
                    try { _vehicle.StartEngine(); } catch (Exception ex) { ZedRVPlugin.LogSource?.LogWarning($"[ZedRV] StartEngine ex: {ex.Message}"); }
                    if (!IsEngineRunning() && _vehicle.engine != null)
                    {
                        try { _vehicle.engine.OnEngineStart(); } catch { }
                    }
                }
                finally
                {
                    if (tempSetDriver && _vehicle != null && _vehicle.driverCharacterController == player)
                        _vehicle.driverCharacterController = null;
                }
            }

            if (!IsEngineRunning())
            {
                bool canStartBat = false;
                try { canStartBat = _vehicle.batteryData != null && _vehicle.batteryData.CanStartEngine(); } catch { }
                float fuel = _vehicle.fuelTankData != null ? _vehicle.fuelTankData.fuel : -1f;
                ZedRVPlugin.LogSource?.LogWarning($"[ZedRV] Remote ignition failed for {Uid}: bodyHP={_vehicle.vehicleBodyWorkHP:F1}, engHP={(engPart != null ? engPart.hp : -1f):F1}, fuel={fuel:F2}, batCanStart={canStartBat}");
                failMsg = RvL10n.L(
                    "无法点燃房车引擎，请检查电瓶电量、燃油及发动机耐久！",
                    "無法點燃房車引擎，請檢查電瓶電量、燃油及發動機耐久！",
                    "Failed to ignite RV engine. Check starter battery, fuel and engine condition!");
                return false;
            }

            if (jumpStarted)
            {
                RvManager.ShowToast(RvL10n.L(
                    "原车启动电瓶亏电，已从房车生活电池自动搭电 10Wh 点燃引擎！",
                    "原車啟動電瓶虧電，已從房車生活電池自動搭電 10Wh 點燃引擎！",
                    "Starter battery was low — auto jump-started (10Wh) from RV cabin battery!"), true);
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal bool TryAutoRestartEngineDuringRc(out string failReason)
        {
            failReason = "";
            if (IsEngineRunning()) return true;
            if (Time.unscaledTime < _nextRemoteEngineRetryAt) return true;
            _nextRemoteEngineRetryAt = Time.unscaledTime + 1.5f;

            if (EnsureEngineRunningForRemote(out failReason, allowJumpStart: true))
                return true;

            StopAllRemoteDriving(true);
            return false;
        }

        [HideFromIl2Cpp]
        internal bool ToggleRemoteEngine(out string msg)
        {
            msg = "";
            if (!_bound || _vehicle == null)
            {
                msg = RvL10n.L("未找到可用房车", "未找到可用房車", "No available RV found");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string deny))
            {
                msg = deny;
                return false;
            }

            if (IsEngineRunning())
            {
                StopAllRemoteDriving(true);
                RvManager.StopKeyboardRcCapture();
                try { _vehicle.StopEngine(); } catch { }
                if (IsEngineRunning() && _vehicle.engine != null)
                {
                    try { _vehicle.engine.OnEngineStop(); } catch { }
                }
                msg = RvL10n.L("已远程关闭房车引擎并拉起驻车制动！", "已遠端關閉房車引擎並拉起駐車制動！", "RV engine shut down remotely with brake applied!");
                return true;
            }

            if (!EnsureEngineRunningForRemote(out msg, allowJumpStart: true))
                return false;

            msg = RvL10n.L("房车引擎已远程启动，怠速待命中！", "房車引擎已遠端啟動，怠速待機中！", "RV engine started remotely and idling ready!");
            return true;
        }

        [HideFromIl2Cpp]
        internal VehicleAutopilot EnsureNativeAutopilotConfigured()
        {
            if (_vehicle == null) return null;
            VehicleAutopilot ap = null;
            try
            {
                ap = _vehicle.GetComponent<VehicleAutopilot>();
                if (ap == null)
                    ap = _vehicle.gameObject.AddComponent<VehicleAutopilot>();
                if (ap == null) return null;

                ap.vehicle = _vehicle;
                ap.enabled = true;
                // Critical: BasicVehicle.get_autopilot caches null if queried before AddComponent
                _vehicle.autopilotCache = ap;
                _vehicle.autopilotCached = true;

                if (!_autopilotConfigured)
                {
                    _autopilotConfigured = true;
                    // 房车自动寻路专属调校：收紧轮距与到达半径，结合 FixedUpdate 期间的静态传感器余量缩窄适配宽体房车
                    ap.arriveRadius = (_kind == RvKind.HeavyExpandable) ? 5.8f : 5.0f;
                    if (Mathf.Approximately(ap.wheelBase, 2.8f) || ap.wheelBase > 3.1f)
                        ap.wheelBase = (_kind == RvKind.HeavyExpandable) ? 3.05f : 2.65f;
                }
            }
            catch { }
            return ap;
        }

        public struct AutopilotScopedBoundsState
        {
            public bool Applied;
            public Vector2 SavedVehicleSize;
        }

        [HideFromIl2Cpp]
        internal void BeginAutopilotCompactBounds(out AutopilotScopedBoundsState state)
        {
            state = default;
            if (_vehicle == null) return;
            try
            {
                // 只调整当前车辆实例的 vehicleSize，严禁读写 AutopilotSensors 静态常量字段！
                // （IL2CPP 中写 AutopilotSensors.FlimsyMaxSize 等伪常量字段会错位覆写同静态块里的 candidateSteers 数组指针，导致读档/切岛卸载时 GameAssembly 访问冲突崩溃）
                state.SavedVehicleSize = _vehicle.vehicleSize;

                float origW = _origVehicleSize.x > 0.1f ? _origVehicleSize.x : state.SavedVehicleSize.x * 0.6f;
                float origL = _origVehicleSize.y > 0.1f ? _origVehicleSize.y : state.SavedVehicleSize.y * 0.6f;
                float navW = Mathf.Min(state.SavedVehicleSize.x, Mathf.Max(1.65f, origW * 1.12f));
                float navL = Mathf.Min(state.SavedVehicleSize.y, Mathf.Max(3.30f, origL * 1.18f));
                _vehicle.vehicleSize = new Vector2(navW, navL);
                state.Applied = true;
            }
            catch
            {
                state.Applied = false;
            }
        }

        [HideFromIl2Cpp]
        internal void EndAutopilotCompactBounds(AutopilotScopedBoundsState state)
        {
            if (!state.Applied) return;
            try
            {
                if (_vehicle != null && state.SavedVehicleSize.sqrMagnitude > 0.01f)
                    _vehicle.vehicleSize = state.SavedVehicleSize;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal bool IsTerrainObjectRammableByAutopilot(TerrainObject to)
        {
            if (to == null || !HasActivePlow()) return false;
            if (RvHarmonyPatches.IsProtectedPlayerOrBaseBuilding(to)) return false;
            if (RvHarmonyPatches.IsProtectedOreObject(to))
                return Record != null && Record.PlowAllowMineOre;
            if (RvHarmonyPatches.IsVanillaNaturalTree(to) || RvHarmonyPatches.IsVanillaPlainRock(to))
                return true;
            try
            {
                if (to.objectData != null && !to.objectData.isPlayerBuilt && to.objectData.objectAttrId < 800000)
                {
                    var attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                    if (attr != null && attr.destructible && !attr.isProductionObject && attr.defaultHP <= 600f)
                        return true;
                }
            }
            catch { }
            return false;
        }

        // ---------------------------------------------------------------------
        // 车体防穿模僵尸排斥护盾 + 前铲独立耐久护胎清障系统
        // ---------------------------------------------------------------------

        internal bool IsInPlowZeroDamageWindow
        {
            [HideFromIl2Cpp]
            get => HasActivePlow() && Time.unscaledTime <= _plowZeroDamageUntil;
        }

        [HideFromIl2Cpp]
        internal bool HasAnyFrontPlow() => Record != null && (Record.HasBullbar || Record.HasFrontSpikes);

        [HideFromIl2Cpp]
        internal float GetMaxPlowDurability()
        {
            if (Record == null) return 0f;
            if (!Record.HasBullbar && !Record.HasFrontSpikes) return 0f;
            bool isHeavy = _kind == RvKind.HeavyExpandable;
            if (Record.HasBullbar && Record.HasFrontSpikes)
                return isHeavy ? 1200f : 800f;
            if (Record.HasFrontSpikes)
                return isHeavy ? 1000f : 600f;
            return isHeavy ? 700f : 400f;
        }

        [HideFromIl2Cpp]
        internal float GetCurrentPlowDurability()
        {
            if (Record == null || !HasAnyFrontPlow()) return 0f;
            float max = GetMaxPlowDurability();
            if (Record.PlowDurability < -0.5f)
            {
                Record.PlowDurability = max;
                RvStatePersistence.SaveCurrentWorld();
            }
            Record.PlowDurability = Mathf.Clamp(Record.PlowDurability, 0f, max);
            return Record.PlowDurability;
        }

        [HideFromIl2Cpp]
        internal bool HasActivePlow() => HasAnyFrontPlow() && (Record == null || Record.PlowEnabled) && GetCurrentPlowDurability() > 0.5f;

        [HideFromIl2Cpp]
        internal void ResetPlowDurabilityOnInstall()
        {
            if (Record == null) return;
            Record.PlowDurability = HasAnyFrontPlow() ? GetMaxPlowDurability() : 0f;
            RvStatePersistence.SaveCurrentWorld();
        }

        [HideFromIl2Cpp]
        internal void ArmPlowZeroDamageWindow(float duration = 0.45f)
        {
            _plowZeroDamageUntil = Mathf.Max(_plowZeroDamageUntil, Time.unscaledTime + duration);
        }

        [HideFromIl2Cpp]
        internal void ConsumePlowDurability(float amount)
        {
            if (Record == null || !HasAnyFrontPlow() || amount <= 0f) return;
            float cur = GetCurrentPlowDurability();
            if (cur <= 0f) return;
            float next = Mathf.Max(0f, cur - amount);
            Record.PlowDurability = next;
            if (next <= 0.5f)
            {
                Record.PlowDurability = 0f;
                if (Time.unscaledTime - _lastPlowBrokenToastAt > 4f)
                {
                    _lastPlowBrokenToastAt = Time.unscaledTime;
                    RvManager.ShowToast(RvL10n.L(
                        "前部防撞铲耐久已耗尽！请在中控面板使用少量铁块一键修复。",
                        "前部防撞鏟耐久已耗盡！請在中控面板使用少量鐵塊一鍵修復。",
                        "Front plow durability depleted! Repair it with iron at the dashboard."), true);
                }
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        [HideFromIl2Cpp]
        internal bool TryRepairPlow(HumanCharacterController player, out string msg)
        {
            msg = "";
            if (Record == null || !HasAnyFrontPlow())
            {
                msg = RvL10n.L("请先安装【前部重型防撞杠】或【前部破障尖刺】！", "請先安裝【前部重型防撞槓】或【前部破障尖刺】！", "Install Bullbar or Breacher Spikes first!");
                return false;
            }
            float max = GetMaxPlowDurability();
            float cur = GetCurrentPlowDurability();
            if (cur >= max - 0.5f)
            {
                msg = RvL10n.L("前部防撞铲当前满耐久，无需修复。", "前部防撞鏟目前滿耐久，無需修復。", "Front plow is already at full durability.");
                return false;
            }

            bool freeBuild = Rv3DFurnitureManager.IsDevFreeBuildEnabled();
            if (!freeBuild)
            {
                float missingFrac = Mathf.Clamp01((max - cur) / Mathf.Max(1f, max));
                int needIron = Mathf.Clamp(Mathf.CeilToInt(missingFrac * (_kind == RvKind.HeavyExpandable ? 4f : 2f)), 1, 4);
                var specs = new[] { RvCatalogAndAssets.Mat(8, needIron, null, needIron, "铁块", "鐵塊", "Iron") };
                var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                var cd = player?.characterData;
                var counts = RvCatalogAndAssets.CountPlayerMaterials(cd, _vehicle?.vehicleData);
                if (!RvCatalogAndAssets.HasAllIngredients(ings, counts))
                {
                    counts.TryGetValue(8, out int have);
                    msg = RvL10n.L(
                        $"修复前铲需要 {needIron} 块【铁块】（背包与车仓合计仅有 {have} 块）。",
                        $"修復前鏟需要 {needIron} 塊【鐵塊】（背包與車倉合計僅有 {have} 塊）。",
                        $"Need {needIron} Iron to repair front plow (have {have}).");
                    return false;
                }
                if (!RvCatalogAndAssets.ConsumeIngredients(cd, _vehicle?.vehicleData, ings))
                {
                    msg = RvL10n.L("消耗修复材料失败，请检查背包与车仓。", "消耗修復材料失敗，請檢查背包與車倉。", "Failed to consume repair materials.");
                    return false;
                }
            }

            Record.PlowDurability = max;
            RvStatePersistence.SaveCurrentWorld();
            msg = RvL10n.L(
                $"前部防撞铲已满额修复（{max:F0}/{max:F0}），清障 0 伤车护胎就绪！",
                $"前部防撞鏟已滿額修復（{max:F0}/{max:F0}），清障 0 傷車護胎就緒！",
                $"Front plow fully repaired ({max:F0}/{max:F0})!");
            return true;
        }

        [HideFromIl2Cpp]
        private void TickZombieAntiIntrusion()
        {
            if (Time.unscaledTime < _nextZombieGuardAt) return;
            _nextZombieGuardAt = Time.unscaledTime + 0.08f;

            if (CabinCtrl == null || _vehicle?.vehicleData == null || _vehicle.vehicleBodyWorkHP <= 0f) return;
            bool isHidden = false;
            try { isHidden = _vehicle.isLayerHidden || _vehicle.layerHiddenFlag; } catch { }
            if (isHidden) return;

            var chars = GameController.instance?.characterList;
            if (chars == null || chars.Count == 0) return;

            Vector2 vehPos = _vehicle.transform.position;
            float speed = _vehicle.realVelocity.magnitude;
            bool isHeavy = _kind == RvKind.HeavyExpandable;
            float halfX = isHeavy ? 1.38f : 1.18f;
            float yMin = isHeavy ? -3.38f : -2.68f;
            float yMax = isHeavy ? +3.34f : +2.64f;
            bool slideExpanded = isHeavy && CabinCtrl.SlideOutProgress > 0.15f;
            float slideHalfX = slideExpanded
                ? halfX + CabinCtrl.GetMeta().SlideOutTravelX * CabinCtrl.SlideOutProgress + 0.10f
                : halfX;
            int vehVz = (int)_vehicle.ZLevel;

            for (int i = 0; i < chars.Count; i++)
            {
                var ch = chars[i];
                if (ch == null || ch.isPlayer || ch.deadFlag || ch.netDeadFlag) continue;
                try { if (!ch.gameObject.activeInHierarchy) continue; } catch { continue; }
                // 严禁误推人类玩家与幸存者队友
                if (ch.TryCast<HumanCharacterController>() != null) continue;
                bool isHostile = ch.IsTargetableByHumans ||
                                 ch.TryCast<ZombieController>() != null ||
                                 ch.TryCast<HordeZombieController>() != null;
                if (!isHostile) continue;

                Vector2 zPos = ch.transform.position;
                float distSq = (zPos - vehPos).sqrMagnitude;
                if (distSq > 49f) continue;

                // 严禁地面僵尸爬上房车车顶图层
                if (distSq <= 20.25f && (ch.standVz > vehVz || ch.standRoofLayerFlag))
                {
                    ch.standVz = vehVz;
                    ch.standRoofLayerFlag = false;
                }

                if (!CabinCtrl.TryWorld2DToCabinBp(zPos, 0f, 0, out Vector3 zBp)) continue;
                bool inSlideY = slideExpanded && zBp.y >= -0.58f && zBp.y <= 1.38f;
                float activeHalfX = inSlideY ? slideHalfX : halfX;
                if (zBp.x < -activeHalfX || zBp.x > activeHalfX || zBp.y < yMin || zBp.y > yMax)
                    continue;

                // 高速向前行驶且敌人在车头正面时，保留原版正面撞击碾压手感；穿到中后段立即滑移推出两侧
                if (speed > 1.8f && zBp.y < -1.15f) continue;

                float outX = zBp.x;
                float outY = zBp.y;
                if (speed > 1.8f)
                {
                    outX = zBp.x >= 0f ? (activeHalfX + 0.34f) : (-activeHalfX - 0.34f);
                }
                else
                {
                    float dLeft = activeHalfX - zBp.x;
                    float dRight = zBp.x + activeHalfX;
                    float dFront = zBp.y - yMin;
                    float dBack = yMax - zBp.y;
                    float m = Mathf.Min(Mathf.Min(dLeft, dRight), Mathf.Min(dFront, dBack));
                    if (Mathf.Approximately(m, dLeft)) outX = activeHalfX + 0.30f;
                    else if (Mathf.Approximately(m, dRight)) outX = -activeHalfX - 0.30f;
                    else if (Mathf.Approximately(m, dFront)) outY = yMin - 0.30f;
                    else outY = yMax + 0.30f;
                }

                Vector2 pushW = CabinCtrl.CabinBpToWorld2D(new Vector3(outX, outY, 0f), 0);
                ch.transform.position = new Vector3(pushW.x, pushW.y, ch.transform.position.z);
                if (ch.m_rigidbody != null)
                {
                    Vector2 away = pushW - zPos;
                    if (away.sqrMagnitude > 1e-4f)
                    {
                        away.Normalize();
                        float vn = Vector2.Dot(ch.m_rigidbody.velocity, away);
                        if (vn < 0f) ch.m_rigidbody.velocity -= away * vn;
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        internal void EnqueueDeferredPlowClear(TerrainObject to, Vector2 moveDir)
        {
            if (to == null || to.isDestroyed || to.destroyedFlag || !HasActivePlow()) return;
            if (_deferredPlowQueue.Count >= 24) return;
            int tid = to.GetInstanceID();
            if (!_recentlyPlowedToIds.Add(tid)) return;
            _deferredPlowQueue.Add((to, moveDir));
        }

        [HideFromIl2Cpp]
        private void DrainDeferredPlowQueue()
        {
            if (_deferredPlowQueue.Count == 0) return;
            try
            {
                if (!HasActivePlow() || _vehicle == null || _vehicle.vehicleBodyWorkHP <= 0f)
                {
                    _deferredPlowQueue.Clear();
                    return;
                }
                for (int i = 0; i < _deferredPlowQueue.Count; i++)
                {
                    var item = _deferredPlowQueue[i];
                    if (item.To == null || item.To.isDestroyed || item.To.destroyedFlag) continue;
                    if (RvHarmonyPatches.TryPlowClearTerrainObject(this, item.To, item.Dir, out float durCost))
                    {
                        ArmPlowZeroDamageWindow(0.45f);
                        ConsumePlowDurability(durCost);
                        if (!HasActivePlow()) break;
                    }
                }
            }
            finally
            {
                _deferredPlowQueue.Clear();
            }
        }

        [HideFromIl2Cpp]
        private void TickFrontPlowSweep()
        {
            float now = Time.unscaledTime;
            if (now >= _nextPlowIdClearAt)
            {
                _nextPlowIdClearAt = now + 0.55f;
                _recentlyPlowedToIds.Clear();
            }

            DrainDeferredPlowQueue();

            if (now < _nextPlowSweepAt) return;
            _nextPlowSweepAt = now + 0.035f;

            if (!HasActivePlow() || CabinCtrl == null || _vehicle == null || _vehicle.vehicleBodyWorkHP <= 0f) return;
            if (!_vehicle.isInScreen) return;
            bool drivenOrAuto = _vehicle.driverCharacterController != null || IsRemoteAutopilotActive || IsManualRcDrivingActive;
            if (!drivenOrAuto) return;

            float speed = _vehicle.realVelocity.magnitude;
            if (speed < 1.1f) return;

            Vector2 w0 = CabinCtrl.CabinBpToWorld2D(new Vector3(0f, 0f, 0f), 0);
            Vector2 wFwd = CabinCtrl.CabinBpToWorld2D(new Vector3(0f, -1f, 0f), 0) - w0;
            if (wFwd.sqrMagnitude < 1e-4f) return;
            Vector2 fwd2D = wFwd.normalized;
            if (Vector2.Dot(_vehicle.realVelocity, fwd2D) < 0.85f) return;

            bool isHeavy = _kind == RvKind.HeavyExpandable;
            float lead = Mathf.Clamp(speed * 0.045f, 0f, 0.65f);
            float frontY = (isHeavy ? -3.45f : -2.75f) - 0.80f - lead;
            Vector2 sweepCenter = CabinCtrl.CabinBpToWorld2D(new Vector3(0f, frontY, 0f), 0);
            float sweepWidth = isHeavy ? 4.30f : 3.45f;
            float sweepDepth = 1.60f;
            float sweepAng = Mathf.Atan2(fwd2D.y, fwd2D.x) * Mathf.Rad2Deg - 90f;

            _plowColliderIlBuf ??= new Il2CppReferenceArray<Collider2D>(32);
            int hitCount = 0;
            Il2CppReferenceArray<Collider2D> activeArray = _plowColliderIlBuf;
            try
            {
                hitCount = Physics2D.OverlapBoxNonAlloc(sweepCenter, new Vector2(sweepWidth, sweepDepth), sweepAng, _plowColliderIlBuf);
                if (hitCount > _plowColliderIlBuf.Length) hitCount = _plowColliderIlBuf.Length;
            }
            catch
            {
                try
                {
                    activeArray = Physics2D.OverlapBoxAll(sweepCenter, new Vector2(sweepWidth, sweepDepth), sweepAng);
                    hitCount = activeArray != null ? activeArray.Length : 0;
                }
                catch { hitCount = 0; }
            }

            if (hitCount <= 0 || activeArray == null) return;
            for (int i = 0; i < hitCount; i++)
            {
                var col = activeArray[i];
                if (ReferenceEquals(activeArray, _plowColliderIlBuf))
                    _plowColliderIlBuf[i] = null;
                if (col == null) continue;
                if (IsExteriorHullCollider(col)) continue;
                try { if (col.transform.IsChildOf(_vehicle.transform)) continue; } catch { }

                var to = col.GetComponent<TerrainObject>() ?? col.GetComponentInParent<TerrainObject>();
                if (to == null || to.isDestroyed || to.destroyedFlag) continue;
                int tid = to.GetInstanceID();
                if (!_recentlyPlowedToIds.Add(tid)) continue;

                if (RvHarmonyPatches.TryPlowClearTerrainObject(this, to, fwd2D, out float durCost))
                {
                    ArmPlowZeroDamageWindow(0.45f);
                    ConsumePlowDurability(durCost);
                    if (!HasActivePlow()) break;
                }
            }
        }

        [HideFromIl2Cpp]
        internal void ForceCloseDoorFromSecurity()
        {
            CabinCtrl?.ForceCloseDoor();
        }

        [HideFromIl2Cpp]
        internal bool StartManualRc(out string msg)
        {
            msg = "";
            if (!_bound || _vehicle == null)
            {
                msg = RvL10n.L("未找到可用房车", "未找到可用房車", "No available RV found");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                msg = denyMsg;
                return false;
            }
            if (CabinCtrl != null && CabinCtrl.IsSlideOutExpanded)
            {
                CabinCtrl.AutoRetractSlideOutForDriving();
            }
            if (_vehicle.driverCharacterController != null)
            {
                msg = RvL10n.L("驾驶座当前已有驾驶员！", "駕駛座目前已有駕駛員！", "Driver seat is occupied!");
                return false;
            }

            try
            {
                var ap = _vehicle.autopilot;
                if (ap != null)
                {
                    ap.SetEnabled(false);
                    ap.ClearDestination();
                }
            }
            catch { }
            IsRemoteAutopilotActive = false;
            RemoteAutopilotGoalLabel = "";

            if (!EnsureEngineRunningForRemote(out msg)) return false;

            if (_savedDriverlessSpeedCeiling < 0f)
                _savedDriverlessSpeedCeiling = _vehicle.driverlessSpeedCeiling;
            _vehicle.driverlessSpeedCeiling = 999f;

            IsManualRcDrivingActive = true;
            _rcIdleSince = -1f;
            RcThrottle = 0f;
            RcSteer = 0f;
            RcHandbrake = false;
            _vehicle.handbrakeInputFrame = -999;
            msg = RvL10n.L("已进入手动遥控挪车模式！", "已進入手動遙控挪車模式！", "Manual RC driving active!");
            return true;
        }

        [HideFromIl2Cpp]
        internal void SetManualRcInput(float throttle, float steer, bool handbrake)
        {
            RcThrottle = Mathf.Clamp(throttle, -1f, 1f);
            RcSteer = Mathf.Clamp(steer, -1f, 1f);
            RcHandbrake = handbrake;
            if (Mathf.Abs(RcThrottle) > 0.05f || Mathf.Abs(RcSteer) > 0.05f || RcHandbrake)
                _rcIdleSince = -1f;
            else if (_rcIdleSince < 0f)
                _rcIdleSince = Time.unscaledTime;
        }

        [HideFromIl2Cpp]
        internal bool StartRemoteAutopilotTo(Vector2 worldTarget, string goalLabel, out string msg)
        {
            msg = "";
            if (!_bound || _vehicle == null)
            {
                msg = RvL10n.L("未找到可用房车", "未找到可用房車", "No available RV found");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                msg = denyMsg;
                return false;
            }
            if (CabinCtrl != null && CabinCtrl.IsSlideOutExpanded)
            {
                CabinCtrl.AutoRetractSlideOutForDriving();
            }

            var ap = EnsureNativeAutopilotConfigured();
            if (ap == null)
            {
                msg = RvL10n.L("未检测到原版自动驾驶模块，无法启动自动驾驶！", "未檢測到原版自動駕駛模組，無法啟動自動駕駛！", "Vanilla VehicleAutopilot component missing!");
                return false;
            }

            float dist = Vector2.Distance(_vehicle.transform.position, worldTarget);
            float minMoveDist = Mathf.Max(3.0f, ap.arriveRadius + 0.6f);
            if (dist <= minMoveDist)
            {
                msg = RvL10n.L("房车已经在目标点附近啦！", "房車已經在目標點附近啦！", "RV is already right at the target!");
                return true;
            }

            if (!EnsureEngineRunningForRemote(out msg)) return false;

            IsManualRcDrivingActive = false;
            _rcIdleSince = -1f;
            RcThrottle = 0f;
            RcSteer = 0f;
            RcHandbrake = false;
            _vehicle.handbrakeInputFrame = -999;

            if (_savedDriverlessSpeedCeiling < 0f)
                _savedDriverlessSpeedCeiling = _vehicle.driverlessSpeedCeiling;
            _vehicle.driverlessSpeedCeiling = 999f;

            IsRemoteAutopilotActive = true;
            RemoteAutopilotGoalLabel = string.IsNullOrEmpty(goalLabel) ? RvL10n.L("目标位置", "目標位置", "Target") : goalLabel;

            var player = GameController.instance?.playerCharacter;
            bool tempSetDriver = false;
            bool tempSetPlayerVeh = false;
            if (_vehicle.driverCharacterController == null && player != null && !player.isDriving)
            {
                _vehicle.driverCharacterController = player;
                tempSetDriver = true;
                player.drivingVehicle = _vehicle;
                tempSetPlayerVeh = true;
            }
            try
            {
                ap.SetDestination(worldTarget);
                ap.SetEnabled(true);
            }
            catch (Exception ex)
            {
                IsRemoteAutopilotActive = false;
                RemoteAutopilotGoalLabel = "";
                msg = RvL10n.L("启动自动驾驶失败: ", "啟動自動駕駛失敗: ", "Autopilot start failed: ") + ex.Message;
                return false;
            }
            finally
            {
                if (tempSetPlayerVeh && player != null && player.drivingVehicle == _vehicle)
                    player.drivingVehicle = null;
                if (tempSetDriver && _vehicle != null && _vehicle.driverCharacterController == player)
                    _vehicle.driverCharacterController = null;
            }

            msg = RvL10n.L(
                $"【房车自动驾驶】已启动，正自动驶向{RemoteAutopilotGoalLabel}（距目标 {dist:F0} 米）！",
                $"【房車自動駕駛】已啟動，正自動駛向{RemoteAutopilotGoalLabel}（距目標 {dist:F0} 公尺）！",
                $"[RV Autopilot] Driving to {RemoteAutopilotGoalLabel} ({dist:F0}m away)!");
            return true;
        }

        [HideFromIl2Cpp]
        internal bool ResumeCruiseAutopilotAfterDriverLeft(Vector2 worldTarget, out string msg)
        {
            bool ok = StartRemoteAutopilotTo(worldTarget, RvL10n.L("巡航目的地", "巡航目的地", "Cruise Destination"), out msg);
            return ok && IsRemoteAutopilotActive;
        }

        [HideFromIl2Cpp]
        internal void OnRemoteAutopilotArrived()
        {
            if (!IsRemoteAutopilotActive) return;
            string goal = string.IsNullOrEmpty(RemoteAutopilotGoalLabel) ? RvL10n.L("目标位置", "目標位置", "Target") : RemoteAutopilotGoalLabel;
            StopAllRemoteDriving(applyBrake: true);
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.switchClickClip != null) ac.Play(ac.switchClickClip);
            }
            catch { }
            RvManager.ShowToast(RvL10n.L(
                $"【房车自动驾驶】已安全抵达{goal}并自动刹停！",
                $"【房車自動駕駛】已安全抵達{goal}並自動煞停！",
                $"[RV Autopilot] Arrived safely at {goal}!"), true);
        }

        [HideFromIl2Cpp]
        internal void StopAllRemoteDriving(bool applyBrake)
        {
            try
            {
                var ap = _vehicle != null ? _vehicle.autopilot : null;
                if (ap != null)
                {
                    if (ap.IsEnabled) ap.SetEnabled(false);
                    ap.ClearDestination();
                }
            }
            catch { }

            IsRemoteAutopilotActive = false;
            IsManualRcDrivingActive = false;
            _rcIdleSince = -1f;
            RcThrottle = 0f;
            RcSteer = 0f;
            RcHandbrake = applyBrake;
            RemoteAutopilotGoalLabel = "";

            if (_vehicle != null)
            {
                _vehicle.accelerationFloat = 0f;
                _vehicle.steeringFloat = 0f;
                if (applyBrake)
                {
                    _vehicle.handbrakeInputFrame = Time.frameCount;
                    if (_vehicle.m_rigidbody != null && _vehicle.driverCharacterController == null)
                    {
                        _vehicle.m_rigidbody.velocity *= 0.25f;
                        _vehicle.m_rigidbody.angularVelocity = 0f;
                    }
                }
                if (_savedDriverlessSpeedCeiling >= 0f)
                {
                    _vehicle.driverlessSpeedCeiling = _savedDriverlessSpeedCeiling;
                    _savedDriverlessSpeedCeiling = -1f;
                }
            }
        }

        [HideFromIl2Cpp]
        internal string GetAutopilotStatusText()
        {
            if (IsManualRcDrivingActive) return RvL10n.L("手动遥控挪车中", "手動遙控挪車中", "Manual RC Active");
            var ap = _vehicle != null ? _vehicle.autopilot : null;
            if (IsRemoteAutopilotActive && ap != null)
            {
                switch (ap.CurrentState)
                {
                    case VehicleAutopilot.State.Planning: return RvL10n.L("自动寻路规划中...", "自動尋路規劃中...", "Planning Route...");
                    case VehicleAutopilot.State.Driving: return RvL10n.L($"智驾巡航中 · 剩 {ap.RemainingDistance:F0}m", $"智駕巡航中 · 剩 {ap.RemainingDistance:F0}m", $"Autopilot · {ap.RemainingDistance:F0}m");
                    case VehicleAutopilot.State.Recovering: return RvL10n.L("自动绕障脱困中...", "自動繞障脫困中...", "Avoiding Obstacle...");
                    case VehicleAutopilot.State.Standby: return RvL10n.L("自动驾驶待命中", "自動駕駛待命中", "Autopilot Standby");
                    default: return RvL10n.L("自动驾驶执行中", "自動駕駛執行中", "Autopilot Running");
                }
            }
            if (ap != null && ap.IsEnabled)
            {
                switch (ap.CurrentState)
                {
                    case VehicleAutopilot.State.Planning: return RvL10n.L("车载智驾规划路线中...", "車載智駕規劃路線中...", "Planning Route...");
                    case VehicleAutopilot.State.Driving: return RvL10n.L($"车载智驾 · 剩 {ap.RemainingDistance:F0}m", $"車載智駕 · 剩 {ap.RemainingDistance:F0}m", $"Autopilot · {ap.RemainingDistance:F0}m");
                    case VehicleAutopilot.State.Recovering: return RvL10n.L("车载智驾绕障中...", "車載智駕繞障中...", "Avoiding Obstacle...");
                    case VehicleAutopilot.State.Standby: return RvL10n.L("车载智驾待命（大地图标点启动）", "車載智駕待命（大地圖標點啟動）", "Autopilot Ready (Map [M])");
                    case VehicleAutopilot.State.Off: return RvL10n.L("车载智驾已关闭", "車載智駕已關閉", "Autopilot OFF");
                    default: return RvL10n.L($"车载智驾 · 剩 {ap.RemainingDistance:F0}m", $"車載智駕 · 剩 {ap.RemainingDistance:F0}m", $"Autopilot · {ap.RemainingDistance:F0}m");
                }
            }
            if (CabinCtrl != null && CabinCtrl.IsSlideOutExpanded)
                return RvL10n.L("3D 拓展舱展开中", "3D 拓展艙展開中", "3D Slide-Outs Open");
            if (ap != null)
                return RvL10n.L("车载智驾待命（大地图标点启动）", "車載智駕待命（大地圖標點啟動）", "Autopilot Ready (Map [M])");
            return RvL10n.L("待机", "待機", "Standby");
        }

        [HideFromIl2Cpp]
        private void UpdateRigWheels(float dt)
        {
            if (_vehicle == null || _rig == null || _rig.WheelNodes.Count == 0) return;

            Vector2 curPos = _vehicle.transform.position;
            if (!_hasLastWheelWorldPos)
            {
                _lastWheelWorldPos = curPos;
                _hasLastWheelWorldPos = true;
                return;
            }

            Vector2 delta = curPos - _lastWheelWorldPos;
            _lastWheelWorldPos = curPos;

            if (!_vehicle.isInScreen) return;

            float signedDist = delta.sqrMagnitude > 25f
                ? 0f
                : Vector2.Dot(delta, GetLiveWorldForward2D());

            float steerNorm = _vehicle.visualSteer;
            if (Mathf.Abs(steerNorm) < 0.001f && IsManualRcDrivingActive)
                steerNorm = RcSteer;

            float maxSteerDeg = _kind == RvKind.HeavyExpandable ? 24f : 26f;
            bool moved = _rig.UpdateWheels(signedDist, steerNorm, maxSteerDeg, dt);
            if (moved)
            {
                try { _vehicle.MarkVehicleVisualDirty(2); } catch { }
            }
        }

        [HideFromIl2Cpp]
        private bool IsVehicleHeadlightsOn()
        {
            return _vehicle != null && _vehicle.vehicleData != null && _vehicle.vehicleData.isHeadLightOn;
        }

        [HideFromIl2Cpp]
        private void SyncRigPaintState(string paintId, bool markDirtyIfLightChanged = false)
        {
            bool headOn = IsVehicleHeadlightsOn();
            bool changed = headOn != _lastRigHeadlightsOn;
            _lastRigHeadlightsOn = headOn;
            if (_rig != null)
            {
                EnsureDiy3DLayerLoadedFromRecord();
                if (_diy3DLayerPixels != null)
                {
                    RebuildOwnedDiyTexturesIfNeeded(paintId);
                    Texture2D diyTex = headOn ? (_ownedDiyTexOn ?? _ownedDiyTexOff) : (_ownedDiyTexOff ?? _ownedDiyTexOn);
                    if (diyTex != null)
                        _rig.ApplyDirectAtlasTexture(diyTex);
                    else
                        _rig.ApplyPaint(_kind, paintId, headOn);
                }
                else
                {
                    _rig.ApplyPaint(_kind, paintId, headOn);
                }

                // 同步 3D 车顶机枪塔主题底色与自定义痛车涂装
                EnsureDiyTurretLayerLoadedFromRecord();
                var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
                if (tb != null)
                {
                    string normP = RvPaintThemes.NormalizeId(paintId);
                    if ((_diyTurretLayerPixels != null && HasAnyNonZeroAlpha(_diyTurretLayerPixels)) ||
                        !string.Equals(normP, "default", StringComparison.Ordinal))
                    {
                        RebuildOwnedTurretTextureIfNeeded(normP);
                        if (_ownedTurretTex != null) _rig.ApplyDirectTurretTexture(_ownedTurretTex);
                    }
                    else
                    {
                        if (tb.TurretTex != null) _rig.ApplyDirectTurretTexture(tb.TurretTex);
                    }
                }

                SyncRigInteriorPaintOverlay();
            }
            if (markDirtyIfLightChanged && changed)
            {
                MarkRvCameraDirty(4);
            }
        }

        [HideFromIl2Cpp]
        internal void ApplySyncedNetState(bool doorOpen, bool slideOut, string paintId)
        {
            if (!_bound || Record == null) return;
            bool changed = false;
            if (Record.DoorOpen != doorOpen)
            {
                Record.DoorOpen = doorOpen;
                changed = true;
            }
            if (Record.SlideOutExpanded != slideOut)
            {
                Record.SlideOutExpanded = slideOut;
                changed = true;
            }
            string normPaint = RvPaintThemes.NormalizeId(paintId);
            if (!string.IsNullOrEmpty(normPaint) && !string.Equals(Record.PaintId, normPaint, StringComparison.Ordinal))
            {
                Record.PaintId = normPaint;
                SyncRigPaintState(normPaint, markDirtyIfLightChanged: false);
                changed = true;
            }
            if (changed)
            {
                EnforceRendererState();
                MarkRvCameraDirty(6);
            }
        }

        [HideFromIl2Cpp]
        internal bool ApplyRemotePaintMetadata(
            string paintId,
            bool realisticShade,
            string wallToken,
            float wallTile,
            string floorToken,
            float floorTile,
            bool clearBody,
            bool clearTurret)
        {
            if (!_bound || Record == null) return false;

            bool basePaintOrShadeChanged = false;
            bool interiorChanged = false;
            bool layerChanged = false;

            string normP = RvPaintThemes.NormalizeId(paintId);
            if (!string.IsNullOrEmpty(normP) && !string.Equals(Record.PaintId, normP, StringComparison.Ordinal))
            {
                Record.PaintId = normP;
                basePaintOrShadeChanged = true;
            }
            if (Record.Custom3DPaintRealisticShade != realisticShade)
            {
                Record.Custom3DPaintRealisticShade = realisticShade;
                basePaintOrShadeChanged = true;
            }

            if (!string.Equals(wallToken, "*", StringComparison.Ordinal) &&
                RvInteriorSurfaces.IsSyncablePresetOrDefault(wallToken))
            {
                string normW = RvInteriorSurfaces.NormalizeKey(wallToken);
                if (!string.Equals(Record.InteriorWallTex ?? "", normW, StringComparison.Ordinal))
                {
                    Record.InteriorWallTex = normW;
                    interiorChanged = true;
                }
            }
            float clampedWt = RvInteriorSurfaces.ClampTile(wallTile, false);
            if (Mathf.Abs(Record.InteriorWallTile - clampedWt) > 0.01f)
            {
                Record.InteriorWallTile = clampedWt;
                interiorChanged = true;
            }

            if (!string.Equals(floorToken, "*", StringComparison.Ordinal) &&
                RvInteriorSurfaces.IsSyncablePresetOrDefault(floorToken))
            {
                string normF = RvInteriorSurfaces.NormalizeKey(floorToken);
                if (!string.Equals(Record.InteriorFloorTex ?? "", normF, StringComparison.Ordinal))
                {
                    Record.InteriorFloorTex = normF;
                    interiorChanged = true;
                }
            }
            float clampedFt = RvInteriorSurfaces.ClampTile(floorTile, true);
            if (Mathf.Abs(Record.InteriorFloorTile - clampedFt) > 0.01f)
            {
                Record.InteriorFloorTile = clampedFt;
                interiorChanged = true;
            }

            if (clearBody && (!string.IsNullOrEmpty(Record.Custom3DPaintFile) || _diy3DLayerPixels != null))
            {
                if (!string.IsNullOrEmpty(Record.Custom3DPaintFile))
                {
                    RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DPaintFile);
                    Record.Custom3DPaintFile = "";
                }
                _diy3DLayerPixels = null;
                _diy3DTexWidth = 0;
                _diy3DTexHeight = 0;
                _diy3DLoadedFromDisk = true;
                DisposeOwnedDiy3DTextures();
                layerChanged = true;
            }

            if (clearTurret && (!string.IsNullOrEmpty(Record.Custom3DTurretPaintFile) || _diyTurretLayerPixels != null))
            {
                if (!string.IsNullOrEmpty(Record.Custom3DTurretPaintFile))
                {
                    RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DTurretPaintFile);
                    Record.Custom3DTurretPaintFile = "";
                }
                _diyTurretLayerPixels = null;
                _diyTurretTexWidth = 0;
                _diyTurretTexHeight = 0;
                _diyTurretLoadedFromDisk = true;
                DisposeOwnedDiyTurretTexture();
                layerChanged = true;
            }

            if (basePaintOrShadeChanged)
            {
                _diyTexturesDirty = true;
                _diyOverlayDirty = true;
                _diyTurretDirty = true;
                try
                {
                    if (_vehicle != null && _vehicle.vehicleData != null && VehiclePaintRenderer.HasAnyPaint(_vehicle.vehicleData))
                        _vehicle.RefreshVehiclePaint();
                }
                catch { }
                SyncOfficialVehiclePaint();
            }

            if (basePaintOrShadeChanged || layerChanged)
            {
                SyncRigPaintState(GetCurrentPaintId(), true);
            }
            if (interiorChanged || layerChanged)
            {
                SyncInteriorSurfaces();
            }
            if (basePaintOrShadeChanged || interiorChanged || layerChanged)
            {
                MarkRvCameraDirty(6);
                RvStatePersistence.SaveCurrentWorld();
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal bool ApplyRemoteCustom3DPaintBytes(bool isTurret, byte[] pngBytes)
        {
            if (!_bound || Record == null) return false;

            if (pngBytes == null || pngBytes.Length < 16)
            {
                if (isTurret)
                {
                    if (!string.IsNullOrEmpty(Record.Custom3DTurretPaintFile))
                    {
                        RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DTurretPaintFile);
                        Record.Custom3DTurretPaintFile = "";
                    }
                    _diyTurretLayerPixels = null;
                    _diyTurretTexWidth = 0;
                    _diyTurretTexHeight = 0;
                    _diyTurretLoadedFromDisk = true;
                    DisposeOwnedDiyTurretTexture();
                }
                else
                {
                    if (!string.IsNullOrEmpty(Record.Custom3DPaintFile))
                    {
                        RvStatePersistence.DeleteCustom3DPaintPng(Record.Custom3DPaintFile);
                        Record.Custom3DPaintFile = "";
                    }
                    _diy3DLayerPixels = null;
                    _diy3DTexWidth = 0;
                    _diy3DTexHeight = 0;
                    _diy3DLoadedFromDisk = true;
                    DisposeOwnedDiy3DTextures();
                }
                SyncRigPaintState(GetCurrentPaintId(), !isTurret);
                MarkRvCameraDirty(6);
                RvStatePersistence.SaveCurrentWorld();
                return true;
            }

            int targetW = 0;
            int targetH = 0;
            if (isTurret)
            {
                var tb = Rv3DMeshBuilder.GetHdTurretBundle(_kind);
                if (tb == null || tb.TexWidth <= 0 || tb.TexHeight <= 0) return false;
                targetW = tb.TexWidth;
                targetH = tb.TexHeight;
            }
            else
            {
                var bundle = Rv3DMeshBuilder.GetHdModelBundle(_kind);
                if (bundle == null || bundle.TexWidth <= 0 || bundle.TexHeight <= 0) return false;
                targetW = bundle.TexWidth;
                targetH = bundle.TexHeight;
            }

            string fileName = isTurret
                ? (string.IsNullOrEmpty(Record.Custom3DTurretPaintFile)
                    ? RvStatePersistence.MakeCustom3DTurretPaintFileName(_uid)
                    : Record.Custom3DTurretPaintFile)
                : (string.IsNullOrEmpty(Record.Custom3DPaintFile)
                    ? RvStatePersistence.MakeCustom3DPaintFileName(_uid)
                    : Record.Custom3DPaintFile);

            try
            {
                string dir = RvStatePersistence.GetCustom3DPaintDirectory();
                string path = System.IO.Path.Combine(dir, fileName);
                string tmp = path + ".tmp";
                System.IO.File.WriteAllBytes(tmp, pngBytes);
                System.IO.File.Copy(tmp, path, true);
                System.IO.File.Delete(tmp);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("写入远端房车 3D 痛车 PNG 失败: " + ex.Message);
                return false;
            }

            if (!RvStatePersistence.LoadCustom3DPaintPng(fileName, targetW, targetH, out var px) ||
                !HasAnyNonZeroAlpha(px))
            {
                return false;
            }

            if (isTurret)
            {
                Record.Custom3DTurretPaintFile = fileName;
                _diyTurretLayerPixels = px;
                _diyTurretTexWidth = targetW;
                _diyTurretTexHeight = targetH;
                _diyTurretLoadedFromDisk = true;
                _diyTurretDirty = true;
            }
            else
            {
                Record.Custom3DPaintFile = fileName;
                _diy3DLayerPixels = px;
                _diy3DTexWidth = targetW;
                _diy3DTexHeight = targetH;
                _diy3DLoadedFromDisk = true;
                _diyTexturesDirty = true;
                _diyOverlayDirty = true;
            }

            SyncRigPaintState(GetCurrentPaintId(), !isTurret);
            MarkRvCameraDirty(6);
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        internal bool ApplyRemoteCustomInteriorSurfaceBytes(bool isFloor, string hash8, byte[] imgBytes)
        {
            if (!_bound || Record == null) return false;

            if (imgBytes == null || imgBytes.Length < 16)
            {
                bool changed = false;
                if (isFloor && (Record.InteriorFloorTex ?? "").StartsWith("file:", StringComparison.Ordinal))
                {
                    Record.InteriorFloorTex = "";
                    changed = true;
                }
                else if (!isFloor && (Record.InteriorWallTex ?? "").StartsWith("file:", StringComparison.Ordinal))
                {
                    Record.InteriorWallTex = "";
                    changed = true;
                }
                if (changed)
                {
                    SyncInteriorSurfaces();
                    RvStatePersistence.SaveCurrentWorld();
                }
                return true;
            }

            if (!RvInteriorSurfaces.SaveRemoteCustomSurfaceBytes(hash8, isFloor, imgBytes, out string resultKey))
                return false;

            if (isFloor)
                Record.InteriorFloorTex = resultKey;
            else
                Record.InteriorWallTex = resultKey;

            SyncInteriorSurfaces();
            RvStatePersistence.SaveCurrentWorld();
            return true;
        }

        [HideFromIl2Cpp]
        internal void ToggleRemoteHeadlights()
        {
            if (_vehicle == null || _vehicle.vehicleData == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                RvManager.ShowToast(denyMsg, true);
                return;
            }
            try
            {
                if (_vehicle.vehicleData.isHeadLightOn)
                {
                    _vehicle.CloseHeadLight();
                    RvManager.ShowToast(RvL10n.L("房车车头大灯已关闭", "房車車頭大燈已關閉", "RV headlights OFF"));
                }
                else
                {
                    _vehicle.OpenHeadLight();
                    RvManager.ShowToast(RvL10n.L("房车车头大灯已开启", "房車車頭大燈已開啟", "RV headlights ON"));
                }
                SyncRigPaintState(GetCurrentPaintId(), true);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void ToggleRemoteWarningLights()
        {
            if (_vehicle == null || _vehicle.vehicleData == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                RvManager.ShowToast(denyMsg, true);
                return;
            }
            try
            {
                if (_vehicle.vehicleData.isWarningLightOn)
                {
                    _vehicle.CloseWarningLight();
                    RvManager.ShowToast(RvL10n.L("房车双闪警示灯已关闭", "房車雙閃警示燈已關閉", "Hazard lights OFF"));
                }
                else
                {
                    _vehicle.OpenWarningLight();
                    RvManager.ShowToast(RvL10n.L("房车双闪警示灯已开启", "房車雙閃警示燈已開啟", "Hazard lights ON"));
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void TriggerRemoteHorn()
        {
            if (_vehicle == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                RvManager.ShowToast(denyMsg, true);
                return;
            }
            if (Time.unscaledTime - _lastHornAt < 1.2f) return;
            _lastHornAt = Time.unscaledTime;
            try
            {
                var ac = AudioController.instance;
                if (ac != null)
                {
                    var clip = ac.alarm_vehicle != null ? ac.alarm_vehicle : ac.policeSirenClip_Single;
                    if (clip != null) ac.Play(clip);
                }
            }
            catch { }
            try
            {
                sbyte z = _vehicle.vehicleData != null ? _vehicle.vehicleData.zLevel : (sbyte)0;
                GameController.instance?.PlayerNoise(_vehicle.transform.position, 24f, false, false, z, null);
            }
            catch { }
            RvManager.ShowToast(RvL10n.L("房车已远程鸣笛（吸引周围丧尸注意）！", "房車已遠端鳴笛（吸引周圍喪屍注意）！", "Remote horn sounded (luring nearby zombies)!"), true);
        }

        [HideFromIl2Cpp]
        internal bool TryDeployParked(out string msg, RvFacing? explicitFacing = null)
        {
            msg = "";
            if (!_bound || _vehicle == null || Record == null) return false;
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                msg = denyMsg;
                return false;
            }
            if (CabinCtrl == null) return false;
            if (CabinCtrl.IsSlideOutExpanded)
            {
                msg = RvL10n.L("重型房车双侧 3D 液压拓展舱已展开！", "重型房車雙側 3D 液壓拓展艙已展開！", "Heavy RV 3D slide-outs are already extended!");
                return true;
            }
            return CabinCtrl.ToggleSlideOut(out msg);
        }

        [HideFromIl2Cpp]
        internal bool TryPackUpToDrive(out string msg)
        {
            msg = "";
            if (!_bound || _vehicle == null || Record == null) return false;
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string denyMsg))
            {
                msg = denyMsg;
                return false;
            }
            if (CabinCtrl == null || !CabinCtrl.IsSlideOutExpanded)
            {
                msg = RvL10n.L("纯真 3D 房车无需收车，随时可上车驾驶！", "純真 3D 房車無需收車，隨時可上車駕駛！", "True 3D RV needs no packing — ready to drive anytime!");
                return true;
            }
            return CabinCtrl.ToggleSlideOut(out msg);
        }

        [HideFromIl2Cpp]
        internal float ModifyIncomingDamage(float dmg)
        {
            if (Record == null) return dmg;
            float res = Mathf.Max(0f, dmg);
            if (Record.HasCompositeArmor) res *= 0.60f;
            if (Record.HasBullbar) res *= 0.85f;
            return res;
        }

        // ---------------------------------------------------------------------
        // 9th Upgrade: Onboard High-Freq Arc Furnace (4-Tier Auto-Smelter)
        // ---------------------------------------------------------------------

        private static readonly List<InventoryFillPickerTrigger> _spawnedArcPickers = new List<InventoryFillPickerTrigger>(4);

        [HideFromIl2Cpp]
        internal static void DisableCustomArcPickers()
        {
            for (int i = _spawnedArcPickers.Count - 1; i >= 0; i--)
            {
                var p = _spawnedArcPickers[i];
                if (p == null)
                {
                    _spawnedArcPickers.RemoveAt(i);
                    continue;
                }
                try { if (p.enabled) p.enabled = false; } catch { }
            }
        }

        [HideFromIl2Cpp]
        private static void ComputeRequiredInvSize(InventoryData inv, int minW, int minH, out int reqW, out int reqH)
        {
            reqW = minW;
            reqH = minH;
            if (inv?.itemList == null) return;
            var im = ItemManager.instance;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemId < 0) continue;
                int iw = 1, ih = 1;
                var attr = im?.FindItemAttrById(it.itemId);
                if (attr != null)
                {
                    iw = Mathf.Max(1, attr.itemSize.x);
                    ih = Mathf.Max(1, attr.itemSize.y);
                    if (it.rotateFlag) { int tmp = iw; iw = ih; ih = tmp; }
                }
                reqW = Mathf.Max(reqW, it.inventoryCoordinate.x + iw);
                reqH = Mathf.Max(reqH, it.inventoryCoordinate.y + ih);
            }
        }

        [HideFromIl2Cpp]
        private void EnsureArcFurnaceInventoriesLoaded()
        {
            if (_arcInvsLoaded && _arcFurnaceInputInv != null && _arcFurnaceOutputInv != null) return;
            _arcInvsLoaded = true;

            _arcFurnaceInputInv = new InventoryData
            {
                inventoryId = $"ZedRV_ArcIn_{RvUid}",
                inventoryTitleName = RvL10n.L("原料栏", "原料欄", "Input"),
                inventorySizeX = 20,
                inventorySizeY = 10,
                rejectQuickTransfer = false,
            };
            var limitList = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
            limitList.Add(ItemFeatureType.Meltable);
            _arcFurnaceInputInv.itemFeatureLimit = limitList;
            if (Record?.ArcFurnaceInputInv != null)
                RvStatePersistence.ExportInventoryToRuntime(_arcFurnaceInputInv, Record.ArcFurnaceInputInv);
            ComputeRequiredInvSize(_arcFurnaceInputInv, 20, 10, out int inW, out int inH);
            _arcFurnaceInputInv.inventorySizeX = inW;
            _arcFurnaceInputInv.inventorySizeY = inH;
            _arcFurnaceInputInv.rejectQuickTransfer = false;
            _arcFurnaceInputInv.SetOccupyDataDirty();

            _arcFurnaceOutputInv = new InventoryData
            {
                inventoryId = $"ZedRV_ArcOut_{RvUid}",
                inventoryTitleName = RvL10n.L("产出栏", "產出欄", "Output"),
                inventorySizeX = 20,
                inventorySizeY = 10,
                rejectQuickTransfer = true,
            };
            if (Record?.ArcFurnaceOutputInv != null)
                RvStatePersistence.ExportInventoryToRuntime(_arcFurnaceOutputInv, Record.ArcFurnaceOutputInv);
            ComputeRequiredInvSize(_arcFurnaceOutputInv, 20, 10, out int outW, out int outH);
            _arcFurnaceOutputInv.inventorySizeX = outW;
            _arcFurnaceOutputInv.inventorySizeY = outH;
            _arcFurnaceOutputInv.rejectQuickTransfer = true;
            _arcFurnaceOutputInv.SetOccupyDataDirty();
        }

        [HideFromIl2Cpp]
        internal void FlushArcFurnaceToRecord()
        {
            if (Record == null || !_arcInvsLoaded) return;
            try
            {
                if (_arcFurnaceInputInv != null)
                    Record.ArcFurnaceInputInv = RvStatePersistence.SnapshotRuntimeInventory(_arcFurnaceInputInv);
                if (_arcFurnaceOutputInv != null)
                    Record.ArcFurnaceOutputInv = RvStatePersistence.SnapshotRuntimeInventory(_arcFurnaceOutputInv);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal bool HasArcFurnaceStoredItems()
        {
            EnsureArcFurnaceInventoriesLoaded();
            if (_arcFurnaceInputInv?.itemList != null && _arcFurnaceInputInv.itemList.Count > 0) return true;
            if (_arcFurnaceOutputInv?.itemList != null && _arcFurnaceOutputInv.itemList.Count > 0) return true;
            return false;
        }

        [HideFromIl2Cpp]
        private ItemData FindLastMeltableInputItem()
        {
            if (_arcFurnaceInputInv?.itemList == null || _arcFurnaceInputInv.itemList.Count == 0) return null;
            var im = ItemManager.instance;
            if (im == null) return null;
            for (int i = _arcFurnaceInputInv.itemList.Count - 1; i >= 0; i--)
            {
                var it = _arcFurnaceInputInv.itemList[i];
                if (it == null || it.itemNumberFloat <= 0.001f || it.itemId < 0) continue;
                var attr = im.FindItemAttrById(it.itemId);
                if (attr != null && attr.meltItems != null && attr.meltItems.Length > 0 && attr.meltYieldFloat > 0.0001f)
                    return it;
            }
            return null;
        }

        [HideFromIl2Cpp]
        internal string GetArcFurnaceActiveItemName()
        {
            try
            {
                var it = FindLastMeltableInputItem();
                if (it == null) return "";
                var attr = ItemManager.instance?.FindItemAttrById(it.itemId);
                if (attr == null) return "";
                return RvL10n.L(
                    !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : (!string.IsNullOrEmpty(attr.itemName) ? attr.itemName : (attr.ItemName_EN ?? "")),
                    !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : (!string.IsNullOrEmpty(attr.itemName) ? attr.itemName : (attr.ItemName_EN ?? "")),
                    !string.IsNullOrEmpty(attr.ItemName_EN) ? attr.ItemName_EN : (!string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : (attr.itemName ?? "")));
            }
            catch { return ""; }
        }

        [HideFromIl2Cpp]
        internal bool IsArcFurnacePanelOpen()
        {
            if (ActiveArcFurnacePanelRv != this || _arcFurnaceInputInv == null)
                return false;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.gameObject == null || !mip.gameObject.activeInHierarchy || mip.inventoryPanels == null)
                {
                    ActiveArcFurnacePanelRv = null;
                    DisableCustomArcPickers();
                    return false;
                }
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp != null && cp.gameObject != null && cp.gameObject.activeInHierarchy &&
                        cp.inventoryData != null && cp.inventoryData.Pointer == _arcFurnaceInputInv.Pointer)
                    {
                        return true;
                    }
                }
            }
            catch { }
            ActiveArcFurnacePanelRv = null;
            DisableCustomArcPickers();
            return false;
        }

        [HideFromIl2Cpp]
        private void UpdateArcFurnaceDynamicTitles()
        {
            if (Record == null || _arcFurnaceInputInv == null || _arcFurnaceOutputInv == null) return;
            int tier = Mathf.Clamp(Record.ArcFurnaceTier, 0, 3);
            int lv = tier + 1;
            float speedMult = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(tier);
            float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(tier);
            int pct = Mathf.Clamp(Mathf.RoundToInt(Record.ArcFurnaceMeltProgress * 100f), 0, 100);
            string activeName = GetArcFurnaceActiveItemName();

            if (!Record.ArcFurnaceRunning)
            {
                _arcFurnaceInputInv.inventoryTitleName = RvL10n.L(
                    "原料栏  <color=#F0B85A>已停炉</color>",
                    "原料欄  <color=#F0B85A>已停爐</color>",
                    "Input  <color=#F0B85A>Stopped</color>");
            }
            else if (IsArcFurnaceActiveNow && !string.IsNullOrEmpty(activeName))
            {
                _arcFurnaceInputInv.inventoryTitleName = RvL10n.L(
                    $"原料栏  <color=#6CE08A>冶炼中 {pct}%</color>",
                    $"原料欄  <color=#6CE08A>冶煉中 {pct}%</color>",
                    $"Input  <color=#6CE08A>Smelting {pct}%</color>");
            }
            else
            {
                _arcFurnaceInputInv.inventoryTitleName = RvL10n.L("原料栏", "原料欄", "Input");
            }

            if (IsArcFurnaceLowBattPaused || Record.BatteryWh <= 1.0f)
            {
                _arcFurnaceOutputInv.inventoryTitleName = RvL10n.L(
                    "产出栏  <color=#FF5A5A>没有电力</color>",
                    "產出欄  <color=#FF5A5A>沒有電力</color>",
                    "Output  <color=#FF5A5A>No Power</color>");
            }
            else if (!Record.ArcFurnaceRunning)
            {
                _arcFurnaceOutputInv.inventoryTitleName = RvL10n.L(
                    "产出栏  <color=#F0B85A>已暂停</color>",
                    "產出欄  <color=#F0B85A>已暫停</color>",
                    "Output  <color=#F0B85A>Paused</color>");
            }
            else
            {
                _arcFurnaceOutputInv.inventoryTitleName = RvL10n.L(
                    $"产出栏  <color=#9AD4FF>Lv.{lv} · {speedMult:0.#}x</color>",
                    $"產出欄  <color=#9AD4FF>Lv.{lv} · {speedMult:0.#}x</color>",
                    $"Output  <color=#9AD4FF>Lv.{lv} · {speedMult:0.#}x</color>");
            }
        }

        [HideFromIl2Cpp]
        private void EnsureArcFurnaceVanillaSubControls()
        {
            if (_arcFurnaceInputInv == null || _arcFurnaceOutputInv == null) return;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.inventoryPanels == null) return;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp == null || cp.inventoryData == null || cp.gameObject == null || !cp.gameObject.activeInHierarchy)
                        continue;

                    if (cp.inventoryData.Pointer == _arcFurnaceInputInv.Pointer)
                    {
                        var existing = cp.GetComponent<InventoryFillPickerTrigger>()
                            ?? cp.GetComponentInChildren<InventoryFillPickerTrigger>(true);
                        if (existing == null)
                        {
                            existing = cp.gameObject.AddComponent<InventoryFillPickerTrigger>();
                            if (existing != null && !_spawnedArcPickers.Contains(existing))
                                _spawnedArcPickers.Add(existing);
                        }
                        if (existing != null)
                        {
                            existing.panel = cp;
                            existing.enabled = true;
                        }
                        cp.ShowCollectAllButton();
                    }
                    else if (cp.inventoryData.Pointer == _arcFurnaceOutputInv.Pointer)
                    {
                        var stale = cp.GetComponent<InventoryFillPickerTrigger>()
                            ?? cp.GetComponentInChildren<InventoryFillPickerTrigger>(true);
                        if (stale != null && _spawnedArcPickers.Contains(stale))
                            stale.enabled = false;
                        cp.ShowCollectAllButton();
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void RefreshArcFurnaceLivePanels(bool refreshGrids)
        {
            UpdateArcFurnaceDynamicTitles();
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.inventoryPanels == null) return;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp == null || cp.inventoryData == null || cp.gameObject == null || !cp.gameObject.activeInHierarchy)
                        continue;
                    bool isIn = _arcFurnaceInputInv != null && cp.inventoryData.Pointer == _arcFurnaceInputInv.Pointer;
                    bool isOut = _arcFurnaceOutputInv != null && cp.inventoryData.Pointer == _arcFurnaceOutputInv.Pointer;
                    if (!isIn && !isOut) continue;

                    if (refreshGrids) cp.Refresh();
                    cp.RefreshTitle();
                    if (isOut) cp.ShowCollectAllButton();
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal bool TryUpgradeArcFurnaceTier(HumanCharacterController player, out string msg)
        {
            msg = "";
            if (Record == null || !Record.HasArcFurnace)
            {
                msg = RvL10n.L("尚未安装车载高频电弧熔炉。", "尚未安裝車載高頻電弧熔爐。", "Arc Furnace not installed.");
                return false;
            }
            if (!RvSecuritySystem.CanLocalPlayerAccess(this, out string deny))
            {
                msg = deny;
                return false;
            }
            int curTier = Mathf.Clamp(Record.ArcFurnaceTier, 0, 3);
            if (curTier >= 3)
            {
                msg = RvL10n.L("车载高频电弧熔炉已达极限 Lv.4 (10x 超频)！", "車載高頻電弧熔爐已達極限 Lv.4 (10x 超頻)！", "Arc Furnace is already at max Lv.4 (10x)!");
                return false;
            }
            if (player?.characterData == null) return false;

            int nextTier = curTier + 1;
            var specs = RvCatalogAndAssets.GetArcFurnaceTierUpgradeSpecs(nextTier);
            var ings = RvCatalogAndAssets.ResolveIngredients(specs);
            bool freeBuild = Rv3DFurnitureManager.IsDevFreeBuildEnabled();
            if (!freeBuild && !RvCatalogAndAssets.ConsumeIngredients(player.characterData, _vehicle?.vehicleData, ings))
            {
                msg = RvL10n.L("功率升阶材料不足，请先备齐所需材料（背包与房车货舱均会计入）！", "功率升階材料不足，請先備齊所需材料（背包與房車貨艙均會計入）！", "Insufficient upgrade materials (checks backpack & RV trunk)!");
                return false;
            }

            Record.ArcFurnaceTier = nextTier;
            Record.RecalculateCapacities();
            _arcNextTitleRefreshAt = 0f;
            RefreshArcFurnaceLivePanels(false);
            RvStatePersistence.SaveCurrentWorld();
            CabinCtrl?.BroadcastCabinState(player);

            float spd = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(nextTier);
            float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(nextTier);
            msg = RvL10n.L(
                $"车载电弧熔炉功率已升级至 Lv.{nextTier + 1}（{spd:0.#}x 炼速 · {watts:0}W）！",
                $"車載電弧熔爐功率已升級至 Lv.{nextTier + 1}（{spd:0.#}x 煉速 · {watts:0}W）！",
                $"Arc Furnace upgraded to Lv.{nextTier + 1} ({spd:0.#}x speed · {watts:0}W)!");
            return true;
        }

        [HideFromIl2Cpp]
        private bool TrySmeltOneInputItem(ItemData inputItem)
        {
            var im = ItemManager.instance;
            if (im == null || inputItem == null || _arcFurnaceInputInv == null || _arcFurnaceOutputInv == null || Record == null)
                return false;

            var attr = im.FindItemAttrById(inputItem.itemId);
            if (attr == null || attr.meltItems == null || attr.meltItems.Length == 0 || attr.meltYieldFloat <= 0.0001f)
                return false;

            float fullThresh = ProductionManager.meltYieldFullThreshold > 0.1f ? ProductionManager.meltYieldFullThreshold : 0.999f;
            float carryEps = ProductionManager.meltCarryEpsilon > 0f ? ProductionManager.meltCarryEpsilon : 0.001f;
            float y = attr.meltYieldFloat;

            if (y >= fullThresh)
            {
                int added = 0;
                for (int i = 0; i < attr.meltItems.Length; i++)
                {
                    int outId = attr.meltItems[i];
                    var outAttr = im.FindItemAttrById(outId);
                    if (outAttr == null) continue;
                    var outItem = im.GetRandomDataByAttr(outAttr, false, false);
                    if (outItem == null) continue;
                    if (_arcFurnaceOutputInv.TryAddItem(outItem, true, true))
                        added++;
                    else
                        break;
                }
                if (added == 0) return false;
            }
            else
            {
                Record.ArcFurnaceCarry ??= new Dictionary<int, float>();
                var occ = new Dictionary<int, int>(4);
                for (int i = 0; i < attr.meltItems.Length; i++)
                {
                    int oid = attr.meltItems[i];
                    occ.TryGetValue(oid, out int cnt);
                    occ[oid] = cnt + 1;
                }

                bool triggeredDrop = false;
                int droppedCount = 0;
                var nextCarry = new Dictionary<int, float>(occ.Count);
                foreach (var kv in occ)
                {
                    Record.ArcFurnaceCarry.TryGetValue(kv.Key, out float prevC);
                    float total = Mathf.Max(0f, prevC) + kv.Value * y;
                    int whole = Mathf.FloorToInt(total + carryEps);
                    float rem = Mathf.Max(0f, total - whole);
                    if (whole > 0)
                    {
                        triggeredDrop = true;
                        var outAttr = im.FindItemAttrById(kv.Key);
                        if (outAttr != null)
                        {
                            for (int q = 0; q < whole; q++)
                            {
                                var outItem = im.GetRandomDataByAttr(outAttr, false, false);
                                if (outItem != null && _arcFurnaceOutputInv.TryAddItem(outItem, true, true))
                                {
                                    droppedCount++;
                                }
                                else
                                {
                                    if (droppedCount == 0) return false;
                                    rem += (whole - q);
                                    break;
                                }
                            }
                        }
                    }
                    nextCarry[kv.Key] = rem;
                }
                if (triggeredDrop && droppedCount == 0) return false;
                foreach (var kv in nextCarry)
                {
                    if (kv.Value > 0.0001f) Record.ArcFurnaceCarry[kv.Key] = kv.Value;
                    else Record.ArcFurnaceCarry.Remove(kv.Key);
                }
            }

            if (inputItem.itemNumberFloat > 1.01f)
            {
                inputItem.itemNumberFloat -= 1f;
            }
            else
            {
                _arcFurnaceInputInv.RemoveItem(inputItem, true);
            }
            _arcFurnaceInputInv.SetOccupyDataDirty();
            _arcFurnaceOutputInv.SetOccupyDataDirty();
            return true;
        }

        [HideFromIl2Cpp]
        private void TickArcFurnace(float dt)
        {
            if (Record == null || !Record.HasArcFurnace)
            {
                IsArcFurnaceActiveNow = false;
                IsArcFurnaceLowBattPaused = false;
                if (ActiveArcFurnacePanelRv == this)
                {
                    ActiveArcFurnacePanelRv = null;
                    DisableCustomArcPickers();
                }
                return;
            }

            EnsureArcFurnaceInventoriesLoaded();

            bool panelOpen = IsArcFurnacePanelOpen();
            if (panelOpen)
                EnsureArcFurnaceVanillaSubControls();

            var gc = GameController.instance;
            var gd = gc?.gameData ?? gc?._gameData;
            float curGameTime = gd != null ? gd.inGameTime : -1f;
            float rawGameDt = (curGameTime >= 0f && _arcLastInGameTime >= 0f) ? (curGameTime - _arcLastInGameTime) : 0f;
            _arcLastInGameTime = curGameTime;

            bool softPaused = false;
            try { softPaused = gc != null && gc.isSoftPaused && !RvManager.IsNonSoftPauseBlockingUIOpen(); } catch { }

            float dGame = 0f;
            bool simulatedWhileViewing = false;
            float realUnscaledDt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.25f);
            if (rawGameDt > 0.000001f && rawGameDt <= 0.25f)
            {
                dGame = rawGameDt;
            }
            else if (softPaused && panelOpen && realUnscaledDt > 0.0001f)
            {
                float dayLen = 1800f;
                try
                {
                    if (gc?.gameSettings != null && gc.gameSettings.dayLengthFloat > 30f)
                        dayLen = gc.gameSettings.dayLengthFloat;
                }
                catch { }
                dGame = realUnscaledDt / dayLen;
                simulatedWhileViewing = true;
            }

            if (!Record.ArcFurnaceRunning)
            {
                IsArcFurnaceActiveNow = false;
                IsArcFurnaceLowBattPaused = false;
                if (panelOpen && Time.unscaledTime >= _arcNextTitleRefreshAt)
                {
                    _arcNextTitleRefreshAt = Time.unscaledTime + 0.22f;
                    RefreshArcFurnaceLivePanels(false);
                }
                return;
            }

            if (!IsArcFurnaceLowBattPaused && Record.BatteryWh <= 1.0f)
                IsArcFurnaceLowBattPaused = true;
            else if (IsArcFurnaceLowBattPaused && Record.BatteryWh >= 15.0f)
                IsArcFurnaceLowBattPaused = false;

            if (IsArcFurnaceLowBattPaused)
            {
                IsArcFurnaceActiveNow = false;
                if (panelOpen && Time.unscaledTime >= _arcNextTitleRefreshAt)
                {
                    _arcNextTitleRefreshAt = Time.unscaledTime + 0.22f;
                    RefreshArcFurnaceLivePanels(false);
                }
                return;
            }

            var targetItem = FindLastMeltableInputItem();
            if (targetItem == null)
            {
                IsArcFurnaceActiveNow = false;
                if (Record.ArcFurnaceMeltProgress > 0f) Record.ArcFurnaceMeltProgress = 0f;
                if (panelOpen && Time.unscaledTime >= _arcNextTitleRefreshAt)
                {
                    _arcNextTitleRefreshAt = Time.unscaledTime + 0.22f;
                    RefreshArcFurnaceLivePanels(false);
                }
                return;
            }

            IsArcFurnaceActiveNow = true;
            _arcOutputFullNotified = false;

            if (simulatedWhileViewing)
            {
                float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(Record.ArcFurnaceTier);
                Record.BatteryWh = Mathf.Clamp(Record.BatteryWh - (watts / 36f) * realUnscaledDt, 0f, EffectiveMaxBatteryWh);
            }

            bool didSmelt = false;
            if (dGame > 0f)
            {
                float meltTime = ProductionManager.electricFurnaceMeltMaterialTime > 0.0001f
                    ? ProductionManager.electricFurnaceMeltMaterialTime
                    : (0.041666f / 3f);
                float speedMult = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(Record.ArcFurnaceTier);
                Record.ArcFurnaceMeltProgress += (dGame / meltTime) * speedMult;

                while (Record.ArcFurnaceMeltProgress >= 1.0f)
                {
                    var curInput = FindLastMeltableInputItem();
                    if (curInput == null)
                    {
                        Record.ArcFurnaceMeltProgress = 0f;
                        IsArcFurnaceActiveNow = false;
                        break;
                    }
                    if (!TrySmeltOneInputItem(curInput))
                    {
                        Record.ArcFurnaceMeltProgress = 0.99f;
                        Record.ArcFurnaceRunning = false;
                        IsArcFurnaceActiveNow = false;
                        if (!_arcOutputFullNotified)
                        {
                            _arcOutputFullNotified = true;
                            RvManager.ShowToast(RvL10n.L(
                                "车载电弧熔炉成品仓已满，已自动停炉保留原料（零损耗）！",
                                "車載電弧熔爐成品倉已滿，已自動停爐保留原料（零損耗）！",
                                "RV Arc Furnace output bay full — paused safely (zero material loss)!"), true);
                        }
                        FlushArcFurnaceToRecord();
                        RvStatePersistence.SaveCurrentWorld();
                        didSmelt = true;
                        break;
                    }
                    Record.ArcFurnaceMeltProgress -= 1.0f;
                    didSmelt = true;
                    _arcLastSaveTime = Time.unscaledTime;
                    FlushArcFurnaceToRecord();
                    RvStatePersistence.SaveCurrentWorld();
                }
            }

            if (panelOpen)
            {
                if (didSmelt || Time.unscaledTime >= _arcNextTitleRefreshAt)
                {
                    _arcNextTitleRefreshAt = Time.unscaledTime + 0.14f;
                    RefreshArcFurnaceLivePanels(didSmelt);
                }
            }

            if (Time.unscaledTime - _arcLastSaveTime > 12f)
            {
                _arcLastSaveTime = Time.unscaledTime;
                FlushArcFurnaceToRecord();
            }
        }

        [HideFromIl2Cpp]
        internal void OpenArcFurnacePanel()
        {
            if (Record == null || !Record.HasArcFurnace)
            {
                RvManager.ShowToast(RvL10n.L("请先在改装分页安装【车载高频电弧熔炉】！", "請先在改裝分頁安裝【車載高頻電弧熔爐】！", "Install [Onboard High-Freq Arc Furnace] first!"), true);
                return;
            }
            EnsureArcFurnaceInventoriesLoaded();
            if (_arcFurnaceInputInv == null || _arcFurnaceOutputInv == null) return;

            UpdateArcFurnaceDynamicTitles();

            try
            {
                var ci = CharacterInput.instance;
                if (ci != null)
                {
                    ci.movementInput = Vector2.zero;
                    ci.keyboardSprintToggleFlag = false;
                    ci.controllerSprintFlag = false;
                }
            }
            catch { }

            ActiveArcFurnacePanelRv = this;
            _arcNextTitleRefreshAt = Time.unscaledTime + 0.08f;

            try { PlayerPanel.instance?.OpenPanel(); } catch { }
            try
            {
                var list = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                list.Add(_arcFurnaceInputInv);
                list.Add(_arcFurnaceOutputInv);
                MultipleInventoryPanel.instance?.OpenPanel(list, null);
                EnsureArcFurnaceVanillaSubControls();
                RefreshArcFurnaceLivePanels(false);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开车载电弧熔炉仓失败: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal void OpenArcFurnaceCraftRecipes()
        {
            if (Record == null || !Record.HasArcFurnace)
            {
                RvManager.ShowToast(RvL10n.L("请先在改装分页安装【车载高频电弧熔炉】！", "請先在改裝分頁安裝【車載高頻電弧熔爐】！", "Install [Onboard High-Freq Arc Furnace] first!"), true);
                return;
            }
            if (ActiveArcFurnacePanelRv == this)
            {
                ActiveArcFurnacePanelRv = null;
                DisableCustomArcPickers();
            }
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip != null && mip.gameObject != null && mip.gameObject.activeInHierarchy)
                    mip.ClosePanel();
            }
            catch { }
            try
            {
                if (_arcCraftStationGo == null)
                {
                    _arcCraftStationGo = new GameObject($"ZedRV_3DStation_ArcFurnace_{RvUid}");
                    _arcCraftStationGo.hideFlags = HideFlags.HideAndDontSave;
                    _arcCraftStationGo.SetActive(false);
                    var st = _arcCraftStationGo.AddComponent<TerrainObject>();
                    st.enabled = false;
                    st.objectData = new TerrainObjectData(889948)
                    {
                        terrainObejctGUID = $"ZedRV_3DStation_ArcFurnace_{RvUid}",
                        isPlayerBuilt = true,
                        craftFinishFlag = true,
                        initFlag = true,
                    };
                }
                if (_vehicle != null)
                    _arcCraftStationGo.transform.position = _vehicle.transform.position;
                CraftPanel.instance?.OpenPanel(CraftPlatform.furnace, _arcCraftStationGo);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开电弧熔炉配方界面失败: " + ex.Message);
            }
        }
    }
}
