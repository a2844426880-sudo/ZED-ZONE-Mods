using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedRV
{
    /// <summary>纯 C# 缓存相机与车身矩阵，在高频粒子/地面物品循环内实现 0 次 Unity 原生跨界的 2D->3D 平面投影。</summary>
    internal struct RvFastPlaneProjector
    {
        public Matrix4x4 QuadW2L;
        public float QuadPosZ;
        public Vector3 CamPos;
        public Vector3 CamRight2W;
        public Vector3 CamUp2H;
        public Vector3 RayDir;
        public Matrix4x4 OrientL2W;
        public Matrix4x4 OrientW2L;
        public Vector3 PlaneNormal;
        public float InvDenom;

        public void World2DToCabinBp(float wx, float wy, float targetBpZ, out float bpX, out float bpY)
        {
            float qlx = QuadW2L.m00 * wx + QuadW2L.m01 * wy + QuadW2L.m02 * QuadPosZ + QuadW2L.m03;
            float qly = QuadW2L.m10 * wx + QuadW2L.m11 * wy + QuadW2L.m12 * QuadPosZ + QuadW2L.m13;

            float rox = CamPos.x + CamRight2W.x * qlx + CamUp2H.x * qly;
            float roy = CamPos.y + CamRight2W.y * qlx + CamUp2H.y * qly;
            float roz = CamPos.z + CamRight2W.z * qlx + CamUp2H.z * qly;

            float ptx = OrientL2W.m01 * targetBpZ + OrientL2W.m03;
            float pty = OrientL2W.m11 * targetBpZ + OrientL2W.m13;
            float ptz = OrientL2W.m21 * targetBpZ + OrientL2W.m23;

            float enter = ((ptx - rox) * PlaneNormal.x + (pty - roy) * PlaneNormal.y + (ptz - roz) * PlaneNormal.z) * InvDenom;
            float hx = rox + RayDir.x * enter;
            float hy = roy + RayDir.y * enter;
            float hz = roz + RayDir.z * enter;

            float ux = OrientW2L.m00 * hx + OrientW2L.m01 * hy + OrientW2L.m02 * hz + OrientW2L.m03;
            float uz = OrientW2L.m20 * hx + OrientW2L.m21 * hy + OrientW2L.m22 * hz + OrientW2L.m23;
            bpX = -ux;
            bpY = -uz;
        }
    }

    /// <summary>单辆在屏房车的纯 C# 遮雨边界快照，供雨雪粒子热循环零跨界调用。</summary>
    internal struct RvShelterFastEntry
    {
        public float MinX, MaxX, MinY, MaxY;
        public RvFastPlaneProjector Proj;

        public float MainFloorZ, MainXMin, MainXMax, MainYMin, MainYMax;
        public bool HasSlideLeft;
        public float SlideLFloorZ, SlideLXMin, SlideLXMax, SlideLYMin, SlideLYMax;
        public bool HasSlideRight;
        public float SlideRFloorZ, SlideRXMin, SlideRXMax, SlideRYMin, SlideRYMax;
        public bool CheckAwning;
        public float AwningXMin, AwningXMax, AwningYMin, AwningYMax;

        public bool IsSheltered(float wx, float wy)
        {
            if (wx < MinX || wx > MaxX || wy < MinY || wy > MaxY) return false;

            Proj.World2DToCabinBp(wx, wy, MainFloorZ, out float bx, out float by);
            if (bx >= MainXMin && bx <= MainXMax && by >= MainYMin && by <= MainYMax)
                return true;

            if (HasSlideLeft)
            {
                Proj.World2DToCabinBp(wx, wy, SlideLFloorZ, out bx, out by);
                if (bx >= SlideLXMin && bx <= SlideLXMax && by >= SlideLYMin && by <= SlideLYMax)
                    return true;
            }

            if (HasSlideRight)
            {
                Proj.World2DToCabinBp(wx, wy, SlideRFloorZ, out bx, out by);
                if (bx >= SlideRXMin && bx <= SlideRXMax && by >= SlideRYMin && by <= SlideRYMax)
                    return true;
            }

            if (CheckAwning)
            {
                Proj.World2DToCabinBp(wx, wy, 0.08f, out bx, out by);
                if (bx >= AwningXMin && bx <= AwningXMax && by >= AwningYMin && by <= AwningYMax)
                    return true;
            }

            return false;
        }
    }

    internal enum CabinFurnPoseMode
    {
        None = 0,
        Sit = 1,
        LoungeLie = 2,
        FormalSleep = 3,
    }

    internal sealed class Rv3DCabinController
    {
        internal const string NET_PREFIX = "__ZEDRV_CABIN__:";

        internal sealed class RemoteCabinOccupant
        {
            public string SenderKey;
            public bool InCabin;
            public bool OnRoof;
            public int Zone;
            public float BpX;
            public float BpY;
            public float LastSeenAt;
        }

        private readonly RvVehicleAttachment _att;
        private BasicVehicle _vehicle => _att != null ? _att.Vehicle : null;
        private Rv3DMeshRig _rig => _att != null ? _att.Rig : null;
        private RvPersistentRecord _rec => _att != null ? _att.Record : null;

        private GameObject _bgQuadObj;
        private MeshRenderer _bgQuadMr;
        private Material _bgMat;
        private GameObject _fgQuadObj;
        private MeshRenderer _fgQuadMr;
        private Material _fgMat;
        private Mesh _dualQuadMesh;
        private RenderTexture _fgRt;
        private bool _cutawayActiveLastFrame;
        private bool _loggedDualQuadMatOnce;
        private GameObject _cabinLightGo;
        private Light2D _cabinLight;
        private int _cabinLightEnsuredSortLayerId = int.MinValue;
        private string _cabinLightTemplateSource = "";
        private bool _loggedCabinLightOnce;
        private bool _loggedMissingCabinLightTemplate;
        private float _lastCabinLightOuterRadius = -1f;

        internal bool IsLocalInsideCabin { get; private set; }
        internal bool IsLocalOnRoofDeck { get; private set; }
        internal bool IsLocalInsideOrRoof => IsLocalInsideCabin || IsLocalOnRoofDeck;
        internal bool CruiseUnmannedActive { get; private set; }
        internal void ClearCruiseUnmannedQuietly() { CruiseUnmannedActive = false; }

        internal int LocalZone { get; set; } // 0=main, 1=slideout_l, 2=slideout_r, 3=roof_deck
        internal Vector2 LocalBpPos { get; set; }
        internal CabinFurnPoseMode ActiveFurnPose { get; set; } = CabinFurnPoseMode.None;
        internal string ActiveFurnUid { get; set; } = "";
        internal bool ActiveFurnUpper { get; set; }
        internal Vector2 SavedStandBpPos { get; set; }
        internal int SavedStandZone { get; set; }
        internal bool HasSavedStandPos { get; set; }
        internal float PoseEnteredAt { get; set; } = -999f;
        internal string PendingFormalSleepFurnUid { get; set; } = "";
        internal bool PendingFormalSleepUpper { get; set; }
        internal float PendingFormalSleepAt { get; set; } = -999f;
        internal bool HasActiveFurnPose => ActiveFurnPose != CabinFurnPoseMode.None && !string.IsNullOrEmpty(ActiveFurnUid);

        private float _doorCurrentDeg;
        private float _lastAppliedDoorDeg = -999f;
        private float _slideOutProgress;
        private bool _slideOutRigSyncedOnce;
        private float _prevSlideOutForFurn = -1f;
        private float _pendingMoveLockUntil = -1f;
        private bool _savedPhysicalTriggerState;
        private bool _hasSavedTriggerState;
        private readonly HashSet<IntPtr> _ignoredVehicleColliders = new HashSet<IntPtr>();
        private float _nextNetSendAt = -1f;
        private float _reenterBlockUntil = -1f;
        private static float _globalReenterBlockUntil = -1f;
        private static readonly List<GameObject> _purgeInteractScratch = new List<GameObject>(32);
        private static readonly List<RvVehicleAttachment> _doorContestScratch = new List<RvVehicleAttachment>(8);

        internal sealed class BoardedTeammateEntry
        {
            public GOAPAgent Agent;
            public HumanCharacterController Human;
            public Vector2 BpPos;
            public bool SavedGoapPaused;
            public bool SavedColTrigger;
            public bool HasSavedColTrigger;
            public bool VisualHiddenForClosedRoof;
        }

        private readonly List<BoardedTeammateEntry> _boardedTeammates = new List<BoardedTeammateEntry>(8);
        private float _nextTeammateScanAt = -1f;
        private static readonly List<RvVehicleAttachment> _teammateRvScratch = new List<RvVehicleAttachment>(8);

        internal static bool IsCabinAnchorObject(GameObject go)
        {
            return go != null && _ownerByAnchorPtr.ContainsKey(go.Pointer);
        }

        internal static bool IsPlayerLiftingSomething(HumanCharacterController player)
        {
            try { return player != null && player.liftingTerrainObject != null; }
            catch { return false; }
        }

        internal static void SafelyReleaseLiftingIfInRv(HumanCharacterController player, bool showToast)
        {
            if (player == null) return;
            try
            {
                if (player.liftingTerrainObject != null)
                {
                    player.ReleaseLiftingTerrainObject();
                    if (showToast)
                    {
                        RvManager.ShowToast(RvL10n.L(
                            "检测到车内举物状态，已自动放下以防卡死。",
                            "偵測到車內舉物狀態，已自動放下以防卡死。",
                            "Automatically released carried object inside RV to prevent stuck state."), false);
                    }
                }
            }
            catch { }
        }

        internal static void PurgeExteriorWorldInteracts()
        {
            try
            {
                var im = InteractManager.instance;
                var list = im != null ? im.interactObjectDataList : null;
                if (list == null || list.Count == 0) return;

                _purgeInteractScratch.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    var iod = list[i];
                    if (iod == null || iod.interactObject == null) continue;
                    var go = iod.interactObject.TryCast<GameObject>();
                    if (go == null) continue;
                    if (IsCabinAnchorObject(go) || Rv3DFurnitureManager.IsFurnAnchorObject(go)) continue;

                    bool isExtToOrVeh = false;
                    try
                    {
                        if (go.GetComponent<TerrainObject>() != null ||
                            go.GetComponentInParent<TerrainObject>() != null ||
                            go.GetComponent<BasicVehicle>() != null ||
                            go.GetComponentInParent<BasicVehicle>() != null)
                        {
                            isExtToOrVeh = true;
                        }
                    }
                    catch { }

                    if (isExtToOrVeh)
                        _purgeInteractScratch.Add(go);
                }

                for (int i = 0; i < _purgeInteractScratch.Count; i++)
                {
                    try { im.RemoveInteract(_purgeInteractScratch[i]); } catch { }
                }
                _purgeInteractScratch.Clear();
            }
            catch { }
        }

        private bool IsClosestOpenRvDoorForAutoEnter(HumanCharacterController player, Vector2 thisDoorOutW)
        {
            if (player == null || _att == null) return false;
            Vector2 pPos = player.transform.position;
            float myDistSq = (pPos - thisDoorOutW).sqrMagnitude;

            RvVehicleAttachment.PruneAndCollect(_doorContestScratch);
            for (int i = 0; i < _doorContestScratch.Count; i++)
            {
                var other = _doorContestScratch[i];
                if (other == null || other == _att || other.Vehicle == null || other.Record == null || other.CabinCtrl == null)
                    continue;
                if (!other.Record.DoorOpen || other.CabinCtrl.IsLocalInsideOrRoof)
                    continue;
                if (other.Vehicle.realVelocity.sqrMagnitude >= 1.5f)
                    continue;
                var oMeta = other.CabinCtrl.GetMeta();
                Vector2 oDoorOutW = other.CabinCtrl.CabinBpToWorld2D(oMeta.DoorOutsideBp);
                float oDistSq = (pPos - oDoorOutW).sqrMagnitude;
                if (oDistSq + 0.002f < myDistSq)
                    return false;
            }
            return true;
        }

        // 舱内/露台/车外各静态交互锚点
        private GameObject _anchorDoorOutGo;
        private GameObject _anchorLadderOutGo;
        private GameObject _anchorCabinDoorInGo;
        private GameObject _anchorCabinPassageGo;
        private GameObject _anchorCabinPassageFootGo;
        private GameObject _anchorCabinTerminalGo;
        private GameObject _anchorCabinTerminalFootGo;
        private GameObject _anchorRoofDownGo;
        private GameObject _anchorRoofTurretGo;
        private InteractObjectData _passageLiveIod;
        private float _lastPassageClaimVehAngle = -9999f;

        private readonly HashSet<IntPtr> _registeredAnchors = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, string> _registeredLabels = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, Rv3DCabinController> _ownerByAnchorPtr = new Dictionary<IntPtr, Rv3DCabinController>(64);
        private static readonly Dictionary<IntPtr, int> _kindByAnchorPtr = new Dictionary<IntPtr, int>(64);
        // kind: 1=DoorOut, 2=LadderOut, 3=DoorIn, 4=CabPassage, 5=Terminal, 6=RoofDown, 7=RoofTurret
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _actionByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(64);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _doorToggleActByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(64);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _furnaceActByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(32);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _smartTermActByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(32);

        internal readonly Dictionary<string, RemoteCabinOccupant> RemoteOccupants = new Dictionary<string, RemoteCabinOccupant>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, int> _stateSeqByRvUid = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> _localExplicitStateGuardUntil = new Dictionary<string, float>(StringComparer.Ordinal);

        internal static void ResetNetSyncState()
        {
            _stateSeqByRvUid.Clear();
            _localExplicitStateGuardUntil.Clear();
        }

        internal static bool HasAppliedHigherOrEqualAuthoritativeState(string rvUid)
            => !string.IsNullOrEmpty(rvUid) && _stateSeqByRvUid.TryGetValue(rvUid, out int s) && s > 0;

        private static int PeekStateSeq(string rvUid)
            => !string.IsNullOrEmpty(rvUid) && _stateSeqByRvUid.TryGetValue(rvUid, out int s) ? s : 0;

        private static int NextStateSeq(string rvUid)
        {
            if (string.IsNullOrEmpty(rvUid)) return 1;
            int next = PeekStateSeq(rvUid) + 1;
            _stateSeqByRvUid[rvUid] = next;
            return next;
        }

        internal Rv3DCabinController(RvVehicleAttachment att)
        {
            _att = att;
            _slideOutProgress = (_rec != null && _rec.SlideOutExpanded && _att.Kind == RvKind.HeavyExpandable) ? 1f : 0f;
            _doorCurrentDeg = (_rec != null && _rec.DoorOpen) ? 92f : 0f;
        }

        internal float SlideOutProgress => _slideOutProgress;
        internal float DoorCurrentDeg => _doorCurrentDeg;
        internal bool IsSlideOutPhysicallyOpen => _att != null && _att.Kind == RvKind.HeavyExpandable && _slideOutProgress > 0.88f;
        internal bool IsSlideOutExpanded => _att != null && _att.Kind == RvKind.HeavyExpandable && _rec != null && _rec.SlideOutExpanded;
        internal bool IsCabinLightsActive => _rec != null && _rec.CabinLightsOn;
        internal bool ShouldUseDualLayerNow => IsLocalInsideOrRoof || Rv3DDecorateMode.IsActiveFor(this) || RvRoofTurretSystem.IsLocalInTurretOf(_att);

        internal static bool TryGetAnchorInfo(UnityEngine.Object obj, out Rv3DCabinController ctrl, out int anchorKind, out string label)
        {
            ctrl = null;
            anchorKind = 0;
            label = "";
            if (obj == null) return false;
            var go = obj.TryCast<GameObject>();
            if (go == null)
            {
                var comp = obj.TryCast<Component>();
                if (comp != null) go = comp.gameObject;
            }
            if (go == null) return false;
            if (!_ownerByAnchorPtr.TryGetValue(go.Pointer, out ctrl) || ctrl == null) return false;
            if (!_kindByAnchorPtr.TryGetValue(go.Pointer, out anchorKind)) return false;

            label = ctrl.GetAnchorLabel(anchorKind);
            return !string.IsNullOrEmpty(label);
        }

        private string GetAnchorLabel(int anchorKind)
        {
            string title = _att != null ? _att.GetDisplayTitle() : "RV";
            switch (anchorKind)
            {
                case 1:
                    return RvL10n.L($"进入 {title} 3D车厢", $"進入 {title} 3D車廂", $"Enter {title} 3D Cabin");
                case 2:
                    return RvL10n.L($"爬上 {title} 车顶露台", $"爬上 {title} 車頂露台", $"Climb to {title} Roof Deck");
                case 3:
                    return RvL10n.L("走出房车车厢", "走出房車車廂", "Exit RV Cabin");
                case 4:
                    return CruiseUnmannedActive
                        ? RvL10n.L("返回驾驶室（接管驾驶）", "返回駕駛室（接管駕駛）", "Return to Cab (Take Wheel)")
                        : RvL10n.L("返回驾驶室", "返回駕駛室", "Return to Driver Cab");
                case 5:
                    return RvL10n.L("车载中控终端（改装/水电/门禁/音乐/涂装）", "車載中控終端（改裝/水電/門禁/音樂/塗裝）", "Cabin Terminal (Upgrades / Utility / Lock / Paint)");
                case 6:
                    return RvL10n.L("沿尾梯返回地面 / 车厢", "沿尾梯返回地面 / 車廂", "Climb Down Ladder");
                case 7:
                    return _att != null && _att.Kind == RvKind.HeavyExpandable
                        ? RvL10n.L("坐进车顶双联重机枪塔", "坐進車頂雙聯重機槍塔", "Man Twin Heavy MG Turret")
                        : RvL10n.L("坐进车顶 7.62 机枪塔", "坐進車頂 7.62 機槍塔", "Man 7.62 Roof MG Turret");
                default:
                    return "";
            }
        }

        private GameObject CreateAnchor(string name, int kind, bool activeInit)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.SetActive(activeInit);
            _ownerByAnchorPtr[go.Pointer] = this;
            _kindByAnchorPtr[go.Pointer] = kind;
            return go;
        }

        private void EnsureAnchorsCreated()
        {
            if (_anchorDoorOutGo != null) return;
            _anchorDoorOutGo = CreateAnchor("ZedRV_3DDoorOutAnchor", 1, false);
            _anchorLadderOutGo = CreateAnchor("ZedRV_3DLadderOutAnchor", 2, false);
            _anchorCabinDoorInGo = CreateAnchor("ZedRV_3DDoorInAnchor", 3, false);
            _anchorCabinPassageGo = CreateAnchor("ZedRV_3DCabPassageAnchor", 4, false);
            _anchorCabinPassageFootGo = new GameObject("ZedRV_3DCabPassageFoot");
            _anchorCabinPassageFootGo.hideFlags = HideFlags.HideAndDontSave;
            _anchorCabinPassageFootGo.SetActive(false);
            _anchorCabinTerminalGo = CreateAnchor("ZedRV_3DTerminalAnchor", 5, false);
            _anchorCabinTerminalFootGo = new GameObject("ZedRV_3DTerminalFoot");
            _anchorCabinTerminalFootGo.hideFlags = HideFlags.HideAndDontSave;
            _anchorCabinTerminalFootGo.SetActive(false);
            _anchorRoofDownGo = CreateAnchor("ZedRV_3DRoofDownAnchor", 6, false);
            _anchorRoofTurretGo = CreateAnchor("ZedRV_3DRoofTurretAnchor", 7, false);
        }

        private void RegisterAnchorInteract(GameObject go, int kind, int prio)
        {
            if (go == null) return;
            var im = InteractManager.instance;
            if (im == null) return;

            IntPtr ptr = go.Pointer;
            string mainLbl = GetAnchorLabel(kind);
            string doorLbl = (kind == 1 || kind == 3) ? GetDoorToggleBtnLabel() : "";
            string furnLbl = (kind == 5 && _rec != null && _rec.HasArcFurnace) ? GetArcFurnaceAnchorBtnLabel() : "";
            string termLbl = kind == 5 ? RvAeTerminalBridge.GetNorthAnchorTerminalButtonLabel(_att) : "";
            string stateKey = mainLbl + "|" + doorLbl + "|" + furnLbl + "|" + termLbl;

            if (_registeredAnchors.Contains(ptr) &&
                _registeredLabels.TryGetValue(ptr, out string prevKey) &&
                string.Equals(prevKey, stateKey, StringComparison.Ordinal))
            {
                return;
            }

            bool isExterior = (kind == 1 || kind == 2);
            float range = isExterior
                ? 3.2f
                : (kind == 4 ? 1.95f : (kind == 7 ? 1.85f : (kind == 6 ? 1.65f : 1.50f)));
            Vector2 claimHalf;
            switch (kind)
            {
                case 3: claimHalf = new Vector2(0.46f, 0.48f); break;
                case 4: claimHalf = new Vector2(0.62f, 0.58f); break;
                case 5: claimHalf = new Vector2(0.42f, 0.45f); break;
                case 6: claimHalf = new Vector2(0.48f, 0.48f); break;
                case 7: claimHalf = new Vector2(0.68f, 0.68f); break;
                default: claimHalf = new Vector2(0.55f, 0.55f); break;
            }
            var iod = new InteractObjectData();
            iod.interactObject = go;
            iod.interactType = InteractType.TerrainObject;
            iod.interactRange = range;
            iod.cursorClaimHalfExtent = claimHalf;
            iod.mouseInteractRange = isExterior
                ? range
                : (kind == 4 ? 1.65f : Mathf.Max(1.30f, claimHalf.magnitude + 0.35f));
            iod.maxPlayerInteractRange = isExterior ? range + 0.35f : (kind == 4 ? 2.85f : 2.55f);
            if (kind == 4 && _anchorCabinPassageFootGo != null)
                iod.footprintAnchor = _anchorCabinPassageFootGo.transform;
            if (kind == 5 && _anchorCabinTerminalFootGo != null)
                iod.footprintAnchor = _anchorCabinTerminalFootGo.transform;
            iod.inSightInteractFlag = false;
            iod.beatsCorpse = true;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

            var id = new InteractData();
            id.interactButtonName = RvManager.GetInteractButtonName();
            id.interactStr = mainLbl;
            id.holdingTime = 0f;
            id.interactObjectTemp = go;
            int capKind = kind;
            if (!_actionByAnchorPtr.TryGetValue(ptr, out var act) || act == null)
            {
                act = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OnAnchorInteract(capKind));
                _actionByAnchorPtr[ptr] = act;
            }
            id.interactAction = act;
            iod.interactDataList.Add(id);

            if (kind == 1 || kind == 3)
            {
                if (!_doorToggleActByAnchorPtr.TryGetValue(ptr, out var dAct) || dAct == null)
                {
                    dAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => ToggleDoor());
                    _doorToggleActByAnchorPtr[ptr] = dAct;
                }
                iod.interactDataList.Add(new InteractData
                {
                    interactButtonName = RvManager.RV_DOOR_TOGGLE_BUTTON_NAME,
                    interactStr = doorLbl,
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = dAct,
                });
            }
            else if (kind == 5 && _rec != null && _rec.HasArcFurnace)
            {
                if (!_furnaceActByAnchorPtr.TryGetValue(ptr, out var fAct) || fAct == null)
                {
                    fAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => _att?.OpenArcFurnacePanel());
                    _furnaceActByAnchorPtr[ptr] = fAct;
                }
                iod.interactDataList.Add(new InteractData
                {
                    interactButtonName = Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME,
                    interactStr = furnLbl,
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = fAct,
                });
            }

            if (kind == 5 && !string.IsNullOrEmpty(termLbl))
            {
                if (!_smartTermActByAnchorPtr.TryGetValue(ptr, out var tAct) || tAct == null)
                {
                    tAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => RvAeTerminalBridge.TryOpenSmartTerminalWithToast(_att));
                    _smartTermActByAnchorPtr[ptr] = tAct;
                }
                iod.interactDataList.Add(new InteractData
                {
                    interactButtonName = RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME,
                    interactStr = termLbl,
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = tAct,
                });
            }

            try { im.RemoveInteract(go); } catch { }
            try { im.AddInteractObjectData(iod); } catch { }
            if (kind == 4)
            {
                _passageLiveIod = iod;
                _lastPassageClaimVehAngle = -9999f;
            }
            _registeredAnchors.Add(ptr);
            _registeredLabels[ptr] = stateKey;
        }

        private string GetArcFurnaceAnchorBtnLabel()
        {
            int lv = _rec != null ? Mathf.Clamp(_rec.ArcFurnaceTier, 0, 3) + 1 : 1;
            return RvL10n.L(
                $"打开车载高频电弧熔炉 (Lv.{lv})",
                $"打開車載高頻電弧熔爐 (Lv.{lv})",
                $"Open Arc Furnace (Lv.{lv})");
        }

        private string GetDoorToggleBtnLabel()
        {
            if (_rec != null && _rec.DoorOpen)
                return RvL10n.L("关闭 3D 车门", "關閉 3D 車門", "Close 3D Door");
            return RvL10n.L("打开 3D 车门", "打開 3D 車門", "Open 3D Door");
        }

        private void UnregisterAnchorInteract(GameObject go)
        {
            if (go == null) return;
            if (go == _anchorCabinPassageGo)
            {
                _passageLiveIod = null;
                _lastPassageClaimVehAngle = -9999f;
            }
            _registeredAnchors.Remove(go.Pointer);
            _registeredLabels.Remove(go.Pointer);
            try
            {
                var im = InteractManager.instance;
                if (im != null) im.RemoveInteract(go);
            }
            catch { }
        }

        private void SuppressVanillaVehicleInteract()
        {
            try
            {
                var im = InteractManager.instance;
                if (im == null || _vehicle == null) return;
                if (_vehicle.interactAnchor != null) im.RemoveInteract(_vehicle.interactAnchor);
                im.RemoveInteract(_vehicle.gameObject);
            }
            catch { }
        }

        private void RestoreVanillaVehicleInteractRange()
        {
            try
            {
                if (_vehicle == null) return;
                _vehicle.OnPlayerExitRange();
                _vehicle.OnPlayerEnterRange();
            }
            catch { }
        }

        private void OnAnchorInteract(int kind)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || _att == null || _vehicle == null) return;

            if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }

            switch (kind)
            {
                case 1:
                    EnterCabinFromOutside(player);
                    break;
                case 2:
                    EnterRoofDeckFromLadder(player);
                    break;
                case 3:
                    ExitCabinToOutside(player);
                    break;
                case 4:
                    ReturnToDriverSeat(player);
                    break;
                case 5:
                    RvHudAndUpgradeUI.OpenUpgradePanel(_att);
                    break;
                case 6:
                    ExitRoofDeckToOutside(player);
                    break;
                case 7:
                    RvRoofTurretSystem.TryEnterTurret(_att, player);
                    break;
            }
        }

        // ---------------------------------------------------------------------
        // 3D Blueprint <-> 2D World Orthogonal Projection Converter
        // ---------------------------------------------------------------------

        internal RvCabinMeta GetMeta()
        {
            if (_rig?.CabinMeta != null) return _rig.CabinMeta;
            return Rv3DMeshBuilder.BuildCabinMetaForKind(_att != null ? _att.Kind : RvKind.LightCamper);
        }

        private Vector3 GetZoneUnityOffset(int zone)
        {
            var meta = GetMeta();
            if (meta == null || !meta.HasSlideOut) return Vector3.zero;
            float dx = meta.SlideOutTravelX * Mathf.Clamp01(_slideOutProgress);
            if (zone == 1) return new Vector3(-dx, 0f, 0f);
            if (zone == 2) return new Vector3(+dx, 0f, 0f);
            return Vector3.zero;
        }

        internal Vector2 World3DToMap2D(Vector3 world3D, Vector2 fallback)
        {
            if (_vehicle?.vehicleCamera == null || _vehicle.vehicleQuadObj == null) return fallback;
            try
            {
                Vector3 vp = _vehicle.vehicleCamera.WorldToViewportPoint(world3D);
                Vector3 w2d = _vehicle.vehicleQuadObj.transform.TransformPoint(new Vector3(vp.x - 0.5f, vp.y - 0.5f, 0f));
                return new Vector2(w2d.x, w2d.y);
            }
            catch { return fallback; }
        }

        internal Vector2 CabinBpToWorld2D(Vector3 bp, int zone = 0)
        {
            if (_rig?.OrientTf == null || _vehicle?.vehicleCamera == null || _vehicle.vehicleQuadObj == null)
                return _vehicle != null ? (Vector2)_vehicle.transform.position : Vector2.zero;

            Vector3 uLocal = Rv3DMeshBuilder.MapPointBpToUnity(bp) + GetZoneUnityOffset(zone);
            Vector3 world3D = _rig.OrientTf.TransformPoint(uLocal);
            return World3DToMap2D(world3D, (Vector2)_vehicle.transform.position);
        }

        internal bool TryWorld2DToCabinBp(Vector2 world2d, float targetBpZ, int zone, out Vector3 bp)
        {
            bp = Vector3.zero;
            if (_rig?.OrientTf == null || _vehicle?.vehicleCamera == null || _vehicle.vehicleQuadObj == null)
                return false;

            var cam = _vehicle.vehicleCamera;
            var camTf = cam.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;
            Vector3 qLocal = quadTf.InverseTransformPoint(new Vector3(world2d.x, world2d.y, quadTf.position.z));
            float halfH = cam.orthographicSize;
            float halfW = halfH * Mathf.Max(0.1f, cam.aspect);
            Vector3 rayOrigin = camTf.position + camTf.right * (qLocal.x * 2f * halfW) + camTf.up * (qLocal.y * 2f * halfH);
            Vector3 rayDir = camTf.forward;

            Vector3 planePt = _rig.OrientTf.TransformPoint(new Vector3(0f, targetBpZ, 0f));
            Vector3 planeNormal = _rig.OrientTf.up;
            float denom = Vector3.Dot(rayDir, planeNormal);
            if (Mathf.Abs(denom) < 1e-5f)
                return false;

            float enter = Vector3.Dot(planePt - rayOrigin, planeNormal) / denom;
            Vector3 hitWorld = rayOrigin + rayDir * enter;
            Vector3 uLocal = _rig.OrientTf.InverseTransformPoint(hitWorld) - GetZoneUnityOffset(zone);
            bp = Rv3DMeshBuilder.MapPointUnityToBp(uLocal);
            return true;
        }

        internal float GetCameraDepthForBp(Vector3 bp, int zone = 0)
        {
            if (_rig?.OrientTf == null || _vehicle?.vehicleCamera == null) return 0f;
            Vector3 uLocal = Rv3DMeshBuilder.MapPointBpToUnity(bp) + GetZoneUnityOffset(zone);
            Vector3 w3d = _rig.OrientTf.TransformPoint(uLocal);
            var camTf = _vehicle.vehicleCamera.transform;
            return Vector3.Dot(w3d - camTf.position, camTf.forward);
        }

        // ---------------------------------------------------------------------
        // Enter / Exit / Cruise Unmanned / Slide-Out Controls
        // ---------------------------------------------------------------------

        internal void EnterCabinFromOutside(HumanCharacterController player)
        {
            if (player == null || _vehicle == null) return;
            if (IsPlayerLiftingSomething(player))
            {
                if (Time.unscaledTime >= _reenterBlockUntil)
                {
                    _reenterBlockUntil = Time.unscaledTime + 1.0f;
                    RvManager.ShowToast(RvL10n.L(
                        "手里正举着物体或尸体，请先放下后再进入房车！",
                        "手裡正舉著物體或屍體，請先放下後再進入房車！",
                        "Drop the carried object or corpse before entering the RV!"), true);
                }
                return;
            }
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
                return;

            var meta = GetMeta();
            bool doorAutoOpened = false;
            if (_rec != null && !_rec.DoorOpen)
            {
                _rec.DoorOpen = true;
                doorAutoOpened = true;
                RvStatePersistence.SaveCurrentWorld();
            }
            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();

            ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
            IsLocalInsideCabin = true;
            IsLocalOnRoofDeck = false;
            CruiseUnmannedActive = false;
            LocalZone = 0;
            LocalBpPos = new Vector2(meta.DoorInsideBp.x, meta.DoorInsideBp.y);
            _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 0.9f);
            ApplyCabinPhysicsEntry(player);
            SuppressVanillaVehicleInteract();
            RvManager.RefreshPlayerInsideRvState(player);
            PurgeExteriorWorldInteracts();
            _att?.FurnitureMgr?.FlushPendingSpawnsImmediately();
            _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(true);
            if (doorAutoOpened)
                BroadcastCabinState(player);
            else
                BroadcastCabinPositionHeartbeat();
            RvManager.ShowToast(RvL10n.L(
                "已进入房车 3D 车厢（内按 [B] 自由摆放 3D 家具，靠近驾驶洞按 [F] 上座开车）。",
                "已進入房車 3D 車廂（內按 [B] 自由擺放 3D 家具，靠近駕駛洞按 [F] 上座開車）。",
                "Entered RV 3D Cabin! Press [B] to decorate 3D furniture; press [F] at cab passage to drive."), false);
        }

        internal void EnterCabinFromDriverSeat(HumanCharacterController player, bool keepAutopilotCruise)
        {
            if (player == null || _vehicle == null) return;
            RvManager.MarkDeployKeyConsumed(0.45f);
            SafelyReleaseLiftingIfInRv(player, false);
            var meta = GetMeta();
            ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);

            var ap = _vehicle.autopilot;
            bool apWasEnabled = false;
            try { apWasEnabled = ap != null && ap.IsEnabled; } catch { }
            Vector2 resolvedDest = Vector2.zero;
            bool hasResolvedDest = false;
            try
            {
                hasResolvedDest = RvDashboardHud.TryResolveAutopilotDestination(ap, _att, out resolvedDest, out _);
            }
            catch { }
            bool wantsCruise = keepAutopilotCruise && apWasEnabled && hasResolvedDest;
            if (wantsCruise)
            {
                RvDashboardHud.RememberAutopilotDestination(_att, resolvedDest);
            }

            IsLocalInsideCabin = true;
            IsLocalOnRoofDeck = false;
            Vector2 spawnBp = new Vector2(meta.CabPassageBp.x, meta.MainBounds.YMin + 0.22f);
            int spawnZone = 0;
            if (!IsWalkableAndUnblocked(spawnBp.x, spawnBp.y, 0.16f, out spawnZone))
            {
                Vector2[] fallbacks = new[]
                {
                    new Vector2(meta.CabPassageBp.x, meta.MainBounds.YMin + 0.36f),
                    new Vector2(0f, 0f),
                    new Vector2(meta.DoorInsideBp.x, meta.DoorInsideBp.y),
                };
                bool foundFallback = false;
                for (int i = 0; i < fallbacks.Length; i++)
                {
                    if (IsWalkableAndUnblocked(fallbacks[i].x, fallbacks[i].y, 0.16f, out int fz))
                    {
                        spawnBp = fallbacks[i];
                        spawnZone = fz;
                        foundFallback = true;
                        break;
                    }
                }
                if (!foundFallback && TryFindSafeStandBpNearFurniture(
                    meta.CabPassageBp.x, meta.MainBounds.YMin + 0.22f, 0, 0,
                    null, out Vector2 safeBp, out int safeZone))
                {
                    spawnBp = safeBp;
                    spawnZone = safeZone;
                }
            }
            LocalZone = spawnZone;
            LocalBpPos = spawnBp;
            _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 0.9f);

            try { player.GetOutVehicle(); } catch { }
            ApplyCabinPhysicsEntry(player);

            if (wantsCruise)
            {
                string apMsg = "";
                bool cruiseStarted = _att != null && _att.ResumeCruiseAutopilotAfterDriverLeft(resolvedDest, out apMsg);
                if (cruiseStarted)
                {
                    CruiseUnmannedActive = true;
                    _vehicle.driverlessSpeedCeiling = 999f;
                    RvManager.ShowToast(RvL10n.L(
                        "【巡航离座已开启】房车将继续自动驾驶前往标点！可在车厢内躺床小憩/坐沙发/做饭/存取，走到车头连接墙按 [F] 随时返回驾驶室！",
                        "【巡航離座已開啟】房車將繼續自動駕駛前往標點！可在車廂內躺床小憩/坐沙發/做飯/存取，走到車頭連接牆按 [F] 隨時返回駕駛室！",
                        "[Cruise Walk-Around ON] RV stays on Autopilot! Nap on bed, sit, cook or store inside — walk to the front cab wall and press [F] to return to the wheel!"), true);
                }
                else
                {
                    CruiseUnmannedActive = false;
                    _vehicle.accelerationFloat = 0f;
                    _vehicle.steeringFloat = 0f;
                    _vehicle.handbrakeInputFrame = Time.frameCount;
                    string prefix = string.IsNullOrEmpty(apMsg) ? "" : apMsg + " ";
                    RvManager.ShowToast(prefix + RvL10n.L(
                        "已安全进入 3D 车厢（走到车头连接墙按 [F] 可随时返回驾驶室）。",
                        "已安全進入 3D 車廂（走到車頭連接牆按 [F] 可隨時返回駕駛室）。",
                        "Safely entered 3D Cabin (walk to the front cab wall and press [F] to return to the driver cab)."), true);
                }
            }
            else
            {
                CruiseUnmannedActive = false;
                _vehicle.accelerationFloat = 0f;
                _vehicle.steeringFloat = 0f;
                _vehicle.handbrakeInputFrame = Time.frameCount;
                if (ap != null && apWasEnabled)
                {
                    try { ap.SetEnabled(false); } catch { }
                }
                if (apWasEnabled)
                {
                    RvManager.ShowToast(RvL10n.L(
                        "已进入 3D 车厢（当前未设大地图标点，已自动驻车）；回驾驶室按 [M] 标点启航后再按 [G] 即可巡航休息，靠近车头连接墙按 [F] 返回驾驶室！",
                        "已進入 3D 車廂（目前未設大地圖標點，已自動駐車）；回駕駛室按 [M] 標點啟航後再按 [G] 即可巡航休息，靠近車頭連接牆按 [F] 返回駕駛室！",
                        "Entered 3D Cabin (no Map [M] destination set — RV parked safely). Walk to the front cab wall and press [F] to return to the cab!"), true);
                }
                else
                {
                    RvManager.ShowToast(RvL10n.L(
                        "已进入房车 3D 车厢（靠近车头连接墙按 [F] 可随时返回驾驶室；按 [B] 摆放家具）。",
                        "已進入房車 3D 車廂（靠近車頭連接牆按 [F] 可隨時返回駕駛室；按 [B] 擺放家具）。",
                        "Entered RV 3D Cabin (walk to the front cab wall and press [F] to return to the driver cab; press [B] to decorate)."), false);
                }
            }

            SuppressVanillaVehicleInteract();
            RvManager.RefreshPlayerInsideRvState(player);
            PurgeExteriorWorldInteracts();
            _att?.FurnitureMgr?.FlushPendingSpawnsImmediately();
            _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(true);
            SyncAnchorPositionsAndRegistration(player);
            BroadcastCabinPositionHeartbeat();
        }

        internal void EnterRoofDeckFromLadder(HumanCharacterController player)
        {
            if (player == null || _vehicle == null) return;
            if (IsPlayerLiftingSomething(player))
            {
                if (Time.unscaledTime >= _reenterBlockUntil)
                {
                    _reenterBlockUntil = Time.unscaledTime + 1.0f;
                    RvManager.ShowToast(RvL10n.L(
                        "手里正举着物体或尸体，请先放下后再攀上车顶！",
                        "手裡正舉著物體或屍體，請先放下後再攀上車頂！",
                        "Drop the carried object or corpse before climbing onto the RV roof!"), true);
                }
                return;
            }
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
                return;

            var meta = GetMeta();
            ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
            IsLocalInsideCabin = false;
            IsLocalOnRoofDeck = true;
            CruiseUnmannedActive = false;
            LocalZone = 3;
            LocalBpPos = new Vector2(meta.LadderRoofEntryBp.x, meta.LadderRoofEntryBp.y);
            _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 0.9f);
            ApplyCabinPhysicsEntry(player);
            SuppressVanillaVehicleInteract();
            RvManager.RefreshPlayerInsideRvState(player);
            PurgeExteriorWorldInteracts();
            _att?.FurnitureMgr?.FlushPendingSpawnsImmediately();
            _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(true);
            BroadcastCabinPositionHeartbeat();
            RvManager.ShowToast(RvL10n.L(
                "已攀上车顶平台（按 [B] 可建造沙袋矮墙与探照灯，靠近尾梯按 [F] 返回地面）。",
                "已攀上車頂平台（按 [B] 可建造沙袋矮牆與探照燈，靠近尾梯按 [F] 返回地面）。",
                "Climbed onto RV Roof Deck! Press [B] to place sandbags/searchlights; press [F] at ladder to climb down."), false);
        }

        internal void EnterRoofDeckNearTurret(HumanCharacterController player)
        {
            if (player == null || _vehicle == null) return;
            var meta = GetMeta();
            Vector3 mbp = _rig != null ? _rig.TurretMountBp : new Vector3(0f, meta.RoofDeckBounds.YMax - 0.6f, meta.RoofDeckBounds.FloorZ);
            float safeDist = RvRoofTurretSystem.GetRoofTurretCollisionRadiusBp(_att != null ? _att.Kind : RvKind.LightCamper) + 0.24f;
            float xMin = meta.RoofDeckBounds.XMin + 0.20f;
            float xMax = meta.RoofDeckBounds.XMax - 0.20f;
            float yMin = meta.RoofDeckBounds.YMin + 0.20f;
            float yMax = meta.RoofDeckBounds.YMax - 0.20f;

            Vector2[] cands = new[]
            {
                new Vector2(mbp.x, mbp.y + safeDist),
                new Vector2(mbp.x - safeDist, mbp.y),
                new Vector2(mbp.x + safeDist, mbp.y),
                new Vector2(mbp.x, mbp.y - safeDist),
            };
            Vector2 bestPos = new Vector2(Mathf.Clamp(mbp.x, xMin, xMax), Mathf.Clamp(mbp.y + safeDist, yMin, yMax));
            float bestDist = -1f;
            for (int i = 0; i < cands.Length; i++)
            {
                Vector2 cand = new Vector2(Mathf.Clamp(cands[i].x, xMin, xMax), Mathf.Clamp(cands[i].y, yMin, yMax));
                float d = Vector2.Distance(cand, new Vector2(mbp.x, mbp.y));
                bool blockedByFurn = _att?.FurnitureMgr != null && _att.FurnitureMgr.CollidesWithAnySolidFurniture(cand.x, cand.y, 0.16f, 3);
                if (!blockedByFurn && d >= safeDist - 0.02f)
                {
                    bestPos = cand;
                    bestDist = d;
                    break;
                }
                if (d > bestDist)
                {
                    bestDist = d;
                    bestPos = cand;
                }
            }

            ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
            IsLocalInsideCabin = false;
            IsLocalOnRoofDeck = true;
            CruiseUnmannedActive = false;
            LocalZone = 3;
            LocalBpPos = bestPos;
            _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 0.9f);
            ApplyCabinPhysicsEntry(player);
            SuppressVanillaVehicleInteract();
            RvManager.RefreshPlayerInsideRvState(player);
            PurgeExteriorWorldInteracts();
            _att?.FurnitureMgr?.FlushPendingSpawnsImmediately();
            _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(true);
            BroadcastCabinPositionHeartbeat();
        }

        internal void ExitCabinToOutside(HumanCharacterController player)
        {
            if (player == null) return;
            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
            var meta = GetMeta();
            Vector2 outW = CabinBpToWorld2D(meta.DoorOutsideBp + new Vector3(-0.42f, 0f, 0f), 0);
            _reenterBlockUntil = Time.unscaledTime + 1.4f;
            ForceLeaveCabinInternal(player, outW);
            bool doorChanged = false;
            if (_rec != null && _rec.DoorOpen)
            {
                _rec.DoorOpen = false;
                doorChanged = true;
                RvStatePersistence.SaveCurrentWorld();
            }
            if (doorChanged)
                BroadcastCabinState(player);
            else
                BroadcastCabinPositionHeartbeat();
        }

        internal void ExitRoofDeckToOutside(HumanCharacterController player)
        {
            if (player == null) return;
            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
            var meta = GetMeta();
            Vector2 outW = CabinBpToWorld2D(meta.LadderAnchorBp + new Vector3(0f, 0.35f, 0f), 0);
            ForceLeaveCabinInternal(player, outW);
            BroadcastCabinPositionHeartbeat();
        }

        internal void ReturnToDriverSeat(HumanCharacterController player)
        {
            if (player == null || _vehicle == null) return;
            if (_vehicle.driverCharacterController != null && _vehicle.driverCharacterController != player)
            {
                RvManager.ShowToast(RvL10n.L(
                    "驾驶座当前已有其他玩家驾驶，请稍后再返回驾驶室！",
                    "駕駛座目前已有其他玩家駕駛，請稍後再返回駕駛室！",
                    "Another player is currently in the driver seat!"), true);
                return;
            }
            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();

            Vector2 savedBp = LocalBpPos;
            int savedZone = LocalZone;

            Vector2? preservedDest = null;
            bool wasCruise = CruiseUnmannedActive || (_att != null && _att.IsRemoteAutopilotActive);
            try
            {
                var ap = _vehicle.autopilot;
                if (wasCruise && ap != null)
                {
                    if (ap.destination != null && ap.destination.HasValue)
                        preservedDest = ap.destination.Value;
                    else if (RvDashboardHud.TryResolveAutopilotDestination(ap, _att, out Vector2 resolved, out _))
                        preservedDest = resolved;
                }
            }
            catch { }

            Vector2 nearW = (Vector2)_vehicle.transform.position;
            ForceLeaveCabinInternal(player, nearW);
            _att?.StopAllRemoteDriving(applyBrake: false);

            try { _vehicle.PlayerGetInVehicle(null); } catch { }
            bool isClient = false;
            try { isClient = ZedZone.Net.NetworkManager.isClient; } catch { }
            if (!isClient && !(player.isDriving && player.drivingVehicle == _vehicle))
            {
                try { player.GetInVehicle(_vehicle); } catch { }
            }

            if (player.isDriving && player.drivingVehicle == _vehicle)
            {
                if (_vehicle.driverCharacterController == null)
                {
                    _vehicle.driverCharacterController = player;
                    try { _vehicle.OnCharacterGetInVehicle(player); } catch { }
                }
                RvManager.SafeCloseVanillaDrivingPanel();

                if (wasCruise && preservedDest.HasValue)
                {
                    try
                    {
                        var ap = _vehicle.autopilot;
                        if (ap != null)
                        {
                            RvDashboardHud.RememberAutopilotDestination(_att, preservedDest.Value);
                            ap.SetDestination(preservedDest.Value);
                            ap.SetEnabled(true);
                            if (ap.CurrentState == VehicleAutopilot.State.Standby ||
                                ap.CurrentState == VehicleAutopilot.State.Off)
                            {
                                ap.StartPlan();
                            }
                        }
                    }
                    catch { }
                }
            }
            else if (!isClient)
            {
                IsLocalInsideCabin = true;
                IsLocalOnRoofDeck = false;
                LocalZone = savedZone;
                LocalBpPos = savedBp;
                _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 0.5f);
                ApplyCabinPhysicsEntry(player);
                SuppressVanillaVehicleInteract();
                RvManager.RefreshPlayerInsideRvState(player);
                PurgeExteriorWorldInteracts();
                _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(true);
                SyncAnchorPositionsAndRegistration(player);

                if (wasCruise && preservedDest.HasValue && _att != null)
                {
                    if (_att.ResumeCruiseAutopilotAfterDriverLeft(preservedDest.Value, out _))
                    {
                        CruiseUnmannedActive = true;
                        _vehicle.driverlessSpeedCeiling = 999f;
                    }
                }
                RvManager.ShowToast(RvL10n.L(
                    "暂时未能坐回驾驶座，已安全留回车厢内，可稍后再试一次！",
                    "暫時未能坐回駕駛座，已安全留回車廂內，可稍後再試一次！",
                    "Could not enter the driver seat yet — safely kept inside the 3D cabin!"), true);
            }
            BroadcastCabinPositionHeartbeat();
        }

        internal void ForceLeaveCabinInternal(HumanCharacterController player, Vector2? dropWorldPos = null)
        {
            if (!IsLocalInsideOrRoof) return;
            SafelyReleaseLiftingIfInRv(player, false);
            ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
            IsLocalInsideCabin = false;
            IsLocalOnRoofDeck = false;
            CruiseUnmannedActive = false;
            _globalReenterBlockUntil = Mathf.Max(_globalReenterBlockUntil, Time.unscaledTime + 1.4f);
            RestoreCabinPhysicsExit(player);

            if (player != null && dropWorldPos.HasValue)
            {
                Vector3 cur = player.transform.position;
                player.transform.position = new Vector3(dropWorldPos.Value.x, dropWorldPos.Value.y, cur.z);
                if (player.m_rigidbody != null) player.m_rigidbody.velocity = Vector2.zero;
            }
            RvManager.RefreshPlayerInsideRvState(player);
            _att?.FurnitureMgr?.SyncAllVisualsAndAnchors(false);
            RestoreVanillaVehicleInteractRange();
        }

        private void ApplyCabinPhysicsEntry(HumanCharacterController player)
        {
            if (player == null) return;
            if (player.physicalCollider != null)
            {
                if (!_hasSavedTriggerState)
                {
                    _savedPhysicalTriggerState = player.physicalCollider.isTrigger;
                    _hasSavedTriggerState = true;
                }
                player.physicalCollider.isTrigger = true;
                if (_vehicle != null)
                {
                    var vCols = _vehicle.GetComponentsInChildren<Collider2D>(true);
                    if (vCols != null)
                    {
                        for (int i = 0; i < vCols.Length; i++)
                        {
                            var vc = vCols[i];
                            if (vc != null)
                            {
                                try { Physics2D.IgnoreCollision(player.physicalCollider, vc, true); } catch { }
                                _ignoredVehicleColliders.Add(vc.Pointer);
                            }
                        }
                    }
                }
            }
            SnapPlayerToCurrentBp(player);
        }

        private void RestoreCabinPhysicsExit(HumanCharacterController player)
        {
            if (player == null) return;
            if (player.physicalCollider != null)
            {
                if (!player.isDriving)
                    player.physicalCollider.isTrigger = false;
                else if (_hasSavedTriggerState)
                    player.physicalCollider.isTrigger = _savedPhysicalTriggerState;
                _hasSavedTriggerState = false;

                if (_vehicle != null)
                {
                    if (_vehicle.vehicleCollider2D != null)
                    {
                        try { Physics2D.IgnoreCollision(player.physicalCollider, _vehicle.vehicleCollider2D, false); } catch { }
                    }
                    var vCols = _vehicle.GetComponentsInChildren<Collider2D>(true);
                    if (vCols != null)
                    {
                        for (int i = 0; i < vCols.Length; i++)
                        {
                            var vc = vCols[i];
                            if (vc != null && (_ignoredVehicleColliders.Contains(vc.Pointer) || !vc.isTrigger))
                            {
                                try { Physics2D.IgnoreCollision(player.physicalCollider, vc, false); } catch { }
                            }
                        }
                    }
                }
            }
            _ignoredVehicleColliders.Clear();
            _att?.SetExteriorHullIgnoreForPlayer(player, false);
        }

        internal bool ToggleSlideOut(out string feedback)
        {
            feedback = "";
            if (_att == null || _att.Kind != RvKind.HeavyExpandable)
            {
                feedback = RvL10n.L("轻型房车车厢已紧凑一体精装，无需液压拓展！", "輕型房車車廂已緊湊一體精裝，無需液壓拓展！", "Light Camper has a compact cabin — no slide-out needed!");
                return false;
            }
            if (_rec == null) return false;

            if (!_rec.SlideOutExpanded)
            {
                if (_vehicle != null && _vehicle.realVelocity.sqrMagnitude > 0.25f)
                {
                    feedback = RvL10n.L("请先将重型房车停稳再展开双侧液压拓展舱！", "請先將重型房車停穩再展開雙側液壓拓展艙！", "Stop the Heavy RV completely before extending hydraulic slide-outs!");
                    return false;
                }
                _rec.SlideOutExpanded = true;
                RvStatePersistence.SaveCurrentWorld();
                BroadcastCabinState(GameController.instance?.playerCharacter);
                feedback = RvL10n.L("重型房车双侧 3D 液压拓展舱与支腿正在平滑伸出！", "重型房車雙側 3D 液壓拓展艙與支腿正在平滑伸出！", "Heavy RV 3D hydraulic slide-outs & jacks extending smoothly!");
                return true;
            }
            else
            {
                if (Rv3DDecorateMode.IsActiveFor(this)) Rv3DDecorateMode.Close();
                bool poseInSlideOut = HasActiveFurnPose && _att?.FurnitureMgr != null &&
                    (_att.FurnitureMgr.FindEntry(ActiveFurnUid)?.Data.Zone == 1 ||
                     _att.FurnitureMgr.FindEntry(ActiveFurnUid)?.Data.Zone == 2);
                // 若玩家当前站在或坐卧在拓展舱内，先安全移到主舱中央过道防止被夹住
                if (IsLocalInsideCabin && (LocalZone == 1 || LocalZone == 2 || poseInSlideOut))
                {
                    Vector2 fallbackStand = (HasSavedStandPos && SavedStandZone == 0) ? SavedStandBpPos : LocalBpPos;
                    ExitActiveCabinFurnPose(GameController.instance?.playerCharacter, restoreStandPos: false, showToast: false);
                    var meta = GetMeta();
                    LocalZone = 0;
                    LocalBpPos = new Vector2(Mathf.Clamp(fallbackStand.x, meta.MainBounds.XMin + 0.35f, meta.MainBounds.XMax - 0.35f), fallbackStand.y);
                }
                _rec.SlideOutExpanded = false;
                RvStatePersistence.SaveCurrentWorld();
                BroadcastCabinState(GameController.instance?.playerCharacter);
                int stowedCnt = _att.FurnitureMgr != null ? _att.FurnitureMgr.CountSlideOutFurniture() : 0;
                feedback = stowedCnt > 0
                    ? RvL10n.L(
                        $"双侧 3D 液压拓展舱已平滑收回（拓展区 {stowedCnt} 件家具已原地液压折叠收纳，再次展开即原位升起）。",
                        $"雙側 3D 液壓拓展艙已平滑收回（拓展區 {stowedCnt} 件家具已原地液壓折疊收納，再次展開即原位升起）。",
                        $"3D slide-outs retracted ({stowedCnt} zone items hydro-folded flush — re-extending restores them).")
                    : RvL10n.L("双侧 3D 液压拓展舱已平滑收回，随时可以出发！", "雙側 3D 液壓拓展艙已平滑收回，隨時可以出發！", "3D hydraulic slide-outs retracted smoothly — ready to drive!");
                return true;
            }
        }

        internal void AutoRetractSlideOutForDriving()
        {
            if (_att == null || _att.Kind != RvKind.HeavyExpandable || _rec == null || !_rec.SlideOutExpanded) return;
            if (Rv3DDecorateMode.IsActiveFor(this)) Rv3DDecorateMode.Close();
            bool poseInSlideOut = HasActiveFurnPose && _att?.FurnitureMgr != null &&
                (_att.FurnitureMgr.FindEntry(ActiveFurnUid)?.Data.Zone == 1 ||
                 _att.FurnitureMgr.FindEntry(ActiveFurnUid)?.Data.Zone == 2);
            if (IsLocalInsideCabin && (LocalZone == 1 || LocalZone == 2 || poseInSlideOut))
            {
                Vector2 fallbackStand = (HasSavedStandPos && SavedStandZone == 0) ? SavedStandBpPos : LocalBpPos;
                ExitActiveCabinFurnPose(GameController.instance?.playerCharacter, restoreStandPos: false, showToast: false);
                var meta = GetMeta();
                LocalZone = 0;
                LocalBpPos = new Vector2(Mathf.Clamp(fallbackStand.x, meta.MainBounds.XMin + 0.35f, meta.MainBounds.XMax - 0.35f), fallbackStand.y);
            }
            _rec.SlideOutExpanded = false;
            _pendingMoveLockUntil = Time.unscaledTime + 1.15f;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastCabinState(GameController.instance?.playerCharacter);
            RvManager.ShowToast(RvL10n.L("正在自动收回双侧 3D 液压拓展舱准备发车...", "正在自動收回雙側 3D 液壓拓展艙準備發車...", "Auto-retracting 3D hydraulic slide-outs before departure..."), false);
        }

        // ---------------------------------------------------------------------
        // Tick Update & Inside Walk Clamping
        // ---------------------------------------------------------------------

        internal void TickUpdate(float dt, HumanCharacterController player, bool blockingUi)
        {
            if (_att == null || _vehicle == null) return;
            EnsureAnchorsCreated();

            // 1. 平滑动画（开关门 & 液压拓展舱）
            float targetDoor = (_rec != null && _rec.DoorOpen) ? 92f : 0f;
            _doorCurrentDeg = Mathf.MoveTowards(_doorCurrentDeg, targetDoor, 220f * dt);
            if (Mathf.Abs(_doorCurrentDeg - _lastAppliedDoorDeg) > 0.01f)
            {
                _lastAppliedDoorDeg = _doorCurrentDeg;
                _rig?.SetDoorOpenAngle(_doorCurrentDeg);
            }

            if (_att.Kind == RvKind.HeavyExpandable)
            {
                if (!_slideOutRigSyncedOnce && _rig != null)
                {
                    _slideOutRigSyncedOnce = true;
                    float initSmooth = Mathf.SmoothStep(0f, 1f, _slideOutProgress);
                    _rig.SetSlideOutProgress(initSmooth);
                    _prevSlideOutForFurn = _slideOutProgress;
                    _att.FurnitureMgr?.UpdateSlideOutFoldAnimation(initSmooth);
                    _att.FurnitureMgr?.RestoreAllRenderersAfterDualPass();
                    _vehicle.MarkVehicleVisualDirty(2);
                }

                float targetSlide = (_rec != null && _rec.SlideOutExpanded) ? 1f : 0f;
                if (Mathf.Abs(_slideOutProgress - targetSlide) > 0.001f)
                {
                    bool wasVisStowed = _prevSlideOutForFurn < 0.82f;
                    bool wasPhysOpen = _prevSlideOutForFurn > 0.88f;

                    _slideOutProgress = Mathf.MoveTowards(_slideOutProgress, targetSlide, dt / 1.15f);
                    bool reachedTarget = false;
                    if (Mathf.Abs(_slideOutProgress - targetSlide) <= 0.001f)
                    {
                        _slideOutProgress = targetSlide;
                        reachedTarget = true;
                    }

                    float smooth = Mathf.SmoothStep(0f, 1f, _slideOutProgress);
                    _rig?.SetSlideOutProgress(smooth);
                    _att.FurnitureMgr?.UpdateSlideOutFoldAnimation(smooth);
                    _vehicle.MarkVehicleVisualDirty(2);

                    bool nowVisStowed = _slideOutProgress < 0.82f;
                    bool nowPhysOpen = _slideOutProgress > 0.88f;
                    if (wasVisStowed != nowVisStowed || wasPhysOpen != nowPhysOpen || reachedTarget)
                    {
                        _att.FurnitureMgr?.RestoreAllRenderersAfterDualPass();
                        _att.FurnitureMgr?.SyncAllVisualsAndAnchors(IsLocalInsideOrRoof);
                    }
                    _prevSlideOutForFurn = _slideOutProgress;
                }

                // 仅当有真实驱动输入/自动寻路时才自动收拢拓展舱；闲置挂起态禁止弹回
                if (_rec != null && _rec.SlideOutExpanded)
                {
                    var apSt = _vehicle.autopilot != null ? _vehicle.autopilot.CurrentState : VehicleAutopilot.State.Off;
                    bool apMoving = apSt == VehicleAutopilot.State.Driving ||
                                    apSt == VehicleAutopilot.State.Planning ||
                                    apSt == VehicleAutopilot.State.Recovering;
                    bool manualMoving = _att.IsManualRcDrivingActive &&
                                        (Mathf.Abs(_att.RcThrottle) > 0.05f || Mathf.Abs(_att.RcSteer) > 0.05f);
                    bool wantsDrive = (_vehicle.driverCharacterController != null && Mathf.Abs(_vehicle.accelerationFloat) > 0.1f) ||
                                      _att.IsRemoteAutopilotActive || manualMoving || apMoving;
                    if (wantsDrive) AutoRetractSlideOutForDriving();
                }
                if (_slideOutProgress > 0.08f && Time.unscaledTime < _pendingMoveLockUntil && _vehicle.m_rigidbody != null)
                {
                    _vehicle.m_rigidbody.velocity *= 0.85f;
                }
            }

            // 2. 更新各锚点 2D 坐标和激活状态
            SyncAnchorPositionsAndRegistration(player);

            // 2.5 若车门已打开且车已基本停稳，玩家从车外直接推方向键走向门洞时自动步入 3D 车厢
            // 严禁在已在任意房车内/车顶时跨车互传，也严禁在举起物体/尸体时被开着门吸进车厢导致卡死
            if (!IsLocalInsideOrRoof && !RvManager.IsLocalPlayerInsideAnyRv && !RvManager.IsLocalPlayerOnAnyRvRoof &&
                !RvRoofTurretSystem.IsLocalInTurret &&
                player != null && !player.isDriving && !blockingUi &&
                !IsPlayerLiftingSomething(player) &&
                _rec != null && _rec.DoorOpen &&
                Time.unscaledTime >= _reenterBlockUntil && Time.unscaledTime >= _globalReenterBlockUntil &&
                _vehicle.realVelocity.sqrMagnitude < 1.5f)
            {
                Vector2 moveIn = Vector2.zero;
                try
                {
                    var ci = CharacterInput.instance;
                    if (ci != null) moveIn = ci.movementInput;
                }
                catch { }
                if (moveIn.sqrMagnitude > 0.02f)
                {
                    var meta = GetMeta();
                    Vector2 doorOutW = CabinBpToWorld2D(meta.DoorOutsideBp);
                    Vector2 doorInW = CabinBpToWorld2D(meta.DoorInsideBp);
                    Vector2 pPos = player.transform.position;
                    float dOut = Vector2.Distance(pPos, doorOutW);
                    float dIn = Vector2.Distance(pPos, doorInW);
                    Vector2 toDoorIn = doorInW - pPos;
                    bool nearClose = dOut <= 1.25f;
                    bool walkingTowardDoor = (dOut <= 1.95f || dIn <= 2.15f) &&
                                             toDoorIn.sqrMagnitude > 0.001f &&
                                             Vector2.Dot(moveIn.normalized, toDoorIn.normalized) > 0.05f;
                    if ((nearClose || walkingTowardDoor) && IsClosestOpenRvDoorForAutoEnter(player, doorOutW))
                    {
                        if (RvSecuritySystem.CanLocalPlayerAccess(_att, out string deny))
                        {
                            EnterCabinFromOutside(player);
                            return;
                        }
                        _reenterBlockUntil = Time.unscaledTime + 1.4f;
                        RvManager.ShowToast(deny, true);
                    }
                }
            }

            // 3. 若在驾驶座处于自动驾驶时按 G：开启巡航离座进 3D 车厢
            // (由 RvManager 主热键路由调用 TryHandleDeployOrCruiseKey)

            // 4. 巡航离座状态维护
            if (CruiseUnmannedActive)
            {
                if (!IsLocalInsideCabin || _vehicle.vehicleBodyWorkHP <= 0f)
                {
                    CruiseUnmannedActive = false;
                }
                else
                {
                    _vehicle.driverlessSpeedCeiling = 999f;
                    var ap = _vehicle.autopilot;
                    if (ap == null || ap.CurrentState == VehicleAutopilot.State.Off || ap.CurrentState == VehicleAutopilot.State.Arrived || ap.CurrentState == VehicleAutopilot.State.Failed)
                    {
                        CruiseUnmannedActive = false;
                        RvManager.ShowToast(RvL10n.L(
                            "【房车巡航】自动驾驶已抵达或结束，随时可回驾驶座接管或安心待在车内！",
                            "【房車巡航】自動駕駛已抵達或結束，隨時可回駕駛座接管或安心待在車內！",
                            "[RV Cruise] Autopilot finished or paused — feel free to stay inside or retake the wheel."), true);
                    }
                }
            }

            // 5. 本地玩家在车厢或露台内的行走与碰撞钳制
            if (IsLocalInsideOrRoof && player != null)
            {
                SafelyReleaseLiftingIfInRv(player, true);
                bool deadOrDowned = false;
                try
                {
                    deadOrDowned = player.deadFlag || player.netDeadFlag || player.netDownedFlag || player.IsNetImpactDowned;
                }
                catch { }
                if (player.drivingVehicle != null || deadOrDowned)
                {
                    ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
                    if (player.drivingVehicle != null)
                    {
                        ForceLeaveCabinInternal(player, null);
                        return;
                    }
                }

                // 车厢坐卧期间严禁原版椅座传送锚点在移动后触发瞬移
                try
                {
                    if (player.hasSitReturnPosition) player.hasSitReturnPosition = false;
                    if (player.hasSitAnchor) player.hasSitAnchor = false;
                }
                catch { }

                if (!string.IsNullOrEmpty(PendingFormalSleepFurnUid) &&
                    ActiveFurnPose != CabinFurnPoseMode.FormalSleep &&
                    Time.unscaledTime - PendingFormalSleepAt > 1.5f)
                {
                    PendingFormalSleepFurnUid = "";
                    PendingFormalSleepUpper = false;
                }

                if (HasActiveFurnPose)
                {
                    if (ActiveFurnPose == CabinFurnPoseMode.Sit)
                    {
                        if (!blockingUi && Time.unscaledTime - PoseEnteredAt > 0.15f && Input.GetKeyDown(KeyCode.Space))
                        {
                            ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: false);
                        }
                        else if (Time.unscaledTime - PoseEnteredAt > 0.35f)
                        {
                            bool stillSitClip = false;
                            try { stillSitClip = player.IsPlayingAnimationClip("Human_SitOnChair"); } catch { }
                            if (!stillSitClip)
                            {
                                ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: false);
                            }
                        }
                    }
                    else if (ActiveFurnPose == CabinFurnPoseMode.LoungeLie)
                    {
                        if (!blockingUi && Time.unscaledTime - PoseEnteredAt > 0.20f && Input.GetKeyDown(KeyCode.Space))
                        {
                            ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: true);
                        }
                    }
                    else if (ActiveFurnPose == CabinFurnPoseMode.FormalSleep)
                    {
                        if (Time.unscaledTime - PoseEnteredAt > 0.80f)
                        {
                            bool sleepingNow = false;
                            try { sleepingNow = player.isSleeping; } catch { }
                            if (!sleepingNow)
                            {
                                ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: false);
                            }
                        }
                    }
                }

                if (!blockingUi)
                    HandleInsideMovementInput(dt, player);

                if (Time.unscaledTime >= _nextNetSendAt)
                {
                    _nextNetSendAt = Time.unscaledTime + 0.10f;
                    BroadcastCabinPositionHeartbeat();
                }
            }

            // 6. 同步 3D 家具内部状态（空调、探照灯、净水集水、暖灯开关、交互坐标）
            _att.FurnitureMgr?.Tick(dt, player, IsLocalInsideOrRoof);

            // 7. 雇佣兵随车入舱与防行驶甩飞保护
            TickBoardedTeammates(player);
        }

        private void HandleInsideMovementInput(float dt, HumanCharacterController player)
        {
            if (ActiveFurnPose == CabinFurnPoseMode.FormalSleep)
                return;

            Vector2 moveIn = Vector2.zero;
            try
            {
                var ci = CharacterInput.instance;
                if (ci != null) moveIn = ci.movementInput;
            }
            catch { }

            if (moveIn.sqrMagnitude < 0.01f)
                return;

            // 如果正在沙发坐姿或床铺躺卧小憩，推动方向键立即安全起身回到过道（短暂防误触防抖）
            if (HasActiveFurnPose)
            {
                float debounce = ActiveFurnPose == CabinFurnPoseMode.Sit ? 0.40f : 0.35f;
                if (Time.unscaledTime - PoseEnteredAt < debounce)
                    return;

                bool showLieToast = ActiveFurnPose == CabinFurnPoseMode.LoungeLie;
                ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: showLieToast);
                return;
            }

            // 将世界 WASD 输入向量映射成车辆 Blueprint (bpX, bpY) 移动方向！
            // 因为 OrientTf 正前方对应的车辆朝向可以由 CabinBpToWorld2D 的两个单位基底矢量直接准确求得：
            float floorZ = GetActiveFloorZ();
            Vector2 wOrigin = CabinBpToWorld2D(new Vector3(0f, 0f, floorZ), 0);
            Vector2 wPlusX = (CabinBpToWorld2D(new Vector3(1f, 0f, floorZ), 0) - wOrigin);
            Vector2 wPlusY = (CabinBpToWorld2D(new Vector3(0f, 1f, floorZ), 0) - wOrigin);

            float lenX = Mathf.Max(0.01f, wPlusX.magnitude);
            float lenY = Mathf.Max(0.01f, wPlusY.magnitude);
            Vector2 uX = wPlusX / lenX;
            Vector2 uY = wPlusY / lenY;

            // 将世界移动矢量投影到 (uX, uY) 局部基上（使用逆矩阵，处理非正交48°斜投影依然精准跟手！）
            float det = uX.x * uY.y - uX.y * uY.x;
            Vector2 localDir;
            if (Mathf.Abs(det) > 0.05f)
            {
                localDir = new Vector2(
                    (moveIn.x * uY.y - moveIn.y * uY.x) / det,
                    (-moveIn.x * uX.y + moveIn.y * uX.x) / det);
            }
            else
            {
                localDir = new Vector2(Vector2.Dot(moveIn, uX), Vector2.Dot(moveIn, uY));
            }
            if (localDir.sqrMagnitude > 1f) localDir.Normalize();

            float walkSpeedBp = (_att.Kind == RvKind.HeavyExpandable ? 2.1f : 2.3f);
            Vector2 delta = localDir * (walkSpeedBp * dt);

            Vector2 next = LocalBpPos + delta;
            ClampPointInsideWalkableSpace(LocalBpPos, ref next, out int newZone);
            LocalBpPos = next;
            LocalZone = newZone;
        }

        internal float GetRoofFloorZAtBpY(float bpY)
        {
            if (_att != null && _att.Kind == RvKind.HeavyExpandable && bpY < 1.84f)
                return 1.99f;
            return GetMeta().RoofDeckBounds.FloorZ;
        }

        internal float GetActiveFloorZ()
        {
            var meta = GetMeta();
            if (IsLocalOnRoofDeck) return GetRoofFloorZAtBpY(LocalBpPos.y);
            if (LocalZone == 1 && meta.SlideOutLeftBounds != null) return meta.SlideOutLeftBounds.FloorZ;
            if (LocalZone == 2 && meta.SlideOutRightBounds != null) return meta.SlideOutRightBounds.FloorZ;
            return meta.MainBounds.FloorZ;
        }

        private bool IsPointWalkableInCabin(float x, float y, out int resolvedZone)
        {
            var meta = GetMeta();
            if (IsLocalOnRoofDeck)
            {
                resolvedZone = 3;
                return meta.RoofDeckBounds.ContainsPoint(x, y, 0.16f);
            }
            if (meta.MainBounds.ContainsPoint(x, y, 0.16f))
            {
                resolvedZone = 0;
                return true;
            }
            if (meta.HasSlideOut && IsSlideOutPhysicallyOpen)
            {
                var l = meta.SlideOutLeftBounds;
                if (l != null &&
                    x >= l.XMin - 0.25f && x <= l.XMax - 0.14f &&
                    y >= l.YMin + 0.12f && y <= l.YMax - 0.12f)
                {
                    resolvedZone = 1;
                    return true;
                }
                var r = meta.SlideOutRightBounds;
                if (r != null &&
                    x >= r.XMin + 0.14f && x <= r.XMax + 0.25f &&
                    y >= r.YMin + 0.12f && y <= r.YMax - 0.12f)
                {
                    resolvedZone = 2;
                    return true;
                }
            }
            resolvedZone = 0;
            return false;
        }

        private bool CollidesWithRoofTurret(float x, float y, float playerRadius)
        {
            if (!IsLocalOnRoofDeck || _rec == null || !_rec.HasRoofTurret || _rig == null || _att == null)
                return false;
            float minDist = RvRoofTurretSystem.GetRoofTurretCollisionRadiusBp(_att.Kind) + playerRadius;
            float dx = x - _rig.TurretMountBp.x;
            float dy = y - _rig.TurretMountBp.y;
            return (dx * dx + dy * dy) < (minDist * minDist);
        }

        private bool IsWalkableAndUnblocked(float x, float y, float playerRadius, out int resolvedZone)
        {
            if (!IsPointWalkableInCabin(x, y, out resolvedZone)) return false;
            if (_att?.FurnitureMgr != null && _att.FurnitureMgr.CollidesWithAnySolidFurniture(x, y, playerRadius, IsLocalOnRoofDeck ? 3 : -1))
                return false;
            if (CollidesWithRoofTurret(x, y, playerRadius))
                return false;
            return true;
        }

        private void ClampPointInsideWalkableSpace(Vector2 prev, ref Vector2 next, out int outZone)
        {
            var meta = GetMeta();
            float playerRadius = 0.16f;

            // 先对车顶炮塔圆做径向推离（贴圆环顺滑绕行，不生硬卡死）
            if (IsLocalOnRoofDeck && _rec != null && _rec.HasRoofTurret && _rig != null && _att != null)
            {
                Vector2 center = new Vector2(_rig.TurretMountBp.x, _rig.TurretMountBp.y);
                float minDist = RvRoofTurretSystem.GetRoofTurretCollisionRadiusBp(_att.Kind) + playerRadius;
                Vector2 dv = next - center;
                float d2 = dv.sqrMagnitude;
                if (d2 < minDist * minDist)
                {
                    Vector2 pushDir = d2 > 1e-5f ? (dv / Mathf.Sqrt(d2)) : (prev - center).normalized;
                    if (pushDir.sqrMagnitude < 1e-5f) pushDir = Vector2.up;
                    Vector2 pushed = center + pushDir * (minDist + 0.004f);
                    if (IsWalkableAndUnblocked(pushed.x, pushed.y, playerRadius, out outZone))
                    {
                        next = pushed;
                        return;
                    }
                }
            }

            // 先检查主舱 + 拓展舱整体外轮廓滑墙（拆成 X、Y 分轴回退，实现贴墙/贴炮塔丝滑行走）
            bool okBoth = IsWalkableAndUnblocked(next.x, next.y, playerRadius, out outZone);
            if (okBoth) return;

            // 试仅 X 移动
            Vector2 tryX = new Vector2(next.x, prev.y);
            bool okX = IsWalkableAndUnblocked(tryX.x, tryX.y, playerRadius, out int zX);

            // 试仅 Y 移动
            Vector2 tryY = new Vector2(prev.x, next.y);
            bool okY = IsWalkableAndUnblocked(tryY.x, tryY.y, playerRadius, out int zY);

            if (okX && !okY)
            {
                next = tryX;
                outZone = zX;
                return;
            }
            if (okY && !okX)
            {
                next = tryY;
                outZone = zY;
                return;
            }
            if (okX && okY)
            {
                next = Mathf.Abs(next.x - prev.x) >= Mathf.Abs(next.y - prev.y) ? tryX : tryY;
                outZone = Mathf.Abs(next.x - prev.x) >= Mathf.Abs(next.y - prev.y) ? zX : zY;
                return;
            }

            // 都不合法则保底夹紧到主舱内
            next = prev;
            if (!IsPointWalkableInCabin(next.x, next.y, out outZone))
            {
                if (IsLocalOnRoofDeck)
                {
                    next.x = Mathf.Clamp(next.x, meta.RoofDeckBounds.XMin + 0.18f, meta.RoofDeckBounds.XMax - 0.18f);
                    next.y = Mathf.Clamp(next.y, meta.RoofDeckBounds.YMin + 0.18f, meta.RoofDeckBounds.YMax - 0.18f);
                    outZone = 3;
                }
                else
                {
                    next.x = Mathf.Clamp(next.x, meta.MainBounds.XMin + 0.18f, meta.MainBounds.XMax - 0.18f);
                    next.y = Mathf.Clamp(next.y, meta.MainBounds.YMin + 0.18f, meta.MainBounds.YMax - 0.18f);
                    outZone = 0;
                }
            }
        }

        private void ComputeCabinPassageAnchorBp(RvCabinMeta meta, out Vector3 visualBp, out Vector3 footBp)
        {
            float wallY = meta.MainBounds.YMin;
            float xMin = meta.MainBounds.XMin;
            float xMax = meta.MainBounds.XMax;
            bool nearFrontWall = IsLocalInsideCabin && LocalBpPos.y <= wallY + 0.34f;
            float pad = nearFrontWall
                ? 0.26f
                : ((_att != null && _att.Kind == RvKind.HeavyExpandable) ? 0.50f : 0.42f);
            float px = IsLocalInsideCabin
                ? Mathf.Clamp(LocalBpPos.x, xMin + pad, xMax - pad)
                : meta.CabPassageBp.x;
            footBp = new Vector3(px, wallY + 0.14f, meta.MainBounds.FloorZ);
            visualBp = new Vector3(px, wallY + 0.08f, meta.MainBounds.FloorZ + 0.42f);
        }

        private void SyncPassageDynamicClaimHalf(RvCabinMeta meta, Vector3 visualBp)
        {
            if (_passageLiveIod == null || _anchorCabinPassageGo == null || !_anchorCabinPassageGo.activeSelf || _vehicle == null)
                return;
            float vehAngle = _vehicle.transform.eulerAngles.z;
            if (_lastPassageClaimVehAngle >= -9000f && Mathf.Abs(Mathf.DeltaAngle(_lastPassageClaimVehAngle, vehAngle)) <= 1.5f)
                return;

            Vector2 anchorWp = _anchorCabinPassageGo.transform.position;
            float halfSpan = (meta.MainBounds.XMax - meta.MainBounds.XMin) * 0.34f;
            float wallY = meta.MainBounds.YMin + 0.08f;
            float zLow = meta.MainBounds.FloorZ;
            float zHigh = zLow + 0.82f;
            Vector2[] corners = new[]
            {
                CabinBpToWorld2D(new Vector3(-halfSpan, wallY, zLow), 0),
                CabinBpToWorld2D(new Vector3(+halfSpan, wallY, zLow), 0),
                CabinBpToWorld2D(new Vector3(-halfSpan, wallY, zHigh), 0),
                CabinBpToWorld2D(new Vector3(+halfSpan, wallY, zHigh), 0),
            };
            float maxDx = 0f, maxDy = 0f;
            for (int i = 0; i < corners.Length; i++)
            {
                float dx = Mathf.Abs(corners[i].x - anchorWp.x);
                float dy = Mathf.Abs(corners[i].y - anchorWp.y);
                if (dx > maxDx) maxDx = dx;
                if (dy > maxDy) maxDy = dy;
            }
            float claimX = Mathf.Clamp(maxDx + 0.08f, 0.48f, 0.92f);
            float claimY = Mathf.Clamp(maxDy + 0.08f, 0.46f, 0.88f);
            _passageLiveIod.cursorClaimHalfExtent = new Vector2(claimX, claimY);
            _passageLiveIod.mouseInteractRange = Mathf.Max(1.65f, Mathf.Sqrt(claimX * claimX + claimY * claimY) + 0.35f);
            _lastPassageClaimVehAngle = vehAngle;
        }

        private void SyncLiveAnchorTransformsOnly(RvCabinMeta meta)
        {
            if (_vehicle == null || _rig?.OrientTf == null || meta == null) return;
            bool vehActive = _vehicle.isInScreen && !_vehicle.layerHiddenFlag && _vehicle.vehicleBodyWorkHP > 0f;
            if (!vehActive) return;

            if (_anchorCabinDoorInGo != null && _anchorCabinDoorInGo.activeSelf)
            {
                Vector2 wp = CabinBpToWorld2D(meta.DoorInsideBp, 0);
                _anchorCabinDoorInGo.transform.position = new Vector3(wp.x, wp.y, 0f);
            }
            if (_anchorCabinPassageGo != null && _anchorCabinPassageGo.activeSelf)
            {
                ComputeCabinPassageAnchorBp(meta, out Vector3 passVisBp, out Vector3 passFootBp);
                Vector2 pWp = CabinBpToWorld2D(passVisBp, 0);
                _anchorCabinPassageGo.transform.position = new Vector3(pWp.x, pWp.y, 0f);
                if (_anchorCabinPassageFootGo != null && _anchorCabinPassageFootGo.activeSelf)
                {
                    Vector2 pfWp = CabinBpToWorld2D(passFootBp, 0);
                    _anchorCabinPassageFootGo.transform.position = new Vector3(pfWp.x, pfWp.y, 0f);
                }
                SyncPassageDynamicClaimHalf(meta, passVisBp);
            }
            if (_anchorCabinTerminalGo != null && _anchorCabinTerminalGo.activeSelf)
            {
                Vector2 twp = CabinBpToWorld2D(meta.TerminalBp, 0);
                _anchorCabinTerminalGo.transform.position = new Vector3(twp.x, twp.y, 0f);
                if (_anchorCabinTerminalFootGo != null && _anchorCabinTerminalFootGo.activeSelf)
                {
                    Vector2 tfWp = CabinBpToWorld2D(new Vector3(meta.TerminalBp.x, meta.TerminalBp.y, meta.MainBounds.FloorZ), 0);
                    _anchorCabinTerminalFootGo.transform.position = new Vector3(tfWp.x, tfWp.y, 0f);
                }
            }
            if (_anchorRoofDownGo != null && _anchorRoofDownGo.activeSelf)
            {
                Vector2 rwp = CabinBpToWorld2D(meta.LadderRoofEntryBp, 0);
                _anchorRoofDownGo.transform.position = new Vector3(rwp.x, rwp.y, 0f);
            }
            if (_anchorRoofTurretGo != null && _anchorRoofTurretGo.activeSelf)
            {
                Vector3 turBp = _rig != null ? _rig.TurretMountBp : new Vector3(0f, meta.RoofDeckBounds.YMax - 0.6f, meta.RoofDeckBounds.FloorZ);
                Vector2 tuwp = CabinBpToWorld2D(turBp, 3);
                _anchorRoofTurretGo.transform.position = new Vector3(tuwp.x, tuwp.y, 0f);
            }
        }

        private void SyncAnchorPositionsAndRegistration(HumanCharacterController player)
        {
            if (_vehicle == null || _rig?.OrientTf == null) return;
            var meta = GetMeta();
            bool vehActive = _vehicle.isInScreen && !_vehicle.layerHiddenFlag && _vehicle.vehicleBodyWorkHP > 0f;

            void PlaceAnchor(GameObject go, bool show, Vector3 bp, int zone, int kind, int prio)
            {
                if (go == null) return;
                if (!vehActive || !show)
                {
                    if (go.activeSelf)
                    {
                        UnregisterAnchorInteract(go);
                        go.SetActive(false);
                    }
                    return;
                }
                Vector2 wp = CabinBpToWorld2D(bp, zone);
                go.transform.position = new Vector3(wp.x, wp.y, 0f);
                if (!go.activeSelf) go.SetActive(true);
                RegisterAnchorInteract(go, kind, prio);
            }

            bool playerOutOfRv = player != null && !IsLocalInsideOrRoof && player.drivingVehicle == null;
            bool nearLadderOut = meta.RoofDeckBounds != null && playerOutOfRv && Vector2.Distance(player.transform.position, CabinBpToWorld2D(meta.LadderAnchorBp)) < 3.4f;

            // 车外不再弹“进入 3D 车厢”按钮；车外通过 [Z] 打开车门后直接朝门洞走即可步入车厢
            PlaceAnchor(_anchorDoorOutGo, false, meta.DoorOutsideBp + new Vector3(0.15f, 0f, 0.25f), 0, 1, 88);
            PlaceAnchor(_anchorLadderOutGo, nearLadderOut, meta.LadderAnchorBp, 0, 2, 86);
            PlaceAnchor(_anchorCabinDoorInGo, IsLocalInsideCabin, meta.DoorInsideBp, 0, 3, 85);

            ComputeCabinPassageAnchorBp(meta, out Vector3 passVisBp, out Vector3 passFootBp);
            bool showPassageFoot = vehActive && IsLocalInsideCabin;
            if (_anchorCabinPassageFootGo != null)
            {
                if (_anchorCabinPassageFootGo.activeSelf != showPassageFoot)
                    _anchorCabinPassageFootGo.SetActive(showPassageFoot);
                if (showPassageFoot)
                {
                    Vector2 pfWp = CabinBpToWorld2D(passFootBp, 0);
                    _anchorCabinPassageFootGo.transform.position = new Vector3(pfWp.x, pfWp.y, 0f);
                }
            }
            PlaceAnchor(_anchorCabinPassageGo, IsLocalInsideCabin, passVisBp, 0, 4, 89);
            if (showPassageFoot)
                SyncPassageDynamicClaimHalf(meta, passVisBp);

            PlaceAnchor(_anchorCabinTerminalGo, IsLocalInsideCabin, meta.TerminalBp, 0, 5, 84);
            if (_anchorCabinTerminalFootGo != null)
            {
                bool showFoot = vehActive && IsLocalInsideCabin;
                if (_anchorCabinTerminalFootGo.activeSelf != showFoot)
                    _anchorCabinTerminalFootGo.SetActive(showFoot);
                if (showFoot)
                {
                    Vector2 tfWp = CabinBpToWorld2D(new Vector3(meta.TerminalBp.x, meta.TerminalBp.y, meta.MainBounds.FloorZ), 0);
                    _anchorCabinTerminalFootGo.transform.position = new Vector3(tfWp.x, tfWp.y, 0f);
                }
            }
            PlaceAnchor(_anchorRoofDownGo, IsLocalOnRoofDeck, meta.LadderRoofEntryBp, 0, 6, 86);
            bool showRoofTurretAnchor = IsLocalOnRoofDeck && _rec != null && _rec.HasRoofTurret && !RvRoofTurretSystem.IsLocalInTurret;
            Vector3 turBp = _rig != null ? _rig.TurretMountBp : new Vector3(0f, meta.RoofDeckBounds.YMax - 0.6f, meta.RoofDeckBounds.FloorZ);
            PlaceAnchor(_anchorRoofTurretGo, showRoofTurretAnchor, turBp, 3, 7, 89);
        }

        // ---------------------------------------------------------------------
        // LateUpdate: 2D World Snap + Dual-Layer Cutaway Sandwich Rendering
        // ---------------------------------------------------------------------

        internal void TickLateUpdate(HumanCharacterController player)
        {
            if (_att == null || _vehicle == null || _rig == null) return;

            // 1. 强制将本地与远端舱内成员精准锁定到车厢地板投影世界坐标上（0抖动、0掉车）
            if (IsLocalInsideOrRoof && player != null)
            {
                SnapPlayerToCurrentBp(player);
            }
            SyncRemoteOccupantPositions();
            SyncBoardedTeammatePositions(player);

            // 1.5 紧随车厢投影与角色吸附之后同步车内/车顶交互锚点，消除巡航行车中的 1 帧位置漂移
            if (IsLocalInsideOrRoof)
            {
                SyncLiveAnchorTransformsOnly(GetMeta());
            }

            // 2. 更新所有车内 3D 家具的实时 2D 交互锚点 & 随车移动的灯源 (壁灯/探照灯)
            _att.FurnitureMgr?.TickLateUpdateWorldSync(this);

            // 3. 处理双层 3D Quad 夹心渲染与车厢暖光吸顶灯
            bool needCutaway = IsLocalInsideOrRoof || Rv3DDecorateMode.IsActiveFor(this) || RvRoofTurretSystem.IsLocalInTurretOf(_att);
            if (!needCutaway)
            {
                if (_cutawayActiveLastFrame) RestoreOutsideSinglePassRender();
                else SyncCabinLight2D(player);
                return;
            }

            SyncCabinLight2D(player);
            RenderDualLayerSandwich(player);
        }

        private void SnapPlayerToCurrentBp(HumanCharacterController player)
        {
            if (player == null || _vehicle == null) return;
            if (HasActiveFurnPose && _att?.FurnitureMgr != null &&
                _att.FurnitureMgr.ApplyActivePoseTransform(this, player))
            {
                return;
            }
            float zBp = GetActiveFloorZ();
            int animZone = (LocalZone == 1 || LocalZone == 2) ? 0 : LocalZone;
            // 若玩家在拓展舱内，家具与局部坐标系中我们存的是展开后实际 BP，对应主坐标轴，所以传 zone=0
            Vector2 wp = CabinBpToWorld2D(new Vector3(LocalBpPos.x, LocalBpPos.y, zBp), animZone);
            Vector3 oldPos = player.transform.position;
            player.transform.position = new Vector3(wp.x, wp.y, oldPos.z);
            if (player.m_rigidbody != null)
            {
                player.m_rigidbody.velocity = _vehicle.realVelocity;
            }
        }

        internal bool TryFindSafeStandBpNearFurniture(
            float furnBpX,
            float furnBpY,
            int furnZone,
            int yawStep,
            Vector2? preferredBp,
            out Vector2 safeBp,
            out int safeZone)
        {
            const float r = 0.16f;
            if (preferredBp.HasValue)
            {
                Vector2 pref = preferredBp.Value;
                float dist = Vector2.Distance(pref, new Vector2(furnBpX, furnBpY));
                if (dist >= 0.42f && dist <= 2.4f && IsWalkableAndUnblocked(pref.x, pref.y, r, out int pz))
                {
                    safeBp = pref;
                    safeZone = pz;
                    return true;
                }
            }

            Vector2 center = new Vector2(furnBpX, furnBpY);
            Vector2 front = Rv3DFurnitureManager.RotateFurnLocalBp(new Vector2(0f, 1f), yawStep);
            Vector2 right = Rv3DFurnitureManager.RotateFurnLocalBp(new Vector2(1f, 0f), yawStep);
            Vector2[] dirs = new[]
            {
                front,
                (front * 0.8f + right * 0.6f).normalized,
                (front * 0.8f - right * 0.6f).normalized,
                right,
                -right,
                -front,
                (-front * 0.8f + right * 0.6f).normalized,
                (-front * 0.8f - right * 0.6f).normalized,
            };
            float[] dists = new[] { 0.56f, 0.72f, 0.88f, 1.06f, 1.24f };
            for (int di = 0; di < dists.Length; di++)
            {
                for (int k = 0; k < dirs.Length; k++)
                {
                    Vector2 cand = center + dirs[k] * dists[di];
                    if (IsWalkableAndUnblocked(cand.x, cand.y, r, out int cz))
                    {
                        safeBp = cand;
                        safeZone = cz;
                        return true;
                    }
                }
            }

            var meta = GetMeta();
            float[] axisYs = new[] { furnBpY, 0f, meta.DoorInsideBp.y, meta.CabPassageBp.y + 0.25f };
            for (int i = 0; i < axisYs.Length; i++)
            {
                float ay = Mathf.Clamp(axisYs[i], meta.MainBounds.YMin + 0.22f, meta.MainBounds.YMax - 0.22f);
                if (IsWalkableAndUnblocked(0f, ay, r, out int az))
                {
                    safeBp = new Vector2(0f, ay);
                    safeZone = az;
                    return true;
                }
            }

            safeBp = IsLocalOnRoofDeck ? meta.LadderRoofEntryBp : meta.DoorInsideBp;
            safeZone = IsLocalOnRoofDeck ? 3 : 0;
            return IsWalkableAndUnblocked(safeBp.x, safeBp.y, r, out _);
        }

        internal void ExitActiveCabinFurnPose(HumanCharacterController player, bool restoreStandPos, bool showToast)
        {
            var prevPose = ActiveFurnPose;
            string prevUid = ActiveFurnUid;
            Vector2 savedBp = SavedStandBpPos;
            bool hasSaved = HasSavedStandPos;

            ActiveFurnPose = CabinFurnPoseMode.None;
            ActiveFurnUid = "";
            ActiveFurnUpper = false;
            HasSavedStandPos = false;
            PendingFormalSleepFurnUid = "";
            PendingFormalSleepUpper = false;

            if (player != null)
            {
                try
                {
                    if (player.animator != null)
                        player.animator.SetBool("IsSleeping", false);
                }
                catch { }
                try { player.ResumeRuntimeAnimation(); } catch { }
                try
                {
                    if (player.m_rigidbody != null)
                    {
                        player.m_rigidbody.simulated = true;
                        player.m_rigidbody.velocity = _vehicle != null ? _vehicle.realVelocity : Vector2.zero;
                    }
                }
                catch { }
                try
                {
                    player.transform.eulerAngles = Vector3.zero;
                    if (player.spriteParent != null) player.spriteParent.localRotation = Quaternion.identity;
                    player.hasSitReturnPosition = false;
                    player.hasSitAnchor = false;
                    if (prevPose == CabinFurnPoseMode.Sit || prevPose == CabinFurnPoseMode.LoungeLie)
                    {
                        player.holsterWeapon = false;
                        player.PullOutWeapon();
                    }
                }
                catch { }
            }

            if (restoreStandPos && prevPose != CabinFurnPoseMode.None)
            {
                var entry = !string.IsNullOrEmpty(prevUid) ? _att?.FurnitureMgr?.FindEntry(prevUid) : null;
                if (entry != null && TryFindSafeStandBpNearFurniture(
                    entry.Data.BpX, entry.Data.BpY, entry.Data.Zone, entry.Data.YawStep,
                    hasSaved ? (Vector2?)savedBp : null, out Vector2 safeBp, out int safeZone))
                {
                    LocalBpPos = safeBp;
                    LocalZone = safeZone;
                }
                else if (hasSaved)
                {
                    Vector2 clamped = savedBp;
                    ClampPointInsideWalkableSpace(savedBp, ref clamped, out int cz);
                    LocalBpPos = clamped;
                    LocalZone = cz;
                }

                if (player != null)
                    SnapPlayerToCurrentBp(player);

                if (player != null && entry != null && IsLocalInsideOrRoof)
                {
                    try
                    {
                        float fz = GetActiveFloorZ();
                        Vector2 fw = CabinBpToWorld2D(new Vector3(entry.Data.BpX, entry.Data.BpY, fz), 0);
                        player.LookAtPosition(fw, true);
                    }
                    catch { }
                }
            }

            if (prevPose != CabinFurnPoseMode.None && !string.IsNullOrEmpty(prevUid))
            {
                _att?.FurnitureMgr?.RefreshAnchorInteractLabel(prevUid);
            }

            if (showToast && prevPose == CabinFurnPoseMode.LoungeLie)
            {
                RvManager.ShowToast(RvL10n.L("已起身离开床铺。", "已起身離開床鋪。", "Got up from the bed."), false);
            }
        }

        internal static void OnBeforeCharacterStartSleeping(
            HumanCharacterController hc,
            float sleepDays,
            ref Vector3 sleepPos,
            ref int sleepDir,
            ref float bodyWarmTime)
        {
            try
            {
                var local = GameController.instance?.playerCharacter;
                if (hc == null || local == null || hc != local) return;
                var att = RvManager.LocalPlayerCurrentRv;
                var ctrl = att?.CabinCtrl;
                var fm = att?.FurnitureMgr;
                if (ctrl == null || fm == null || !ctrl.IsLocalInsideOrRoof) return;

                Rv3DFurnitureManager.LiveFurnEntry bed = !string.IsNullOrEmpty(ctrl.PendingFormalSleepFurnUid)
                    ? fm.FindEntry(ctrl.PendingFormalSleepFurnUid)
                    : fm.FindClosestBedForCoSleep(ctrl.LocalBpPos, ctrl.LocalZone);
                if (bed == null) return;

                bool isUpper = !string.IsNullOrEmpty(ctrl.PendingFormalSleepFurnUid) && ctrl.PendingFormalSleepUpper;
                if (!ctrl.HasSavedStandPos)
                {
                    ctrl.SavedStandBpPos = ctrl.LocalBpPos;
                    ctrl.SavedStandZone = ctrl.LocalZone;
                    ctrl.HasSavedStandPos = true;
                }

                if (ctrl.HasActiveFurnPose && ctrl.ActiveFurnPose != CabinFurnPoseMode.FormalSleep)
                {
                    string prevUid = ctrl.ActiveFurnUid;
                    ctrl.ActiveFurnPose = CabinFurnPoseMode.None;
                    ctrl.ActiveFurnUid = "";
                    ctrl.ActiveFurnUpper = false;
                    if (!string.IsNullOrEmpty(prevUid)) fm.RefreshAnchorInteractLabel(prevUid);
                    try { hc.ResumeRuntimeAnimation(); } catch { }
                }

                if (fm.ComputeBedSleepWorldPose(ctrl, bed, isUpper, out Vector2 bedWorldPos, out _, out int vanillaDir))
                {
                    Vector2 vanillaOffset = Vector2.zero;
                    if (vanillaDir == 2) vanillaOffset = new Vector2(0.7f, 0.2f);
                    else if (vanillaDir == 3) vanillaOffset = new Vector2(-0.7f, 0.2f);
                    else if (vanillaDir == 0) vanillaOffset = new Vector2(0f, -0.3f);
                    Vector2 prePos = bedWorldPos - vanillaOffset;
                    sleepPos = new Vector3(prePos.x, prePos.y, sleepPos.z);
                    sleepDir = vanillaDir;
                    bodyWarmTime = 2.0f;
                    ctrl.PendingFormalSleepFurnUid = bed.Data.Uid;
                    ctrl.PendingFormalSleepUpper = isUpper;
                    ctrl.PendingFormalSleepAt = Time.unscaledTime;
                }
            }
            catch { }
        }

        internal static void OnAfterCharacterStartSleeping(HumanCharacterController hc)
        {
            try
            {
                var local = GameController.instance?.playerCharacter;
                if (hc == null || local == null || hc != local) return;
                var att = RvManager.LocalPlayerCurrentRv;
                var ctrl = att?.CabinCtrl;
                var fm = att?.FurnitureMgr;
                if (ctrl == null || fm == null || !ctrl.IsLocalInsideOrRoof) return;
                if (string.IsNullOrEmpty(ctrl.PendingFormalSleepFurnUid)) return;

                string uid = ctrl.PendingFormalSleepFurnUid;
                bool isUpper = ctrl.PendingFormalSleepUpper;
                ctrl.ActiveFurnPose = CabinFurnPoseMode.FormalSleep;
                ctrl.ActiveFurnUid = uid;
                ctrl.ActiveFurnUpper = isUpper;
                ctrl.PoseEnteredAt = Time.unscaledTime;
                ctrl.PendingFormalSleepFurnUid = "";
                ctrl.PendingFormalSleepUpper = false;

                try
                {
                    hc.hasSitReturnPosition = false;
                    hc.hasSitAnchor = false;
                    if (hc.m_rigidbody != null) hc.m_rigidbody.simulated = false;
                }
                catch { }

                fm.ApplyActivePoseTransform(ctrl, hc);
                fm.RefreshAnchorInteractLabel(uid);
            }
            catch { }
        }

        internal static void OnAfterCharacterWakeup(HumanCharacterController hc)
        {
            try
            {
                var local = GameController.instance?.playerCharacter;
                if (hc == null || local == null || hc != local) return;
                var att = RvManager.LocalPlayerCurrentRv;
                var ctrl = att?.CabinCtrl;
                if (ctrl == null || !ctrl.IsLocalInsideOrRoof) return;

                if (ctrl.HasActiveFurnPose || !string.IsNullOrEmpty(ctrl.PendingFormalSleepFurnUid))
                {
                    ctrl.ExitActiveCabinFurnPose(hc, restoreStandPos: true, showToast: false);
                }
                else
                {
                    try
                    {
                        hc.transform.eulerAngles = Vector3.zero;
                        if (hc.m_rigidbody != null) hc.m_rigidbody.simulated = true;
                    }
                    catch { }
                    ctrl.SnapPlayerToCurrentBp(hc);
                }
            }
            catch { }
        }

        private static HumanCharacterController FindOnlineCharacterBySenderKey(string keyOrName)
        {
            if (string.IsNullOrEmpty(keyOrName)) return null;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<HumanCharacterController>();
                if (all == null) return null;
                var local = GameController.instance?.playerCharacter;
                for (int i = 0; i < all.Length; i++)
                {
                    var hc = all[i];
                    if (hc == null || hc == local) continue;
                    string n = hc.characterData != null ? (hc.characterData.characterName ?? "") : "";
                    string cid = hc.characterData != null ? (hc.characterData.characterId ?? "") : "";
                    if (string.Equals(n, keyOrName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cid, keyOrName, StringComparison.OrdinalIgnoreCase))
                        return hc;
                }
            }
            catch { }
            return null;
        }

        internal static GOAPAgent ResolveLiveTeammateAgent(GOAPNPCData data, GOAPNPCManager npcMgr)
        {
            if (data == null) return null;
            GOAPAgent agent = null;
            try { agent = data.agentCache; } catch { agent = null; }
            if (agent == null && npcMgr != null && !string.IsNullOrEmpty(data.npcGUID))
            {
                try
                {
                    var act = npcMgr.activeNPCs;
                    if (act != null && act.TryGetValue(data.npcGUID, out var found))
                        agent = found;
                }
                catch { }
            }
            return agent;
        }

        internal bool IsTeammateBoarded(GOAPAgent agent)
        {
            if (agent == null || _boardedTeammates.Count == 0) return false;
            IntPtr ptr = agent.Pointer;
            for (int i = 0; i < _boardedTeammates.Count; i++)
            {
                var e = _boardedTeammates[i];
                if (e != null && e.Agent != null && e.Agent.Pointer == ptr) return true;
            }
            return false;
        }

        private static bool IsTeammateBoardedInAnyRv(GOAPAgent agent)
        {
            if (agent == null) return false;
            RvVehicleAttachment.PruneAndCollect(_teammateRvScratch);
            for (int i = 0; i < _teammateRvScratch.Count; i++)
            {
                var ctrl = _teammateRvScratch[i]?.CabinCtrl;
                if (ctrl != null && ctrl.IsTeammateBoarded(agent)) return true;
            }
            return false;
        }

        private Vector2 AllocateTeammateCabinBp()
        {
            var meta = GetMeta();
            float xMin = meta.MainBounds.XMin + 0.22f;
            float xMax = meta.MainBounds.XMax - 0.22f;
            float yMin = meta.MainBounds.YMin + 0.24f;
            float yMax = meta.MainBounds.YMax - 0.24f;

            bool IsSpotFree(float px, float py)
            {
                if (!meta.MainBounds.ContainsPoint(px, py, 0.16f)) return false;
                if (_att?.FurnitureMgr != null && _att.FurnitureMgr.CollidesWithAnySolidFurniture(px, py, 0.16f, 0))
                    return false;
                for (int i = 0; i < _boardedTeammates.Count; i++)
                {
                    if ((_boardedTeammates[i].BpPos - new Vector2(px, py)).sqrMagnitude < 0.13f)
                        return false;
                }
                return true;
            }

            Vector2[] candidates = new[]
            {
                new Vector2(meta.DoorInsideBp.x, Mathf.Clamp(meta.DoorInsideBp.y - 0.10f, yMin, yMax)),
                new Vector2(0f, Mathf.Clamp(0.35f, yMin, yMax)),
                new Vector2(Mathf.Clamp(-0.36f, xMin, xMax), Mathf.Clamp(0.35f, yMin, yMax)),
                new Vector2(Mathf.Clamp(+0.36f, xMin, xMax), Mathf.Clamp(0.35f, yMin, yMax)),
                new Vector2(Mathf.Clamp(-0.36f, xMin, xMax), Mathf.Clamp(-0.55f, yMin, yMax)),
                new Vector2(Mathf.Clamp(+0.36f, xMin, xMax), Mathf.Clamp(-0.55f, yMin, yMax)),
                new Vector2(0f, Mathf.Clamp(-0.55f, yMin, yMax)),
                new Vector2(meta.CabPassageBp.x, Mathf.Clamp(meta.CabPassageBp.y + 0.28f, yMin, yMax)),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (IsSpotFree(candidates[i].x, candidates[i].y))
                    return candidates[i];
            }

            for (float py = yMin + 0.15f; py <= yMax - 0.10f; py += 0.34f)
            {
                for (float px = xMin + 0.15f; px <= xMax - 0.10f; px += 0.34f)
                {
                    if (IsSpotFree(px, py))
                        return new Vector2(px, py);
                }
            }

            int idx = _boardedTeammates.Count;
            float angle = idx * 1.35f;
            float fx = Mathf.Clamp(meta.DoorInsideBp.x + Mathf.Cos(angle) * 0.18f, xMin, xMax);
            float fy = Mathf.Clamp(meta.DoorInsideBp.y + Mathf.Sin(angle) * 0.18f, yMin, yMax);
            return new Vector2(fx, fy);
        }

        private void RestoreSingleTeammateState(BoardedTeammateEntry entry, Vector2? dropWorldPos)
        {
            if (entry == null) return;
            try
            {
                var h = entry.Human;
                if (h != null)
                {
                    if (entry.VisualHiddenForClosedRoof && h.spriteParent != null && !h.spriteParent.gameObject.activeSelf)
                    {
                        h.spriteParent.gameObject.SetActive(true);
                    }
                    entry.VisualHiddenForClosedRoof = false;

                    if (h.physicalCollider != null)
                    {
                        h.physicalCollider.isTrigger = entry.HasSavedColTrigger ? entry.SavedColTrigger : false;
                        _att?.SetExteriorHullIgnoreForCollider(h.physicalCollider, false);
                    }
                    if (dropWorldPos.HasValue)
                    {
                        Vector3 oldP = h.transform.position;
                        h.transform.position = new Vector3(dropWorldPos.Value.x, dropWorldPos.Value.y, oldP.z);
                        if (h.m_rigidbody != null) h.m_rigidbody.velocity = Vector2.zero;
                    }
                }
                if (entry.Agent != null)
                {
                    entry.Agent.goapPauseFlag = entry.SavedGoapPaused;
                    try { entry.Agent.SetFollowLeaderColliderSuppressed(false); } catch { }
                }
            }
            catch { }
        }

        private void DisembarkAllTeammates(bool teleportOutside, HumanCharacterController localPlayer)
        {
            if (_boardedTeammates.Count == 0) return;
            Vector2 baseOut = Vector2.zero;
            if (teleportOutside && _vehicle != null)
            {
                var meta = GetMeta();
                baseOut = CabinBpToWorld2D(meta.DoorOutsideBp + new Vector3(-0.42f, 0f, 0f), 0);
            }

            for (int i = 0; i < _boardedTeammates.Count; i++)
            {
                var e = _boardedTeammates[i];
                Vector2? drop = null;
                if (teleportOutside)
                {
                    float ang = i * 1.15f;
                    float rad = 0.25f + 0.12f * (i / 4);
                    drop = baseOut + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                }
                RestoreSingleTeammateState(e, drop);
            }
            _boardedTeammates.Clear();
            _att?.SyncExteriorHullIgnoreForTeammates(localPlayer, true);
        }

        private void TickBoardedTeammates(HumanCharacterController localPlayer)
        {
            if (_vehicle == null || _att == null) return;

            for (int i = _boardedTeammates.Count - 1; i >= 0; i--)
            {
                var e = _boardedTeammates[i];
                bool invalid = e == null || e.Agent == null || e.Human == null || e.Human.deadFlag || e.Human.gameObject == null
                    || (localPlayer != null && e.Agent.leaderCharacter != localPlayer && !e.Agent.IsPlayerTeammate());
                if (invalid)
                {
                    RestoreSingleTeammateState(e, null);
                    _boardedTeammates.RemoveAt(i);
                }
            }

            bool localIsDriver = localPlayer != null && localPlayer.isDriving && localPlayer.drivingVehicle != null
                && localPlayer.drivingVehicle.Pointer == _vehicle.Pointer;
            bool localOnThisRv = IsLocalInsideOrRoof || localIsDriver || RvRoofTurretSystem.IsLocalInTurretOf(_att);

            if (!localOnThisRv && _boardedTeammates.Count > 0)
            {
                bool stopped = _vehicle.realVelocity.sqrMagnitude < 1.2f;
                bool ownerFar = localPlayer != null && ((Vector2)localPlayer.transform.position - (Vector2)_vehicle.transform.position).sqrMagnitude > 25f;
                if (stopped || ownerFar)
                {
                    DisembarkAllTeammates(teleportOutside: true, localPlayer);
                    return;
                }
            }

            if (localOnThisRv && localPlayer != null && Time.unscaledTime >= _nextTeammateScanAt)
            {
                _nextTeammateScanAt = Time.unscaledTime + 0.25f;
                try
                {
                    var npcMgr = GOAPNPCManager.instance;
                    var teammates = npcMgr != null ? npcMgr.teammateNPCs : null;
                    if (teammates != null && teammates.Count > 0)
                    {
                        Vector2 rvPos = _vehicle.transform.position;
                        bool moving = Mathf.Abs(_vehicle.speedFloat) > 0.35f || _vehicle.realVelocity.sqrMagnitude > 0.25f;
                        float maxRangeSq = moving ? 676f : 196f;
                        bool boardedAny = false;

                        foreach (var npcData in teammates)
                        {
                            var agent = ResolveLiveTeammateAgent(npcData, npcMgr);
                            if (agent == null) continue;
                            var h = agent.humanCharacter;
                            if (h == null || h.deadFlag || h.gameObject == null) continue;
                            if (agent.downedStateFlag) continue;
                            if (agent.leaderCharacter != localPlayer && !agent.IsPlayerTeammate()) continue;
                            if (IsTeammateBoardedInAnyRv(agent)) continue;

                            Vector2 hp = h.transform.position;
                            if ((hp - rvPos).sqrMagnitude > maxRangeSq) continue;

                            var entry = new BoardedTeammateEntry
                            {
                                Agent = agent,
                                Human = h,
                                BpPos = AllocateTeammateCabinBp(),
                                SavedGoapPaused = agent.goapPauseFlag,
                            };
                            if (h.physicalCollider != null)
                            {
                                entry.SavedColTrigger = h.physicalCollider.isTrigger;
                                entry.HasSavedColTrigger = true;
                                h.physicalCollider.isTrigger = true;
                                _att.SetExteriorHullIgnoreForCollider(h.physicalCollider, true);
                            }
                            agent.goapPauseFlag = true;
                            try
                            {
                                agent.SetFollowLeaderColliderSuppressed(true);
                                if (agent.wayPoints != null && agent.wayPoints.Count > 0)
                                    agent.wayPoints.Clear();
                            }
                            catch { }

                            _boardedTeammates.Add(entry);
                            boardedAny = true;
                        }
                        if (boardedAny)
                        {
                            _att.SyncExteriorHullIgnoreForTeammates(localPlayer, true);
                        }
                    }
                }
                catch { }
            }

            for (int i = 0; i < _boardedTeammates.Count; i++)
            {
                var e = _boardedTeammates[i];
                if (e.Agent != null)
                {
                    e.Agent.goapPauseFlag = true;
                    try
                    {
                        if (e.Agent.wayPoints != null && e.Agent.wayPoints.Count > 0)
                            e.Agent.wayPoints.Clear();
                    }
                    catch { }
                }
            }
        }

        private void SyncBoardedTeammatePositions(HumanCharacterController localPlayer)
        {
            if (_boardedTeammates.Count == 0 || _vehicle == null) return;
            var meta = GetMeta();
            float floorZ = meta.MainBounds.FloorZ;
            bool showCabinInteriorSprites = IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(this) && !Rv3DDecorateMode.IsRoofModeActive);

            for (int i = 0; i < _boardedTeammates.Count; i++)
            {
                var e = _boardedTeammates[i];
                var h = e.Human;
                if (h == null || h.deadFlag || h.gameObject == null) continue;

                try
                {
                    if (h.spriteParent != null)
                    {
                        if (!showCabinInteriorSprites)
                        {
                            if (h.spriteParent.gameObject.activeSelf)
                            {
                                h.spriteParent.gameObject.SetActive(false);
                                e.VisualHiddenForClosedRoof = true;
                            }
                        }
                        else if (e.VisualHiddenForClosedRoof)
                        {
                            if (!h.spriteParent.gameObject.activeSelf)
                                h.spriteParent.gameObject.SetActive(true);
                            e.VisualHiddenForClosedRoof = false;
                        }
                    }
                }
                catch { }

                Vector2 wp = CabinBpToWorld2D(new Vector3(e.BpPos.x, e.BpPos.y, floorZ), 0);
                h.transform.position = new Vector3(wp.x, wp.y, h.transform.position.z);
                if (h.m_rigidbody != null) h.m_rigidbody.velocity = _vehicle.realVelocity;
            }
        }

        private void SyncRemoteOccupantPositions()
        {
            if (RemoteOccupants.Count == 0) return;
            var meta = GetMeta();
            float now = Time.unscaledTime;
            List<string> stale = null;
            foreach (var kv in RemoteOccupants)
            {
                if (now - kv.Value.LastSeenAt > 6f)
                {
                    stale ??= new List<string>(2);
                    stale.Add(kv.Key);
                    continue;
                }
                if (!kv.Value.InCabin && !kv.Value.OnRoof) continue;
                var hc = FindOnlineCharacterBySenderKey(kv.Key);
                if (hc == null || hc == GameController.instance?.playerCharacter) continue;
                float fz = kv.Value.OnRoof ? GetRoofFloorZAtBpY(kv.Value.BpY) : meta.MainBounds.FloorZ;
                Vector2 wp = CabinBpToWorld2D(new Vector3(kv.Value.BpX, kv.Value.BpY, fz), 0);
                hc.transform.position = new Vector3(wp.x, wp.y, hc.transform.position.z);
                if (hc.m_rigidbody != null) hc.m_rigidbody.velocity = _vehicle.realVelocity;
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++) RemoteOccupants.Remove(stale[i]);
            }
        }

        internal static Il2CppStructArray<int> EnsureSortingLayersInclude(Il2CppStructArray<int> srcLayers, int requiredLayerId)
        {
            if (srcLayers == null || srcLayers.Length == 0)
            {
                return requiredLayerId == 0
                    ? (Il2CppStructArray<int>)new int[] { 0 }
                    : (Il2CppStructArray<int>)new int[] { 0, requiredLayerId };
            }
            for (int i = 0; i < srcLayers.Length; i++)
            {
                if (srcLayers[i] == requiredLayerId) return srcLayers;
            }
            int[] expanded = new int[srcLayers.Length + 1];
            for (int i = 0; i < srcLayers.Length; i++)
                expanded[i] = srcLayers[i];
            expanded[srcLayers.Length] = requiredLayerId;
            return (Il2CppStructArray<int>)expanded;
        }

        internal static Il2CppStructArray<int> BuildCabinLightSortingLayers(int playerSortLayerId, Il2CppStructArray<int> templateLayers)
        {
            var ids = new List<int>(16);
            void AddUnique(int id)
            {
                if (!ids.Contains(id)) ids.Add(id);
            }

            if (templateLayers != null)
            {
                for (int i = 0; i < templateLayers.Length; i++)
                    AddUnique(templateLayers[i]);
            }

            AddUnique(0);
            AddUnique(playerSortLayerId);

            try
            {
                var allLayers = SortingLayer.layers;
                if (allLayers != null)
                {
                    for (int i = 0; i < allLayers.Length; i++)
                    {
                        var sl = allLayers[i];
                        string nm = sl.name ?? string.Empty;
                        // 不照亮屋顶与离线烘焙专用层，避免穿顶透光；其余世界/角色/前景/背景层全覆盖
                        if (string.Equals(nm, "Roof", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(nm, "Bake", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        AddUnique(sl.id);
                    }
                }
            }
            catch { }

            return ids.Count > 0
                ? (Il2CppStructArray<int>)ids.ToArray()
                : EnsureSortingLayersInclude(templateLayers, playerSortLayerId);
        }

        internal static Light2D InstantiateSafePointLight2D(
            HumanCharacterController player,
            BasicVehicle vehicle,
            string objName,
            out GameObject lightGo,
            out string sourceTag)
        {
            lightGo = null;
            sourceTag = "";
            string foundSourceTag = "";

            GameObject TryCloneFromTemplate(GameObject tplGo, string tag, out Light2D outComp)
            {
                outComp = null;
                if (tplGo == null) return null;
                var lCheck = tplGo.GetComponent<Light2D>();
                if (lCheck == null) return null;

                var go = UnityEngine.Object.Instantiate(tplGo);
                if (go == null) return null;
                go.SetActive(false);
                go.name = objName;
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetParent(null, false);
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                for (int cIdx = go.transform.childCount - 1; cIdx >= 0; cIdx--)
                {
                    var child = go.transform.GetChild(cIdx);
                    if (child != null) UnityEngine.Object.Destroy(child.gameObject);
                }
                var comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    var c = comps[i];
                    if (c == null) continue;
                    if (c.TryCast<Transform>() == null && c.TryCast<Light2D>() == null)
                        UnityEngine.Object.Destroy(c);
                }

                outComp = go.GetComponent<Light2D>();
                if (outComp == null)
                {
                    UnityEngine.Object.Destroy(go);
                    return null;
                }
                foundSourceTag = tag;
                return go;
            }

            // 优先级 1/2：游戏内置标准 URP 2D 点光预制体（不依赖手电筒/大灯是否已装配或开启）
            string[] resPaths = { "FX/URPLight2D", "FX/CharacterDefaultLight" };
            for (int r = 0; r < resPaths.Length; r++)
            {
                try
                {
                    var pf = Resources.Load<GameObject>(resPaths[r]);
                    if (pf != null)
                    {
                        lightGo = TryCloneFromTemplate(pf, "Resources:" + resPaths[r], out var lc);
                        if (lightGo != null && lc != null)
                        {
                            sourceTag = foundSourceTag;
                            return lc;
                        }
                    }
                }
                catch { }
            }

            // 优先级 3：玩家手电筒
            try
            {
                var fl = player != null ? player.handFlashLight : GameController.instance?.playerCharacter?.handFlashLight;
                if (fl != null && fl.m_ApplyToSortingLayers != null && fl.m_ApplyToSortingLayers.Length > 0)
                {
                    lightGo = TryCloneFromTemplate(fl.gameObject, "PlayerHandFlashLight", out var lc);
                    if (lightGo != null && lc != null)
                    {
                        sourceTag = foundSourceTag;
                        return lc;
                    }
                }
            }
            catch { }

            // 优先级 4：车辆大灯
            try
            {
                var hl = vehicle?.headlight_Left?.GetComponent<Light2D>();
                if (hl != null && hl.m_ApplyToSortingLayers != null && hl.m_ApplyToSortingLayers.Length > 0)
                {
                    lightGo = TryCloneFromTemplate(hl.gameObject, "VehicleHeadlightL", out var lc);
                    if (lightGo != null && lc != null)
                    {
                        sourceTag = foundSourceTag;
                        return lc;
                    }
                }
            }
            catch { }
            try
            {
                var hr = vehicle?.headlight_Right?.GetComponent<Light2D>();
                if (hr != null && hr.m_ApplyToSortingLayers != null && hr.m_ApplyToSortingLayers.Length > 0)
                {
                    lightGo = TryCloneFromTemplate(hr.gameObject, "VehicleHeadlightR", out var lc);
                    if (lightGo != null && lc != null)
                    {
                        sourceTag = foundSourceTag;
                        return lc;
                    }
                }
            }
            catch { }

            // 优先级 5：场景任意在役 Point Light2D 模板
            try
            {
                var sceneLights = UnityEngine.Object.FindObjectsOfType<Light2D>();
                if (sceneLights != null)
                {
                    for (int i = 0; i < sceneLights.Length; i++)
                    {
                        var sl = sceneLights[i];
                        if (sl == null || sl.lightType == Light2D.LightType.Global) continue;
                        if (sl.m_ApplyToSortingLayers == null || sl.m_ApplyToSortingLayers.Length == 0) continue;
                        lightGo = TryCloneFromTemplate(sl.gameObject, "ScenePointLight:" + sl.gameObject.name, out var lc);
                        if (lightGo != null && lc != null)
                        {
                            sourceTag = foundSourceTag;
                            return lc;
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        private void EnsureCabinLightCreated(HumanCharacterController player, int playerSortLayerId)
        {
            if (_cabinLight != null) return;
            try
            {
                var l2d = InstantiateSafePointLight2D(player, _vehicle, "ZedRV_3DCabinWarmLight", out var lGo, out var srcTag);
                if (lGo == null || l2d == null)
                {
                    if (!_loggedMissingCabinLightTemplate)
                    {
                        _loggedMissingCabinLightTemplate = true;
                        ZedRVPlugin.LogWarn("未找到任何可用的 2D 光源模板，车厢暖光吸顶灯将延迟等待模板就绪。");
                    }
                    return;
                }

                l2d.m_ApplyToSortingLayers = BuildCabinLightSortingLayers(playerSortLayerId, l2d.m_ApplyToSortingLayers);
                if (l2d.m_ApplyToSortingLayers == null || l2d.m_ApplyToSortingLayers.Length == 0)
                {
                    UnityEngine.Object.Destroy(lGo);
                    return;
                }

                l2d.lightCookieSprite = null;
                l2d.lightType = Light2D.LightType.Point;
                l2d.pointLightInnerAngle = 360f;
                l2d.pointLightOuterAngle = 360f;
                l2d.shadowsEnabled = false;
                l2d.shadowIntensity = 0f;
                l2d.volumetricEnabled = false;
                l2d.volumeIntensityEnabled = false;
                l2d.volumeIntensity = 0f;
                l2d.falloffIntensity = 0.54f;
                l2d.color = new Color(1.0f, 0.90f, 0.74f, 1f);
                l2d.enabled = false;

                _cabinLightGo = lGo;
                _cabinLight = l2d;
                _cabinLightEnsuredSortLayerId = playerSortLayerId;
                _cabinLightTemplateSource = srcTag;
                _lastCabinLightOuterRadius = -1f;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("创建 3D 车厢暖光灯失败: " + ex.Message);
            }
        }

        private void SyncCabinLight2D(HumanCharacterController player)
        {
            bool cabinOpenView = IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(this) && !Rv3DDecorateMode.IsRoofModeActive);
            bool powerOk = _rec == null || _rec.BatteryWh > 0.5f;
            bool wantOn = cabinOpenView && IsCabinLightsActive && powerOk;

            if (!wantOn)
            {
                if (_cabinLightGo != null && _cabinLightGo.activeSelf) _cabinLightGo.SetActive(false);
                if (_cabinLight != null && _cabinLight.enabled) _cabinLight.enabled = false;
                return;
            }

            int playerSortLayerId = player?.foot1SR != null ? player.foot1SR.sortingLayerID : 0;
            if (_cabinLight == null)
                EnsureCabinLightCreated(player, playerSortLayerId);
            if (_cabinLightGo == null || _cabinLight == null)
                return;

            var curLayers = _cabinLight.m_ApplyToSortingLayers;
            if (curLayers == null || curLayers.Length == 0)
            {
                if (_cabinLightGo.activeSelf) _cabinLightGo.SetActive(false);
                if (_cabinLight.enabled) _cabinLight.enabled = false;
                return;
            }

            bool wasOff = !_cabinLightGo.activeSelf || !_cabinLight.enabled;
            bool layerChanged = _cabinLightEnsuredSortLayerId != playerSortLayerId;
            if (layerChanged)
            {
                _cabinLight.m_ApplyToSortingLayers = BuildCabinLightSortingLayers(playerSortLayerId, curLayers);
                _cabinLightEnsuredSortLayerId = playerSortLayerId;
            }

            Vector2 centerW = GetCabinCenterWorld();
            _cabinLightGo.transform.position = new Vector3(centerW.x, centerW.y, 0f);
            _cabinLightGo.transform.rotation = Quaternion.identity;

            bool isHeavy = _att != null && _att.Kind == RvKind.HeavyExpandable;
            float innerR = isHeavy ? Mathf.Lerp(1.35f, 1.95f, _slideOutProgress) : 1.15f;
            float outerR = isHeavy ? Mathf.Lerp(3.55f, 4.55f, _slideOutProgress) : 2.95f;
            bool radiusChanged = Mathf.Abs(outerR - _lastCabinLightOuterRadius) > 0.05f;
            _cabinLight.pointLightInnerRadius = innerR;
            _cabinLight.pointLightOuterRadius = outerR;

            float ambientLux = 0.35f;
            try
            {
                var tc = TimeController.instance;
                if (tc != null)
                {
                    if (tc.globalLight != null)
                    {
                        Color gc = tc.globalLight.color;
                        float colLum = 0.299f * gc.r + 0.587f * gc.g + 0.114f * gc.b;
                        ambientLux = Mathf.Clamp01(tc.globalLight.intensity * Mathf.Clamp01(colLum));
                    }
                    else
                    {
                        ambientLux = Mathf.Clamp01(tc.globalLight2DIntensity);
                    }
                }
            }
            catch { }
            float brightPct = _rec != null ? _rec.GetNormalizedCabinLightBrightness() : 0.55f;
            float brightScale = Mathf.Lerp(0.18f, 1.00f, (brightPct - 0.10f) / 0.90f);
            float baseIntensity = Mathf.Lerp(1.02f, 0.34f, ambientLux);
            _cabinLight.intensity = baseIntensity * brightScale;

            if (!_cabinLightGo.activeSelf) _cabinLightGo.SetActive(true);
            if (!_cabinLight.enabled) _cabinLight.enabled = true;

            if (wasOff || layerChanged || radiusChanged)
            {
                _lastCabinLightOuterRadius = outerR;
                try
                {
                    _cabinLight.MarkForUpdate();
                    _cabinLight.UpdateMesh(true);
                    _cabinLight.UpdateBoundingSphere();
                }
                catch { }
            }

            if (!_loggedCabinLightOnce)
            {
                _loggedCabinLightOnce = true;
                ZedRVPlugin.LogInfo(
                    $"3D 车厢暖光吸顶灯已点亮: src={_cabinLightTemplateSource}, pos=({centerW.x:F1},{centerW.y:F1}), outerR={outerR:F2}, bright={Mathf.RoundToInt(brightPct * 100f)}%, intensity={_cabinLight.intensity:F2}, ambientLux={ambientLux:F2}, blend={_cabinLight.blendStyleIndex}, layers={_cabinLight.m_ApplyToSortingLayers.Length}, bat={(_rec != null ? _rec.BatteryWh : -1f):F1}Wh");
            }
        }

        private static bool IsGoodLitMaterial(Material mat)
        {
            if (mat == null || mat.shader == null) return false;
            string sname = mat.shader.name ?? string.Empty;
            if (sname.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (sname.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            try
            {
                if (CircleTransparencyHole.IsHoleEnabled(mat)) return false;
            }
            catch { }
            return true;
        }

        private Material CreateCleanDualLayerQuadMaterial(RenderTexture rt, string matName)
        {
            Material mat = null;
            try
            {
                Shader litSh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
                if (litSh != null)
                    mat = new Material(litSh);
            }
            catch { }

            if (mat == null)
            {
                try
                {
                    Material src = null;
                    var gc = GameController.instance;
                    if (gc != null)
                    {
                        if (IsGoodLitMaterial(gc.characterDefaultMaterial))
                            src = gc.characterDefaultMaterial;
                        else if (IsGoodLitMaterial(gc.defaultMaterial))
                            src = gc.defaultMaterial;
                        else if (gc.playerCharacter != null)
                        {
                            var pSrs = gc.playerCharacter.GetComponentsInChildren<SpriteRenderer>(true);
                            if (pSrs != null)
                            {
                                for (int i = 0; i < pSrs.Length; i++)
                                {
                                    var psr = pSrs[i];
                                    if (psr == null || psr == gc.playerCharacter.shadowSprite || psr == gc.playerCharacter.shadowMaskClone) continue;
                                    if (IsGoodLitMaterial(psr.sharedMaterial))
                                    {
                                        src = psr.sharedMaterial;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    if (src != null)
                        mat = new Material(src);
                }
                catch { }
            }

            if (mat == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
                mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            }

            mat.name = matName;
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_RendererColor")) mat.SetColor("_RendererColor", Color.white);
            mat.mainTexture = rt;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", rt);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);

            if (!_loggedDualQuadMatOnce)
            {
                _loggedDualQuadMatOnce = true;
                ZedRVPlugin.LogInfo($"3D 车厢夹心双层 Quad 材质就绪: name={matName}, shader={mat.shader?.name ?? "null"}");
            }
            return mat;
        }

        private static Mesh CreateLitWhiteQuadMesh(Mesh referenceMesh)
        {
            float minX = -0.5f, maxX = 0.5f, minY = -0.5f, maxY = 0.5f;
            try
            {
                if (referenceMesh != null)
                {
                    Bounds b = referenceMesh.bounds;
                    if (b.size.x > 0.05f && b.size.y > 0.05f)
                    {
                        minX = b.min.x;
                        maxX = b.max.x;
                        minY = b.min.y;
                        maxY = b.max.y;
                    }
                }
            }
            catch { }

            var m = new Mesh();
            m.name = "ZedRV_LitWhiteQuadMesh";
            m.hideFlags = HideFlags.HideAndDontSave;
            m.vertices = (Il2CppStructArray<Vector3>)new[]
            {
                new Vector3(minX, minY, 0f),
                new Vector3(minX, maxY, 0f),
                new Vector3(maxX, maxY, 0f),
                new Vector3(maxX, minY, 0f),
            };
            m.normals = (Il2CppStructArray<Vector3>)new[]
            {
                Vector3.back,
                Vector3.back,
                Vector3.back,
                Vector3.back,
            };
            m.uv = (Il2CppStructArray<Vector2>)new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f),
            };
            m.colors = (Il2CppStructArray<Color>)new[]
            {
                Color.white,
                Color.white,
                Color.white,
                Color.white,
            };
            m.triangles = (Il2CppStructArray<int>)new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }

        private void EnsureDualLayerQuadsCreated(int playerLayer, int playerSortLayerId)
        {
            if (_vehicle?.vehicleQuadObj == null || _vehicle.vehicleCamera == null) return;
            var bgOrigQuad = _vehicle.vehicleQuadObj;

            int rtDim = _att.Kind == RvKind.HeavyExpandable ? 1024 : 768;
            if (_fgRt == null || _fgRt.width != rtDim)
            {
                if (_fgRt != null) UnityEngine.Object.Destroy(_fgRt);
                _fgRt = new RenderTexture(rtDim, rtDim, 24, RenderTextureFormat.ARGB32);
                _fgRt.filterMode = FilterMode.Point;
                _fgRt.antiAliasing = 1;
                _fgRt.hideFlags = HideFlags.HideAndDontSave;
                _fgRt.Create();
            }

            if (_dualQuadMesh == null)
            {
                var origMf = bgOrigQuad.GetComponent<MeshFilter>();
                Mesh refMesh = origMf != null ? origMf.sharedMesh : null;
                _dualQuadMesh = CreateLitWhiteQuadMesh(refMesh);
            }

            void BuildLayerQuad(ref GameObject qObj, ref MeshRenderer qMr, ref Material qMat, RenderTexture rt, string objName, string matName)
            {
                if (qObj == null)
                {
                    qObj = new GameObject(objName);
                    qObj.hideFlags = HideFlags.HideAndDontSave;
                    var mf = qObj.AddComponent<MeshFilter>();
                    if (_dualQuadMesh != null) mf.sharedMesh = _dualQuadMesh;
                    qMr = qObj.AddComponent<MeshRenderer>();
                    qMat = CreateCleanDualLayerQuadMaterial(rt, matName);
                    qMr.sharedMaterial = qMat;
                }
                if (qObj.layer != playerLayer) qObj.layer = playerLayer;
                if (qMr != null)
                {
                    if (qMat != null && qMat.mainTexture != rt)
                    {
                        qMat.mainTexture = rt;
                        if (qMat.HasProperty("_MainTex")) qMat.SetTexture("_MainTex", rt);
                        if (qMat.HasProperty("_BaseMap")) qMat.SetTexture("_BaseMap", rt);
                    }
                    if (qMr.sharedMaterial != qMat) qMr.sharedMaterial = qMat;
                    qMr.sortingLayerID = playerSortLayerId;
                    qMr.enabled = true;
                }
                qObj.transform.position = bgOrigQuad.transform.position;
                qObj.transform.rotation = bgOrigQuad.transform.rotation;
                qObj.transform.localScale = bgOrigQuad.transform.lossyScale;
                if (!qObj.activeSelf) qObj.SetActive(true);
            }

            BuildLayerQuad(ref _bgQuadObj, ref _bgQuadMr, ref _bgMat, _att.RvRenderTexture, "ZedRV_3DBackgroundQuad", "ZedRVBgQuadMat");
            BuildLayerQuad(ref _fgQuadObj, ref _fgQuadMr, ref _fgMat, _fgRt, "ZedRV_3DForegroundQuad", "ZedRVFgQuadMat");
        }

        private void RestoreOutsideSinglePassRender()
        {
            _cutawayActiveLastFrame = false;
            try
            {
                if (_cabinLightGo != null && _cabinLightGo.activeSelf)
                    _cabinLightGo.SetActive(false);
                if (_cabinLight != null && _cabinLight.enabled)
                    _cabinLight.enabled = false;
                if (_bgQuadObj != null && _bgQuadObj.activeSelf)
                    _bgQuadObj.SetActive(false);
                if (_fgQuadObj != null && _fgQuadObj.activeSelf)
                    _fgQuadObj.SetActive(false);

                _rig?.SetRoofOpen(false, false);

                var bgOrigMr = _att?.GetQuadMeshRendererPublic();
                if (bgOrigMr != null && !bgOrigMr.enabled)
                    bgOrigMr.enabled = true;

                if (_vehicle?.vehicleCamera != null)
                {
                    if (_att.RvRenderTexture != null) _vehicle.vehicleCamera.targetTexture = _att.RvRenderTexture;
                    _vehicle.vehicleCamera.enabled = true;
                    _att?.MarkRvCameraDirty(6);
                }

                if (_rig != null)
                {
                    for (int i = 0; i < _rig.CabinWallRenderers.Count; i++)
                    {
                        var mr = _rig.CabinWallRenderers[i].Mr;
                        if (mr != null) mr.enabled = true;
                    }
                }
                _att?.FurnitureMgr?.RestoreAllRenderersAfterDualPass();
            }
            catch { }
        }

        private bool EvaluateWallInForeground(Rv3DMeshRig.WallSortEntry w, Vector2 playerBp, float playerFloorDepth, float floorZ)
        {
            if (w == null || !IsLocalInsideCabin) return false;

            float wallX = w.CenterBp.x;
            float wallY = w.CenterBp.y;
            Vector2 outNorm = w.OutwardNormalBp;
            bool isOuter = w.IsOuterBoundary;

            Vector2 segA = w.SegA_Bp;
            Vector2 segB = w.SegB_Bp;
            if (segA == Vector2.zero && segB == Vector2.zero)
            {
                segA = new Vector2(wallX, wallY);
                segB = segA;
            }

            if (w.Zone == 1)
            {
                float dx = GetMeta().SlideOutTravelX * _slideOutProgress;
                wallX += dx;
                segA.x += dx;
                segB.x += dx;
            }
            else if (w.Zone == 2)
            {
                float dx = GetMeta().SlideOutTravelX * _slideOutProgress;
                wallX -= dx;
                segA.x -= dx;
                segB.x -= dx;
            }

            if (w.IsDoor && _rec != null && _rec.DoorOpen && _doorCurrentDeg > 15f)
            {
                var meta = GetMeta();
                bool isHeavy = _att != null && _att.Kind == RvKind.HeavyExpandable;
                float rad = _doorCurrentDeg * Mathf.Deg2Rad;
                // SetDoorOpenAngle 绕 Unity +Y 旋转；对应 2D BP (-X, +Y) 朝车外前张开：dx = -sin(rad)*L, dy = -cos(rad)*L
                Vector2 hinge = new Vector2(meta.DoorHingeBp.x, meta.DoorHingeBp.y);
                Vector2 doorLeafDir = new Vector2(-Mathf.Sin(rad), -Mathf.Cos(rad));
                Vector2 doorMid = hinge + doorLeafDir * 0.31f;
                wallX = doorMid.x;
                wallY = doorMid.y;
                segA = hinge;
                segB = hinge + doorLeafDir * (isHeavy ? 0.62f : 0.54f);
                outNorm = new Vector2(-Mathf.Cos(rad), Mathf.Sin(rad));
                isOuter = false;
            }

            Vector2 mid = 0.5f * (segA + segB);
            Vector3 basePt = new Vector3(mid.x, mid.y, floorZ);
            float baseDepth = GetCameraDepthForBp(basePt, 0);
            float nDepth = GetCameraDepthForBp(basePt + new Vector3(outNorm.x, outNorm.y, 0f), 0);
            float normalCamDot = nDepth - baseDepth;

            if (isOuter)
            {
                return normalCamDot < -0.02f;
            }

            float dA = GetCameraDepthForBp(new Vector3(segA.x, segA.y, floorZ), 0);
            float dB = GetCameraDepthForBp(new Vector3(segB.x, segB.y, floorZ), 0);
            float dMin = Mathf.Min(dA, dB);
            float dMax = Mathf.Max(dA, dB);

            // 整条壁段完全处于玩家靠相机一侧 -> 全部进前景；完全处于远离相机一侧 -> 全部留背景（杜绝局部凹墙劈穿远处家具）
            if (dMax < playerFloorDepth - 0.02f) return true;
            if (dMin > playerFloorDepth + 0.02f) return false;

            Vector2 segVec = segB - segA;
            float segLenSq = segVec.sqrMagnitude;
            if (segLenSq > 1e-4f)
            {
                float dX = GetCameraDepthForBp(new Vector3(mid.x + 1f, mid.y, floorZ), 0) - baseDepth;
                float dY = GetCameraDepthForBp(new Vector3(mid.x, mid.y + 1f, floorZ), 0) - baseDepth;
                Vector2 toCamRaw = new Vector2(-dX, -dY);
                if (toCamRaw.sqrMagnitude > 1e-5f)
                {
                    Vector2 toCam = toCamRaw.normalized;
                    float denom = toCam.x * segVec.y - toCam.y * segVec.x;
                    if (Mathf.Abs(denom) > 0.04f * Mathf.Sqrt(segLenSq))
                    {
                        Vector2 diff = segA - playerBp;
                        float t = (diff.x * segVec.y - diff.y * segVec.x) / denom;
                        float u = (diff.x * toCam.y - diff.y * toCam.x) / denom;
                        if (u >= -0.15f && u <= 1.15f)
                            return t > 0.02f;
                    }
                }
            }

            return 0.5f * (dA + dB) < playerFloorDepth - 0.02f;
        }

        internal bool EvaluateSconceWallInForeground(
            float effBpX,
            float bpY,
            Vector2 outNormBp,
            int zone,
            Vector2 playerBp,
            float playerFloorDepth,
            float sortFloorZ)
        {
            if (_rig == null || !IsLocalInsideCabin) return false;

            Rv3DMeshRig.WallSortEntry bestWall = null;
            float bestDistSq = float.MaxValue;
            Vector2 sconcePt = new Vector2(effBpX, bpY);
            float slideDx = GetMeta().SlideOutTravelX * _slideOutProgress;

            for (int i = 0; i < _rig.CabinWallRenderers.Count; i++)
            {
                var w = _rig.CabinWallRenderers[i];
                if (w?.Mr == null || !w.Mr.gameObject.activeInHierarchy) continue;
                if (w.Zone != zone || w.IsDoor) continue;
                string gName = w.Mr.gameObject.name;
                if (string.Equals(gName, "awning", StringComparison.Ordinal) ||
                    gName.StartsWith("shutters", StringComparison.Ordinal))
                {
                    continue;
                }
                if (Vector2.Dot(w.OutwardNormalBp, outNormBp) < 0.70f) continue;

                Vector2 a = w.SegA_Bp;
                Vector2 b = w.SegB_Bp;
                if (w.Zone == 1)
                {
                    a.x += slideDx;
                    b.x += slideDx;
                }
                else if (w.Zone == 2)
                {
                    a.x -= slideDx;
                    b.x -= slideDx;
                }
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                Vector2 proj = lenSq > 1e-5f
                    ? a + ab * Mathf.Clamp01(Vector2.Dot(sconcePt - a, ab) / lenSq)
                    : a;
                float dSq = (sconcePt - proj).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestWall = w;
                }
            }

            if (bestWall != null)
                return EvaluateWallInForeground(bestWall, playerBp, playerFloorDepth, sortFloorZ);

            float ptDepth = GetCameraDepthForBp(new Vector3(effBpX, bpY, sortFloorZ), 0);
            return ptDepth < playerFloorDepth - 0.02f;
        }

        private void RenderDualLayerSandwich(HumanCharacterController player)
        {
            var cam = _vehicle.vehicleCamera;
            if (cam == null || _att.RvRenderTexture == null || _rig?.OrientTf == null) return;

            int playerLayer = player?.foot1SR != null ? player.foot1SR.gameObject.layer : 0;
            int playerSortLayerId = player?.foot1SR != null ? player.foot1SR.sortingLayerID : 0;

            EnsureDualLayerQuadsCreated(playerLayer, playerSortLayerId);
            if (_bgQuadObj == null || _fgQuadObj == null || _fgRt == null) return;

            _cutawayActiveLastFrame = true;

            // 彻底屏蔽原版带 Stencil/金色穿透剪影 Shader 的 Quad，改由干净的双层 Sprites/Default Quad 夹住人物
            var bgOrigMr = _att.GetQuadMeshRendererPublic();
            if (bgOrigMr != null && bgOrigMr.enabled)
                bgOrigMr.enabled = false;

            if (_bgQuadMr != null)
            {
                _bgQuadMr.sortingLayerID = playerSortLayerId;
                _bgQuadMr.sortingOrder = -20;
            }
            if (_fgQuadMr != null)
            {
                _fgQuadMr.sortingLayerID = playerSortLayerId;
                _fgQuadMr.sortingOrder = +25;
            }

            // 禁用原版每帧渲染以防重绘覆盖 Pass 1
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);

            bool inTurret = RvRoofTurretSystem.IsLocalInTurretOf(_att);
            bool onRoof = IsLocalOnRoofDeck;
            bool roofView = onRoof || inTurret;

            // 统一以地板高度 FloorZ 作为相机景深对比平面，彻底杜绝 Z 高度差导致的远墙/高家具倒挂盖人
            float refFloorZ = GetActiveFloorZ();
            Vector3 refBp;
            Vector2 playerBp2D;
            if (inTurret && RvRoofTurretSystem.TryGetLocalGunnerBp(_att, out Vector3 gBp))
            {
                refFloorZ = GetRoofFloorZAtBpY(gBp.y);
                refBp = new Vector3(gBp.x, gBp.y, refFloorZ);
                playerBp2D = new Vector2(gBp.x, gBp.y);
            }
            else if (HasActiveFurnPose && _att?.FurnitureMgr != null &&
                _att.FurnitureMgr.TryGetActivePoseRenderBp(this, out Vector2 poseBp))
            {
                refBp = new Vector3(poseBp.x, poseBp.y, refFloorZ);
                playerBp2D = poseBp;
            }
            else if (IsLocalInsideOrRoof)
            {
                refBp = new Vector3(LocalBpPos.x, LocalBpPos.y, refFloorZ);
                playerBp2D = LocalBpPos;
            }
            else
            {
                refFloorZ = GetMeta().MainBounds.FloorZ;
                refBp = new Vector3(0f, 0f, refFloorZ);
                playerBp2D = Vector2.zero;
            }
            float playerDepth = GetCameraDepthForBp(refBp, roofView ? 3 : 0);

            bool hideRoof = roofView ? false : (!IsLocalOnRoofDeck || Rv3DDecorateMode.IsActiveFor(this));
            bool hideSolarAndRailings = roofView ? false : (IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(this) && !Rv3DDecorateMode.IsRoofModeActive));

            bool savedFlashL = _rig.TurretMuzzleFlashL != null && _rig.TurretMuzzleFlashL.enabled;
            bool savedFlashR = _rig.TurretMuzzleFlashR != null && _rig.TurretMuzzleFlashR.enabled;

            bool hasTurretVisible = roofView && _rec != null && _rec.HasRoofTurret && _rig.TurretRootGo != null && _rig.TurretRootGo.activeSelf;
            bool turretUpperInFg = false;
            bool turretSeatInFg = false;
            if (hasTurretVisible)
            {
                Vector2 aimDirBp = inTurret ? RvRoofTurretSystem.GetLocalAimBpDir() : new Vector2(0f, -1f);
                if (_rig.TurretUpperRenderers.Count > 0)
                {
                    Vector3 tCheckBp = new Vector3(_rig.TurretMountBp.x + aimDirBp.x * 0.24f, _rig.TurretMountBp.y + aimDirBp.y * 0.24f, refFloorZ);
                    float turretDepth = GetCameraDepthForBp(tCheckBp, 3);
                    turretUpperInFg = turretDepth < playerDepth - 0.02f;
                }
                if (_rig.TurretSeatRenderers.Count > 0)
                {
                    Vector3 sCheckBp = new Vector3(_rig.TurretMountBp.x - aimDirBp.x * 0.48f, _rig.TurretMountBp.y - aimDirBp.y * 0.48f, refFloorZ);
                    float seatDepth = GetCameraDepthForBp(sCheckBp, 3);
                    turretSeatInFg = seatDepth < playerDepth - 0.02f;
                }
            }

            // 按同一地板平面 + 外法线半空间分拣主舱墙、分段侧墙、旋转车门与拓展舱 3 面墙（拓展舱地板不在 CabinWallRenderers，永驻 Pass 1 脚底）
            var bgWalls = new List<MeshRenderer>(16);
            var fgWalls = new List<MeshRenderer>(16);
            bool backWallInFg = false;
            bool frontWallInFg = false;
            float sortFloorZ = GetMeta().MainBounds.FloorZ;
            for (int i = 0; i < _rig.CabinWallRenderers.Count; i++)
            {
                var w = _rig.CabinWallRenderers[i];
                if (w.Mr == null || !w.Mr.gameObject.activeInHierarchy) continue;
                bool inFg = EvaluateWallInForeground(w, playerBp2D, playerDepth, sortFloorZ);
                if (w.IsBackWall && inFg) backWallInFg = true;
                if (w.IsFrontWall && inFg) frontWallInFg = true;
                if (inFg)
                {
                    fgWalls.Add(w.Mr);
                    if (w.OverlayMr != null && w.OverlayMr.gameObject.activeInHierarchy)
                        fgWalls.Add(w.OverlayMr);
                    if (w.PaintOverlayMr != null && w.PaintOverlayMr.gameObject.activeInHierarchy)
                        fgWalls.Add(w.PaintOverlayMr);
                }
                else
                {
                    bgWalls.Add(w.Mr);
                    if (w.OverlayMr != null && w.OverlayMr.gameObject.activeInHierarchy)
                        bgWalls.Add(w.OverlayMr);
                    if (w.PaintOverlayMr != null && w.PaintOverlayMr.gameObject.activeInHierarchy)
                        bgWalls.Add(w.PaintOverlayMr);
                }
            }
            if (IsLocalInsideCabin && backWallInFg)
            {
                for (int i = 0; i < _rig.RoofDeckRenderers.Count; i++)
                {
                    var rm = _rig.RoofDeckRenderers[i];
                    if (rm != null && rm.gameObject.activeInHierarchy)
                        fgWalls.Add(rm);
                }
            }
            else
            {
                for (int i = 0; i < _rig.RoofDeckRenderers.Count; i++)
                {
                    var rm = _rig.RoofDeckRenderers[i];
                    if (rm != null && rm.gameObject.activeInHierarchy)
                        bgWalls.Add(rm);
                }
            }
            if (IsLocalInsideCabin && frontWallInFg)
            {
                for (int i = 0; i < _rig.CabRenderers.Count; i++)
                {
                    var cm = _rig.CabRenderers[i];
                    if (cm != null && cm.gameObject.activeInHierarchy)
                        fgWalls.Add(cm);
                }
            }
            else
            {
                for (int i = 0; i < _rig.CabRenderers.Count; i++)
                {
                    var cm = _rig.CabRenderers[i];
                    if (cm != null && cm.gameObject.activeInHierarchy)
                        bgWalls.Add(cm);
                }
            }

            var furnMgr = _att.FurnitureMgr;
            var ghost = Rv3DDecorateMode.IsActiveFor(this) ? Rv3DDecorateMode.GetLiveGhostInstance() : null;

            void ApplyTurretLayerVisibility(bool fgPass)
            {
                if (!hasTurretVisible) return;
                for (int i = 0; i < _rig.TurretBaseRenderers.Count; i++)
                {
                    var mr = _rig.TurretBaseRenderers[i];
                    if (mr != null) mr.enabled = !fgPass;
                }
                for (int i = 0; i < _rig.TurretSeatRenderers.Count; i++)
                {
                    var mr = _rig.TurretSeatRenderers[i];
                    if (mr != null) mr.enabled = fgPass ? turretSeatInFg : !turretSeatInFg;
                }
                for (int i = 0; i < _rig.TurretUpperRenderers.Count; i++)
                {
                    var mr = _rig.TurretUpperRenderers[i];
                    if (mr == null) continue;
                    bool showUpper = fgPass ? turretUpperInFg : !turretUpperInFg;
                    if (mr == _rig.TurretMuzzleFlashL)
                        mr.enabled = showUpper && savedFlashL;
                    else if (mr == _rig.TurretMuzzleFlashR)
                        mr.enabled = showUpper && savedFlashR;
                    else
                        mr.enabled = showUpper;
                }
            }

            try
            {
                RvVehicleAttachment.OnBeginAnyVehicleCameraRendering(cam);

                // ---- PASS 1：背景层（底盘/轮子/木地板/车顶/底座/远端墙/背后家具） ----
                _rig.SetRoofOpen(hideRoof, hideSolarAndRailings);
                for (int i = 0; i < bgWalls.Count; i++) bgWalls[i].enabled = true;
                for (int i = 0; i < fgWalls.Count; i++) fgWalls[i].enabled = false;
                ApplyTurretLayerVisibility(false);
                furnMgr?.ApplyDualPassVisibility(false, this, playerDepth, playerBp2D, sortFloorZ, ActiveFurnPose, ActiveFurnUid, ActiveFurnUpper);
                if (ghost != null)
                {
                    for (int i = 0; i < ghost.MainRenderers.Count; i++)
                        if (ghost.MainRenderers[i] != null) ghost.MainRenderers[i].enabled = true;
                }

                cam.targetTexture = _att.RvRenderTexture;
                cam.Render();

                // ---- PASS 2：前景层（近侧墙/前景防弹钢盾/身前家具/睡姿盖被，纯透明叠在玩家前方） ----
                for (int i = 0; i < _rig.AllRenderers.Count; i++)
                {
                    if (_rig.AllRenderers[i] != null) _rig.AllRenderers[i].enabled = false;
                }
                for (int i = 0; i < fgWalls.Count; i++) fgWalls[i].enabled = true;
                ApplyTurretLayerVisibility(true);
                furnMgr?.ApplyDualPassVisibility(true, this, playerDepth, playerBp2D, sortFloorZ, ActiveFurnPose, ActiveFurnUid, ActiveFurnUpper);
                if (ghost != null)
                {
                    for (int i = 0; i < ghost.MainRenderers.Count; i++)
                        if (ghost.MainRenderers[i] != null) ghost.MainRenderers[i].enabled = false;
                }

                cam.targetTexture = _fgRt;
                cam.Render();
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("双层 3D 夹心渲染异常: " + ex.Message);
            }
            finally
            {
                for (int i = 0; i < _rig.AllRenderers.Count; i++)
                {
                    if (_rig.AllRenderers[i] != null) _rig.AllRenderers[i].enabled = true;
                }
                _rig.SetRoofOpen(hideRoof, hideSolarAndRailings);
                if (_rig.TurretMuzzleFlashL != null) _rig.TurretMuzzleFlashL.enabled = savedFlashL;
                if (_rig.TurretMuzzleFlashR != null) _rig.TurretMuzzleFlashR.enabled = savedFlashR;
                furnMgr?.RestoreAllRenderersAfterDualPass();
                if (ghost != null)
                {
                    for (int i = 0; i < ghost.MainRenderers.Count; i++)
                        if (ghost.MainRenderers[i] != null) ghost.MainRenderers[i].enabled = true;
                }
                cam.targetTexture = _att.RvRenderTexture;
                RvVehicleAttachment.OnEndAnyVehicleCameraRendering(cam);
            }
        }

        // ---------------------------------------------------------------------
        // Multiplayer Cabin Sync (__ZEDRV_CABIN__:)
        //   POS|...   : 0.10s 高频玩家车厢/车顶坐标心跳（绝不夹带或覆写门/拓展舱状态）
        //   STATE|... : 显式门/拓展舱/供电/改装/内饰状态包（房主权威 seq + 全房间确认广播）
        // ---------------------------------------------------------------------

        internal void BroadcastCabinPositionHeartbeat()
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline || _att == null) return;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";
                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}POS|{1}|{2}|{3}|{4}|{5}|{6:F3}|{7:F3}",
                    NET_PREFIX, _att.RvUid, sender,
                    IsLocalInsideCabin ? 1 : 0,
                    IsLocalOnRoofDeck ? 1 : 0,
                    LocalZone,
                    LocalBpPos.x, LocalBpPos.y);
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        internal void BroadcastCabinState(HumanCharacterController player, LiteNetLib.NetPeer targetPeer = null, bool isExplicitMutation = true)
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline || _att == null) return;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";

                bool isHost = ZedRvDirectNet.IsHost();
                int seq;
                if (isHost)
                {
                    seq = isExplicitMutation ? NextStateSeq(_att.RvUid) : Math.Max(1, PeekStateSeq(_att.RvUid));
                    _stateSeqByRvUid[_att.RvUid] = seq;
                }
                else
                {
                    seq = PeekStateSeq(_att.RvUid);
                    if (isExplicitMutation)
                        _localExplicitStateGuardUntil[_att.RvUid] = Time.unscaledTime + 0.55f;
                }

                int upgMask = 0;
                if (_rec != null)
                {
                    if (_rec.HasBullbar) upgMask |= (1 << 0);
                    if (_rec.HasFrontSpikes) upgMask |= (1 << 1);
                    if (_rec.HasCompositeArmor) upgMask |= (1 << 2);
                    if (_rec.HasWindowShutters) upgMask |= (1 << 3);
                    if (_rec.HasSolarArray) upgMask |= (1 << 4);
                    if (_rec.HasAwningKit) upgMask |= (1 << 5);
                    if (_rec.HasRoofRailings) upgMask |= (1 << 6);
                    if (_rec.HasRoofTurret) upgMask |= (1 << 7);
                    if (_rec.HasArcFurnace) upgMask |= (1 << 8);
                    if (_rec.HasSmartTerminal) upgMask |= (1 << 9);
                }
                string wallNet = _rec != null
                    ? (RvInteriorSurfaces.IsSyncablePresetOrDefault(_rec.InteriorWallTex) ? (_rec.InteriorWallTex ?? "") : "*")
                    : "";
                string floorNet = _rec != null
                    ? (RvInteriorSurfaces.IsSyncablePresetOrDefault(_rec.InteriorFloorTex) ? (_rec.InteriorFloorTex ?? "") : "*")
                    : "";
                wallNet = wallNet.Replace("|", "");
                floorNet = floorNet.Replace("|", "");
                float wallTileNet = _rec != null ? RvInteriorSurfaces.ClampTile(_rec.InteriorWallTile, false) : RvInteriorSurfaces.DEFAULT_WALL_TILE;
                float floorTileNet = _rec != null ? RvInteriorSurfaces.ClampTile(_rec.InteriorFloorTile, true) : RvInteriorSurfaces.DEFAULT_FLOOR_TILE;

                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}STATE|{1}|{2}|{3}|{4}|{5}|{6}|{7:F3}|{8:F3}|{9}|{10}|{11}|{12}|{13}|{14}|{15}|{16:F2}|{17:F2}",
                    NET_PREFIX, _att.RvUid, sender, seq,
                    IsLocalInsideCabin ? 1 : 0,
                    IsLocalOnRoofDeck ? 1 : 0,
                    LocalZone,
                    LocalBpPos.x, LocalBpPos.y,
                    (_rec != null && _rec.DoorOpen) ? 1 : 0,
                    (_rec != null && _rec.SlideOutExpanded) ? 1 : 0,
                    (_rec != null && _rec.ExternalPowerExportOn) ? 1 : 0,
                    upgMask,
                    _rec != null ? _rec.ArcFurnaceTier : 0,
                    wallNet,
                    floorNet,
                    wallTileNet,
                    floorTileNet);

                if (targetPeer != null)
                    ZedRvDirectNet.SendTextToPeer(payload, targetPeer);
                else
                    ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        internal static void HandleNetMessage(string rawText, bool isOnHost)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
                string body = rawText.Substring(NET_PREFIX.Length);
                string[] parts = body.Split('|');
                string localKey = RvSecuritySystem.GetLocalPrimaryKey();

                // 分支 A：纯车内/车顶位置心跳包，绝不修改任何车门/拓展舱/改装状态
                if (body.StartsWith("POS|", StringComparison.Ordinal))
                {
                    if (parts.Length < 8) return;
                    string pRvUid = parts[1];
                    string pSender = parts[2];
                    if (string.Equals(pSender, localKey, StringComparison.OrdinalIgnoreCase))
                        return;

                    bool pInCab = parts[3] == "1";
                    bool pOnRoof = parts[4] == "1";
                    int.TryParse(parts[5], out int pZone);
                    float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float pBpx);
                    float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float pBpy);

                    var pRv = RvManager.FindLiveRvByUid(pRvUid);
                    if (pRv?.CabinCtrl != null)
                    {
                        pRv.CabinCtrl.RemoteOccupants[pSender] = new RemoteCabinOccupant
                        {
                            SenderKey = pSender,
                            InCabin = pInCab,
                            OnRoof = pOnRoof,
                            Zone = pZone,
                            BpX = pBpx,
                            BpY = pBpy,
                            LastSeenAt = Time.unscaledTime,
                        };
                    }
                    if (isOnHost)
                    {
                        ZedRvDirectNet.SendText(rawText, ZedRvDirectNet.CurrentRxPeer);
                    }
                    return;
                }

                // 分支 B：显式状态变更/房主权威确认包
                int off = body.StartsWith("STATE|", StringComparison.Ordinal) ? 1 : 0;
                bool hasSeq = off == 1;
                if (parts.Length < (hasSeq ? 10 : 9)) return;

                string rvUid = parts[off + 0];
                string senderKey = parts[off + 1];
                if (string.Equals(senderKey, localKey, StringComparison.OrdinalIgnoreCase))
                    return;

                int netSeq = 0;
                int sIdx = off + 2;
                if (hasSeq)
                {
                    int.TryParse(parts[off + 2], out netSeq);
                    sIdx = off + 3;
                }

                bool inCab = parts[sIdx + 0] == "1";
                bool onRoof = parts[sIdx + 1] == "1";
                int.TryParse(parts[sIdx + 2], out int zone);
                float.TryParse(parts[sIdx + 3], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpx);
                float.TryParse(parts[sIdx + 4], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpy);
                bool doorOpen = parts[sIdx + 5] == "1";
                bool slideOut = parts[sIdx + 6] == "1";
                bool hasExtPower = parts.Length > sIdx + 7;
                bool extPowerOn = hasExtPower && parts[sIdx + 7] == "1";
                int upgMask = 0;
                bool hasUpgMask = parts.Length > sIdx + 8 && int.TryParse(parts[sIdx + 8], out upgMask);
                int netArcTier = 0;
                bool hasArcTier = parts.Length > sIdx + 9 && int.TryParse(parts[sIdx + 9], out netArcTier);
                bool hasInterior = parts.Length > sIdx + 13;
                string netWallTex = hasInterior ? RvInteriorSurfaces.NormalizeKey(parts[sIdx + 10]) : "";
                string netFloorTex = hasInterior ? RvInteriorSurfaces.NormalizeKey(parts[sIdx + 11]) : "";
                float netWallTile = RvInteriorSurfaces.DEFAULT_WALL_TILE;
                float netFloorTile = RvInteriorSurfaces.DEFAULT_FLOOR_TILE;
                if (hasInterior)
                {
                    if (float.TryParse(parts[sIdx + 12], NumberStyles.Float, CultureInfo.InvariantCulture, out float wt))
                        netWallTile = RvInteriorSurfaces.ClampTile(wt, false);
                    if (float.TryParse(parts[sIdx + 13], NumberStyles.Float, CultureInfo.InvariantCulture, out float ft))
                        netFloorTile = RvInteriorSurfaces.ClampTile(ft, true);
                }

                var rv = RvManager.FindLiveRvByUid(rvUid);
                if (rv == null || rv.CabinCtrl == null) return;

                rv.CabinCtrl.RemoteOccupants[senderKey] = new RemoteCabinOccupant
                {
                    SenderKey = senderKey,
                    InCabin = inCab,
                    OnRoof = onRoof,
                    Zone = zone,
                    BpX = bpx,
                    BpY = bpy,
                    LastSeenAt = Time.unscaledTime,
                };

                if (!isOnHost)
                {
                    if (hasSeq && netSeq > 0)
                    {
                        int prevSeq = PeekStateSeq(rvUid);
                        if (netSeq < prevSeq)
                            return;
                        if (_localExplicitStateGuardUntil.TryGetValue(rvUid, out float guardUntil) &&
                            Time.unscaledTime < guardUntil &&
                            netSeq <= prevSeq)
                        {
                            return;
                        }
                        if (netSeq > prevSeq)
                            _stateSeqByRvUid[rvUid] = netSeq;
                    }
                    else if (_localExplicitStateGuardUntil.TryGetValue(rvUid, out float guardUntil2) &&
                             Time.unscaledTime < guardUntil2)
                    {
                        return;
                    }
                }
                else
                {
                    // 房主防呆校验：仅重型房车允许展开拓展舱，且行驶中禁止展开
                    if (rv.Kind != RvKind.HeavyExpandable)
                        slideOut = false;
                    else if (rv.Record != null && !rv.Record.SlideOutExpanded && slideOut &&
                             rv.Vehicle != null && rv.Vehicle.realVelocity.sqrMagnitude > 0.25f)
                        slideOut = false;
                }

                if (rv.Record != null)
                {
                    bool extChanged = hasExtPower && rv.Record.ExternalPowerExportOn != extPowerOn;
                    bool upgChanged = false;
                    if (hasUpgMask)
                    {
                        for (int s = 0; s <= 9; s++)
                        {
                            bool bVal = (upgMask & (1 << s)) != 0;
                            var slot = (RvUpgradeSlot)s;
                            if (rv.Record.GetUpgrade(slot) != bVal)
                            {
                                rv.Record.SetUpgrade(slot, bVal);
                                upgChanged = true;
                            }
                        }
                    }
                    bool arcTierChanged = false;
                    if (hasArcTier)
                    {
                        int clampedTier = Mathf.Clamp(netArcTier, 0, 3);
                        if (rv.Record.ArcFurnaceTier != clampedTier)
                        {
                            rv.Record.ArcFurnaceTier = clampedTier;
                            arcTierChanged = true;
                        }
                    }
                    bool interiorChanged = false;
                    if (hasInterior)
                    {
                        if (!string.Equals(netWallTex, "*", StringComparison.Ordinal) &&
                            RvInteriorSurfaces.IsSyncablePresetOrDefault(netWallTex))
                        {
                            if (!string.Equals(rv.Record.InteriorWallTex ?? "", netWallTex, StringComparison.Ordinal))
                            {
                                rv.Record.InteriorWallTex = netWallTex;
                                interiorChanged = true;
                            }
                        }
                        if (Mathf.Abs(rv.Record.InteriorWallTile - netWallTile) > 0.01f)
                        {
                            rv.Record.InteriorWallTile = netWallTile;
                            interiorChanged = true;
                        }
                        if (!string.Equals(netFloorTex, "*", StringComparison.Ordinal) &&
                            RvInteriorSurfaces.IsSyncablePresetOrDefault(netFloorTex))
                        {
                            if (!string.Equals(rv.Record.InteriorFloorTex ?? "", netFloorTex, StringComparison.Ordinal))
                            {
                                rv.Record.InteriorFloorTex = netFloorTex;
                                interiorChanged = true;
                            }
                        }
                        if (Mathf.Abs(rv.Record.InteriorFloorTile - netFloorTile) > 0.01f)
                        {
                            rv.Record.InteriorFloorTile = netFloorTile;
                            interiorChanged = true;
                        }
                    }
                    bool anyStateDiff = rv.Record.DoorOpen != doorOpen || rv.Record.SlideOutExpanded != slideOut || extChanged || upgChanged || arcTierChanged || interiorChanged;
                    if (anyStateDiff)
                    {
                        rv.Record.DoorOpen = doorOpen;
                        rv.Record.SlideOutExpanded = slideOut;
                        if (extChanged)
                        {
                            rv.Record.ExternalPowerExportOn = extPowerOn;
                            if (!extPowerOn) rv.ClearExternalExportStatsAndMarkGridDirty();
                            else { try { ProductionManager.MarkElectricGridDirty(); } catch { } }
                        }
                        if (upgChanged) rv.SyncUpgradesAndVisuals();
                        if (interiorChanged) rv.SyncInteriorSurfaces();
                        RvStatePersistence.SaveCurrentWorld();
                    }

                    if (!isOnHost)
                    {
                        RvManager.UpdateClientIdentityDoorSlideCache(rvUid, rv.Record.DoorOpen, rv.Record.SlideOutExpanded);
                    }
                    else
                    {
                        // 房主将最新权威状态以更高 seq 广播给房间内全体客机确认（含防止多客机失步与纠正非法展开）
                        rv.CabinCtrl.BroadcastCabinState(GameController.instance?.playerCharacter, targetPeer: null, isExplicitMutation: true);
                    }
                }
            }
            catch { }
        }

        internal void ToggleDoor()
        {
            if (_rec == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }
            _rec.DoorOpen = !_rec.DoorOpen;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastCabinState(GameController.instance?.playerCharacter);
            if (!IsLocalInsideOrRoof)
            {
                RestoreVanillaVehicleInteractRange();
            }
            RvManager.ShowToast(_rec.DoorOpen
                ? RvL10n.L("已打开房车 3D 舱门", "已打開房車 3D 艙門", "Opened RV 3D cabin door")
                : RvL10n.L("已关闭房车 3D 舱门", "已關閉房車 3D 艙門", "Closed RV 3D cabin door"), false);
        }

        internal void ForceCloseDoor()
        {
            if (_rec == null || !_rec.DoorOpen) return;
            _rec.DoorOpen = false;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastCabinState(GameController.instance?.playerCharacter);
        }

        internal void ToggleCabinLights()
        {
            if (_rec == null) return;
            _rec.CabinLightsOn = !_rec.CabinLightsOn;
            SyncCabinLight2D(GameController.instance?.playerCharacter);
            _att?.SyncUpgradesAndVisuals();
            bool lowBat = _rec.CabinLightsOn && _rec.BatteryWh <= 0.5f;
            float brightPct = _rec.GetNormalizedCabinLightBrightness();
            ZedRVPlugin.LogInfo(
                $"切换车内暖光灯: on={_rec.CabinLightsOn}, bright={Mathf.RoundToInt(brightPct * 100f)}%, bat={_rec.BatteryWh:F1}Wh, src={_cabinLightTemplateSource}, lightCreated={_cabinLight != null}, lightActive={_cabinLightGo != null && _cabinLightGo.activeSelf && _cabinLight != null && _cabinLight.enabled}, intensity={(_cabinLight != null ? _cabinLight.intensity : 0f):F2}");
            if (lowBat)
            {
                RvManager.ShowToast(
                    RvL10n.L("车内暖光灯已开启（当前车载电量耗尽，请充电或等待太阳能补电）",
                        "車內暖光燈已開啟（當前車載電量耗盡，請充電或等待太陽能補電）",
                        "Cabin lights ON (RV battery depleted — recharge or wait for solar)"),
                    true);
            }
            else
            {
                RvManager.ShowToast(_rec.CabinLightsOn
                    ? RvL10n.L("车内暖光灯已开启", "車內暖光燈已開啟", "Cabin warm lights ON")
                    : RvL10n.L("车内暖光灯已关闭", "車內暖光燈已關閉", "Cabin warm lights OFF"), false);
            }
        }

        internal void SetCabinLightBrightness(float value, bool saveNow = false)
        {
            if (_rec == null) return;
            _rec.CabinLightBrightness = Mathf.Clamp(value, 0.10f, 1.00f);
            SyncCabinLight2D(GameController.instance?.playerCharacter);
            if (saveNow) RvStatePersistence.SaveCurrentWorld();
        }

        internal void ToggleShutters()
        {
            if (_rec == null || !_rec.HasWindowShutters) return;
            _rec.ShuttersClosed = !_rec.ShuttersClosed;
            _att?.SyncUpgradesAndVisuals();
            RvManager.ShowToast(_rec.ShuttersClosed
                ? RvL10n.L("车窗装甲百叶护板已关闭防窥护窗", "車窗裝甲百葉護板已關閉防窺護窗", "Armored window shutters CLOSED")
                : RvL10n.L("车窗装甲百叶护板已打开", "車窗裝甲百葉護板已打開", "Armored window shutters OPEN"), false);
        }

        internal Vector2 GetCabinCenterWorld()
        {
            var meta = GetMeta();
            Vector3 c = new Vector3((meta.MainBounds.XMin + meta.MainBounds.XMax) * 0.5f,
                                    (meta.MainBounds.YMin + meta.MainBounds.YMax) * 0.5f,
                                    meta.MainBounds.FloorZ);
            return CabinBpToWorld2D(c, 0);
        }

        internal bool IsPlayerNearAnyPart(Vector2 playerPos, float maxDist)
        {
            if (_vehicle == null) return false;
            float d = Vector2.Distance(playerPos, (Vector2)_vehicle.transform.position);
            float hullR = _att != null && _att.Kind == RvKind.HeavyExpandable ? 5.6f : 3.9f;
            return d <= hullR + maxDist;
        }

        internal bool IsWorldPointInsideCabin(Vector2 worldPos)
        {
            var meta = GetMeta();
            if (TryWorld2DToCabinBp(worldPos, meta.MainBounds.FloorZ, 0, out var bp0) &&
                meta.MainBounds.ContainsPoint(bp0.x, bp0.y, -0.05f))
                return true;

            if (meta.HasSlideOut && IsSlideOutPhysicallyOpen)
            {
                if (meta.SlideOutLeftBounds != null &&
                    TryWorld2DToCabinBp(worldPos, meta.SlideOutLeftBounds.FloorZ, 0, out var bp1) &&
                    meta.SlideOutLeftBounds.ContainsPoint(bp1.x, bp1.y, -0.05f))
                    return true;
                if (meta.SlideOutRightBounds != null &&
                    TryWorld2DToCabinBp(worldPos, meta.SlideOutRightBounds.FloorZ, 0, out var bp2) &&
                    meta.SlideOutRightBounds.ContainsPoint(bp2.x, bp2.y, -0.05f))
                    return true;
            }
            return false;
        }

        internal bool IsWorldPointInsideCabinOrRoof(Vector2 worldPos)
        {
            if (IsWorldPointInsideCabin(worldPos)) return true;
            var meta = GetMeta();
            if (meta.HasRoofDeck &&
                TryWorld2DToCabinBp(worldPos, meta.RoofDeckBounds.FloorZ, 3, out var bp3) &&
                meta.RoofDeckBounds.ContainsPoint(bp3.x, bp3.y, -0.05f))
                return true;
            return false;
        }

        internal bool IsWorldPointUnder3DAwning(Vector2 worldPos)
        {
            if (_rec == null || !_rec.HasAwningKit || _vehicle == null) return false;
            if (_vehicle.realVelocity.sqrMagnitude > 1.5f) return false;
            if (!TryWorld2DToCabinBp(worldPos, 0.08f, 0, out var bp)) return false;

            bool isHeavy = _att != null && _att.Kind == RvKind.HeavyExpandable;
            if (isHeavy)
            {
                float slideOff = _slideOutProgress * GetMeta().SlideOutTravelX;
                return bp.x >= (-2.95f - slideOff) && bp.x <= (-1.28f - slideOff) && bp.y >= -0.55f && bp.y <= +1.40f;
            }
            return bp.x >= -2.45f && bp.x <= -0.92f && bp.y >= -0.85f && bp.y <= +2.10f;
        }

        internal bool TryBuildFastPlaneProjector(out RvFastPlaneProjector proj)
        {
            proj = default;
            if (_rig?.OrientTf == null || _vehicle?.vehicleCamera == null || _vehicle.vehicleQuadObj == null)
                return false;

            var cam = _vehicle.vehicleCamera;
            var camTf = cam.transform;
            var quadTf = _vehicle.vehicleQuadObj.transform;
            var orientTf = _rig.OrientTf;

            Vector3 rayDir = camTf.forward;
            Vector3 planeNormal = orientTf.up;
            float denom = Vector3.Dot(rayDir, planeNormal);
            if (Mathf.Abs(denom) < 1e-5f)
                return false;

            float halfH = cam.orthographicSize;
            float halfW = halfH * Mathf.Max(0.1f, cam.aspect);

            proj.QuadW2L = quadTf.worldToLocalMatrix;
            proj.QuadPosZ = quadTf.position.z;
            proj.CamPos = camTf.position;
            proj.CamRight2W = camTf.right * (2f * halfW);
            proj.CamUp2H = camTf.up * (2f * halfH);
            proj.RayDir = rayDir;
            proj.OrientL2W = orientTf.localToWorldMatrix;
            proj.OrientW2L = orientTf.worldToLocalMatrix;
            proj.PlaneNormal = planeNormal;
            proj.InvDenom = 1f / denom;
            return true;
        }

        internal bool TryBuildShelterFastEntry(out RvShelterFastEntry entry)
        {
            entry = default;
            if (_vehicle == null) return false;
            if (!TryBuildFastPlaneProjector(out var proj)) return false;

            var meta = GetMeta();
            if (meta == null || meta.MainBounds == null) return false;

            Vector3 rvPos = _vehicle.transform.position;
            bool isHeavy = _att != null && _att.Kind == RvKind.HeavyExpandable;
            float r = isHeavy ? 7.0f : 5.5f;

            entry.MinX = rvPos.x - r;
            entry.MaxX = rvPos.x + r;
            entry.MinY = rvPos.y - r;
            entry.MaxY = rvPos.y + r;
            entry.Proj = proj;

            entry.MainFloorZ = meta.MainBounds.FloorZ;
            entry.MainXMin = meta.MainBounds.XMin - 0.05f;
            entry.MainXMax = meta.MainBounds.XMax + 0.05f;
            entry.MainYMin = meta.MainBounds.YMin - 0.05f;
            entry.MainYMax = meta.MainBounds.YMax + 0.05f;

            bool slideOpen = meta.HasSlideOut && IsSlideOutPhysicallyOpen;
            if (slideOpen && meta.SlideOutLeftBounds != null)
            {
                entry.HasSlideLeft = true;
                entry.SlideLFloorZ = meta.SlideOutLeftBounds.FloorZ;
                entry.SlideLXMin = meta.SlideOutLeftBounds.XMin - 0.05f;
                entry.SlideLXMax = meta.SlideOutLeftBounds.XMax + 0.05f;
                entry.SlideLYMin = meta.SlideOutLeftBounds.YMin - 0.05f;
                entry.SlideLYMax = meta.SlideOutLeftBounds.YMax + 0.05f;
            }

            if (slideOpen && meta.SlideOutRightBounds != null)
            {
                entry.HasSlideRight = true;
                entry.SlideRFloorZ = meta.SlideOutRightBounds.FloorZ;
                entry.SlideRXMin = meta.SlideOutRightBounds.XMin - 0.05f;
                entry.SlideRXMax = meta.SlideOutRightBounds.XMax + 0.05f;
                entry.SlideRYMin = meta.SlideOutRightBounds.YMin - 0.05f;
                entry.SlideRYMax = meta.SlideOutRightBounds.YMax + 0.05f;
            }

            if (_rec != null && _rec.HasAwningKit && _vehicle.realVelocity.sqrMagnitude <= 1.5f)
            {
                entry.CheckAwning = true;
                if (isHeavy)
                {
                    float slideOff = _slideOutProgress * meta.SlideOutTravelX;
                    entry.AwningXMin = -2.95f - slideOff;
                    entry.AwningXMax = -1.28f - slideOff;
                    entry.AwningYMin = -0.55f;
                    entry.AwningYMax = +1.40f;
                }
                else
                {
                    entry.AwningXMin = -2.45f;
                    entry.AwningXMax = -0.92f;
                    entry.AwningYMin = -0.85f;
                    entry.AwningYMax = +2.10f;
                }
            }

            return true;
        }

        internal void Dispose()
        {
            try
            {
                var player = GameController.instance?.playerCharacter;
                DisembarkAllTeammates(teleportOutside: false, player);
                if (IsLocalInsideOrRoof && player != null)
                    ForceLeaveCabinInternal(player, null);
            }
            catch { }

            void KillAnchor(ref GameObject go)
            {
                if (go == null) return;
                _ownerByAnchorPtr.Remove(go.Pointer);
                _kindByAnchorPtr.Remove(go.Pointer);
                _actionByAnchorPtr.Remove(go.Pointer);
                _doorToggleActByAnchorPtr.Remove(go.Pointer);
                _furnaceActByAnchorPtr.Remove(go.Pointer);
                _smartTermActByAnchorPtr.Remove(go.Pointer);
                UnregisterAnchorInteract(go);
                UnityEngine.Object.Destroy(go);
                go = null;
            }

            KillAnchor(ref _anchorDoorOutGo);
            KillAnchor(ref _anchorLadderOutGo);
            KillAnchor(ref _anchorCabinDoorInGo);
            KillAnchor(ref _anchorCabinPassageGo);
            try { if (_anchorCabinPassageFootGo != null) UnityEngine.Object.Destroy(_anchorCabinPassageFootGo); } catch { }
            _anchorCabinPassageFootGo = null;
            _passageLiveIod = null;
            _lastPassageClaimVehAngle = -9999f;
            KillAnchor(ref _anchorCabinTerminalGo);
            try { if (_anchorCabinTerminalFootGo != null) UnityEngine.Object.Destroy(_anchorCabinTerminalFootGo); } catch { }
            _anchorCabinTerminalFootGo = null;
            KillAnchor(ref _anchorRoofDownGo);
            KillAnchor(ref _anchorRoofTurretGo);

            try { if (_bgQuadObj != null) UnityEngine.Object.Destroy(_bgQuadObj); } catch { }
            try { if (_bgMat != null) UnityEngine.Object.Destroy(_bgMat); } catch { }
            _bgQuadObj = null;
            _bgQuadMr = null;
            _bgMat = null;
            try { if (_fgQuadObj != null) UnityEngine.Object.Destroy(_fgQuadObj); } catch { }
            try { if (_fgMat != null) UnityEngine.Object.Destroy(_fgMat); } catch { }
            try { if (_fgRt != null) UnityEngine.Object.Destroy(_fgRt); } catch { }
            try { if (_dualQuadMesh != null) UnityEngine.Object.Destroy(_dualQuadMesh); } catch { }
            _fgQuadObj = null;
            _fgQuadMr = null;
            _fgMat = null;
            _fgRt = null;
            _dualQuadMesh = null;
            try { if (_cabinLightGo != null) UnityEngine.Object.Destroy(_cabinLightGo); } catch { }
            _cabinLightGo = null;
            _cabinLight = null;
            _cabinLightEnsuredSortLayerId = int.MinValue;
            _cabinLightTemplateSource = "";
            _loggedCabinLightOnce = false;
            _loggedMissingCabinLightTemplate = false;
            _lastCabinLightOuterRadius = -1f;
        }
    }
}
