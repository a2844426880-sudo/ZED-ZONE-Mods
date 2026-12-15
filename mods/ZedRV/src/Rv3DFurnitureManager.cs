using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LiteNetLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedRV
{
    internal sealed class Rv3DFurnitureManager
    {
        internal const string NET_F3D_PREFIX = "__ZEDRV_F3D__:";
        internal const string RV_FURN_DISMANTLE_BUTTON_NAME = "ZedRV_Dismantle3DFurniture";
        internal const string RV_FURN_UPGRADE_BUTTON_NAME = "ZedRV_Upgrade3DStorage";

        internal const byte BIN_OP_FURN_INV = 2;
        private const byte INV_SUB_FULL_RV = 1;
        private const byte INV_SUB_SINGLE = 2;
        private const byte INV_SUB_REQ_SINGLE = 3;

        public sealed class RvFurnInvNetEntry
        {
            public string Uid { get; set; } = "";
            public RvSavedInventory Inv { get; set; }
            public RvSavedInventory Inv2 { get; set; }
            public RvSavedInventory Inv3 { get; set; }
        }

        public sealed class RvFurnInvNetPacket
        {
            public string RvUid { get; set; } = "";
            public string SenderKey { get; set; } = "";
            public long Seq { get; set; }
            public bool IsAuthoritySync { get; set; }
            public List<RvFurnInvNetEntry> Entries { get; set; } = new List<RvFurnInvNetEntry>();
        }

        internal sealed class LiveFurnEntry
        {
            public RvCabin3DFurnitureItem Data;
            public RvFurn3DSpec Spec;
            public RvFurn3DInstance Inst3D;
            public GameObject AnchorGo;
            public GameObject FootprintGo;
            public InteractObjectData LiveIod;
            public float LastClaimVehAngle = -9999f;
            public GameObject StationGo;
            public TerrainObject StationTo;
            public GameObject LightGo;
            public Light2D LightComp;
            public InventoryData RuntimeInv;
            public ulong LastSyncedInvHash;
            public float LastInvPullReqAt = -10f;
        }

        private readonly RvVehicleAttachment _att;
        private readonly List<LiveFurnEntry> _entries = new List<LiveFurnEntry>(16);
        private readonly Queue<RvCabin3DFurnitureItem> _pendingSpawnQueue = new Queue<RvCabin3DFurnitureItem>(16);
        internal bool HasPendingSpawns => _pendingSpawnQueue.Count > 0;
        private static readonly Dictionary<IntPtr, Rv3DFurnitureManager> _mgrByAnchorPtr = new Dictionary<IntPtr, Rv3DFurnitureManager>(128);
        private static readonly Dictionary<IntPtr, string> _uidByAnchorPtr = new Dictionary<IntPtr, string>(128);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _actFByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(128);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _actTByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(128);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _actUpgradeByAnchorPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>(128);
        private readonly HashSet<IntPtr> _registeredFurnAnchors = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, string> _registeredFurnLabels = new Dictionary<IntPtr, string>();
        private static readonly List<RvVehicleAttachment> _chillScratchRvs = new List<RvVehicleAttachment>(8);
        private static readonly HashSet<string> _clientFurnSyncedRvUids = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> _clientFurnReqCooldown = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<RvCabin3DFurnitureItem>> _pendingClientSnapshots = new Dictionary<string, List<RvCabin3DFurnitureItem>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Dictionary<string, RvFurnInvNetEntry>> _pendingClientInvSnapshots = new Dictionary<string, Dictionary<string, RvFurnInvNetEntry>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> _pendingClientDismantles = new Dictionary<string, float>(StringComparer.Ordinal);
        private static long _invSeqCounter;
        private const float RV_FRIDGE_AGING_RATE = 0.20f;

        internal static void ResetClientSyncState()
        {
            _clientFurnSyncedRvUids.Clear();
            _clientFurnReqCooldown.Clear();
            _pendingClientSnapshots.Clear();
            _pendingClientInvSnapshots.Clear();
            _pendingClientDismantles.Clear();
        }

        private static bool _freeBuildFieldChecked;
        private static System.Reflection.FieldInfo _freeBuildField;

        private float _lastTickTime = -1f;
        private float _nextCondenseCheckAt = -1f;
        private float _nextWorldSaveAt = -1f;
        private float _nextInvPollAt = -1f;
        private static float _lastSucculentUseAt = -999f;
        private float _lastSofaSitHeadingDeg = -9999f;

        internal Rv3DFurnitureManager(RvVehicleAttachment att)
        {
            _att = att;
        }

        internal IReadOnlyList<LiveFurnEntry> Entries => _entries;

        internal static bool IsFurnAnchorObject(GameObject go)
        {
            return go != null && _mgrByAnchorPtr.ContainsKey(go.Pointer);
        }

        internal static bool TryGetAnchorLabel(UnityEngine.Object obj, out string label)
        {
            label = "";
            if (obj == null) return false;
            var go = obj.TryCast<GameObject>();
            if (go == null)
            {
                var c = obj.TryCast<Component>();
                if (c != null) go = c.gameObject;
            }
            if (go == null) return false;
            if (!_mgrByAnchorPtr.TryGetValue(go.Pointer, out var mgr) || mgr == null) return false;
            if (!_uidByAnchorPtr.TryGetValue(go.Pointer, out string uid)) return false;

            var e = mgr.FindEntry(uid);
            if (e == null) return false;
            label = mgr.GetActionLabel(e);
            return !string.IsNullOrEmpty(label);
        }

        internal LiveFurnEntry FindEntry(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Data.Uid, uid, StringComparison.Ordinal))
                    return _entries[i];
            }
            return null;
        }

        internal static Vector2 RotateFurnLocalBp(Vector2 local, int yawStep)
        {
            int y = ((yawStep % 4) + 4) % 4;
            switch (y)
            {
                case 1: return new Vector2(local.y, -local.x);
                case 2: return new Vector2(-local.x, -local.y);
                case 3: return new Vector2(-local.y, local.x);
                default: return local;
            }
        }

        private static Vector2 GetEntryEffectiveCabinBp(LiveFurnEntry e, Rv3DCabinController ctrl, out float floorZ)
        {
            var meta = ctrl.GetMeta();
            float slide = ctrl.SlideOutProgress;
            float effX = e.Data.BpX;
            if (e.Data.Zone == 1) effX -= meta.SlideOutTravelX * (1f - slide);
            else if (e.Data.Zone == 2) effX += meta.SlideOutTravelX * (1f - slide);

            if (e.Data.Zone == 3)
                floorZ = ctrl.GetRoofFloorZAtBpY(e.Data.BpY);
            else if (e.Data.Zone == 1 && meta.SlideOutLeftBounds != null)
                floorZ = meta.SlideOutLeftBounds.FloorZ;
            else if (e.Data.Zone == 2 && meta.SlideOutRightBounds != null)
                floorZ = meta.SlideOutRightBounds.FloorZ;
            else
                floorZ = meta.MainBounds.FloorZ;

            return new Vector2(effX, e.Data.BpY);
        }

        internal static bool IsBedAttrId(int attrId)
        {
            return attrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID ||
                   attrId == RvCatalogAndAssets.FURN_FOLDING_BED_ID ||
                   attrId == RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID;
        }

        internal LiveFurnEntry FindClosestBedForCoSleep(Vector2 playerBp, int zone)
        {
            LiveFurnEntry best = null;
            float bestD2 = float.MaxValue;
            var ctrl = _att?.CabinCtrl;
            bool slideOpen = ctrl != null && ctrl.IsSlideOutPhysicallyOpen;
            bool onRoof = zone == 3;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e == null || !IsBedAttrId(e.Data.AttrId)) continue;
                if (onRoof && e.Data.Zone != 3) continue;
                if (!onRoof && e.Data.Zone == 3) continue;
                if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;
                float dx = e.Data.BpX - playerBp.x;
                float dy = e.Data.BpY - playerBp.y;
                float d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = e;
                }
            }
            return best;
        }

        internal void RefreshAnchorInteractLabel(string uid)
        {
            var e = FindEntry(uid);
            if (e != null) RegisterOrUpdateFurnitureInteract(e);
        }

        internal bool TryGetActivePoseRenderBp(Rv3DCabinController ctrl, out Vector2 bpPos)
        {
            bpPos = Vector2.zero;
            if (ctrl == null || !ctrl.HasActiveFurnPose) return false;
            var e = FindEntry(ctrl.ActiveFurnUid);
            if (e == null) return false;
            bpPos = GetEntryEffectiveCabinBp(e, ctrl, out _);
            return true;
        }

        internal bool ComputeSofaSitWorldPose(
            Rv3DCabinController ctrl,
            LiveFurnEntry sofa,
            out Vector2 worldSeatPos,
            out Vector2 worldLookPos)
        {
            worldSeatPos = Vector2.zero;
            worldLookPos = Vector2.zero;
            if (ctrl == null || sofa == null) return false;

            Vector2 centerBp = GetEntryEffectiveCabinBp(sofa, ctrl, out float floorZ);
            Vector2 seatBp = centerBp + RotateFurnLocalBp(new Vector2(0f, 0.08f), sofa.Data.YawStep);
            Vector2 frontDir = RotateFurnLocalBp(new Vector2(0f, 1f), sofa.Data.YawStep);
            float sitZ = floorZ + 0.16f;
            worldSeatPos = ctrl.CabinBpToWorld2D(new Vector3(seatBp.x, seatBp.y, sitZ), 0);
            worldLookPos = ctrl.CabinBpToWorld2D(new Vector3(seatBp.x + frontDir.x * 1.25f, seatBp.y + frontDir.y * 1.25f, sitZ), 0);
            return true;
        }

        internal bool ComputeBedSleepWorldPose(
            Rv3DCabinController ctrl,
            LiveFurnEntry bed,
            bool isUpper,
            out Vector2 worldBedPos,
            out float angleZ,
            out int vanillaDir)
        {
            worldBedPos = Vector2.zero;
            angleZ = 0f;
            vanillaDir = 0;
            if (ctrl == null || bed == null) return false;

            Vector2 centerBp = GetEntryEffectiveCabinBp(bed, ctrl, out float floorZ);
            float dz = 0.34f;
            if (bed.Data.AttrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
                dz = isUpper ? 0.92f : 0.34f;
            else if (bed.Data.AttrId == RvCatalogAndAssets.FURN_FOLDING_BED_ID)
                dz = 0.36f;

            float sleepZ = floorZ + dz;
            // 三款 3D 床的枕头均位于局部 -X 端；原版人物 transform.position 在脚底，需沿头向反向回退适配脚底锚点
            Vector2 headDirBp = RotateFurnLocalBp(new Vector2(-1f, 0f), bed.Data.YawStep);
            Vector2 headW = ctrl.CabinBpToWorld2D(new Vector3(centerBp.x + headDirBp.x * 0.45f, centerBp.y + headDirBp.y * 0.45f, sleepZ), 0);
            Vector2 footW = ctrl.CabinBpToWorld2D(new Vector3(centerBp.x - headDirBp.x * 0.45f, centerBp.y - headDirBp.y * 0.45f, sleepZ), 0);
            Vector2 bedCenterW = 0.5f * (headW + footW);
            Vector2 headVec2D = headW - footW;
            Vector2 headDirW = headVec2D.sqrMagnitude > 1e-5f ? headVec2D.normalized : Vector2.up;
            float projHalfLen = 0.5f * headVec2D.magnitude;
            float backOff = Mathf.Clamp(projHalfLen * 0.92f, 0.42f, 0.62f);

            worldBedPos = bedCenterW - headDirW * backOff;
            angleZ = Mathf.Atan2(-headDirW.x, headDirW.y) * Mathf.Rad2Deg;
            if (Mathf.Abs(headDirW.x) >= Mathf.Abs(headDirW.y))
                vanillaDir = headDirW.x < 0f ? 2 : 3;
            else
                vanillaDir = 0;
            return true;
        }

        private static void ApplySofaSitVisualAndFacing(HumanCharacterController player, Vector2 seatW, Vector2 lookW, bool applyAnimAndLook)
        {
            if (player == null) return;
            if (applyAnimAndLook)
                player.SuspendRuntimeAnimation(10000f);

            player.transform.position = new Vector3(seatW.x, seatW.y, player.transform.position.z);
            player.transform.eulerAngles = Vector3.zero;
            if (player.spriteParent != null)
                player.spriteParent.localRotation = Quaternion.identity;

            if (!applyAnimAndLook) return;

            Vector2 frontVec = lookW - seatW;
            Vector2 frontDirW = frontVec.sqrMagnitude > 1e-5f ? frontVec.normalized : Vector2.down;
            if (player.spriteParent != null && Mathf.Abs(frontDirW.x) > 0.15f)
            {
                Vector3 sc = player.spriteParent.localScale;
                sc.x = frontDirW.x < 0f ? -Mathf.Abs(sc.x) : Mathf.Abs(sc.x);
                player.spriteParent.localScale = sc;
            }
            player.animator?.SetBool("IsSleeping", false);
            player.animator?.Play("Human_SitOnChair");
            player.LookAtPosition(seatW + frontDirW * 10f, true);
        }

        internal bool ApplyActivePoseTransform(Rv3DCabinController ctrl, HumanCharacterController player)
        {
            if (ctrl == null || player == null || !ctrl.HasActiveFurnPose) return false;
            var e = FindEntry(ctrl.ActiveFurnUid);
            if (e == null || (e.Data.Zone != 0 && e.Data.Zone != 3 && !ctrl.IsSlideOutPhysicallyOpen))
                return false;

            try
            {
                if (player.hasSitReturnPosition) player.hasSitReturnPosition = false;
                if (player.hasSitAnchor) player.hasSitAnchor = false;
            }
            catch { }

            if (ctrl.ActiveFurnPose == CabinFurnPoseMode.Sit)
            {
                if (!ComputeSofaSitWorldPose(ctrl, e, out Vector2 seatW, out Vector2 lookW))
                    return false;

                try
                {
                    if (player.m_rigidbody != null) player.m_rigidbody.velocity = _att?.Vehicle != null ? _att.Vehicle.realVelocity : Vector2.zero;

                    float vehDeg = _att?.Vehicle != null ? _att.Vehicle.transform.eulerAngles.z : 0f;
                    bool needHeadingRefresh = _lastSofaSitHeadingDeg < -9000f || Mathf.Abs(Mathf.DeltaAngle(vehDeg, _lastSofaSitHeadingDeg)) > 25f;
                    if (needHeadingRefresh)
                        _lastSofaSitHeadingDeg = vehDeg;

                    ApplySofaSitVisualAndFacing(player, seatW, lookW, needHeadingRefresh);
                }
                catch { }
                return true;
            }

            if (ctrl.ActiveFurnPose == CabinFurnPoseMode.LoungeLie || ctrl.ActiveFurnPose == CabinFurnPoseMode.FormalSleep)
            {
                if (!ComputeBedSleepWorldPose(ctrl, e, ctrl.ActiveFurnUpper, out Vector2 bedW, out float angleZ, out _))
                    return false;

                player.transform.position = new Vector3(bedW.x, bedW.y, player.transform.position.z);
                player.transform.eulerAngles = new Vector3(0f, 0f, angleZ);
                try
                {
                    if (player.m_rigidbody != null)
                    {
                        player.m_rigidbody.simulated = false;
                        player.m_rigidbody.velocity = Vector2.zero;
                    }
                    if (ctrl.ActiveFurnPose == CabinFurnPoseMode.LoungeLie && player.animator != null)
                    {
                        if (!player.animator.GetBool("IsSleeping"))
                        {
                            player.animator.SetBool("IsSleeping", true);
                            player.SuspendRuntimeAnimation(10000f);
                        }
                    }
                }
                catch { }
                return true;
            }

            return false;
        }

        private void EnterCabinSofaSit(LiveFurnEntry sofa)
        {
            var player = GameController.instance?.playerCharacter;
            var ctrl = _att?.CabinCtrl;
            if (sofa == null || player == null || ctrl == null) return;

            if (ctrl.ActiveFurnPose == CabinFurnPoseMode.Sit &&
                string.Equals(ctrl.ActiveFurnUid, sofa.Data.Uid, StringComparison.Ordinal))
            {
                ctrl.ExitActiveCabinFurnPose(player, restoreStandPos: true, showToast: false);
                return;
            }

            bool alreadyHasStand = ctrl.HasSavedStandPos;
            Vector2 standBp = alreadyHasStand ? ctrl.SavedStandBpPos : ctrl.LocalBpPos;
            int standZ = alreadyHasStand ? ctrl.SavedStandZone : ctrl.LocalZone;
            if (ctrl.HasActiveFurnPose)
                ctrl.ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);

            ctrl.SavedStandBpPos = standBp;
            ctrl.SavedStandZone = standZ;
            ctrl.HasSavedStandPos = true;
            ctrl.ActiveFurnPose = CabinFurnPoseMode.Sit;
            ctrl.ActiveFurnUid = sofa.Data.Uid;
            ctrl.ActiveFurnUpper = false;
            ctrl.PoseEnteredAt = Time.unscaledTime;
            ctrl.LocalBpPos = new Vector2(sofa.Data.BpX, sofa.Data.BpY);
            ctrl.LocalZone = sofa.Data.Zone;

            try
            {
                player.TurnOffLight();
                player.HolsterWeapon(false, true);
                player.holsterWeapon = true;
                player.hasSitReturnPosition = false;
                player.hasSitAnchor = false;
                if (player.m_rigidbody != null)
                    player.m_rigidbody.velocity = _att?.Vehicle != null ? _att.Vehicle.realVelocity : Vector2.zero;
                if (ComputeSofaSitWorldPose(ctrl, sofa, out Vector2 seatW, out Vector2 lookW))
                {
                    ApplySofaSitVisualAndFacing(player, seatW, lookW, applyAnimAndLook: true);
                }
                else
                {
                    player.SuspendRuntimeAnimation(10000f);
                    player.animator?.SetBool("IsSleeping", false);
                    player.animator?.Play("Human_SitOnChair");
                }
            }
            catch { }

            _lastSofaSitHeadingDeg = _att?.Vehicle != null ? _att.Vehicle.transform.eulerAngles.z : 0f;
            RefreshAnchorInteractLabel(sofa.Data.Uid);
            RvManager.ShowToast(RvL10n.L(
                "已坐到卡座沙发上（推方向键 / 按 [Space] / 再按 [F] 起身）。",
                "已坐到卡座沙發上（推方向鍵 / 按 [Space] / 再按 [F] 起身）。",
                "Seated on the dinette sofa (WASD / [Space] / [F] to stand up)."), false);
        }

        private void EnterCabinBedLounge(LiveFurnEntry bed, bool isUpper)
        {
            var player = GameController.instance?.playerCharacter;
            var ctrl = _att?.CabinCtrl;
            if (bed == null || player == null || ctrl == null) return;

            bool alreadyHasStand = ctrl.HasSavedStandPos;
            Vector2 standBp = alreadyHasStand ? ctrl.SavedStandBpPos : ctrl.LocalBpPos;
            int standZ = alreadyHasStand ? ctrl.SavedStandZone : ctrl.LocalZone;
            if (ctrl.HasActiveFurnPose)
                ctrl.ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);

            ctrl.SavedStandBpPos = standBp;
            ctrl.SavedStandZone = standZ;
            ctrl.HasSavedStandPos = true;
            ctrl.ActiveFurnPose = CabinFurnPoseMode.LoungeLie;
            ctrl.ActiveFurnUid = bed.Data.Uid;
            ctrl.ActiveFurnUpper = isUpper;
            ctrl.PoseEnteredAt = Time.unscaledTime;
            ctrl.LocalBpPos = new Vector2(bed.Data.BpX, bed.Data.BpY);
            ctrl.LocalZone = bed.Data.Zone;

            try
            {
                player.TurnOffLight();
                player.HolsterWeapon(false, true);
                player.holsterWeapon = true;
                player.hasSitReturnPosition = false;
                player.hasSitAnchor = false;
                ApplyActivePoseTransform(ctrl, player);
                player.animator?.SetBool("IsSleeping", true);
                player.SuspendRuntimeAnimation(10000f);
            }
            catch { }

            RefreshAnchorInteractLabel(bed.Data.Uid);
            RvManager.ShowToast(RvL10n.L(
                "已躺上房车床铺小憩（不跳时间 · 推方向键或按 [Space] 起身）。",
                "已躺上房車床鋪小憩（不跳時間 · 推方向鍵或按 [Space] 起身）。",
                "Lying on the RV bed (no time skip — WASD / [Space] to get up)."), true);
        }

        internal int CountInverterCabinets()
        {
            int c = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Data.AttrId == RvCatalogAndAssets.FURN_INVERTER_CABINET_ID) c++;
            }
            return c;
        }

        internal static bool IsStorageAttrId(int attrId) =>
            attrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID ||
            attrId == RvCatalogAndAssets.FURN_WALL_LOCKER_ID ||
            attrId == RvCatalogAndAssets.FURN_GUN_CABINET_ID;

        internal static bool IsCraftingStationAttrId(int attrId) =>
            attrId == RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID ||
            attrId == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID;

        internal static bool IsStationUpgraded(RvCabin3DFurnitureItem item) =>
            item != null && IsCraftingStationAttrId(item.AttrId) && item.StorageTier >= 1;

        internal static bool CanUpgradeStationEntry(RvCabin3DFurnitureItem item) =>
            item != null && IsCraftingStationAttrId(item.AttrId) && item.StorageTier < 1;

        internal static bool HasDailyInteract(int attrId) =>
            !RvFurnitureSystem.IsComfortRug(attrId) &&
            attrId != RvCatalogAndAssets.FURN_ROOF_SANDBAG_ID;

        internal static bool IsWallMountedAttrId(int attrId) =>
            attrId == RvCatalogAndAssets.FURN_AMBER_SCONCE_ID ||
            attrId == RvCatalogAndAssets.FURN_MINI_HVAC_ID ||
            attrId == RvCatalogAndAssets.FURN_WALL_LOCKER_ID ||
            attrId == RvCatalogAndAssets.FURN_INVERTER_CABINET_ID;

        internal static float GetWallMountZOffset(RvKind kind) =>
            GetWallMountZOffset(kind, RvCatalogAndAssets.FURN_AMBER_SCONCE_ID);

        internal static float GetWallMountZOffset(RvKind kind, int attrId)
        {
            bool heavy = kind == RvKind.HeavyExpandable;
            switch (attrId)
            {
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    return heavy ? 0.72f : 0.66f;
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    return heavy ? 0.68f : 0.62f;
                default:
                    return heavy ? 0.60f : 0.56f;
            }
        }

        internal static float GetWallMountHalfWidth(int attrId)
        {
            switch (attrId)
            {
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                    return 0.30f;
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    return 0.18f;
                default:
                    return 0.08f;
            }
        }

        internal static float GetWallMountBackplateInset(int attrId)
        {
            switch (attrId)
            {
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    return 0.075f;
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                    return 0.095f;
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    return 0.092f;
                default:
                    return 0.125f;
            }
        }

        internal static Vector3 GetWallMountBaseScale(int attrId)
        {
            switch (attrId)
            {
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    return new Vector3(0.82f, 0.42f, 0.72f);
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                    return new Vector3(0.66f, 0.48f, 0.54f);
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    return new Vector3(0.64f, 0.46f, 0.54f);
                default:
                    return Vector3.one;
            }
        }

        internal static Vector2 GetWallInwardNormalForYaw(int yawStep)
        {
            switch (((yawStep % 4) + 4) % 4)
            {
                case 0: return new Vector2(0f, +1f);
                case 1: return new Vector2(+1f, 0f);
                case 2: return new Vector2(0f, -1f);
                default: return new Vector2(-1f, 0f);
            }
        }

        internal static Vector2 GetWallOutwardNormalForYaw(int yawStep) =>
            -GetWallInwardNormalForYaw(yawStep);

        internal readonly struct RvWallMountSegment
        {
            public readonly int Zone;
            public readonly bool WallAlongY;
            public readonly float FixedCoord;
            public readonly float SegMin;
            public readonly float SegMax;
            public readonly int YawStep;
            public readonly Vector2 InwardNormalBp;

            public RvWallMountSegment(int zone, bool wallAlongY, float fixedCoord, float segMin, float segMax, int yawStep)
            {
                Zone = zone;
                WallAlongY = wallAlongY;
                FixedCoord = fixedCoord;
                SegMin = segMin;
                SegMax = segMax;
                YawStep = yawStep;
                InwardNormalBp = GetWallInwardNormalForYaw(yawStep);
            }
        }

        internal static List<RvWallMountSegment> GetWallMountSegments(RvKind kind, bool slideOutOpen)
        {
            var list = new List<RvWallMountSegment>(18);
            if (kind == RvKind.HeavyExpandable)
            {
                // 主舱实心内壁（严格避让驾驶过道门洞 [-0.45..+0.45]、防弹前窗与壁挂终端 [-1.36..-0.76]、右侧入户门 [-1.38..-0.74] 及双侧拓展开口 [-0.44..+1.28]）
                list.Add(new RvWallMountSegment(0, false, -1.59f, -1.04f, -0.56f, 0));
                list.Add(new RvWallMountSegment(0, false, -1.59f, +0.56f, +1.04f, 0));
                list.Add(new RvWallMountSegment(0, false, +1.75f, -1.04f, +1.04f, 2));
                list.Add(new RvWallMountSegment(0, true, +1.14f, -1.50f, -1.44f, 3));
                list.Add(new RvWallMountSegment(0, true, +1.14f, -0.66f, -0.54f, 3));
                list.Add(new RvWallMountSegment(0, true, +1.14f, +1.38f, +1.65f, 3));
                list.Add(new RvWallMountSegment(0, true, -1.14f, -1.50f, -1.46f, 1));
                list.Add(new RvWallMountSegment(0, true, -1.14f, -0.64f, -0.54f, 1));
                list.Add(new RvWallMountSegment(0, true, -1.14f, +1.38f, +1.65f, 1));

                if (slideOutOpen)
                {
                    // 左拓展舱 (+X) 实墙段（避让外侧观景窗 [-0.02..+0.86]）
                    list.Add(new RvWallMountSegment(1, true, +2.115f, -0.30f, -0.14f, 3));
                    list.Add(new RvWallMountSegment(1, true, +2.115f, +0.98f, +1.14f, 3));
                    list.Add(new RvWallMountSegment(1, false, -0.375f, +1.24f, +1.98f, 0));
                    list.Add(new RvWallMountSegment(1, false, +1.215f, +1.24f, +1.98f, 2));

                    // 右拓展舱 (-X) 实墙段
                    list.Add(new RvWallMountSegment(2, true, -2.115f, -0.30f, -0.14f, 1));
                    list.Add(new RvWallMountSegment(2, true, -2.115f, +0.98f, +1.14f, 1));
                    list.Add(new RvWallMountSegment(2, false, -0.375f, -1.98f, -1.24f, 0));
                    list.Add(new RvWallMountSegment(2, false, +1.215f, -1.98f, -1.24f, 2));
                }
            }
            else
            {
                // 轻型房车实心内壁（避让驾驶过道 [-0.42..+0.42]、车尾窗 [-0.44..+0.44]、左前中控与大窗 [-0.90..+0.59]、右入户门 [-0.98..-0.42]）
                list.Add(new RvWallMountSegment(0, false, -1.08f, -0.86f, -0.52f, 0));
                list.Add(new RvWallMountSegment(0, false, -1.08f, +0.52f, +0.86f, 0));
                list.Add(new RvWallMountSegment(0, false, +2.46f, -0.86f, -0.54f, 2));
                list.Add(new RvWallMountSegment(0, false, +2.46f, +0.54f, +0.86f, 2));
                list.Add(new RvWallMountSegment(0, true, +0.96f, +0.70f, +2.34f, 3));
                list.Add(new RvWallMountSegment(0, true, -0.96f, -0.30f, +2.34f, 1));
            }
            return list;
        }

        internal static bool TrySnapToWallMount(
            RvKind kind,
            bool slideOutOpen,
            Vector2 rawBp,
            float maxSnapDist,
            out Vector2 snappedBp,
            out int snappedYaw,
            out int snappedZone,
            int attrId = RvCatalogAndAssets.FURN_AMBER_SCONCE_ID)
        {
            float halfW = GetWallMountHalfWidth(attrId);
            float inset = GetWallMountBackplateInset(attrId);
            snappedBp = rawBp;
            snappedYaw = 0;
            snappedZone = 0;

            var segs = GetWallMountSegments(kind, slideOutOpen);
            float bestDistSq = maxSnapDist * maxSnapDist;
            bool found = false;

            for (int i = 0; i < segs.Count; i++)
            {
                var seg = segs[i];
                if (seg.SegMax - seg.SegMin < halfW * 2f) continue;

                float minAlong = seg.SegMin + halfW;
                float maxAlong = seg.SegMax - halfW;
                float projAlong = Mathf.Clamp(seg.WallAlongY ? rawBp.y : rawBp.x, minAlong, maxAlong);
                float snapAlong = Mathf.Clamp(Mathf.Round(projAlong / 0.05f) * 0.05f, minAlong, maxAlong);

                Vector2 wallContact = seg.WallAlongY
                    ? new Vector2(seg.FixedCoord, snapAlong)
                    : new Vector2(snapAlong, seg.FixedCoord);
                Vector2 rawProj = seg.WallAlongY
                    ? new Vector2(seg.FixedCoord, projAlong)
                    : new Vector2(projAlong, seg.FixedCoord);
                Vector2 candCenter = wallContact + seg.InwardNormalBp * inset;

                float dWallSq = (rawBp - rawProj).sqrMagnitude;
                float dCenterSq = (rawBp - candCenter).sqrMagnitude;
                float dSq = Mathf.Min(dWallSq, dCenterSq);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    snappedBp = candCenter;
                    snappedYaw = seg.YawStep;
                    snappedZone = seg.Zone;
                    found = true;
                }
            }
            return found;
        }

        internal static bool TryNormalizeWallMountedSconceYaw(RvKind kind, RvCabin3DFurnitureItem item)
        {
            if (item == null || !IsWallMountedAttrId(item.AttrId) || item.Zone == 3)
                return false;

            float inset = GetWallMountBackplateInset(item.AttrId);
            float halfW = GetWallMountHalfWidth(item.AttrId);
            var segs = GetWallMountSegments(kind, slideOutOpen: true);
            for (int i = 0; i < segs.Count; i++)
            {
                var seg = segs[i];
                if (seg.Zone != item.Zone) continue;
                if (seg.SegMax - seg.SegMin < halfW * 2f) continue;
                float expectedFixed = seg.FixedCoord + (seg.WallAlongY ? seg.InwardNormalBp.x : seg.InwardNormalBp.y) * inset;
                float actualFixed = seg.WallAlongY ? item.BpX : item.BpY;
                float actualAlong = seg.WallAlongY ? item.BpY : item.BpX;
                if (Mathf.Abs(actualFixed - expectedFixed) <= 0.16f &&
                    actualAlong >= seg.SegMin - 0.12f && actualAlong <= seg.SegMax + 0.12f)
                {
                    if (((item.YawStep % 4) + 4) % 4 != seg.YawStep)
                        item.YawStep = seg.YawStep;
                    return true;
                }
            }
            return false;
        }

        internal static bool IsEntryMountedOnWall(RvKind kind, RvCabin3DFurnitureItem item)
        {
            if (item == null || !IsWallMountedAttrId(item.AttrId) || item.Zone == 3)
                return false;

            float inset = GetWallMountBackplateInset(item.AttrId);
            float halfW = GetWallMountHalfWidth(item.AttrId);
            int yaw = ((item.YawStep % 4) + 4) % 4;
            var segs = GetWallMountSegments(kind, slideOutOpen: true);
            for (int i = 0; i < segs.Count; i++)
            {
                var seg = segs[i];
                if (seg.Zone != item.Zone || seg.YawStep != yaw) continue;
                if (seg.SegMax - seg.SegMin < halfW * 2f) continue;
                float expectedFixed = seg.FixedCoord + (seg.WallAlongY ? seg.InwardNormalBp.x : seg.InwardNormalBp.y) * inset;
                float actualFixed = seg.WallAlongY ? item.BpX : item.BpY;
                float actualAlong = seg.WallAlongY ? item.BpY : item.BpX;
                if (Mathf.Abs(actualFixed - expectedFixed) <= 0.16f &&
                    actualAlong >= seg.SegMin - 0.12f && actualAlong <= seg.SegMax + 0.12f)
                {
                    return true;
                }
            }
            return false;
        }

        internal static void ComputeFurnitureWorld2DBounds(
            Rv3DCabinController ctrl,
            RvKind kind,
            LiveFurnEntry e,
            float drawBpX,
            float floorZ,
            out Vector2 minW,
            out Vector2 maxW,
            out Vector2 centerW)
        {
            minW = maxW = centerW = Vector2.zero;
            if (ctrl == null || e?.Spec == null) return;

            bool onWall = IsEntryMountedOnWall(kind, e.Data);
            Vector3 wallScale = onWall ? GetWallMountBaseScale(e.Data.AttrId) : Vector3.one;
            float zMin = onWall ? floorZ + GetWallMountZOffset(kind, e.Data.AttrId) + 0.04f : floorZ;
            float zMax = onWall
                ? zMin + Mathf.Clamp(e.Spec.Height * wallScale.z, 0.24f, 0.52f)
                : floorZ + Mathf.Max(0.03f, e.Spec.Height);
            Vector2 rawHe = e.Spec.GetHalfExtents(e.Data.YawStep);
            bool swapped = (((e.Data.YawStep % 4) + 4) % 4) % 2 == 1;
            Vector2 he = onWall
                ? new Vector2(rawHe.x * (swapped ? wallScale.y : wallScale.x), rawHe.y * (swapped ? wallScale.x : wallScale.y))
                : rawHe;
            float x0 = drawBpX - he.x;
            float x1 = drawBpX + he.x;
            float y0 = e.Data.BpY - he.y;
            float y1 = e.Data.BpY + he.y;

            Vector2 first = ctrl.CabinBpToWorld2D(new Vector3(x0, y0, zMin), 0);
            minW = maxW = first;
            for (int ix = 0; ix < 2; ix++)
            {
                float bx = ix == 0 ? x0 : x1;
                for (int iy = 0; iy < 2; iy++)
                {
                    float by = iy == 0 ? y0 : y1;
                    for (int iz = 0; iz < 2; iz++)
                    {
                        float bz = iz == 0 ? zMin : zMax;
                        Vector2 p = ctrl.CabinBpToWorld2D(new Vector3(bx, by, bz), 0);
                        if (p.x < minW.x) minW.x = p.x;
                        if (p.y < minW.y) minW.y = p.y;
                        if (p.x > maxW.x) maxW.x = p.x;
                        if (p.y > maxW.y) maxW.y = p.y;
                    }
                }
            }
            centerW = ctrl.CabinBpToWorld2D(new Vector3(drawBpX, e.Data.BpY, 0.5f * (zMin + zMax)), 0);
        }

        internal static void GetStorageDimensions(int attrId, int tier, out int sizeX, out int sizeY)
        {
            int t = Mathf.Clamp(tier, 0, 3);
            if (attrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID)
            {
                switch (t)
                {
                    case 0: sizeX = 10; sizeY = 14; return;
                    case 1: sizeX = 12; sizeY = 18; return;
                    case 2: sizeX = 12; sizeY = 24; return;
                    default: sizeX = 14; sizeY = 28; return;
                }
            }
            if (attrId == RvCatalogAndAssets.FURN_GUN_CABINET_ID)
            {
                switch (t)
                {
                    case 0: sizeX = 12; sizeY = 16; return;
                    case 1: sizeX = 12; sizeY = 22; return;
                    case 2: sizeX = 14; sizeY = 28; return;
                    default: sizeX = 14; sizeY = 36; return;
                }
            }
            switch (t)
            {
                case 0: sizeX = 10; sizeY = 12; return;
                case 1: sizeX = 12; sizeY = 16; return;
                case 2: sizeX = 12; sizeY = 22; return;
                default: sizeX = 14; sizeY = 28; return;
            }
        }

        internal static string BuildStorageDisplayTitle(RvCabin3DFurnitureItem item)
        {
            if (item == null) return "";
            RvFurnitureSystem.TryGetAnyRvFurnitureMeta(item.AttrId, out string nm, out _, out _, out _);
            string baseName = string.IsNullOrEmpty(item.CustomName) ? nm : item.CustomName;
            int t = Mathf.Clamp(item.StorageTier, 0, 3);
            GetStorageDimensions(item.AttrId, t, out int w, out int h);
            return $"{baseName} [Lv.{t} · {w}×{h}]";
        }

        internal static bool IsDevFreeBuildEnabled()
        {
            if (!_freeBuildFieldChecked)
            {
                _freeBuildFieldChecked = true;
                try
                {
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var ty = asms[i].GetType("ZedDevToolkit.DevCheatState", false);
                        if (ty != null)
                        {
                            _freeBuildField = ty.GetField("FreeBuild", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                            break;
                        }
                    }
                }
                catch { }
            }
            if (_freeBuildField == null) return false;
            try { return (bool)_freeBuildField.GetValue(null); } catch { return false; }
        }

        internal void RebuildAllFromRecord()
        {
            ClearLiveObjectsOnly();
            var rec = _att?.Record;
            var rig = _att?.Rig;
            if (rec == null || rig == null) return;

            rec.Cabin3DFurniture ??= new List<RvCabin3DFurnitureItem>();
            bool migratedLegacy = false;
            for (int i = 0; i < rec.Cabin3DFurniture.Count; i++)
            {
                var f = rec.Cabin3DFurniture[i];
                if (f == null) continue;
                if (f.AttrId == RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID)
                {
                    f.AttrId = RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID;
                    if (f.StorageTier < 1) f.StorageTier = 1;
                    migratedLegacy = true;
                }
                else if (f.AttrId == RvCatalogAndAssets.FURN_ADV_KITCHEN_ID)
                {
                    f.AttrId = RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID;
                    if (f.StorageTier < 1) f.StorageTier = 1;
                    migratedLegacy = true;
                }
                _pendingSpawnQueue.Enqueue(f);
            }
            if (migratedLegacy && !ZedZone.Net.NetworkManager.isClient)
            {
                ZedRVPlugin.LogInfo("已无损自动迁移旧版高阶工作台/厨药台至原位升阶形态（库存完整保留）。");
                RvStatePersistence.SaveCurrentWorld();
            }

            // 首帧立即生成最多 3 件（若本地玩家已在车内或装修，直接全量生成），其余分帧流式加载去卡顿
            bool needImmediate = (_att.CabinCtrl != null && _att.CabinCtrl.IsLocalInsideOrRoof) ||
                                 Rv3DDecorateMode.IsActiveFor(_att.CabinCtrl);
            TickIncrementalSpawn(needImmediate ? int.MaxValue : 3);
        }

        internal void TickIncrementalSpawn(int maxPerFrame = 3)
        {
            if (_pendingSpawnQueue.Count == 0) return;
            int budget = Mathf.Max(1, maxPerFrame);
            int spawned = 0;
            while (_pendingSpawnQueue.Count > 0 && spawned < budget)
            {
                var f = _pendingSpawnQueue.Dequeue();
                if (f == null) continue;
                SpawnSingleEntry(f);
                spawned++;
            }

            if (_pendingSpawnQueue.Count == 0)
            {
                if (_att.CabinCtrl != null)
                    UpdateSlideOutFoldAnimation(Mathf.SmoothStep(0f, 1f, _att.CabinCtrl.SlideOutProgress));
                SyncAllVisualsAndAnchors(_att.CabinCtrl != null && _att.CabinCtrl.IsLocalInsideOrRoof);
                if (_att.CabinCtrl == null || !_att.CabinCtrl.ShouldUseDualLayerNow)
                    RestoreAllRenderersAfterDualPass();
                _att?.MarkRvCameraDirty(4);
            }
        }

        internal void FlushPendingSpawnsImmediately()
        {
            if (_pendingSpawnQueue.Count > 0)
                TickIncrementalSpawn(int.MaxValue);
        }

        internal void UpdateSlideOutFoldAnimation(float slideProgress)
        {
            float clamped = Mathf.Clamp01(slideProgress);
            float foldT = clamped >= 0.995f
                ? 1f
                : (clamped <= 0.82f ? 0.02f : Mathf.Clamp01((clamped - 0.82f) / 0.175f));
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e == null || (e.Data.Zone != 1 && e.Data.Zone != 2)) continue;
                var tf = e.Inst3D?.RootTf;
                if (tf == null) continue;
                Vector3 baseSc = e.Inst3D.BaseScale;
                Vector3 targetScale = clamped >= 0.995f
                    ? baseSc
                    : new Vector3(baseSc.x, Mathf.Max(0.02f, foldT) * baseSc.y, baseSc.z);
                if (tf.localScale != targetScale)
                    tf.localScale = targetScale;
            }
        }

        private void SpawnSingleEntry(RvCabin3DFurnitureItem item)
        {
            if (item == null || !Rv3DMeshBuilder.TryGetFurn3DSpec(item.AttrId, out var spec))
                return;

            var rig = _att.Rig;
            var meta = _att.CabinCtrl != null ? _att.CabinCtrl.GetMeta() : Rv3DMeshBuilder.BuildCabinMetaForKind(_att.Kind);

            Transform parentTf = rig.FurnitureRootTf;
            float bpLocalX = item.BpX;
            float floorZ = meta.MainBounds.FloorZ;

            if (item.Zone == 1 && rig.SlideOutLeftTf != null && meta.HasSlideOut)
            {
                parentTf = rig.SlideOutLeftTf;
                bpLocalX = item.BpX - meta.SlideOutTravelX;
                floorZ = meta.SlideOutLeftBounds != null ? meta.SlideOutLeftBounds.FloorZ : meta.MainBounds.FloorZ;
            }
            else if (item.Zone == 2 && rig.SlideOutRightTf != null && meta.HasSlideOut)
            {
                parentTf = rig.SlideOutRightTf;
                bpLocalX = item.BpX + meta.SlideOutTravelX;
                floorZ = meta.SlideOutRightBounds != null ? meta.SlideOutRightBounds.FloorZ : meta.MainBounds.FloorZ;
            }
            else if (item.Zone == 3 && rig.RoofDeckFurnitureRootTf != null)
            {
                parentTf = rig.RoofDeckFurnitureRootTf;
                floorZ = _att.CabinCtrl != null ? _att.CabinCtrl.GetRoofFloorZAtBpY(item.BpY) : meta.RoofDeckBounds.FloorZ;
            }

            if (parentTf == null) return;

            int renderLayer = _att.Vehicle?.vehicleCamera != null ? 19 : 0;
            if (rig.OrientTf != null) renderLayer = rig.OrientTf.gameObject.layer;

            TryNormalizeWallMountedSconceYaw(_att.Kind, item);
            bool onWall = IsEntryMountedOnWall(_att.Kind, item);
            Vector3? wallScale = onWall ? GetWallMountBaseScale(item.AttrId) : (Vector3?)null;
            var inst = Rv3DMeshBuilder.SpawnFurniture3DInstance(
                item.AttrId,
                parentTf,
                renderLayer,
                false,
                true,
                wallScale,
                upgradedStation: IsStationUpgraded(item));
            if (inst == null) return;

            float baseZ = onWall
                ? floorZ + GetWallMountZOffset(_att.Kind, item.AttrId)
                : floorZ;
            inst.RootTf.localPosition = Rv3DMeshBuilder.MapPointBpToUnity(new Vector3(bpLocalX, item.BpY, baseZ));
            inst.SetYawStep(item.YawStep);
            inst.SetSearchlightYawStep(item.SearchlightYawStep);

            GameObject anchorGo = null;
            GameObject footprintGo = null;
            if (HasDailyInteract(item.AttrId))
            {
                anchorGo = new GameObject($"ZedRV_F3DAnchor_{item.AttrId}");
                anchorGo.hideFlags = HideFlags.HideAndDontSave;
                anchorGo.SetActive(false);
                _mgrByAnchorPtr[anchorGo.Pointer] = this;
                _uidByAnchorPtr[anchorGo.Pointer] = item.Uid;

                footprintGo = new GameObject($"ZedRV_F3DFoot_{item.AttrId}");
                footprintGo.hideFlags = HideFlags.HideAndDontSave;
                footprintGo.SetActive(false);
            }

            InventoryData rtInv = null;
            if (IsStorageAttrId(item.AttrId))
            {
                item.StorageTier = Mathf.Clamp(item.StorageTier, 0, 3);
                GetStorageDimensions(item.AttrId, item.StorageTier, out int wantW, out int wantH);
                rtInv = new InventoryData
                {
                    inventorySizeX = wantW,
                    inventorySizeY = wantH,
                    inventoryTitleName = BuildStorageDisplayTitle(item),
                };
                if (item.Inv != null) RvStatePersistence.ExportInventoryToRuntime(rtInv, item.Inv);
                if (rtInv.inventorySizeX < wantW) rtInv.inventorySizeX = wantW;
                if (rtInv.inventorySizeY < wantH) rtInv.inventorySizeY = wantH;
                rtInv.inventoryTitleName = BuildStorageDisplayTitle(item);
                rtInv.SetOccupyDataDirty();
            }

            GameObject stationGo = null;
            TerrainObject stationTo = null;
            if (IsCraftingStationAttrId(item.AttrId))
            {
                try
                {
                    stationGo = new GameObject($"ZedRV_3DStation_{item.Uid}");
                    stationGo.hideFlags = HideFlags.HideAndDontSave;
                    stationGo.SetActive(false);
                    stationGo.transform.position = anchorGo != null
                        ? new Vector3(anchorGo.transform.position.x, anchorGo.transform.position.y, 0f)
                        : Vector3.zero;

                    stationTo = stationGo.AddComponent<TerrainObject>();
                    stationTo.enabled = false;
                    var tod = new TerrainObjectData(item.AttrId)
                    {
                        terrainObejctGUID = $"ZedRV_3DStation_{item.Uid}",
                        isPlayerBuilt = true,
                        craftFinishFlag = true,
                        initFlag = true,
                    };
                    stationTo.objectData = tod;
                    try { stationTo.attr = GameController.instance?.GetTerrainObjectAttrById(item.AttrId); } catch { }
                    try { CraftPanel.EnsureStationInventories(stationTo); } catch { }
                    if (tod.inventoryData == null) tod.inventoryData = new InventoryData { inventorySizeX = 8, inventorySizeY = 6 };
                    if (tod.inventoryData2 == null) tod.inventoryData2 = new InventoryData { inventorySizeX = 6, inventorySizeY = 4 };
                    if (tod.inventoryData3 == null) tod.inventoryData3 = new InventoryData { inventorySizeX = 8, inventorySizeY = 6, rejectQuickTransfer = true };

                    void RestoreStationInv(InventoryData target, RvSavedInventory saved)
                    {
                        if (target == null || saved == null) return;
                        int ow = target.inventorySizeX;
                        int oh = target.inventorySizeY;
                        RvStatePersistence.ExportInventoryToRuntime(target, saved);
                        if (target.inventorySizeX < ow) target.inventorySizeX = ow;
                        if (target.inventorySizeY < oh) target.inventorySizeY = oh;
                        target.SetOccupyDataDirty();
                    }
                    RestoreStationInv(tod.inventoryData, item.Inv);
                    RestoreStationInv(tod.inventoryData2, item.Inv2);
                    RestoreStationInv(tod.inventoryData3, item.Inv3);
                }
                catch (Exception ex)
                {
                    ZedRVPlugin.LogWarn("初始化 3D 制造台工作台宿主异常: " + ex.Message);
                }
            }

            var entry = new LiveFurnEntry
            {
                Data = item,
                Spec = spec,
                Inst3D = inst,
                AnchorGo = anchorGo,
                FootprintGo = footprintGo,
                StationGo = stationGo,
                StationTo = stationTo,
                RuntimeInv = rtInv,
            };

            if (item.AttrId == RvCatalogAndAssets.FURN_AMBER_SCONCE_ID ||
                item.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID)
            {
                SetupEntryLight2D(entry);
            }

            if (_att != null && !string.IsNullOrEmpty(_att.RvUid) &&
                _pendingClientInvSnapshots.TryGetValue(_att.RvUid, out var pendingMap) &&
                pendingMap != null && !string.IsNullOrEmpty(item.Uid) &&
                pendingMap.TryGetValue(item.Uid, out var pendingEntry))
            {
                pendingMap.Remove(item.Uid);
                if (pendingMap.Count == 0) _pendingClientInvSnapshots.Remove(_att.RvUid);
                ApplyRemoteInventoryToEntry(entry, pendingEntry, refreshPanels: false);
            }

            entry.LastSyncedInvHash = ComputeEntryInventoryHash(entry);
            _entries.Add(entry);
        }

        private void SetupEntryLight2D(LiveFurnEntry e)
        {
            if (e == null || e.LightComp != null) return;
            try
            {
                var p = GameController.instance?.playerCharacter;
                var l2d = Rv3DCabinController.InstantiateSafePointLight2D(
                    p, _att?.Vehicle, $"ZedRV_F3DLight_{e.Data.AttrId}", out var lGo, out _);
                if (lGo == null || l2d == null) return; // 模板灯尚未就绪时暂不裸建，等待 Tick 延迟补建

                int playerSortLayerId = p?.foot1SR != null ? p.foot1SR.sortingLayerID : 0;
                l2d.m_ApplyToSortingLayers = Rv3DCabinController.BuildCabinLightSortingLayers(playerSortLayerId, l2d.m_ApplyToSortingLayers);

                if (l2d.m_ApplyToSortingLayers == null || l2d.m_ApplyToSortingLayers.Length == 0)
                {
                    UnityEngine.Object.Destroy(lGo);
                    return;
                }

                l2d.lightCookieSprite = null;
                l2d.lightType = Light2D.LightType.Point;
                if (e.Data.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID)
                {
                    l2d.color = new Color(1.0f, 0.96f, 0.85f, 1f);
                    l2d.intensity = 1.65f;
                    l2d.pointLightInnerRadius = 1.2f;
                    l2d.pointLightOuterRadius = 19.5f;
                    l2d.pointLightInnerAngle = 36f;
                    l2d.pointLightOuterAngle = 62f;
                }
                else
                {
                    l2d.shadowsEnabled = false;
                    l2d.shadowIntensity = 0f;
                    l2d.volumetricEnabled = false;
                    l2d.volumeIntensityEnabled = false;
                    l2d.volumeIntensity = 0f;
                    l2d.falloffIntensity = 0.50f;
                    l2d.color = new Color(1.0f, 0.78f, 0.48f, 1f);
                    l2d.intensity = 0.62f;
                    l2d.pointLightInnerRadius = 0.45f;
                    l2d.pointLightOuterRadius = 3.8f;
                    l2d.pointLightInnerAngle = 360f;
                    l2d.pointLightOuterAngle = 360f;
                }
                e.LightGo = lGo;
                e.LightComp = l2d;
                SyncEntryLightVisual(e);
                if (lGo.activeSelf && l2d.enabled)
                {
                    try
                    {
                        l2d.MarkForUpdate();
                        l2d.UpdateMesh(true);
                        l2d.UpdateBoundingSphere();
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn($"创建 3D 家具光源失败 ({e.Data.AttrId}): {ex.Message}");
            }
        }

        private void SyncEntryLightVisual(LiveFurnEntry e)
        {
            if (e?.LightGo == null || e.LightComp == null) return;
            var layers = e.LightComp.m_ApplyToSortingLayers;
            if (layers == null || layers.Length == 0)
            {
                if (e.LightGo.activeSelf) e.LightGo.SetActive(false);
                e.LightComp.enabled = false;
                return;
            }
            bool slideStowed = (e.Data.Zone == 1 || e.Data.Zone == 2) &&
                               (_att?.CabinCtrl == null || _att.CabinCtrl.SlideOutProgress < 0.82f);
            if (slideStowed)
            {
                if (e.LightGo.activeSelf) e.LightGo.SetActive(false);
                e.LightComp.enabled = false;
                return;
            }
            bool insideOpen = _att.CabinCtrl != null &&
                (_att.CabinCtrl.IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(_att.CabinCtrl) && !Rv3DDecorateMode.IsRoofModeActive));
            bool powerOk = _att.Record == null || _att.Record.BatteryWh > 0.5f;
            bool active;
            if (e.Data.AttrId == RvCatalogAndAssets.FURN_AMBER_SCONCE_ID)
            {
                // 壁灯仅在开着且玩家掀顶查看舱内时亮起，闭顶离舱不穿帮透光
                active = e.Data.SwitchOn && powerOk && insideOpen;
            }
            else
            {
                active = e.Data.SwitchOn && powerOk;
            }
            bool turnedOnNow = active && (!e.LightGo.activeSelf || !e.LightComp.enabled);
            if (e.LightGo.activeSelf != active) e.LightGo.SetActive(active);
            e.LightComp.enabled = active;
            if (turnedOnNow)
            {
                try
                {
                    e.LightComp.MarkForUpdate();
                    e.LightComp.UpdateMesh(true);
                    e.LightComp.UpdateBoundingSphere();
                }
                catch { }
            }
        }

        internal int CountSlideOutFurniture()
        {
            int cnt = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                int z = _entries[i].Data.Zone;
                if (z == 1 || z == 2) cnt++;
            }
            return cnt;
        }

        internal void FlushAllRuntimeInventoriesToRecord()
        {
            FlushPendingSpawnsImmediately();
            bool fridgePowered = _att?.Record != null && _att.Record.BatteryWh > 1f;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID && e.RuntimeInv != null)
                {
                    TickSingleFridgeRefrigeration(e, fridgePowered);
                }
                if (e.RuntimeInv != null)
                {
                    e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(e.RuntimeInv);
                }
                else if (e.StationTo?.objectData != null)
                {
                    var tod = e.StationTo.objectData;
                    e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData);
                    e.Data.Inv2 = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData2);
                    e.Data.Inv3 = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData3);
                }
            }
        }

        internal void CollectStorageContainersForExternalBridge(
            List<string> outKeys,
            List<string> outTitles,
            List<InventoryData> outInventories,
            List<bool> outIsFridge,
            List<bool> outIsPowered)
        {
            if (outKeys == null || outTitles == null || outInventories == null || outIsFridge == null || outIsPowered == null)
                return;

            FlushPendingSpawnsImmediately();
            bool slideOpen = _att?.CabinCtrl != null && _att.CabinCtrl.IsSlideOutPhysicallyOpen;
            bool fridgePowered = _att?.Record != null && _att.Record.BatteryWh > 1f;
            string rvUid = _att != null ? (_att.RvUid ?? "") : "";

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e == null || e.Data == null || e.RuntimeInv == null) continue;
                if (!IsStorageAttrId(e.Data.AttrId)) continue;
                if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;

                bool isFridge = (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID);
                if (isFridge)
                {
                    TickSingleFridgeRefrigeration(e, fridgePowered);
                }

                outKeys.Add(RvAeTerminalBridge.RV3D_KEY_PREFIX + rvUid + "_" + (e.Data.Uid ?? i.ToString()));
                outTitles.Add(BuildStorageDisplayTitle(e.Data));
                outInventories.Add(e.RuntimeInv);
                outIsFridge.Add(isFridge);
                outIsPowered.Add(isFridge && fridgePowered);
            }
        }

        internal void NotifyExternalStorageModified(string furnUid)
        {
            bool fridgePowered = _att?.Record != null && _att.Record.BatteryWh > 1f;
            var e = !string.IsNullOrEmpty(furnUid) ? FindEntry(furnUid) : null;
            if (e != null && e.Data != null && e.RuntimeInv != null)
            {
                if (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID)
                    TickSingleFridgeRefrigeration(e, fridgePowered);
                try
                {
                    e.RuntimeInv.SetOccupyDataDirty();
                    e.RuntimeInv.RefreshTotalItemWeight();
                }
                catch { }
                e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(e.RuntimeInv);
                e.LastSyncedInvHash = ComputeEntryInventoryHash(e);
                float targetAt = Time.unscaledTime + 0.8f;
                if (_nextWorldSaveAt < 0f || targetAt < _nextWorldSaveAt)
                    _nextWorldSaveAt = targetAt;
                BroadcastSingleEntryInventory(e, isAuthoritySync: ZedRvDirectNet.IsHost());
                return;
            }

            FlushAllRuntimeInventoriesToRecord();
            RvStatePersistence.SaveCurrentWorld();
        }

        internal void NotifyRuntimeContainerMutated(string furnUid, bool immediateBroadcast = true)
        {
            if (string.IsNullOrEmpty(furnUid)) return;
            var e = FindEntry(furnUid);
            if (e == null || e.Data == null) return;
            if (e.RuntimeInv != null)
            {
                try
                {
                    e.RuntimeInv.SetOccupyDataDirty();
                    e.RuntimeInv.RefreshTotalItemWeight();
                }
                catch { }
                e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(e.RuntimeInv);
            }
            ulong newHash = ComputeEntryInventoryHash(e);
            if (newHash != e.LastSyncedInvHash && immediateBroadcast)
            {
                e.LastSyncedInvHash = newHash;
                BroadcastSingleEntryInventory(e, isAuthoritySync: ZedRvDirectNet.IsHost());
            }
            float targetAt = Time.unscaledTime + 1.2f;
            if (_nextWorldSaveAt < 0f || targetAt < _nextWorldSaveAt)
                _nextWorldSaveAt = targetAt;
        }

        internal void CollectTurretAmmoInventories(List<InventoryData> outInvs, List<string> outFurnUids)
        {
            if (outInvs == null || outFurnUids == null) return;
            FlushPendingSpawnsImmediately();
            var ctrl = _att?.CabinCtrl;
            bool slideOpen = ctrl != null && ctrl.IsSlideOutPhysicallyOpen;

            // 先优先枪柜，再吊柜（拓展舱闭合时跳过折叠区）
            for (int pass = 0; pass < 2; pass++)
            {
                int targetAttr = pass == 0
                    ? RvCatalogAndAssets.FURN_GUN_CABINET_ID
                    : RvCatalogAndAssets.FURN_WALL_LOCKER_ID;
                for (int i = 0; i < _entries.Count; i++)
                {
                    var e = _entries[i];
                    if (e?.Data == null || e.RuntimeInv == null) continue;
                    if (e.Data.AttrId != targetAttr) continue;
                    if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;
                    outInvs.Add(e.RuntimeInv);
                    outFurnUids.Add(e.Data.Uid ?? "");
                }
            }
        }

        internal static void AppendLocalRvInventoriesToList(Il2CppSystem.Collections.Generic.List<InventoryData> targetList)
        {
            if (targetList == null) return;
            var rv = RvManager.LocalPlayerCurrentRv;
            if (rv == null || rv.CabinCtrl == null || !rv.CabinCtrl.IsLocalInsideCabin) return;

            var existing = new HashSet<IntPtr>();
            for (int i = 0; i < targetList.Count; i++)
            {
                if (targetList[i] != null) existing.Add(targetList[i].Pointer);
            }

            var mgr = rv.FurnitureMgr;
            if (mgr != null)
            {
                bool slideOpen = rv.CabinCtrl.IsSlideOutPhysicallyOpen;
                for (int i = 0; i < mgr._entries.Count; i++)
                {
                    var e = mgr._entries[i];
                    if (e?.RuntimeInv == null) continue;
                    if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;
                    if (existing.Add(e.RuntimeInv.Pointer))
                        targetList.Add(e.RuntimeInv);
                }
            }

            var trunk = rv.Vehicle?.vehicleData?.inventoryData;
            if (trunk != null && existing.Add(trunk.Pointer))
                targetList.Add(trunk);
        }

        internal void SyncAllVisualsAndAnchors(bool playerInCabinOrRoof)
        {
            var im = InteractManager.instance;
            var ctrl = _att?.CabinCtrl;
            bool slideOpen = ctrl != null && ctrl.IsSlideOutPhysicallyOpen;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.LightComp == null && (e.Data.AttrId == RvCatalogAndAssets.FURN_AMBER_SCONCE_ID || e.Data.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID))
                    SetupEntryLight2D(e);
                SyncEntryLightVisual(e);
                if (e.AnchorGo == null) continue;

                bool zoneAccessible = e.Data.Zone == 0 || e.Data.Zone == 3 || ((e.Data.Zone == 1 || e.Data.Zone == 2) && slideOpen);
                bool canShowAnchor = HasDailyInteract(e.Data.AttrId) && playerInCabinOrRoof && zoneAccessible &&
                    ((ctrl.IsLocalOnRoofDeck && e.Data.Zone == 3) || (!ctrl.IsLocalOnRoofDeck && e.Data.Zone != 3));

                if (!canShowAnchor)
                {
                    if (e.AnchorGo.activeSelf || _registeredFurnAnchors.Contains(e.AnchorGo.Pointer))
                    {
                        try { im?.RemoveInteract(e.AnchorGo); } catch { }
                        _registeredFurnAnchors.Remove(e.AnchorGo.Pointer);
                        _registeredFurnLabels.Remove(e.AnchorGo.Pointer);
                        e.LiveIod = null;
                        if (e.AnchorGo.activeSelf) e.AnchorGo.SetActive(false);
                    }
                    if (e.FootprintGo != null && e.FootprintGo.activeSelf)
                        e.FootprintGo.SetActive(false);
                    continue;
                }

                if (!e.AnchorGo.activeSelf) e.AnchorGo.SetActive(true);
                if (e.FootprintGo != null && !e.FootprintGo.activeSelf) e.FootprintGo.SetActive(true);
                if (ctrl != null)
                {
                    var meta = ctrl.GetMeta();
                    Vector2 effBp = GetEntryEffectiveCabinBp(e, ctrl, out float floorZ);
                    bool onWall = IsEntryMountedOnWall(_att.Kind, e.Data);
                    float mountBottomZ = onWall ? floorZ + GetWallMountZOffset(_att.Kind, e.Data.AttrId) : floorZ;
                    float visualOffZ;
                    if (onWall)
                    {
                        switch (e.Data.AttrId)
                        {
                            case RvCatalogAndAssets.FURN_MINI_HVAC_ID: visualOffZ = 0.26f; break;
                            case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                            case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID: visualOffZ = 0.22f; break;
                            default: visualOffZ = 0.21f; break;
                        }
                    }
                    else
                    {
                        visualOffZ = Mathf.Clamp(e.Spec != null ? e.Spec.Height * 0.48f : 0.30f, 0.08f, 0.52f);
                    }
                    Vector2 footWp = ctrl.CabinBpToWorld2D(new Vector3(effBp.x, effBp.y, floorZ), 0);
                    Vector2 anchorWp = ctrl.CabinBpToWorld2D(new Vector3(effBp.x, effBp.y, mountBottomZ + visualOffZ), 0);
                    e.AnchorGo.transform.position = new Vector3(anchorWp.x, anchorWp.y, 0f);
                    if (e.FootprintGo != null)
                        e.FootprintGo.transform.position = new Vector3(footWp.x, footWp.y, 0f);
                    e.LastClaimVehAngle = -9999f;
                }
                RegisterOrUpdateFurnitureInteract(e);
            }
            if (ctrl == null || !ctrl.ShouldUseDualLayerNow)
                RestoreAllRenderersAfterDualPass();
        }

        private static Vector2 ComputeInitialClaimHalfExtent(LiveFurnEntry e, RvKind kind)
        {
            if (e?.Spec == null) return new Vector2(0.45f, 0.45f);
            if (IsEntryMountedOnWall(kind, e.Data))
            {
                switch (e.Data.AttrId)
                {
                    case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                        return new Vector2(0.42f, 0.36f);
                    case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                        return new Vector2(0.36f, 0.36f);
                    default:
                        return new Vector2(0.36f, 0.38f);
                }
            }
            Vector2 he = e.Spec.GetHalfExtents(e.Data.YawStep);
            float baseW = Mathf.Clamp(Mathf.Max(he.x, he.y) * 1.15f, 0.38f, 0.72f);
            float baseH = Mathf.Clamp((Mathf.Min(he.x, he.y) + e.Spec.Height * 0.45f) * 0.95f, 0.38f, 0.72f);
            return new Vector2(baseW, baseH);
        }

        private void RegisterOrUpdateFurnitureInteract(LiveFurnEntry e)
        {
            var im = InteractManager.instance;
            if (im == null || e?.AnchorGo == null) return;

            IntPtr ptr = e.AnchorGo.Pointer;
            if (!HasDailyInteract(e.Data.AttrId))
            {
                try { im.RemoveInteract(e.AnchorGo); } catch { }
                _registeredFurnAnchors.Remove(ptr);
                _registeredFurnLabels.Remove(ptr);
                e.LiveIod = null;
                if (e.AnchorGo.activeSelf) e.AnchorGo.SetActive(false);
                if (e.FootprintGo != null && e.FootprintGo.activeSelf) e.FootprintGo.SetActive(false);
                return;
            }
            string curLabel = GetActionLabel(e);
            bool canStorageUpg = IsStorageAttrId(e.Data.AttrId) && e.Data.StorageTier < 3;
            bool canStationUpg = CanUpgradeStationEntry(e.Data);
            bool canUpg = canStorageUpg || canStationUpg;
            string upgLabel = "";
            if (canStorageUpg)
            {
                int nextTier = e.Data.StorageTier + 1;
                GetStorageDimensions(e.Data.AttrId, nextTier, out int nw, out int nh);
                upgLabel = RvL10n.L(
                    $"扩容储物空间 (Lv.{e.Data.StorageTier}→Lv.{nextTier}: {nw}×{nh})",
                    $"擴容儲物空間 (Lv.{e.Data.StorageTier}→Lv.{nextTier}: {nw}×{nh})",
                    $"Expand Storage (Lv.{e.Data.StorageTier}→Lv.{nextTier}: {nw}x{nh})");
            }
            else if (canStationUpg)
            {
                upgLabel = e.Data.AttrId == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                    ? RvL10n.L("原地升级：重工精密集成工作台 (六合一)", "原地升級：重工精密集成工作檯 (六合一)", "Upgrade In-Place: Multi-Lathe Bench (6-in-1)")
                    : RvL10n.L("原地升级：全能生化厨药集成台 (四合一)", "原地升級：全能生化廚藥集成檯 (四合一)", "Upgrade In-Place: Bio-Chem & Culinary Station (4-in-1)");
            }
            bool isBed = e.Data.AttrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID ||
                         e.Data.AttrId == RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID ||
                         e.Data.AttrId == RvCatalogAndAssets.FURN_FOLDING_BED_ID;
            bool isRespawnBound = isBed && _att != null && RvRespawnAnchorSystem.IsBedBoundForLocal(_att.RvUid, e.Data.Uid);
            bool sittingHere = e.Data.AttrId == RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID &&
                _att?.CabinCtrl != null &&
                _att.CabinCtrl.ActiveFurnPose == CabinFurnPoseMode.Sit &&
                string.Equals(_att.CabinCtrl.ActiveFurnUid, e.Data.Uid, StringComparison.Ordinal);
            string stateKey = curLabel + "|" + upgLabel + "|" + (sittingHere ? "SIT1" : "SIT0") + (isBed ? (isRespawnBound ? "|RSP1" : "|RSP0") : "");
            if (_registeredFurnAnchors.Contains(ptr) &&
                _registeredFurnLabels.TryGetValue(ptr, out string prevLbl) &&
                string.Equals(prevLbl, stateKey, StringComparison.Ordinal))
            {
                return;
            }

            Vector2 initClaim = ComputeInitialClaimHalfExtent(e, _att != null ? _att.Kind : RvKind.LightCamper);
            var iod = new InteractObjectData();
            iod.interactObject = e.AnchorGo;
            iod.interactType = InteractType.TerrainObject;
            iod.interactRange = 1.85f;
            iod.cursorClaimHalfExtent = initClaim;
            iod.mouseInteractRange = Mathf.Max(1.45f, initClaim.magnitude + 0.35f);
            iod.maxPlayerInteractRange = 2.65f;
            if (e.FootprintGo != null)
                iod.footprintAnchor = e.FootprintGo.transform;
            iod.inSightInteractFlag = false;
            iod.beatsCorpse = true;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

            string fBtn = RvManager.GetInteractButtonName();
            LiveFurnEntry cap = e;
            if (e.Data.AttrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
            {
                var idTop = new InteractData
                {
                    interactButtonName = fBtn,
                    interactStr = RvL10n.L("睡双层床上铺", "睡雙層床上鋪", "Sleep in Top Bunk"),
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OpenBunkMenu(cap, true)),
                };
                var idLow = new InteractData
                {
                    interactButtonName = RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME,
                    interactStr = RvL10n.L("睡双层床下铺", "睡雙層床下鋪", "Sleep in Bottom Bunk"),
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OpenBunkMenu(cap, false)),
                };
                _actFByAnchorPtr[ptr] = idTop.interactAction;
                _actTByAnchorPtr[ptr] = idLow.interactAction;
                iod.interactDataList.Add(idTop);
                iod.interactDataList.Add(idLow);
            }
            else if (e.Data.AttrId == RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID)
            {
                var idSit = new InteractData
                {
                    interactButtonName = fBtn,
                    interactStr = curLabel,
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => EnterCabinSofaSit(cap)),
                };
                var idBed = new InteractData
                {
                    interactButtonName = RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME,
                    interactStr = RvL10n.L("在沙发床上睡觉", "在沙發床上睡覺", "Sleep on Sofa Bed"),
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OpenBedMenu(cap, allowLounge: true, isUpperBunk: false)),
                };
                _actFByAnchorPtr[ptr] = idSit.interactAction;
                _actTByAnchorPtr[ptr] = idBed.interactAction;
                iod.interactDataList.Add(idSit);
                iod.interactDataList.Add(idBed);
            }
            else
            {
                var idMain = new InteractData
                {
                    interactButtonName = fBtn,
                    interactStr = curLabel,
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OnInteractFurniture(cap)),
                };
                _actFByAnchorPtr[ptr] = idMain.interactAction;
                iod.interactDataList.Add(idMain);
            }

            if (canUpg)
            {
                bool stationMode = canStationUpg;
                var idUpg = new InteractData
                {
                    interactButtonName = RV_FURN_UPGRADE_BUTTON_NAME,
                    interactStr = upgLabel,
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ =>
                    {
                        if (stationMode) OpenStationUpgradeMenu(cap);
                        else OpenStorageUpgradeMenu(cap);
                    }),
                };
                _actUpgradeByAnchorPtr[ptr] = idUpg.interactAction;
                iod.interactDataList.Add(idUpg);
            }

            if (isBed)
            {
                string rspLabel = isRespawnBound
                    ? RvL10n.L("取消房车重生点 (已绑定)", "取消房車重生點 (已綁定)", "Clear RV Respawn Point (Active)")
                    : RvL10n.L("设为房车重生点", "設為房車重生點", "Set RV Respawn Point");
                var idRsp = new InteractData
                {
                    interactButtonName = RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME,
                    interactStr = rspLabel,
                    holdingTime = 0f,
                    interactObjectTemp = e.AnchorGo,
                    interactAction = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ =>
                    {
                        RvRespawnAnchorSystem.ToggleLocalBedRespawn(_att, cap.Data.Uid);
                        _registeredFurnLabels.Remove(ptr);
                        SyncAllVisualsAndAnchors(_att?.CabinCtrl != null && _att.CabinCtrl.IsLocalInsideOrRoof);
                    }),
                };
                iod.interactDataList.Add(idRsp);
            }

            try { im.RemoveInteract(e.AnchorGo); } catch { }
            try { im.AddInteractObjectData(iod); } catch { }
            e.LiveIod = iod;
            e.LastClaimVehAngle = -9999f;
            _registeredFurnAnchors.Add(ptr);
            _registeredFurnLabels[ptr] = stateKey;
        }

        private string GetActionLabel(LiveFurnEntry e)
        {
            if (e == null) return "";
            RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string name, out _, out _, out _);
            bool upgraded = IsStationUpgraded(e.Data);
            switch (e.Data.AttrId)
            {
                case RvCatalogAndAssets.BUNK_BED_ATTR_ID:
                    return RvL10n.L("睡双层床上铺", "睡雙層床上鋪", "Sleep in Top Bunk");
                case RvCatalogAndAssets.FURN_FOLDING_BED_ID:
                    return RvL10n.L("睡折叠床", "睡折疊床", "Sleep in Folding Bed");
                case RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID:
                {
                    var ctrl = _att?.CabinCtrl;
                    bool sittingHere = ctrl != null &&
                        ctrl.ActiveFurnPose == CabinFurnPoseMode.Sit &&
                        string.Equals(ctrl.ActiveFurnUid, e.Data.Uid, StringComparison.Ordinal);
                    return sittingHere
                        ? RvL10n.L("从沙发起身", "從沙發起身", "Stand Up from Sofa")
                        : RvL10n.L("坐到沙发上", "坐到沙發上", "Sit on Sofa");
                }
                case RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID:
                    return upgraded
                        ? RvL10n.L("打开四合一厨药台 (烹饪/制药/化工/罐头)", "打開四合一廚藥檯 (烹飪/製藥/化工/罐頭)", "Open 4-in-1 Station (Cook/Med/Chem/Can)")
                        : RvL10n.L("打开房车烹饪灶台", "打開房車烹飪灶台", "Use RV Kitchenette");
                case RvCatalogAndAssets.FURN_MINI_FRIDGE_ID:
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                case RvCatalogAndAssets.FURN_GUN_CABINET_ID:
                    return BuildStorageDisplayTitle(e.Data);
                case RvCatalogAndAssets.FURN_WATER_PURIFIER_ID:
                    return $"{name} ({e.Data.WaterLiters:0.0}L)";
                case RvCatalogAndAssets.FURN_SUCCULENT_POT_ID:
                    return RvL10n.L("照料多肉盆栽 (+心情)", "照料多肉盆栽 (+心情)", "Tend Succulent (+Sanity)");
                case RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID:
                    return upgraded
                        ? RvL10n.L("打开六合一集成工作台 (工作台/双车床/注塑/装弹/3D打印)", "打開六合一集成工作檯 (工作檯/雙車床/注塑/裝彈/3D列印)", "Open 6-in-1 Bench (Workbench/Lathes/Mold/Loader/3D Printer)")
                        : RvL10n.L("打开精密工作台", "打開精密工作台", "Use Workbench");
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    return RvL10n.L("壁挂逆变电柜 (充电/扩容)", "壁掛逆變電櫃 (充電/擴容)", "Inverter Bank (Recharge)");
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    return RvL10n.L(
                        $"车载空调 [{(e.Data.SwitchOn ? "开" : "关")}]",
                        $"車載空調 [{(e.Data.SwitchOn ? "開" : "關")}]",
                        $"Mini HVAC [{(e.Data.SwitchOn ? "ON" : "OFF")}]");
                case RvCatalogAndAssets.FURN_AMBER_SCONCE_ID:
                    return RvL10n.L(
                        $"暖光壁灯 [{(e.Data.SwitchOn ? "亮" : "灭")}]",
                        $"暖光壁燈 [{(e.Data.SwitchOn ? "亮" : "滅")}]",
                        $"Amber Sconce [{(e.Data.SwitchOn ? "ON" : "OFF")}]");
                case RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID:
                    return RvL10n.L(
                        $"探照灯控制 [{(e.Data.SwitchOn ? "亮" : "灭")}]",
                        $"探照燈控制 [{(e.Data.SwitchOn ? "亮" : "滅")}]",
                        $"Searchlight [{(e.Data.SwitchOn ? "ON" : "OFF")}]");
                default:
                    return name;
            }
        }

        // ---------------------------------------------------------------------
        // Spatial Collision & Placement Check (BP Local Coordinates)
        // ---------------------------------------------------------------------

        internal bool CollidesWithAnySolidFurniture(float bpX, float bpY, float radius, int zoneFilter = -1)
        {
            var ctrl = _att?.CabinCtrl;
            bool slideOpen = ctrl != null && ctrl.IsSlideOutPhysicallyOpen;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.Spec == null || e.Spec.Crossable) continue;
                if (IsEntryMountedOnWall(_att.Kind, e.Data)) continue;
                if (zoneFilter == 3 && e.Data.Zone != 3) continue;
                if (zoneFilter != 3 && e.Data.Zone == 3) continue;
                if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;

                Vector2 he = e.Spec.GetHalfExtents(e.Data.YawStep);
                // 给一点穿插贴身柔度 (-0.04m) 让窄车厢走位顺畅
                float hx = Mathf.Max(0.08f, he.x + radius - 0.05f);
                float hy = Mathf.Max(0.08f, he.y + radius - 0.05f);
                if (Mathf.Abs(bpX - e.Data.BpX) < hx && Mathf.Abs(bpY - e.Data.BpY) < hy)
                    return true;
            }
            return false;
        }

        internal bool CheckFurnitureOverlap(int attrId, float bpX, float bpY, int yawStep, int zone, string ignoreUid)
        {
            if (!Rv3DMeshBuilder.TryGetFurn3DSpec(attrId, out var spec)) return true;
            if (spec.Crossable) return false;
            bool isWallA = IsWallMountedAttrId(attrId);
            Vector2 heA = spec.GetHalfExtents(yawStep);

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (string.Equals(e.Data.Uid, ignoreUid, StringComparison.Ordinal)) continue;
                if (e.Spec == null || e.Spec.Crossable) continue;
                bool isWallB = IsEntryMountedOnWall(_att.Kind, e.Data);
                if (isWallA != isWallB) continue;
                if ((zone == 3) != (e.Data.Zone == 3)) continue;

                if (isWallA)
                {
                    float minWallDist = Mathf.Max(0.24f, GetWallMountHalfWidth(attrId) + GetWallMountHalfWidth(e.Data.AttrId) + 0.04f);
                    if (Vector2.Distance(new Vector2(bpX, bpY), new Vector2(e.Data.BpX, e.Data.BpY)) < minWallDist)
                        return true;
                    continue;
                }

                Vector2 heB = e.Spec.GetHalfExtents(e.Data.YawStep);
                if (Mathf.Abs(bpX - e.Data.BpX) < (heA.x + heB.x - 0.03f) &&
                    Mathf.Abs(bpY - e.Data.BpY) < (heA.y + heB.y - 0.03f))
                {
                    return true;
                }
            }
            return false;
        }

        // ---------------------------------------------------------------------
        // Runtime Tick: HVAC, Rug, Purifier, Fridge Spoil Freeze, Lounge, Lights
        // ---------------------------------------------------------------------

        internal void Tick(float dt, HumanCharacterController player, bool localInside)
        {
            var rec = _att?.Record;
            if (rec == null) return;

            float delta = _lastTickTime < 0f ? 0f : Mathf.Clamp(Time.unscaledTime - _lastTickTime, 0f, 1.5f);
            _lastTickTime = Time.unscaledTime;

            var ctrl = _att?.CabinCtrl;
            bool hvacActive = false;
            bool rugActive = false;
            bool hasFridge = false;
            float powerUseW = 0f;

            bool isRaining = false;
            try { isRaining = WeatherController.instance != null && (WeatherController.instance.isRaining || WeatherController.instance.snowFlag); } catch { }

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.LightComp == null && (e.Data.AttrId == RvCatalogAndAssets.FURN_AMBER_SCONCE_ID || e.Data.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID))
                    SetupEntryLight2D(e);
                SyncEntryLightVisual(e);

                if (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID && e.RuntimeInv != null)
                {
                    hasFridge = true;
                    bool fridgePowered = rec.BatteryWh > 1f;
                    if (fridgePowered) powerUseW += 35f;
                    TickSingleFridgeRefrigeration(e, fridgePowered);
                }
                else if (e.Data.AttrId == RvCatalogAndAssets.FURN_WATER_PURIFIER_ID)
                {
                    if (e.Data.WaterLiters < 120f && delta > 0f && Time.unscaledTime >= _nextCondenseCheckAt)
                    {
                        float gain = isRaining ? 2.4f : (rec.BatteryWh > 15f ? 0.55f : 0.15f);
                        e.Data.WaterLiters = Mathf.Min(120f, e.Data.WaterLiters + gain);
                        // 顺便满 40L 后自动向主水箱溢出一点
                        if (e.Data.WaterLiters > 35f && rec.CleanWaterLiters < rec.MaxWaterLiters)
                        {
                            float xfer = Mathf.Min(0.4f, rec.MaxWaterLiters - rec.CleanWaterLiters);
                            e.Data.WaterLiters -= xfer;
                            rec.CleanWaterLiters += xfer;
                        }
                    }
                }
                else if (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_HVAC_ID && e.Data.SwitchOn && rec.BatteryWh > 1f)
                {
                    powerUseW += 55f;
                    if (localInside && ctrl != null)
                    {
                        if (Vector2.Distance(ctrl.LocalBpPos, new Vector2(e.Data.BpX, e.Data.BpY)) <= 4.5f)
                            hvacActive = true;
                    }
                }
                else if (e.Data.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID && e.Data.SwitchOn && rec.BatteryWh > 1f)
                {
                    powerUseW += 45f;
                }
                else if (RvFurnitureSystem.IsComfortRug(e.Data.AttrId) && localInside && ctrl != null)
                {
                    float rugR = e.Spec != null ? Mathf.Max(0.95f, Mathf.Max(e.Spec.HalfX, e.Spec.HalfY) + 0.35f) : 0.95f;
                    if (Vector2.Distance(ctrl.LocalBpPos, new Vector2(e.Data.BpX, e.Data.BpY)) <= rugR)
                        rugActive = true;
                }
            }

            if (Time.unscaledTime >= _nextCondenseCheckAt) _nextCondenseCheckAt = Time.unscaledTime + 2.5f;

            if (powerUseW > 0f && delta > 0f)
            {
                // 按游戏小时比例缓缓消耗车载电池
                rec.BatteryWh = Mathf.Max(0f, rec.BatteryWh - (powerUseW / 3600f) * delta * 3.0f);
            }

            if (localInside && player?.characterData?.characterStatusData != null)
            {
                var st = player.characterData.characterStatusData;
                if (hvacActive)
                {
                    float ideal = CharacterStatusData.standardBodyTemperature > 30f ? CharacterStatusData.standardBodyTemperature : 36.8f;
                    if (Mathf.Abs(ideal - st.bodyTemperature) > 0.05f)
                        st.bodyTemperature = Mathf.MoveTowards(st.bodyTemperature, ideal, 0.35f * dt);
                }
                if (rugActive)
                {
                    if (st.fatigue < st.maxFatigue) st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + 0.14f * dt);
                    if (st.sanity < st.maxSanity) st.sanity = Mathf.Min(st.maxSanity, st.sanity + 0.08f * dt);
                }
            }

            // 沙发坐姿 & 床上躺卧小憩实时恢复状态（CharacterStatusData.fatigue 为正向精神满值语义）
            if (ctrl != null && ctrl.HasActiveFurnPose && localInside && player != null &&
                ctrl.ActiveFurnPose != CabinFurnPoseMode.FormalSleep)
            {
                var activeFurn = FindEntry(ctrl.ActiveFurnUid);
                if (activeFurn == null || (activeFurn.Data.Zone != 0 && activeFurn.Data.Zone != 3 && !ctrl.IsSlideOutPhysicallyOpen))
                {
                    ctrl.ExitActiveCabinFurnPose(player, restoreStandPos: false, showToast: false);
                }
                else
                {
                    ctrl.LocalBpPos = new Vector2(activeFurn.Data.BpX, activeFurn.Data.BpY);
                    var st = player.characterData?.characterStatusData;
                    if (st != null && delta > 0f)
                    {
                        bool isSit = ctrl.ActiveFurnPose == CabinFurnPoseMode.Sit;
                        float energyRate = isSit ? 0.014f : 0.024f;
                        float fatigueRate = isSit ? 0.010f : 0.020f;
                        float sanityRate = isSit ? 0.14f : 0.10f;
                        st.energy = Mathf.Min(st.maxEnergy, st.energy + st.maxEnergy * energyRate * delta);
                        st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + st.maxFatigue * fatigueRate * delta);
                        if (st.sanity < st.maxSanity)
                            st.sanity = Mathf.Min(st.maxSanity, st.sanity + sanityRate * delta);
                        player.energy = st.energy;
                    }
                }
            }

            if (hasFridge || _entries.Count > 0)
            {
                if (ZedRvDirectNet.IsOnline() && ZedRvDirectNet.IsWorldMessagesReady() && Time.unscaledTime >= _nextInvPollAt)
                {
                    _nextInvPollAt = Time.unscaledTime + 0.35f;
                    PollAndBroadcastChangedInventories();
                }
                if (Time.unscaledTime >= _nextWorldSaveAt)
                {
                    _nextWorldSaveAt = Time.unscaledTime + 12f;
                    FlushAllRuntimeInventoriesToRecord();
                    RvStatePersistence.SaveCurrentWorld();
                }
            }
        }

        internal void TickSingleFridgeRefrigeration(LiveFurnEntry e, bool isPowered)
        {
            if (e?.Data == null || e.Data.AttrId != RvCatalogAndAssets.FURN_MINI_FRIDGE_ID || e.RuntimeInv == null)
                return;
            try
            {
                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                if (gd == null) return;
                float now = gd.inGameTime;

                if (e.Data.LastChillGameTime < 0f || e.Data.LastChillGameTime > now)
                {
                    e.Data.LastChillGameTime = now;
                    if (e.Data.LastChillPowered != isPowered)
                    {
                        e.Data.LastChillPowered = isPowered;
                        try { FoodRefrigeration.ClearDisplayCache(); } catch { }
                    }
                    return;
                }

                float deltaGameTime = now - e.Data.LastChillGameTime;
                if (deltaGameTime > 0.0001f)
                {
                    if (isPowered)
                    {
                        bool advance = true;
                        try { advance = ZedZone.Net.NetSim.advanceWorldEvents; } catch { }
                        if (advance)
                        {
                            float credit = deltaGameTime * (1f - RV_FRIDGE_AGING_RATE);
                            if (credit > 0f)
                                FoodRefrigeration.ApplyColdCredit(e.RuntimeInv, credit, now);
                        }
                    }
                    e.Data.LastChillGameTime = now;
                }

                if (e.Data.LastChillPowered != isPowered)
                {
                    e.Data.LastChillPowered = isPowered;
                    try { FoodRefrigeration.ClearDisplayCache(); } catch { }
                }
            }
            catch { }
        }

        internal static bool TryGet3DFridgeChillScope(InventoryData inv, out FoodRefrigeration.ChillScope scope)
        {
            scope = FoodRefrigeration.ChillScope.None;
            if (inv == null) return false;
            try
            {
                IntPtr targetPtr = inv.Pointer;
                RvVehicleAttachment.PruneAndCollect(_chillScratchRvs);
                for (int r = 0; r < _chillScratchRvs.Count; r++)
                {
                    var rv = _chillScratchRvs[r];
                    var mgr = rv?.FurnitureMgr;
                    if (mgr == null) continue;
                    for (int i = 0; i < mgr._entries.Count; i++)
                    {
                        var e = mgr._entries[i];
                        if (e?.Data == null || e.Data.AttrId != RvCatalogAndAssets.FURN_MINI_FRIDGE_ID || e.RuntimeInv == null)
                            continue;
                        if (e.RuntimeInv.Pointer == targetPtr)
                        {
                            bool powered = rv.Record != null && rv.Record.BatteryWh > 1f;
                            scope = powered ? FoodRefrigeration.ChillScope.Active : FoodRefrigeration.ChillScope.Idle;
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        internal void TickLateUpdateWorldSync(Rv3DCabinController ctrl)
        {
            if (ctrl == null) return;
            var meta = ctrl.GetMeta();
            float curSlide = ctrl.SlideOutProgress;
            float vehAngle = _att?.Vehicle != null ? _att.Vehicle.transform.eulerAngles.z : 0f;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                float floorZ = meta.MainBounds.FloorZ;
                float drawBpX = e.Data.BpX;
                if (e.Data.Zone == 1 && meta.HasSlideOut)
                {
                    floorZ = meta.SlideOutLeftBounds != null ? meta.SlideOutLeftBounds.FloorZ : meta.MainBounds.FloorZ;
                    drawBpX = e.Data.BpX - meta.SlideOutTravelX * (1f - curSlide);
                }
                else if (e.Data.Zone == 2 && meta.HasSlideOut)
                {
                    floorZ = meta.SlideOutRightBounds != null ? meta.SlideOutRightBounds.FloorZ : meta.MainBounds.FloorZ;
                    drawBpX = e.Data.BpX + meta.SlideOutTravelX * (1f - curSlide);
                }
                else if (e.Data.Zone == 3)
                {
                    floorZ = ctrl.GetRoofFloorZAtBpY(e.Data.BpY);
                }

                bool onWall = IsEntryMountedOnWall(_att.Kind, e.Data);
                float mountBottomZ = onWall ? floorZ + GetWallMountZOffset(_att.Kind, e.Data.AttrId) : floorZ;
                float visualOffZ = onWall
                    ? (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_HVAC_ID ? 0.26f : 0.21f)
                    : Mathf.Clamp(e.Spec != null ? e.Spec.Height * 0.48f : 0.30f, 0.08f, 0.52f);

                Vector2 footWp = ctrl.CabinBpToWorld2D(new Vector3(drawBpX, e.Data.BpY, floorZ), 0);
                Vector2 anchorWp = ctrl.CabinBpToWorld2D(new Vector3(drawBpX, e.Data.BpY, mountBottomZ + visualOffZ), 0);

                if (e.AnchorGo != null && e.AnchorGo.activeSelf)
                    e.AnchorGo.transform.position = new Vector3(anchorWp.x, anchorWp.y, 0f);
                if (e.FootprintGo != null && e.FootprintGo.activeSelf)
                    e.FootprintGo.transform.position = new Vector3(footWp.x, footWp.y, 0f);
                if (e.StationGo != null)
                    e.StationGo.transform.position = new Vector3(footWp.x, footWp.y, 0f);

                if (e.LiveIod != null && e.AnchorGo != null && e.AnchorGo.activeSelf && e.Spec != null &&
                    Mathf.Abs(Mathf.DeltaAngle(e.LastClaimVehAngle, vehAngle)) > 1.5f)
                {
                    ComputeFurnitureWorld2DBounds(ctrl, _att.Kind, e, drawBpX, floorZ, out Vector2 minW, out Vector2 maxW, out _);
                    float claimX = Mathf.Clamp(Mathf.Max(maxW.x - anchorWp.x, anchorWp.x - minW.x) + 0.06f, 0.28f, 0.88f);
                    float claimY = Mathf.Clamp(Mathf.Max(maxW.y - anchorWp.y, anchorWp.y - minW.y) + 0.06f, 0.28f, 0.88f);
                    e.LiveIod.cursorClaimHalfExtent = new Vector2(claimX, claimY);
                    e.LiveIod.mouseInteractRange = Mathf.Max(1.45f, Mathf.Sqrt(claimX * claimX + claimY * claimY) + 0.35f);
                    e.LastClaimVehAngle = vehAngle;
                }

                if (e.LightGo != null && e.LightGo.activeSelf)
                {
                    Vector2 lightWp = footWp;
                    if (onWall)
                    {
                        Vector2 inN = GetWallInwardNormalForYaw(e.Data.YawStep);
                        lightWp = ctrl.CabinBpToWorld2D(new Vector3(drawBpX + inN.x * 0.14f, e.Data.BpY + inN.y * 0.14f, mountBottomZ + 0.21f), 0);
                    }
                    e.LightGo.transform.position = new Vector3(lightWp.x, lightWp.y, 0f);
                    if (e.Data.AttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID && _att?.Vehicle != null)
                    {
                        int totalStep = (e.Data.YawStep + e.Data.SearchlightYawStep) % 4;
                        Vector2 aimWorld = ctrl.CabinBpToWorld2D(new Vector3(drawBpX + DirStepX(totalStep), e.Data.BpY + DirStepY(totalStep), floorZ), 0) - footWp;
                        if (aimWorld.sqrMagnitude > 1e-4f)
                        {
                            float ang = Mathf.Atan2(aimWorld.y, aimWorld.x) * Mathf.Rad2Deg - 90f;
                            e.LightGo.transform.rotation = Quaternion.Euler(0f, 0f, ang);
                        }
                    }
                }
            }
        }

        private static float DirStepX(int s) => s == 1 ? -1f : (s == 3 ? 1f : 0f);
        private static float DirStepY(int s) => s == 0 ? 1f : (s == 2 ? -1f : 0f);

        internal void ApplyDualPassVisibility(
            bool isForegroundPass,
            Rv3DCabinController ctrl,
            float playerDepth,
            Vector2 playerBp2D,
            float sortFloorZ,
            CabinFurnPoseMode activePose,
            string activeUid,
            bool activeUpper)
        {
            var meta = ctrl.GetMeta();
            float slide = ctrl.SlideOutProgress;
            bool roofView = ctrl.IsLocalOnRoofDeck || RvRoofTurretSystem.IsLocalInTurretOf(_att);

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                var inst = e.Inst3D;
                if (inst == null) continue;

                bool showInThisPass = false;
                bool isActiveFurn = activePose != CabinFurnPoseMode.None &&
                    !string.IsNullOrEmpty(activeUid) &&
                    string.Equals(e.Data.Uid, activeUid, StringComparison.Ordinal);
                bool isBunkSleeping = isActiveFurn &&
                    e.Data.AttrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID &&
                    (activePose == CabinFurnPoseMode.LoungeLie || activePose == CabinFurnPoseMode.FormalSleep);

                bool slideStowed = (e.Data.Zone == 1 || e.Data.Zone == 2) && ctrl.SlideOutProgress < 0.82f;
                if (slideStowed)
                {
                    showInThisPass = false;
                    if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                    if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                }
                else if (roofView && e.Data.Zone != 3)
                {
                    showInThisPass = false;
                    if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                    if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                }
                else if (!roofView && e.Data.Zone == 3)
                {
                    // 玩家进入车厢内部时，车顶摆放的所有家具一律隐藏不浮入舱内视角
                    showInThisPass = false;
                    if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                    if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                }
                else if (e.Spec.Crossable)
                {
                    // 地毯永远在背景 Pass 1 贴于脚底
                    showInThisPass = !isForegroundPass;
                }
                else if (IsEntryMountedOnWall(_att.Kind, e.Data))
                {
                    // 挂墙壁灯 100% 跟随所属内壁在同一渲染 Pass 切换，零穿墙、零浮空
                    float effX = e.Data.BpX;
                    if (e.Data.Zone == 1) effX -= meta.SlideOutTravelX * (1f - slide);
                    else if (e.Data.Zone == 2) effX += meta.SlideOutTravelX * (1f - slide);
                    Vector2 outNorm = GetWallOutwardNormalForYaw(e.Data.YawStep);
                    bool wallFg = ctrl.EvaluateSconceWallInForeground(effX, e.Data.BpY, outNorm, e.Data.Zone, playerBp2D, playerDepth, sortFloorZ);
                    showInThisPass = isForegroundPass ? wallFg : !wallFg;
                    if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                    if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                }
                else if (isActiveFurn)
                {
                    // 玩家正在此沙发坐着或在此床铺躺睡：家具主体留在背景 Pass 1，若是双层床则对应盖被在前景 Pass 2 夹心覆盖
                    showInThisPass = !isForegroundPass;
                    if (isBunkSleeping)
                    {
                        if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = isForegroundPass && !activeUpper;
                        if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = isForegroundPass && activeUpper;
                    }
                    else
                    {
                        if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                        if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                    }
                }
                else
                {
                    float fz = e.Data.Zone == 3 ? ctrl.GetRoofFloorZAtBpY(e.Data.BpY) : meta.MainBounds.FloorZ;
                    float effX = e.Data.BpX;
                    if (e.Data.Zone == 1) effX -= meta.SlideOutTravelX * (1f - slide);
                    else if (e.Data.Zone == 2) effX += meta.SlideOutTravelX * (1f - slide);

                    float fDepth = ctrl.GetCameraDepthForBp(new Vector3(effX, e.Data.BpY, fz), 0);
                    bool nearCam = fDepth < playerDepth - 0.04f;
                    showInThisPass = isForegroundPass ? nearCam : !nearCam;

                    if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                    if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
                }

                for (int r = 0; r < inst.MainRenderers.Count; r++)
                {
                    if (inst.MainRenderers[r] != null)
                        inst.MainRenderers[r].enabled = showInThisPass;
                }
            }
        }

        internal void RestoreAllRenderersAfterDualPass()
        {
            var ctrl = _att?.CabinCtrl;
            bool interiorVisible = ctrl != null &&
                (ctrl.IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(ctrl) && !Rv3DDecorateMode.IsRoofModeActive));
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                var inst = e.Inst3D;
                if (inst == null) continue;
                bool slideStowed = (e.Data.Zone == 1 || e.Data.Zone == 2) && (ctrl == null || ctrl.SlideOutProgress < 0.82f);
                bool hideIndoorClosed = e.Data.Zone != 3 && !interiorVisible;
                bool visible = !slideStowed && !hideIndoorClosed;
                for (int r = 0; r < inst.MainRenderers.Count; r++)
                {
                    if (inst.MainRenderers[r] != null) inst.MainRenderers[r].enabled = visible;
                }
                if (inst.CoverLowMr != null) inst.CoverLowMr.enabled = false;
                if (inst.CoverUpMr != null) inst.CoverUpMr.enabled = false;
            }
        }

        // ---------------------------------------------------------------------
        // Interactions: Sleep, Cook, Workbench, Loot Containers, Utilities
        // ---------------------------------------------------------------------

        private void OnInteractFurniture(LiveFurnEntry e)
        {
            var player = GameController.instance?.playerCharacter;
            if (e == null || player == null) return;

            switch (e.Data.AttrId)
            {
                case RvCatalogAndAssets.FURN_FOLDING_BED_ID:
                    OpenBedMenu(e, allowLounge: true, isUpperBunk: false);
                    break;
                case RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID:
                    EnterCabinSofaSit(e);
                    break;
                case RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID:
                    try
                    {
                        RequestSingleInventoryPull(e);
                        var refTf = e.FootprintGo != null ? e.FootprintGo.transform : e.AnchorGo?.transform;
                        if (e.StationGo != null && refTf != null)
                            e.StationGo.transform.position = refTf.position;
                        if (IsStationUpgraded(e.Data))
                        {
                            LiveFurnEntry capKitchen = e;
                            RvFurnitureSystem.OpenMultiPlatformStationMenu(
                                e.StationGo != null ? e.StationGo : e.AnchorGo,
                                isAdvWorkbench: false,
                                () =>
                                {
                                    if (capKitchen.StationTo != null)
                                        CraftPanel.EnsureStationInventories(capKitchen.StationTo);
                                });
                        }
                        else
                        {
                            if (e.StationTo != null)
                                CraftPanel.EnsureStationInventories(e.StationTo);
                            CraftPanel.instance?.OpenPanel(CraftPlatform.Cooking, e.StationGo != null ? e.StationGo : e.AnchorGo);
                        }
                    }
                    catch (Exception ex)
                    {
                        ZedRVPlugin.LogWarn("打开 3D 车载灶台失败: " + ex);
                    }
                    break;
                case RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID:
                    try
                    {
                        RequestSingleInventoryPull(e);
                        var refTf = e.FootprintGo != null ? e.FootprintGo.transform : e.AnchorGo?.transform;
                        if (e.StationGo != null && refTf != null)
                            e.StationGo.transform.position = refTf.position;
                        if (IsStationUpgraded(e.Data))
                        {
                            LiveFurnEntry capBench = e;
                            RvFurnitureSystem.OpenMultiPlatformStationMenu(
                                e.StationGo != null ? e.StationGo : e.AnchorGo,
                                isAdvWorkbench: true,
                                () =>
                                {
                                    if (capBench.StationTo != null)
                                        CraftPanel.EnsureStationInventories(capBench.StationTo);
                                });
                        }
                        else
                        {
                            if (e.StationTo != null)
                                CraftPanel.EnsureStationInventories(e.StationTo);
                            CraftPanel.instance?.OpenPanel(CraftPlatform.workbench, e.StationGo != null ? e.StationGo : e.AnchorGo);
                        }
                    }
                    catch (Exception ex)
                    {
                        ZedRVPlugin.LogWarn("打开 3D 折叠工作台失败: " + ex);
                    }
                    break;
                case RvCatalogAndAssets.FURN_MINI_FRIDGE_ID:
                case RvCatalogAndAssets.FURN_WALL_LOCKER_ID:
                case RvCatalogAndAssets.FURN_GUN_CABINET_ID:
                    if (e.RuntimeInv != null)
                    {
                        RequestSingleInventoryPull(e);
                        if (e.Data.AttrId == RvCatalogAndAssets.FURN_MINI_FRIDGE_ID)
                        {
                            TickSingleFridgeRefrigeration(e, _att?.Record != null && _att.Record.BatteryWh > 1f);
                            try { FoodRefrigeration.ClearDisplayCache(); } catch { }
                        }
                        string title = BuildStorageDisplayTitle(e.Data);
                        e.RuntimeInv.inventoryTitleName = title;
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
                        try { PlayerPanel.instance?.OpenPanel(); } catch { }
                        try { LootInventoryPanel.instance?.OpenPanel(e.RuntimeInv, title, null); } catch (Exception ex) { ZedRVPlugin.LogWarn("打开 3D 储物柜失败: " + ex.Message); }
                    }
                    break;
                case RvCatalogAndAssets.FURN_WATER_PURIFIER_ID:
                    OpenPurifierMenu(e);
                    break;
                case RvCatalogAndAssets.FURN_SUCCULENT_POT_ID:
                    HandleSucculentInteract(player);
                    break;
                case RvCatalogAndAssets.FURN_INVERTER_CABINET_ID:
                    OpenInverterMenu(e, player);
                    break;
                case RvCatalogAndAssets.FURN_MINI_HVAC_ID:
                    e.Data.SwitchOn = !e.Data.SwitchOn;
                    SyncEntryLightVisual(e);
                    RegisterOrUpdateFurnitureInteract(e);
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", e.Data);
                    RvManager.ShowToast(e.Data.SwitchOn
                        ? RvL10n.L("迷你冷暖空调已开启：周围 6.8m 维持舒适恒温。", "迷你冷暖空調已開啟：周圍 6.8m 維持舒適恆溫。", "Mini HVAC ON: maintaining comfy temperature within 6.8m.")
                        : RvL10n.L("迷你冷暖空调已关闭。", "迷你冷暖空調已關閉。", "Mini HVAC turned OFF."), true);
                    break;
                case RvCatalogAndAssets.FURN_AMBER_SCONCE_ID:
                    e.Data.SwitchOn = !e.Data.SwitchOn;
                    SyncEntryLightVisual(e);
                    RegisterOrUpdateFurnitureInteract(e);
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", e.Data);
                    break;
                case RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID:
                    OpenSearchlightMenu(e);
                    break;
            }
        }

        private void OpenBunkMenu(LiveFurnEntry e, bool isUpper)
        {
            OpenBedMenu(e, allowLounge: true, isUpperBunk: isUpper, bunkLabel: isUpper
                ? RvL10n.L("睡上铺", "睡上鋪", "Top Bunk")
                : RvL10n.L("睡下铺", "睡下鋪", "Bottom Bunk"));
        }

        private void OpenBedMenu(LiveFurnEntry e, bool allowLounge, bool isUpperBunk, string bunkLabel = null)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string nm, out _, out _, out _);
                var group = new CommonOptionGroupData
                {
                    titleStr = string.IsNullOrEmpty(bunkLabel) ? nm : $"{nm} · {bunkLabel}",
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };

                LiveFurnEntry cap = e;
                bool capUpper = isUpperBunk;
                bool isCruising = _att?.CabinCtrl != null && _att.CabinCtrl.CruiseUnmannedActive;
                if (allowLounge)
                {
                    string loungeTxt = isCruising
                        ? RvL10n.L(
                            "躺下小憩（保持自动巡航 · 实时回体力与精神）",
                            "躺下小憩（保持自動巡航 · 即時回體力與精神）",
                            "Lie down & lounge (Keep Cruise · Regens Energy & Rest)")
                        : RvL10n.L(
                            "躺下小憩（不跳时间 · 自动回体力与精神）",
                            "躺下小憩（不跳時間 · 自動回體力與精神）",
                            "Lie down & lounge (no time skip, regens energy)");

                    AddOpt(group, loungeTxt, _ => EnterCabinBedLounge(cap, capUpper));
                }

                AddOpt(group, RvL10n.L("小睡 2 小时", "小睡 2 小時", "Nap 2 hours"), _ => TriggerSleep(cap, capUpper, 2f / 24f));
                AddOpt(group, RvL10n.L("小睡 4 小时", "小睡 4 小時", "Nap 4 hours"), _ => TriggerSleep(cap, capUpper, 4f / 24f));
                AddOpt(group, RvL10n.L("睡到精力恢复", "睡到精力恢復", "Sleep until rested"), _ => TriggerSleep(cap, capUpper, 6f / 24f));
                AddOpt(group, RvL10n.L("睡到天亮（清晨 6:00）", "睡到天亮（清晨 6:00）", "Sleep until dawn (06:00)"), _ =>
                {
                    float days = 8f / 24f;
                    try
                    {
                        var gd = GameController.instance?.gameData;
                        if (gd != null)
                        {
                            float tod = gd.inGameTime - Mathf.Floor(gd.inGameTime);
                            float diff = 0.25f - tod;
                            if (diff < 1f / 24f) diff += 1f;
                            days = Mathf.Clamp(diff, 2f / 24f, 18f / 24f);
                        }
                    }
                    catch { }
                    TriggerSleep(cap, capUpper, days);
                });

                panel.OpenPanel(group);
            }
            catch { }
        }

        private void TriggerSleep(LiveFurnEntry e, bool isUpper, float sleepDays)
        {
            try
            {
                var tc = TimeController.instance;
                var player = GameController.instance?.playerCharacter;
                if (tc == null || player == null || e?.AnchorGo == null) return;
                if (TimeController.IsPlayerTooAwakeToSleep())
                {
                    RvManager.ShowToast(RvL10n.L("现在精力还很充足睡不着哦~", "現在精力還很充足睡不著哦~", "You are too wide awake to sleep right now!"), true);
                    return;
                }
                var ctrl = _att?.CabinCtrl;
                if (_att != null && (_att.IsRemoteAutopilotActive || (ctrl != null && ctrl.CruiseUnmannedActive)))
                {
                    ctrl?.ClearCruiseUnmannedQuietly();
                    _att.StopAllRemoteDriving(applyBrake: true);
                    RvManager.ShowToast(RvL10n.L(
                        "深度睡眠将跳过时间，已为你安全自动驻车（边巡航边休息请选「躺下小憩」）。",
                        "深度睡眠將跳過時間，已為你安全自動駐車（邊巡航邊休息請選「躺下小憩」）。",
                        "Deep sleep skips time — RV safely parked (choose Lounge to rest while cruising)."), false);
                }
                if (ctrl != null)
                {
                    if (!ctrl.HasSavedStandPos)
                    {
                        ctrl.SavedStandBpPos = ctrl.LocalBpPos;
                        ctrl.SavedStandZone = ctrl.LocalZone;
                        ctrl.HasSavedStandPos = true;
                    }
                    ctrl.PendingFormalSleepFurnUid = e.Data.Uid;
                    ctrl.PendingFormalSleepUpper = isUpper;
                    ctrl.PendingFormalSleepAt = Time.unscaledTime;
                }
                Vector3 pos = e.AnchorGo.transform.position;
                int dir = e.Data.YawStep;
                if (ctrl != null && ComputeBedSleepWorldPose(ctrl, e, isUpper, out Vector2 bw, out _, out int vDir))
                {
                    pos = new Vector3(bw.x, bw.y, pos.z);
                    dir = vDir;
                }
                tc.StartSleeping(Mathf.Max(1f / 24f, sleepDays), pos, dir, 2.0f, false);
            }
            catch { }
        }

        private void OpenPurifierMenu(LiveFurnEntry e)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string nm, out _, out _, out _);
                var group = new CommonOptionGroupData
                {
                    titleStr = $"{nm} ({e.Data.WaterLiters:0.0} / 120.0 L)",
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };
                LiveFurnEntry cap = e;

                AddOpt(group, RvL10n.L("饮用一杯洁净水 (消耗 0.5L · 回复 40% 口渴)", "飲用一杯潔淨水 (消耗 0.5L · 回覆 40% 口渴)", "Drink Clean Water (0.5L -> +40% Thirst)"), _ =>
                {
                    if (cap.Data.WaterLiters < 0.5f)
                    {
                        RvManager.ShowToast(RvL10n.L("滤水器内洁净水不足，请等待收集！", "濾水器內潔淨水不足，請等待收集！", "Not enough purified water left!"), true);
                        return;
                    }
                    var st = GameController.instance?.playerCharacter?.characterData?.characterStatusData;
                    if (st != null)
                    {
                        float maxT = Mathf.Max(100f, st.maxThirst);
                        st.thirst = Mathf.Min(maxT, st.thirst + maxT * 0.40f);
                    }
                    cap.Data.WaterLiters -= 0.5f;
                    RegisterOrUpdateFurnitureInteract(cap);
                    RvStatePersistence.SaveCurrentWorld();
                    RvManager.ShowToast(RvL10n.L($"甘甜清凉！剩余净水 {cap.Data.WaterLiters:0.0}L。", $"甘甜清涼！剩餘淨水 {cap.Data.WaterLiters:0.0}L。", $"Refreshing! Remaining: {cap.Data.WaterLiters:0.0}L."), true);
                });

                AddOpt(group, RvL10n.L("向所在房车净水箱补注全部余水", "向所在房車淨水箱補註全部餘水", "Transfer Reserve to RV Tank"), _ =>
                {
                    var rec = _att?.Record;
                    if (rec == null) return;
                    float room = Mathf.Max(0f, rec.MaxWaterLiters - rec.CleanWaterLiters);
                    float xfer = Mathf.Min(cap.Data.WaterLiters, room);
                    if (xfer < 0.1f)
                    {
                        RvManager.ShowToast(RvL10n.L("房车水箱已满或滤水器无余水。", "房車水箱已滿或濾水器無餘水。", "RV tank is full or purifier is empty."), false);
                        return;
                    }
                    cap.Data.WaterLiters -= xfer;
                    rec.CleanWaterLiters += xfer;
                    RegisterOrUpdateFurnitureInteract(cap);
                    RvStatePersistence.SaveCurrentWorld();
                    RvManager.ShowToast(RvL10n.L($"已向房车水箱注入 {xfer:0.0}L 洁净水！", $"已向房車水箱注入 {xfer:0.0}L 潔淨水！", $"Transferred {xfer:0.0}L to the RV tank!"), true);
                });

                panel.OpenPanel(group);
            }
            catch { }
        }

        private static void HandleSucculentInteract(HumanCharacterController player)
        {
            if (Time.unscaledTime - _lastSucculentUseAt < 90f)
            {
                RvManager.ShowToast(RvL10n.L("小多肉刚浇过水啦，翠绿饱满的，看着心情就很棒~", "小多肉剛澆過水啦，翠綠飽滿的，看著心情就很棒~", "Your succulent was watered recently and looks vibrant!"), false);
                return;
            }
            _lastSucculentUseAt = Time.unscaledTime;
            var st = player?.characterData?.characterStatusData;
            if (st != null)
            {
                st.sanity = Mathf.Min(st.maxSanity, st.sanity + Mathf.Max(8f, st.maxSanity * 0.12f));
                st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + st.maxFatigue * 0.08f);
            }
            RvManager.ShowToast(RvL10n.L("帮小多肉松了松土，在末日里也守住了一份温柔小家感！(+心情)", "幫小多肉鬆了鬆土，在末日裡也守住了一份溫柔小家感！(+心情)", "Tended the potted succulent (+Sanity)"), true);
        }

        private void OpenInverterMenu(LiveFurnEntry e, HumanCharacterController player)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string nm, out _, out _, out _);
                var group = new CommonOptionGroupData
                {
                    titleStr = $"{nm} (+180Wh)",
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };
                AddOpt(group, RvL10n.L("为随身手持照明与装备/背包电池充满电", "為隨身手持照明與裝備/背包電池充滿電", "Recharge Carried Flashlight & Batteries"), _ =>
                {
                    int charged = RvFurnitureSystem.RechargePlayerGearAndBatteries(GameController.instance?.playerCharacter);
                    RvManager.ShowToast(charged > 0
                        ? RvL10n.L($"供电成功！已为 {charged} 件随身用电装备/电池补满电力！", $"供電成功！已為 {charged} 件隨身用電裝備/電池補滿電力！", $"Recharged {charged} carried items!")
                        : RvL10n.L("随身照明装备与电池电量均已饱满。", "隨身照明裝備與電池電量均已飽滿。", "All carried powered items are already full!"), true);
                });
                panel.OpenPanel(group);
            }
            catch { }
        }

        private void OpenSearchlightMenu(LiveFurnEntry e)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string nm, out _, out _, out _);
                var group = new CommonOptionGroupData
                {
                    titleStr = nm,
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };
                LiveFurnEntry cap = e;

                AddOpt(group, cap.Data.SwitchOn
                    ? RvL10n.L("关闭战术探照灯", "關閉戰術探照燈", "Turn Off Searchlight")
                    : RvL10n.L("开启战术探照灯", "開啟戰術探照燈", "Turn On Searchlight"), _ =>
                {
                    cap.Data.SwitchOn = !cap.Data.SwitchOn;
                    SyncEntryLightVisual(cap);
                    RegisterOrUpdateFurnitureInteract(cap);
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", cap.Data);
                });

                AddOpt(group, RvL10n.L("顺时针旋转 90° 照射朝向", "順時針旋轉 90° 照射朝向", "Rotate Beam 90° Clockwise"), _ =>
                {
                    cap.Data.SearchlightYawStep = (cap.Data.SearchlightYawStep + 1) % 4;
                    cap.Inst3D?.SetSearchlightYawStep(cap.Data.SearchlightYawStep);
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", cap.Data);
                    RvManager.ShowToast(RvL10n.L("探照灯已顺时针旋转 90°！", "探照燈已順時針旋轉 90°！", "Searchlight rotated 90° clockwise!"), false);
                });

                panel.OpenPanel(group);
            }
            catch { }
        }

        private static RvIngredientSpec[] GetStorageUpgradeSpecs(int targetTier)
        {
            switch (targetTier)
            {
                case 1:
                    return new[]
                    {
                        RvCatalogAndAssets.Mat(59, 6, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
                        RvCatalogAndAssets.Mat(29, 2, "xiyue.industry.part.precision_gearbox", 1, "精密零件 / 精密齿轮组", "精密零件 / 精密齒輪組", "Precision Part / Gearbox"),
                    };
                case 2:
                    return new[]
                    {
                        RvCatalogAndAssets.Mat(59, 10, "xiyue.industry.ingot.duralumin", 4, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
                        RvCatalogAndAssets.Mat(61, 4, "xiyue.industry.part.precision_gearbox", 2, "机械元件 / 精密齿轮组", "機械元件 / 精密齒輪組", "Mechanical Part / Gearbox"),
                        RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
                    };
                default:
                    return new[]
                    {
                        RvCatalogAndAssets.Mat(66, 6, "xiyue.industry.part.composite_armor_plate", 3, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                        RvCatalogAndAssets.Mat(29, 4, null, 4, "精密零件", "精密零件", "Precision Part"),
                        RvCatalogAndAssets.Mat(64, 4, "xiyue.industry.part.pcb_board", 2, "合金零件 / PCB基板", "合金零件 / PCB基板", "Alloy Part / PCB Board"),
                    };
            }
        }

        private void OpenStorageUpgradeMenu(LiveFurnEntry e)
        {
            if (e == null || !IsStorageAttrId(e.Data.AttrId) || e.RuntimeInv == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }
            if (e.Data.StorageTier >= 3)
            {
                RvManager.ShowToast(RvL10n.L("该储物柜已扩容至最高 Lv.3 满级容量！", "該儲物櫃已擴容至最高 Lv.3 滿級容量！", "Container is already at max Lv.3 capacity!"), false);
                return;
            }

            try
            {
                var panel = CommonOptionPanel.instance;
                var player = GameController.instance?.playerCharacter;
                if (panel == null || player == null) return;

                int curTier = Mathf.Clamp(e.Data.StorageTier, 0, 2);
                int nextTier = curTier + 1;
                GetStorageDimensions(e.Data.AttrId, curTier, out int cw, out int ch);
                GetStorageDimensions(e.Data.AttrId, nextTier, out int nw, out int nh);

                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string nm, out _, out _, out _);
                string baseName = string.IsNullOrEmpty(e.Data.CustomName) ? nm : e.Data.CustomName;

                var specs = GetStorageUpgradeSpecs(nextTier);
                var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                var counts = RvCatalogAndAssets.CountPlayerMaterials(player.characterData, _att?.Vehicle?.vehicleData);
                bool freeBuild = IsDevFreeBuildEnabled();
                bool hasMats = freeBuild || RvCatalogAndAssets.HasAllIngredients(ings, counts);

                var sb = new System.Text.StringBuilder(96);
                for (int i = 0; i < ings.Count; i++)
                {
                    if (i > 0) sb.Append(" · ");
                    counts.TryGetValue(ings[i].ItemId, out int have);
                    sb.Append(ings[i].Name).Append(" ").Append(have).Append("/").Append(ings[i].RequiredCount);
                }

                var group = new CommonOptionGroupData
                {
                    titleStr = RvL10n.L(
                        $"{baseName} 扩容 ({cw}×{ch} → {nw}×{nh})",
                        $"{baseName} 擴容 ({cw}×{ch} → {nw}×{nh})",
                        $"{baseName} Expand ({cw}x{ch} -> {nw}x{nh})"),
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };

                LiveFurnEntry cap = e;
                string confirmLbl = freeBuild
                    ? RvL10n.L($"立即无损扩容 Lv.{nextTier} ({nw}×{nh}) [免费]", $"立即無損擴容 Lv.{nextTier} ({nw}×{nh}) [免費]", $"Expand Now Lv.{nextTier} ({nw}x{nh}) [Free]")
                    : RvL10n.L($"确认无损扩容 Lv.{nextTier} ({nw}×{nh})", $"確認無損擴容 Lv.{nextTier} ({nw}×{nh})", $"Confirm Expand Lv.{nextTier} ({nw}x{nh})");

                AddOpt(group, confirmLbl, _ =>
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p == null || cap.RuntimeInv == null || cap.Data.StorageTier >= 3) return;
                    if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string d2))
                    {
                        RvManager.ShowToast(d2, true);
                        return;
                    }
                    int tNow = Mathf.Clamp(cap.Data.StorageTier, 0, 2) + 1;
                    var sp2 = GetStorageUpgradeSpecs(tNow);
                    var ing2 = RvCatalogAndAssets.ResolveIngredients(sp2);
                    if (!IsDevFreeBuildEnabled() && !RvCatalogAndAssets.ConsumeIngredients(p.characterData, _att?.Vehicle?.vehicleData, ing2))
                    {
                        RvManager.ShowToast(RvL10n.L("扩容材料不足，请先备齐所需材料（背包与房车货舱均会计入）！", "擴容材料不足，請先備齊所需材料（背包與房車貨艙均會計入）！", "Not enough materials (checks backpack and RV trunk)!"), true);
                        return;
                    }

                    GetStorageDimensions(cap.Data.AttrId, tNow, out int tw, out int th);
                    cap.Data.StorageTier = tNow;
                    cap.RuntimeInv.inventorySizeX = Mathf.Max(cap.RuntimeInv.inventorySizeX, tw);
                    cap.RuntimeInv.inventorySizeY = Mathf.Max(cap.RuntimeInv.inventorySizeY, th);
                    cap.RuntimeInv.inventoryTitleName = BuildStorageDisplayTitle(cap.Data);
                    cap.RuntimeInv.SetOccupyDataDirty();
                    RegisterOrUpdateFurnitureInteract(cap);
                    FlushAllRuntimeInventoriesToRecord();
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", cap.Data);

                    RvManager.ShowToast(RvL10n.L(
                        $"【{baseName}】已无损扩容至 Lv.{tNow}（{tw}×{th} = {tw * th} 格），原有物品全部保留！",
                        $"【{baseName}】已無損擴容至 Lv.{tNow}（{tw}×{th} = {tw * th} 格），原有物品全部保留！",
                        $"[{baseName}] expanded to Lv.{tNow} ({tw}x{th}), all items preserved!"), true);
                });

                if (!freeBuild)
                {
                    AddIngredientCostLines(group, ings, counts);
                    if (!hasMats)
                        AddOpt(group, RvL10n.L("提示：尚缺材料，请先补齐再升级", "提示：尚缺材料，請先補齊再升級", "Missing materials (checks Bag & RV Trunk)"), _ => { });
                }
                AddOpt(group, RvL10n.L("取消 / 暂不扩容", "取消 / 暫不擴容", "Cancel"), _ => { });

                panel.OpenPanel(group);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开储物扩容菜单异常: " + ex.Message);
            }
        }

        private void OpenStationUpgradeMenu(LiveFurnEntry e)
        {
            if (e == null || !CanUpgradeStationEntry(e.Data)) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }

            try
            {
                var panel = CommonOptionPanel.instance;
                var player = GameController.instance?.playerCharacter;
                if (panel == null || player == null) return;

                bool isWorkbench = e.Data.AttrId == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID;
                RvFurnitureSystem.TryGetAnyRvFurnitureMeta(e.Data.AttrId, out string fromName, out _, out _, out _);
                string toName = isWorkbench
                    ? RvL10n.L("重工精密集成工作台 (六合一)", "重工精密集成工作檯 (六合一)", "Precision Multi-Lathe Bench (6-in-1)")
                    : RvL10n.L("全能生化厨药集成台 (四合一)", "全能生化廚藥集成檯 (四合一)", "Bio-Chem & Culinary Station (4-in-1)");

                var specs = isWorkbench
                    ? RvFurnitureSystem.SpecsUpgradeWorkbench
                    : RvFurnitureSystem.SpecsUpgradeKitchen;
                var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                var counts = RvCatalogAndAssets.CountPlayerMaterials(player.characterData, _att?.Vehicle?.vehicleData);
                bool freeBuild = IsDevFreeBuildEnabled();
                bool hasMats = freeBuild || RvCatalogAndAssets.HasAllIngredients(ings, counts);

                var sb = new System.Text.StringBuilder(96);
                for (int i = 0; i < ings.Count; i++)
                {
                    if (i > 0) sb.Append(" · ");
                    counts.TryGetValue(ings[i].ItemId, out int have);
                    sb.Append(ings[i].Name).Append(" ").Append(have).Append("/").Append(ings[i].RequiredCount);
                }

                string shortToName = isWorkbench
                    ? RvL10n.L("重工集成工作台(6合1)", "重工集成工作檯(6合1)", "Precision Multi-Bench (6-in-1)")
                    : RvL10n.L("全能生化厨药台(4合1)", "全能生化廚藥檯(4合1)", "Bio-Chem Kitchen (4-in-1)");

                var group = new CommonOptionGroupData
                {
                    titleStr = RvL10n.L(
                        $"原地升阶 → {shortToName}",
                        $"原地升階 → {shortToName}",
                        $"Upgrade -> {shortToName}"),
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };

                LiveFurnEntry cap = e;
                bool capIsWorkbench = isWorkbench;
                string confirmLbl = freeBuild
                    ? RvL10n.L("立即原地升阶 (保留库存) [免费]", "立即原地升階 (保留庫存) [免費]", "Confirm Upgrade (Keeps Items) [Free]")
                    : RvL10n.L("确认原地升阶 (保留位置与库存)", "確認原地升階 (保留位置與庫存)", "Confirm Upgrade (Keeps Pose & Items)");

                AddOpt(group, confirmLbl, _ =>
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p == null || _att?.Record == null) return;
                    if (!CanUpgradeStationEntry(cap.Data)) return;
                    if (!RvSecuritySystem.CanLocalPlayerAccess(_att, out string d2))
                    {
                        RvManager.ShowToast(d2, true);
                        return;
                    }
                    var sp2 = capIsWorkbench
                        ? RvFurnitureSystem.SpecsUpgradeWorkbench
                        : RvFurnitureSystem.SpecsUpgradeKitchen;
                    var ing2 = RvCatalogAndAssets.ResolveIngredients(sp2);
                    if (!IsDevFreeBuildEnabled() && !RvCatalogAndAssets.ConsumeIngredients(p.characterData, _att?.Vehicle?.vehicleData, ing2))
                    {
                        RvManager.ShowToast(RvL10n.L("升阶材料不足，请先备齐所需材料（背包与房车货舱均会计入）！", "升階材料不足，請先備齊所需材料（背包與房車貨艙均會計入）！", "Not enough upgrade materials (checks backpack & RV trunk)!"), true);
                        return;
                    }

                    RvCabin3DFurnitureItem itemRef = cap.Data;
                    FlushAllRuntimeInventoriesToRecord();
                    itemRef.StorageTier = 1;
                    RebuildAllFromRecord();
                    RvStatePersistence.SaveCurrentWorld();
                    BroadcastFurnMutation("UPD", itemRef);

                    RvManager.ShowToast(RvL10n.L(
                        $"已原地无损升阶为【{toName}】！台面原有物品完整保留，按 [F] 可切换全部集成制造/实验平台。",
                        $"已原地無損升階為【{toName}】！檯面原有物品完整保留，按 [F] 可切換全部集成製造/實驗平台。",
                        $"Upgraded in-place to [{toName}]! Existing station items preserved — press [F] to pick any platform."), true);
                });

                if (!freeBuild)
                {
                    AddIngredientCostLines(group, ings, counts);
                    if (!hasMats)
                        AddOpt(group, RvL10n.L("提示：尚缺材料，请先补齐再升级", "提示：尚缺材料，請先補齊再升級", "Missing materials (checks Bag & RV Trunk)"), _ => { });
                }
                AddOpt(group, RvL10n.L("取消 / 暂不升级", "取消 / 暫不升級", "Cancel"), _ => { });
                panel.OpenPanel(group);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开工作台升阶菜单异常: " + ex.Message);
            }
        }

        internal static void AddIngredientCostLines(
            CommonOptionGroupData group,
            List<RvResolvedIngredient> ings,
            Dictionary<int, int> counts)
        {
            if (group == null || ings == null || ings.Count == 0) return;
            var lineSb = new System.Text.StringBuilder(48);
            for (int i = 0; i < ings.Count; i++)
            {
                if ((i % 2) == 0)
                {
                    lineSb.Clear();
                    lineSb.Append(i == 0 ? RvL10n.L("耗材: ", "耗材: ", "Cost: ") : "      ");
                }
                else
                {
                    lineSb.Append(" · ");
                }
                counts.TryGetValue(ings[i].ItemId, out int have);
                string nm = ings[i].Name ?? "Item";
                if (nm.Length > 6) nm = nm.Substring(0, 5) + "…";
                lineSb.Append(nm).Append(" ").Append(have).Append("/").Append(ings[i].RequiredCount);
                if (have < ings[i].RequiredCount) lineSb.Append(RvL10n.L("[缺]", "[缺]", "!"));

                if ((i % 2) == 1 || i == ings.Count - 1)
                {
                    AddOpt(group, lineSb.ToString(), _ => { });
                }
            }
        }

        private static void AddOpt(CommonOptionGroupData group, string label, Action<Il2CppSystem.Object> cb)
        {
            var opt = new CommonOptionData();
            opt.optionContent = label;
            opt.onSelectAction = (GameController.CommonDelegate)cb;
            group.optionDatas.Add(opt);
        }

        // ---------------------------------------------------------------------
        // Mutation Helpers + Multiplayer Sync (__ZEDRV_F3D__:)
        // ---------------------------------------------------------------------

        internal void AddOrMoveFurniture(RvCabin3DFurnitureItem item, bool isNew)
        {
            if (item == null || _att?.Record == null) return;
            if (isNew)
            {
                _att.Record.Cabin3DFurniture.Add(item);
                SpawnSingleEntry(item);
            }
            else
            {
                FlushAllRuntimeInventoriesToRecord();
                var ex = FindEntry(item.Uid);
                if (ex != null)
                {
                    ex.Data.Zone = item.Zone;
                    ex.Data.BpX = item.BpX;
                    ex.Data.BpY = item.BpY;
                    ex.Data.YawStep = item.YawStep;
                    RebuildAllFromRecord();
                }
            }
            if (_att.CabinCtrl != null)
                UpdateSlideOutFoldAnimation(Mathf.SmoothStep(0f, 1f, _att.CabinCtrl.SlideOutProgress));
            SyncAllVisualsAndAnchors(_att.CabinCtrl != null && _att.CabinCtrl.IsLocalInsideOrRoof);
            RvStatePersistence.SaveCurrentWorld();
            BroadcastFurnMutation(isNew ? "ADD" : "UPD", item);
        }

        internal static bool HasAnyItemsInEntry(LiveFurnEntry e)
        {
            if (e == null) return false;
            if (e.RuntimeInv?.itemList != null && e.RuntimeInv.itemList.Count > 0) return true;
            if (e.StationTo?.objectData != null)
            {
                var stTod = e.StationTo.objectData;
                if ((stTod.inventoryData?.itemList != null && stTod.inventoryData.itemList.Count > 0) ||
                    (stTod.inventoryData2?.itemList != null && stTod.inventoryData2.itemList.Count > 0) ||
                    (stTod.inventoryData3?.itemList != null && stTod.inventoryData3.itemList.Count > 0))
                    return true;
            }
            if (e.Data != null)
            {
                if (e.Data.Inv?.Items != null && e.Data.Inv.Items.Count > 0) return true;
                if (e.Data.Inv2?.Items != null && e.Data.Inv2.Items.Count > 0) return true;
                if (e.Data.Inv3?.Items != null && e.Data.Inv3.Items.Count > 0) return true;
            }
            return false;
        }

        internal void EjectAllEntryItemsSafely(LiveFurnEntry e)
        {
            if (e == null) return;
            var allInvs = new List<InventoryData>(4);
            if (e.RuntimeInv != null) allInvs.Add(e.RuntimeInv);
            if (e.StationTo?.objectData != null)
            {
                var stTod = e.StationTo.objectData;
                if (stTod.inventoryData != null) allInvs.Add(stTod.inventoryData);
                if (stTod.inventoryData2 != null) allInvs.Add(stTod.inventoryData2);
                if (stTod.inventoryData3 != null) allInvs.Add(stTod.inventoryData3);
            }

            var trunk = _att?.Vehicle?.vehicleData?.inventoryData;
            var gc = GameController.instance;
            var player = gc?.playerCharacter;
            int salvaged = 0;

            for (int k = 0; k < allInvs.Count; k++)
            {
                var inv = allInvs[k];
                if (inv?.itemList == null || inv.itemList.Count == 0) continue;
                for (int i = inv.itemList.Count - 1; i >= 0; i--)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue;
                    salvaged++;
                    bool stored = false;
                    if (trunk != null)
                    {
                        try { stored = trunk.TryAddItem(it, false, true); } catch { stored = false; }
                        if (!stored)
                        {
                            try { stored = trunk.AddItem(it, false) > 0; } catch { stored = false; }
                        }
                    }
                    if (!stored && gc != null)
                    {
                        try
                        {
                            Vector2 dropPos = player != null
                                ? (Vector2)player.transform.position
                                : (_att?.Vehicle != null ? (Vector2)_att.Vehicle.transform.position : Vector2.zero);
                            sbyte z = player != null ? (sbyte)Mathf.Clamp(player.standVz, -128, 127) : (sbyte)0;
                            gc.DropItem(it, dropPos, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(z), 0);
                        }
                        catch { }
                    }
                }
                RvStatePersistence.ClearInventoryDataSafely(inv);
            }

            if (trunk != null && salvaged > 0)
            {
                try
                {
                    trunk.SetOccupyDataDirty();
                    trunk.RefreshTotalItemWeight();
                    trunk.NotifyDataChanged(true, null, false);
                }
                catch { }
            }

            if (e.Data != null)
            {
                e.Data.Inv = null;
                e.Data.Inv2 = null;
                e.Data.Inv3 = null;
            }
            if (salvaged > 0)
            {
                RvManager.ShowToast(RvL10n.L(
                    $"拆除前已自动保护并将 {salvaged} 件容器内残留物品转移至房车后备箱/地面，防止丢失！",
                    $"拆除前已自動保護並將 {salvaged} 件容器內殘留物品轉移至房車後車廂/地面，防止遺失！",
                    $"Safely ejected {salvaged} remaining items to RV trunk/ground before dismantling!"), true);
            }
        }

        internal bool RemoveFurniture(string uid, out string blockMsg)
        {
            blockMsg = "";
            var e = FindEntry(uid);
            if (e == null || _att?.Record == null) return false;

            if (e.RuntimeInv?.itemList != null && e.RuntimeInv.itemList.Count > 0)
            {
                blockMsg = RvL10n.L("该柜内还有物品！请先取出物品再拆除回收。", "該櫃內還有物品！請先取出物品再拆除回收。", "Container is not empty! Empty its items before dismantling.");
                return false;
            }
            if (e.StationTo?.objectData != null)
            {
                var stTod = e.StationTo.objectData;
                if ((stTod.inventoryData?.itemList != null && stTod.inventoryData.itemList.Count > 0) ||
                    (stTod.inventoryData2?.itemList != null && stTod.inventoryData2.itemList.Count > 0) ||
                    (stTod.inventoryData3?.itemList != null && stTod.inventoryData3.itemList.Count > 0))
                {
                    blockMsg = RvL10n.L("该工作台/灶台原料、工具或产出栏内还有物品！请先取出后再拆除。", "該工作台/灶台原料、工具或產出欄內還有物品！請先取出後再拆除。", "Station inventories still hold items! Empty them before dismantling.");
                    return false;
                }
            }

            EjectAllEntryItemsSafely(e);
            _att.Record.Cabin3DFurniture.RemoveAll(x => string.Equals(x.Uid, uid, StringComparison.Ordinal));
            DisposeSingleEntry(e);
            _entries.Remove(e);
            RvRespawnAnchorSystem.OnFurnitureRemoved(_att.RvUid, uid);
            RvStatePersistence.SaveCurrentWorld();
            BroadcastFurnMutation("DEL", new RvCabin3DFurnitureItem { Uid = uid });
            return true;
        }

        internal bool RequestClientDismantleFromHost(string uid, out string infoMsg)
        {
            infoMsg = "";
            var e = FindEntry(uid);
            if (e == null || _att?.Record == null || string.IsNullOrEmpty(uid))
            {
                infoMsg = RvL10n.L("未找到目标家具。", "未找到目標家具。", "Furniture not found.");
                return false;
            }
            if (HasAnyItemsInEntry(e))
            {
                infoMsg = e.StationTo != null
                    ? RvL10n.L("该工作台/灶台原料、工具或产出栏内还有物品！请先取出后再拆除。", "該工作台/灶台原料、工具或產出欄內還有物品！請先取出後再拆除。", "Station inventories still hold items! Empty them before dismantling.")
                    : RvL10n.L("该柜内还有物品！请先取出物品再拆除回收。", "該櫃內還有物品！請先取出物品再拆除回收。", "Container is not empty! Empty its items before dismantling.");
                return false;
            }
            if (_pendingClientDismantles.TryGetValue(uid, out float expAt) && Time.unscaledTime < expAt)
            {
                infoMsg = RvL10n.L("正在等待房主核验容器库存，请稍候…", "正在等待房主核驗容器庫存，請稍候…", "Waiting for host inventory verification...");
                return false;
            }

            string sender = RvSecuritySystem.GetLocalPrimaryKey();
            if (string.IsNullOrEmpty(sender)) sender = "client";
            _pendingClientDismantles[uid] = Time.unscaledTime + 3.5f;
            string reqMsg = string.Format(CultureInfo.InvariantCulture,
                "{0}DELREQ|{1}|{2}|{3}", NET_F3D_PREFIX, _att.RvUid, sender, uid);
            if (!ZedRvDirectNet.SendText(reqMsg))
            {
                _pendingClientDismantles.Remove(uid);
                infoMsg = RvL10n.L("网络暂未就绪，无法向房主核验拆除（物品零风险）。", "網路暫未就緒，無法向房主核驗拆除（物品零風險）。", "Network not ready — dismantle canceled safely.");
                return false;
            }
            infoMsg = RvL10n.L("正在向房主核验容器是否为空，核验通过后自动拆除返料…", "正在向房主核驗容器是否為空，核驗通過後自動拆除返料…", "Verifying empty inventory with host before dismantling...");
            return true;
        }

        // ---------------------------------------------------------------------
        // 3D Container & Crafting Station Real-Time Inventory Sync (4号二进制专线)
        // ---------------------------------------------------------------------

        private static ulong HashInvData(ulong h, InventoryData inv)
        {
            const ulong prime = 1099511628211UL;
            if (inv == null || inv.itemList == null)
            {
                h ^= 0x55UL;
                return h * prime;
            }
            int cnt = inv.itemList.Count;
            h ^= (uint)cnt;
            h *= prime;
            for (int i = 0; i < cnt; i++)
            {
                var it = inv.itemList[i];
                if (it == null) { h ^= 0x99UL; h *= prime; continue; }
                h ^= (uint)it.itemId; h *= prime;
                h ^= (uint)Mathf.RoundToInt(it.itemNumberFloat * 100f); h *= prime;
                h ^= (uint)Mathf.RoundToInt(it.durability * 10f); h *= prime;
                h ^= (uint)it.inventoryCoordinate.x; h *= prime;
                h ^= (uint)it.inventoryCoordinate.y; h *= prime;
                h ^= it.rotateFlag ? 1UL : 0UL; h *= prime;
                int subCnt = it.inventoryData?.itemList != null ? it.inventoryData.itemList.Count : 0;
                h ^= (uint)subCnt; h *= prime;
            }
            return h;
        }

        private static ulong ComputeEntryInventoryHash(LiveFurnEntry e)
        {
            if (e == null) return 0UL;
            ulong h = 14695981039346656037UL;
            if (e.RuntimeInv != null)
            {
                h = HashInvData(h, e.RuntimeInv);
            }
            else if (e.StationTo?.objectData != null)
            {
                var tod = e.StationTo.objectData;
                h = HashInvData(h, tod.inventoryData);
                h = HashInvData(h, tod.inventoryData2);
                h = HashInvData(h, tod.inventoryData3);
            }
            return h;
        }

        private static byte[] CompressGzip(byte[] raw)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                gz.Write(raw, 0, raw.Length);
            }
            return ms.ToArray();
        }

        private static byte[] DecompressGzip(byte[] payload, int offset, int count)
        {
            using var src = new MemoryStream(payload, offset, count);
            using var gz = new GZipStream(src, CompressionMode.Decompress);
            using var dst = new MemoryStream();
            gz.CopyTo(dst);
            return dst.ToArray();
        }

        private static byte[] BuildInvBinaryPacket(byte subOp, RvFurnInvNetPacket pkt)
        {
            try
            {
                string json = JsonSerializer.Serialize(pkt);
                byte[] utf8 = Encoding.UTF8.GetBytes(json);
                byte[] gz = CompressGzip(utf8);
                byte[] frame = new byte[2 + gz.Length];
                frame[0] = BIN_OP_FURN_INV;
                frame[1] = subOp;
                Buffer.BlockCopy(gz, 0, frame, 2, gz.Length);
                return frame;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("[ZedRV] 打包 3D 容器库存异常: " + ex.Message);
                return null;
            }
        }

        private static RvFurnInvNetEntry CaptureNetEntryFromLive(LiveFurnEntry e)
        {
            if (e?.Data == null) return null;
            if (e.RuntimeInv != null)
            {
                e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(e.RuntimeInv);
                return new RvFurnInvNetEntry { Uid = e.Data.Uid, Inv = e.Data.Inv };
            }
            if (e.StationTo?.objectData != null)
            {
                var tod = e.StationTo.objectData;
                e.Data.Inv = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData);
                e.Data.Inv2 = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData2);
                e.Data.Inv3 = RvStatePersistence.SnapshotRuntimeInventory(tod.inventoryData3);
                return new RvFurnInvNetEntry { Uid = e.Data.Uid, Inv = e.Data.Inv, Inv2 = e.Data.Inv2, Inv3 = e.Data.Inv3 };
            }
            return null;
        }

        internal void PollAndBroadcastChangedInventories(bool forceImmediateSave = false)
        {
            if (_att == null || string.IsNullOrEmpty(_att.RvUid)) return;
            if (!ZedRvDirectNet.IsOnline() || !ZedRvDirectNet.IsWorldMessagesReady()) return;
            if (!ZedRvDirectNet.IsHost() && !_clientFurnSyncedRvUids.Contains(_att.RvUid)) return;

            bool anyChanged = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e == null || e.Data == null) continue;
                if (e.RuntimeInv == null && e.StationTo == null) continue;

                ulong curHash = ComputeEntryInventoryHash(e);
                if (curHash != e.LastSyncedInvHash)
                {
                    e.LastSyncedInvHash = curHash;
                    BroadcastSingleEntryInventory(e, isAuthoritySync: false);
                    anyChanged = true;
                }
            }
            if (anyChanged || forceImmediateSave)
            {
                if (forceImmediateSave) RvStatePersistence.SaveCurrentWorld();
                else
                {
                    float t = Time.unscaledTime + 1.5f;
                    if (_nextWorldSaveAt < 0f || t < _nextWorldSaveAt) _nextWorldSaveAt = t;
                }
            }
        }

        internal static void OnAnyLootOrCraftPanelClosed()
        {
            if (!ZedRvDirectNet.IsOnline() || !ZedRvDirectNet.IsWorldMessagesReady()) return;
            try
            {
                RvVehicleAttachment.PruneAndCollect(_chillScratchRvs);
                for (int i = 0; i < _chillScratchRvs.Count; i++)
                {
                    _chillScratchRvs[i]?.FurnitureMgr?.PollAndBroadcastChangedInventories(forceImmediateSave: true);
                }
            }
            catch { }
        }

        private void RequestSingleInventoryPull(LiveFurnEntry e)
        {
            if (e?.Data == null || string.IsNullOrEmpty(e.Data.Uid) || _att == null) return;
            if (!ZedRvDirectNet.IsClientOnly() || !ZedRvDirectNet.IsWorldMessagesReady()) return;
            if (Time.unscaledTime - e.LastInvPullReqAt < 0.5f) return;
            e.LastInvPullReqAt = Time.unscaledTime;

            var pkt = new RvFurnInvNetPacket
            {
                RvUid = _att.RvUid,
                SenderKey = RvSecuritySystem.GetLocalPrimaryKey(),
                Seq = ++_invSeqCounter,
                Entries = new List<RvFurnInvNetEntry>(1) { new RvFurnInvNetEntry { Uid = e.Data.Uid } },
            };
            byte[] bin = BuildInvBinaryPacket(INV_SUB_REQ_SINGLE, pkt);
            if (bin != null) ZedRvDirectNet.SendBinary(bin, bin.Length);
        }

        private void BroadcastSingleEntryInventory(LiveFurnEntry e, bool isAuthoritySync)
        {
            if (e?.Data == null || _att == null || !ZedRvDirectNet.IsOnline() || !ZedRvDirectNet.IsWorldMessagesReady()) return;
            var dto = CaptureNetEntryFromLive(e);
            if (dto == null) return;

            var pkt = new RvFurnInvNetPacket
            {
                RvUid = _att.RvUid,
                SenderKey = RvSecuritySystem.GetLocalPrimaryKey(),
                Seq = ++_invSeqCounter,
                IsAuthoritySync = isAuthoritySync,
                Entries = new List<RvFurnInvNetEntry>(1) { dto },
            };
            byte[] bin = BuildInvBinaryPacket(INV_SUB_SINGLE, pkt);
            if (bin != null) ZedRvDirectNet.SendBinary(bin, bin.Length);
        }

        private static void HostSendSingleEntryInvToPeer(RvVehicleAttachment rv, LiveFurnEntry e, NetPeer targetPeer)
        {
            if (rv == null || e?.Data == null || targetPeer == null || !ZedRvDirectNet.IsHost()) return;
            var dto = CaptureNetEntryFromLive(e);
            if (dto == null) return;
            var pkt = new RvFurnInvNetPacket
            {
                RvUid = rv.RvUid,
                SenderKey = RvSecuritySystem.GetLocalPrimaryKey(),
                Seq = ++_invSeqCounter,
                IsAuthoritySync = true,
                Entries = new List<RvFurnInvNetEntry>(1) { dto },
            };
            byte[] bin = BuildInvBinaryPacket(INV_SUB_SINGLE, pkt);
            if (bin != null) ZedRvDirectNet.SendBinaryToPeer(bin, bin.Length, targetPeer);
        }

        internal static void HostSendFullInventoryBinary(string rvUid, RvPersistentRecord rec, NetPeer targetPeer = null)
        {
            if (string.IsNullOrEmpty(rvUid) || rec == null || !ZedRvDirectNet.IsHost()) return;
            try
            {
                var list = new List<RvFurnInvNetEntry>(rec.Cabin3DFurniture != null ? rec.Cabin3DFurniture.Count : 0);
                if (rec.Cabin3DFurniture != null)
                {
                    for (int i = 0; i < rec.Cabin3DFurniture.Count; i++)
                    {
                        var f = rec.Cabin3DFurniture[i];
                        if (f == null || string.IsNullOrEmpty(f.Uid)) continue;
                        if (!IsStorageAttrId(f.AttrId) && !IsCraftingStationAttrId(f.AttrId)) continue;
                        list.Add(new RvFurnInvNetEntry
                        {
                            Uid = f.Uid,
                            Inv = f.Inv,
                            Inv2 = f.Inv2,
                            Inv3 = f.Inv3,
                        });
                    }
                }
                if (list.Count == 0) return;

                var pkt = new RvFurnInvNetPacket
                {
                    RvUid = rvUid,
                    SenderKey = RvSecuritySystem.GetLocalPrimaryKey(),
                    Seq = ++_invSeqCounter,
                    IsAuthoritySync = true,
                    Entries = list,
                };
                byte[] bin = BuildInvBinaryPacket(INV_SUB_FULL_RV, pkt);
                if (bin == null) return;
                if (targetPeer != null) ZedRvDirectNet.SendBinaryToPeer(bin, bin.Length, targetPeer);
                else ZedRvDirectNet.SendBinary(bin, bin.Length);
            }
            catch { }
        }

        private void ApplyRemoteInventoryToEntry(LiveFurnEntry e, RvFurnInvNetEntry remote, bool refreshPanels)
        {
            if (e?.Data == null || remote == null) return;
            e.Data.Inv = remote.Inv;
            e.Data.Inv2 = remote.Inv2;
            e.Data.Inv3 = remote.Inv3;

            if (e.RuntimeInv != null)
            {
                GetStorageDimensions(e.Data.AttrId, Mathf.Clamp(e.Data.StorageTier, 0, 3), out int wantW, out int wantH);
                RvStatePersistence.ExportInventoryToRuntime(e.RuntimeInv, remote.Inv, clearFirst: true);
                if (e.RuntimeInv.inventorySizeX < wantW) e.RuntimeInv.inventorySizeX = wantW;
                if (e.RuntimeInv.inventorySizeY < wantH) e.RuntimeInv.inventorySizeY = wantH;
                e.RuntimeInv.inventoryTitleName = BuildStorageDisplayTitle(e.Data);
                e.LastSyncedInvHash = ComputeEntryInventoryHash(e);

                if (refreshPanels)
                {
                    try
                    {
                        e.RuntimeInv.NotifyDataChanged(true, null, false);
                        var lp = LootInventoryPanel._instance;
                        if (lp != null && lp.gameObject != null && lp.gameObject.activeInHierarchy &&
                            LootInventoryPanel.CurrentOpenInventoryData != null && LootInventoryPanel.CurrentOpenInventoryData.Pointer == e.RuntimeInv.Pointer)
                        {
                            lp.Refresh();
                        }
                        GameController.instance?.RefreshInventoryPanels();
                    }
                    catch { }
                }
            }
            else if (e.StationTo?.objectData != null)
            {
                var tod = e.StationTo.objectData;
                void ReplaceStationInv(InventoryData target, RvSavedInventory src)
                {
                    if (target == null) return;
                    int ow = target.inventorySizeX;
                    int oh = target.inventorySizeY;
                    RvStatePersistence.ExportInventoryToRuntime(target, src, clearFirst: true);
                    if (target.inventorySizeX < ow) target.inventorySizeX = ow;
                    if (target.inventorySizeY < oh) target.inventorySizeY = oh;
                    try { target.NotifyDataChanged(true, null, false); } catch { }
                }
                ReplaceStationInv(tod.inventoryData, remote.Inv);
                ReplaceStationInv(tod.inventoryData2, remote.Inv2);
                ReplaceStationInv(tod.inventoryData3, remote.Inv3);
                e.LastSyncedInvHash = ComputeEntryInventoryHash(e);

                if (refreshPanels)
                {
                    try
                    {
                        var cp = CraftPanel._instance;
                        if (cp != null && cp.gameObject != null && cp.gameObject.activeInHierarchy &&
                            e.StationGo != null && cp.CurrentTargetObject != null &&
                            cp.CurrentTargetObject.Pointer == e.StationGo.Pointer)
                        {
                            cp.materialInventoryPanel?.RefreshItemUI();
                            cp.toolInventoryPanel?.RefreshItemUI();
                            cp.outputInventoryPanel?.RefreshItemUI();
                            cp.RefreshMaterialDrivenUI(true);
                        }
                        GameController.instance?.RefreshInventoryPanels();
                    }
                    catch { }
                }
            }
        }

        internal static void HandleIncomingInventoryBinary(byte[] data, int len, bool isOnHost, int senderPid, NetPeer peer)
        {
            if (data == null || len <= 2 || data[0] != BIN_OP_FURN_INV) return;
            try
            {
                byte subOp = data[1];
                byte[] jsonBytes = DecompressGzip(data, 2, len - 2);
                string json = Encoding.UTF8.GetString(jsonBytes);
                var pkt = JsonSerializer.Deserialize<RvFurnInvNetPacket>(json);
                if (pkt == null || string.IsNullOrEmpty(pkt.RvUid)) return;

                string localKey = RvSecuritySystem.GetLocalPrimaryKey();
                if (!pkt.IsAuthoritySync && subOp != INV_SUB_REQ_SINGLE &&
                    !string.IsNullOrEmpty(pkt.SenderKey) &&
                    string.Equals(pkt.SenderKey, localKey, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var rv = RvManager.FindLiveRvByUid(pkt.RvUid);

                if (subOp == INV_SUB_REQ_SINGLE)
                {
                    if (!isOnHost || peer == null || pkt.Entries == null || pkt.Entries.Count == 0) return;
                    string reqUid = pkt.Entries[0]?.Uid;
                    if (string.IsNullOrEmpty(reqUid)) return;
                    if (rv?.FurnitureMgr != null)
                    {
                        var e = rv.FurnitureMgr.FindEntry(reqUid);
                        if (e != null) HostSendSingleEntryInvToPeer(rv, e, peer);
                        return;
                    }
                    RvStatePersistence.EnsureLoadedForCurrentWorld();
                    if (RvStatePersistence.CurrentStore?.Records != null &&
                        RvStatePersistence.CurrentStore.Records.TryGetValue(pkt.RvUid, out var savedRec) &&
                        savedRec?.Cabin3DFurniture != null)
                    {
                        var savedF = savedRec.Cabin3DFurniture.Find(x => string.Equals(x.Uid, reqUid, StringComparison.Ordinal));
                        if (savedF != null)
                        {
                            var resp = new RvFurnInvNetPacket
                            {
                                RvUid = pkt.RvUid,
                                SenderKey = localKey,
                                Seq = ++_invSeqCounter,
                                IsAuthoritySync = true,
                                Entries = new List<RvFurnInvNetEntry>(1)
                                {
                                    new RvFurnInvNetEntry { Uid = reqUid, Inv = savedF.Inv, Inv2 = savedF.Inv2, Inv3 = savedF.Inv3 }
                                },
                            };
                            byte[] bin = BuildInvBinaryPacket(INV_SUB_SINGLE, resp);
                            if (bin != null) ZedRvDirectNet.SendBinaryToPeer(bin, bin.Length, peer);
                        }
                    }
                    return;
                }

                if (rv?.Record == null || rv.FurnitureMgr == null)
                {
                    if (!isOnHost && pkt.Entries != null)
                    {
                        if (!_pendingClientInvSnapshots.TryGetValue(pkt.RvUid, out var map) || map == null)
                        {
                            map = new Dictionary<string, RvFurnInvNetEntry>(StringComparer.Ordinal);
                            _pendingClientInvSnapshots[pkt.RvUid] = map;
                        }
                        for (int i = 0; i < pkt.Entries.Count; i++)
                        {
                            var pe = pkt.Entries[i];
                            if (pe != null && !string.IsNullOrEmpty(pe.Uid)) map[pe.Uid] = pe;
                        }
                    }
                    else if (isOnHost)
                    {
                        ZedRvDirectNet.SendBinary(data, len, except: peer);
                    }
                    return;
                }

                if (pkt.Entries != null)
                {
                    for (int i = 0; i < pkt.Entries.Count; i++)
                    {
                        var rEntry = pkt.Entries[i];
                        if (rEntry == null || string.IsNullOrEmpty(rEntry.Uid)) continue;
                        var liveE = rv.FurnitureMgr.FindEntry(rEntry.Uid);
                        if (liveE != null)
                        {
                            rv.FurnitureMgr.ApplyRemoteInventoryToEntry(liveE, rEntry, refreshPanels: true);
                        }
                        else if (rv.Record.Cabin3DFurniture != null)
                        {
                            var recF = rv.Record.Cabin3DFurniture.Find(x => string.Equals(x.Uid, rEntry.Uid, StringComparison.Ordinal));
                            if (recF != null)
                            {
                                recF.Inv = rEntry.Inv;
                                recF.Inv2 = rEntry.Inv2;
                                recF.Inv3 = rEntry.Inv3;
                            }
                            else if (!isOnHost)
                            {
                                if (!_pendingClientInvSnapshots.TryGetValue(pkt.RvUid, out var map) || map == null)
                                {
                                    map = new Dictionary<string, RvFurnInvNetEntry>(StringComparer.Ordinal);
                                    _pendingClientInvSnapshots[pkt.RvUid] = map;
                                }
                                map[rEntry.Uid] = rEntry;
                            }
                        }
                    }
                }

                if (isOnHost)
                {
                    RvStatePersistence.SaveCurrentWorld();
                    ZedRvDirectNet.SendBinary(data, len, except: peer);
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("[ZedRV] 解包 3D 容器库存异常: " + ex.Message);
            }
        }

        private static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));

        private static string UnB64(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); } catch { return ""; }
        }

        private static string EncodeSnapshotItemToken(RvCabin3DFurnitureItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Uid)) return "";
            string cleanUid = item.Uid.Replace(',', '_').Replace(';', '_').Replace('|', '_');
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3:F3},{4:F3},{5},{6},{7},{8},{9:F2},{10}",
                cleanUid, item.AttrId, item.Zone, item.BpX, item.BpY, item.YawStep,
                item.SwitchOn ? 1 : 0, item.SearchlightYawStep, item.StorageTier,
                item.WaterLiters, B64(item.CustomName));
        }

        private static bool TryDecodeSnapshotItemToken(string token, out RvCabin3DFurnitureItem item)
        {
            item = null;
            if (string.IsNullOrWhiteSpace(token)) return false;
            string[] cols = token.Split(',');
            if (cols.Length < 9) return false;
            string uid = cols[0];
            if (string.IsNullOrEmpty(uid)) return false;
            if (!int.TryParse(cols[1], out int attrId)) return false;
            int.TryParse(cols[2], out int zone);
            float.TryParse(cols[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpx);
            float.TryParse(cols[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpy);
            int.TryParse(cols[5], out int yaw);
            bool swOn = cols[6] == "1";
            int.TryParse(cols[7], out int lYaw);
            int.TryParse(cols[8], out int sTier);
            float water = 30f;
            if (cols.Length >= 10 && float.TryParse(cols[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float wParsed))
                water = wParsed;
            string cName = cols.Length >= 11 ? UnB64(cols[10]) : "";

            item = new RvCabin3DFurnitureItem
            {
                Uid = uid,
                AttrId = attrId,
                Zone = zone,
                BpX = bpx,
                BpY = bpy,
                YawStep = yaw,
                SwitchOn = swOn,
                SearchlightYawStep = lYaw,
                StorageTier = Mathf.Clamp(sTier, 0, 3),
                WaterLiters = water,
                CustomName = cName,
            };
            return true;
        }

        internal static void HostSendFullSnapshotForRv(RvVehicleAttachment rv, LiteNetLib.NetPeer targetPeer = null)
        {
            if (rv == null || string.IsNullOrEmpty(rv.RvUid) || !ZedRvDirectNet.IsHost()) return;
            try
            {
                rv.FurnitureMgr?.FlushAllRuntimeInventoriesToRecord();
                HostSendFullSnapshotFromRecord(rv.RvUid, rv.Record, targetPeer);
            }
            catch { }
        }

        private static void HostSendFullSnapshotFromRecord(string rvUid, RvPersistentRecord rec, LiteNetLib.NetPeer targetPeer)
        {
            if (string.IsNullOrEmpty(rvUid) || rec == null || !ZedRvDirectNet.IsHost()) return;
            try
            {
                var list = rec.Cabin3DFurniture;
                var sb = new StringBuilder(512);
                sb.Append(NET_F3D_PREFIX).Append("SNAP|").Append(rvUid).Append('|');
                if (list != null && list.Count > 0)
                {
                    bool first = true;
                    for (int i = 0; i < list.Count; i++)
                    {
                        string tk = EncodeSnapshotItemToken(list[i]);
                        if (string.IsNullOrEmpty(tk)) continue;
                        if (!first) sb.Append(';');
                        sb.Append(tk);
                        first = false;
                    }
                }
                string msg = sb.ToString();
                if (targetPeer != null) ZedRvDirectNet.SendTextToPeer(msg, targetPeer);
                else ZedRvDirectNet.SendText(msg);
                HostSendFullInventoryBinary(rvUid, rec, targetPeer);
            }
            catch { }
        }

        internal static void OnClientRvAttached(RvVehicleAttachment rv)
        {
            if (rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            if (!ZedRvDirectNet.IsClientOnly() || !ZedRvDirectNet.IsWorldMessagesReady()) return;

            if (_pendingClientSnapshots.TryGetValue(rv.RvUid, out var pending))
            {
                _pendingClientSnapshots.Remove(rv.RvUid);
                ApplyFullSnapshotToRv(rv, pending);
                _clientFurnSyncedRvUids.Add(rv.RvUid);
                return;
            }

            if (_clientFurnSyncedRvUids.Contains(rv.RvUid)) return;

            float now = Time.unscaledTime;
            if (_clientFurnReqCooldown.TryGetValue(rv.RvUid, out float nextAt) && now < nextAt)
                return;
            _clientFurnReqCooldown[rv.RvUid] = now + 2.5f;
            ZedRvDirectNet.SendText($"{NET_F3D_PREFIX}REQ|{rv.RvUid}");
        }

        private static void ApplyFullSnapshotToRv(RvVehicleAttachment rv, List<RvCabin3DFurnitureItem> remoteList)
        {
            if (rv?.Record == null || rv.FurnitureMgr == null || remoteList == null) return;
            rv.FurnitureMgr.FlushAllRuntimeInventoriesToRecord();

            var prevByUid = new Dictionary<string, RvCabin3DFurnitureItem>(StringComparer.Ordinal);
            if (rv.Record.Cabin3DFurniture != null)
            {
                for (int i = 0; i < rv.Record.Cabin3DFurniture.Count; i++)
                {
                    var oldItem = rv.Record.Cabin3DFurniture[i];
                    if (oldItem != null && !string.IsNullOrEmpty(oldItem.Uid) && !prevByUid.ContainsKey(oldItem.Uid))
                        prevByUid[oldItem.Uid] = oldItem;
                }
            }

            var nextList = new List<RvCabin3DFurnitureItem>(remoteList.Count);
            for (int i = 0; i < remoteList.Count; i++)
            {
                var rItem = remoteList[i];
                if (rItem == null || string.IsNullOrEmpty(rItem.Uid)) continue;
                if (prevByUid.TryGetValue(rItem.Uid, out var reused) && reused != null)
                {
                    reused.AttrId = rItem.AttrId;
                    reused.Zone = rItem.Zone;
                    reused.BpX = rItem.BpX;
                    reused.BpY = rItem.BpY;
                    reused.YawStep = rItem.YawStep;
                    reused.SwitchOn = rItem.SwitchOn;
                    reused.SearchlightYawStep = rItem.SearchlightYawStep;
                    reused.StorageTier = rItem.StorageTier;
                    reused.WaterLiters = rItem.WaterLiters;
                    reused.CustomName = rItem.CustomName;
                    nextList.Add(reused);
                }
                else
                {
                    nextList.Add(rItem);
                }
            }

            rv.Record.Cabin3DFurniture = nextList;
            rv.FurnitureMgr.RebuildAllFromRecord();
        }

        internal void BroadcastFurnMutation(string op, RvCabin3DFurnitureItem item)
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline || _att == null || item == null) return;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "{0}{1}|{2}|{3}|{4}|{5}|{6}|{7:F3}|{8:F3}|{9}|{10}|{11}|{12}|{13:F2}|{14}",
                    NET_F3D_PREFIX, _att.RvUid, sender, op, item.Uid, item.AttrId, item.Zone,
                    item.BpX, item.BpY, item.YawStep, item.SwitchOn ? 1 : 0, item.SearchlightYawStep, item.StorageTier,
                    item.WaterLiters, B64(item.CustomName));
                ZedRvDirectNet.SendText(msg);
            }
            catch { }
        }

        internal static void HandleNetMessage(string rawText, bool isOnHost)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_F3D_PREFIX, StringComparison.Ordinal)) return;
                string body = rawText.Substring(NET_F3D_PREFIX.Length);

                if (body.StartsWith("DELREQ|", StringComparison.Ordinal))
                {
                    if (!isOnHost) return;
                    string[] dp = body.Split('|');
                    if (dp.Length < 4) return;
                    string dRvUid = dp[1];
                    string dReqKey = dp[2];
                    string dFurnUid = dp[3];
                    var dRv = RvManager.FindLiveRvByUid(dRvUid);
                    if (dRv?.FurnitureMgr == null || dRv.Record == null)
                    {
                        if (ZedRvDirectNet.CurrentRxPeer != null)
                            ZedRvDirectNet.SendTextToPeer($"{NET_F3D_PREFIX}DELNO|{dRvUid}|{dReqKey}|{dFurnUid}|missing", ZedRvDirectNet.CurrentRxPeer);
                        return;
                    }
                    dRv.FurnitureMgr.FlushAllRuntimeInventoriesToRecord();
                    var dEntry = dRv.FurnitureMgr.FindEntry(dFurnUid);
                    if (dEntry == null)
                    {
                        if (ZedRvDirectNet.CurrentRxPeer != null)
                            ZedRvDirectNet.SendTextToPeer($"{NET_F3D_PREFIX}DELNO|{dRvUid}|{dReqKey}|{dFurnUid}|missing", ZedRvDirectNet.CurrentRxPeer);
                        return;
                    }
                    if (HasAnyItemsInEntry(dEntry))
                    {
                        if (ZedRvDirectNet.CurrentRxPeer != null)
                        {
                            ZedRvDirectNet.SendTextToPeer($"{NET_F3D_PREFIX}DELNO|{dRvUid}|{dReqKey}|{dFurnUid}|not_empty", ZedRvDirectNet.CurrentRxPeer);
                            HostSendSingleEntryInvToPeer(dRv, dEntry, ZedRvDirectNet.CurrentRxPeer);
                        }
                        return;
                    }
                    int attrIdRemoved = dEntry.Data.AttrId;
                    bool wasUpgraded = IsStationUpgraded(dEntry.Data);
                    if (dRv.FurnitureMgr.RemoveFurniture(dFurnUid, out _))
                    {
                        if (ZedRvDirectNet.CurrentRxPeer != null)
                        {
                            ZedRvDirectNet.SendTextToPeer(
                                $"{NET_F3D_PREFIX}DELOK|{dRvUid}|{dReqKey}|{dFurnUid}|{attrIdRemoved}|{(wasUpgraded ? 1 : 0)}",
                                ZedRvDirectNet.CurrentRxPeer);
                        }
                    }
                    return;
                }

                if (body.StartsWith("DELOK|", StringComparison.Ordinal))
                {
                    if (isOnHost) return;
                    string[] dp = body.Split('|');
                    if (dp.Length < 6) return;
                    string dReqKey = dp[2];
                    string dFurnUid = dp[3];
                    if (!string.Equals(dReqKey, RvSecuritySystem.GetLocalPrimaryKey(), StringComparison.OrdinalIgnoreCase))
                        return;
                    _pendingClientDismantles.Remove(dFurnUid);
                    int.TryParse(dp[4], out int attrIdRemoved);
                    bool wasUpgraded = dp[5] == "1";
                    Rv3DDecorateMode.OnHostApprovedClientDismantle(attrIdRemoved, wasUpgraded);
                    return;
                }

                if (body.StartsWith("DELNO|", StringComparison.Ordinal))
                {
                    if (isOnHost) return;
                    string[] dp = body.Split('|');
                    if (dp.Length < 5) return;
                    string dReqKey = dp[2];
                    string dFurnUid = dp[3];
                    if (!string.Equals(dReqKey, RvSecuritySystem.GetLocalPrimaryKey(), StringComparison.OrdinalIgnoreCase))
                        return;
                    _pendingClientDismantles.Remove(dFurnUid);
                    string reason = dp[4];
                    if (reason == "not_empty")
                    {
                        RvManager.ShowToast(RvL10n.L(
                            "拆除已拦截：容器或工作台内仍有队友存放的物品（已为您同步最新库存）！",
                            "拆除已攔截：容器或工作台內仍有隊友存放的物品（已為您同步最新庫存）！",
                            "Dismantle blocked: teammate items found inside (inventory synced)!"), true);
                    }
                    else
                    {
                        RvManager.ShowToast(RvL10n.L(
                            "该家具已被其他玩家拆除或状态已变更。",
                            "該家具已被其他玩家拆除或狀態已變更。",
                            "Furniture was already dismantled or updated by another player."), false);
                    }
                    return;
                }

                if (body.StartsWith("REQ|", StringComparison.Ordinal))
                {
                    if (!isOnHost) return;
                    string reqRvUid = body.Substring(4).Trim();
                    if (string.IsNullOrEmpty(reqRvUid)) return;
                    var live = RvManager.FindLiveRvByUid(reqRvUid);
                    if (live != null)
                    {
                        HostSendFullSnapshotForRv(live, ZedRvDirectNet.CurrentRxPeer);
                        return;
                    }
                    RvStatePersistence.EnsureLoadedForCurrentWorld();
                    if (RvStatePersistence.CurrentStore?.Records != null &&
                        RvStatePersistence.CurrentStore.Records.TryGetValue(reqRvUid, out var savedRec) &&
                        savedRec != null)
                    {
                        HostSendFullSnapshotFromRecord(reqRvUid, savedRec, ZedRvDirectNet.CurrentRxPeer);
                    }
                    return;
                }

                if (body.StartsWith("SNAP|", StringComparison.Ordinal))
                {
                    if (isOnHost) return;
                    string snapRest = body.Substring(5);
                    int bar = snapRest.IndexOf('|');
                    if (bar <= 0) return;
                    string snapRvUid = snapRest.Substring(0, bar);
                    string payload = snapRest.Substring(bar + 1);
                    if (string.IsNullOrEmpty(snapRvUid)) return;

                    var parsedList = new List<RvCabin3DFurnitureItem>(16);
                    if (!string.IsNullOrEmpty(payload))
                    {
                        string[] tokens = payload.Split(';');
                        for (int i = 0; i < tokens.Length; i++)
                        {
                            if (TryDecodeSnapshotItemToken(tokens[i], out var item))
                                parsedList.Add(item);
                        }
                    }

                    var liveRv = RvManager.FindLiveRvByUid(snapRvUid);
                    if (liveRv != null)
                    {
                        ApplyFullSnapshotToRv(liveRv, parsedList);
                        _clientFurnSyncedRvUids.Add(snapRvUid);
                        _pendingClientSnapshots.Remove(snapRvUid);
                    }
                    else
                    {
                        _pendingClientSnapshots[snapRvUid] = parsedList;
                    }
                    return;
                }

                string[] parts = body.Split('|');
                if (parts.Length < 11) return;

                string rvUid = parts[0];
                string sender = parts[1];
                if (string.Equals(sender, RvSecuritySystem.GetLocalPrimaryKey(), StringComparison.OrdinalIgnoreCase))
                    return;

                string op = parts[2];
                string fUid = parts[3];
                int.TryParse(parts[4], out int attrId);
                int.TryParse(parts[5], out int zone);
                float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpx);
                float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float bpy);
                int.TryParse(parts[8], out int yaw);
                bool swOn = parts[9] == "1";
                int.TryParse(parts[10], out int lYaw);
                int sTier = 0;
                if (parts.Length >= 12) int.TryParse(parts[11], out sTier);
                float waterVal = 30f;
                bool hasWater = parts.Length >= 13 && float.TryParse(parts[12], NumberStyles.Float, CultureInfo.InvariantCulture, out waterVal);
                bool hasCustomName = parts.Length >= 14;
                string cName = hasCustomName ? UnB64(parts[13]) : null;

                var rv = RvManager.FindLiveRvByUid(rvUid);
                if (rv?.Record == null || rv.FurnitureMgr == null)
                {
                    if (isOnHost) ZedRvDirectNet.SendText(rawText, ZedRvDirectNet.CurrentRxPeer);
                    return;
                }

                if (op == "DEL")
                {
                    rv.FurnitureMgr.FlushAllRuntimeInventoriesToRecord();
                    var dying = rv.FurnitureMgr.FindEntry(fUid);
                    if (dying != null) rv.FurnitureMgr.EjectAllEntryItemsSafely(dying);
                    rv.Record.Cabin3DFurniture.RemoveAll(x => string.Equals(x.Uid, fUid, StringComparison.Ordinal));
                    rv.FurnitureMgr.RebuildAllFromRecord();
                    RvRespawnAnchorSystem.OnFurnitureRemoved(rvUid, fUid);
                }
                else
                {
                    rv.FurnitureMgr.FlushAllRuntimeInventoriesToRecord();
                    var ex = rv.Record.Cabin3DFurniture.Find(x => string.Equals(x.Uid, fUid, StringComparison.Ordinal));
                    if (ex == null)
                    {
                        ex = new RvCabin3DFurnitureItem { Uid = fUid, AttrId = attrId };
                        rv.Record.Cabin3DFurniture.Add(ex);
                    }
                    ex.AttrId = attrId;
                    ex.Zone = zone;
                    ex.BpX = bpx;
                    ex.BpY = bpy;
                    ex.YawStep = yaw;
                    ex.SwitchOn = swOn;
                    ex.SearchlightYawStep = lYaw;
                    ex.StorageTier = Mathf.Clamp(sTier, 0, 3);
                    if (hasWater) ex.WaterLiters = waterVal;
                    if (hasCustomName) ex.CustomName = cName;
                    rv.FurnitureMgr.RebuildAllFromRecord();
                }

                if (isOnHost)
                {
                    RvStatePersistence.SaveCurrentWorld();
                    ZedRvDirectNet.SendText(rawText, ZedRvDirectNet.CurrentRxPeer);
                }
            }
            catch { }
        }

        private void DisposeSingleEntry(LiveFurnEntry e)
        {
            if (e == null) return;
            try { e.Inst3D?.Dispose(); } catch { }
            if (e.AnchorGo != null)
            {
                _mgrByAnchorPtr.Remove(e.AnchorGo.Pointer);
                _uidByAnchorPtr.Remove(e.AnchorGo.Pointer);
                _actFByAnchorPtr.Remove(e.AnchorGo.Pointer);
                _actTByAnchorPtr.Remove(e.AnchorGo.Pointer);
                _actUpgradeByAnchorPtr.Remove(e.AnchorGo.Pointer);
                _registeredFurnAnchors.Remove(e.AnchorGo.Pointer);
                _registeredFurnLabels.Remove(e.AnchorGo.Pointer);
                try { InteractManager.instance?.RemoveInteract(e.AnchorGo); } catch { }
                try { UnityEngine.Object.Destroy(e.AnchorGo); } catch { }
                e.AnchorGo = null;
            }
            e.LiveIod = null;
            if (e.FootprintGo != null)
            {
                try { UnityEngine.Object.Destroy(e.FootprintGo); } catch { }
                e.FootprintGo = null;
            }
            if (e.StationGo != null)
            {
                try { UnityEngine.Object.Destroy(e.StationGo); } catch { }
                e.StationGo = null;
                e.StationTo = null;
            }
            try { if (e.LightGo != null) UnityEngine.Object.Destroy(e.LightGo); } catch { }
            e.LightGo = null;
            e.LightComp = null;
        }

        internal void ClearLiveObjectsOnly()
        {
            _pendingSpawnQueue.Clear();
            for (int i = 0; i < _entries.Count; i++)
                DisposeSingleEntry(_entries[i]);
            _entries.Clear();
        }

        internal void Dispose()
        {
            FlushAllRuntimeInventoriesToRecord();
            ClearLiveObjectsOnly();
        }
    }
}
