using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedRV
{
    internal static class RvRoofTurretSystem
    {
        internal const string NET_PREFIX = "__ZEDRV_TUR__:";
        internal const string RV_TURRET_BUTTON_NAME = "ZedRV_TurretSeat";

        internal sealed class RemoteTurretOccupant
        {
            public string SenderKey;
            public int PlayerId;
            public string RvUid;
            public float WorldAimDeg;
            public float LastSeenAt;
        }

        private sealed class TurretAnimState
        {
            public float RecoilL;
            public float RecoilR;
            public float FlashUntilL;
            public float FlashUntilR;
            public float CurrentYawDeg;
            public bool NextRightBarrel;
        }

        internal static bool IsLocalInTurret { get; private set; }
        internal static RvVehicleAttachment LocalTurretRv { get; private set; }
        internal static float LocalTurretAimDeg { get; private set; }

        private static Vector3 _lastLocalGunnerBp;
        private static bool _hasLocalGunnerBp;
        private static Vector2 _lastLocalAimBpDir = new Vector2(0f, -1f);
        private static Vector2 _lastLocalAimWorld2D;
        private static bool _hasLocalAimWorld2D;

        internal static bool TryGetLocalGunnerBp(RvVehicleAttachment rv, out Vector3 gunnerBp)
        {
            if (IsLocalInTurretOf(rv) && _hasLocalGunnerBp)
            {
                gunnerBp = _lastLocalGunnerBp;
                return true;
            }
            gunnerBp = Vector3.zero;
            return false;
        }

        internal static Vector2 GetLocalAimBpDir() => _lastLocalAimBpDir;

        private static bool _hasSavedTriggerState;
        private static bool _savedPhysicalTriggerState;
        private static readonly HashSet<IntPtr> _ignoredVehicleColliders = new HashSet<IntPtr>();
        private static float _nextFireAt = -10f;
        private static float _nextEmptyToastAt = -10f;
        private static float _nextReloadAt = -10f;
        private static float _nextAmmoSwitchAt = -10f;
        private static float _nextAimSendAt = -10f;
        private static float _nextInteractBlockUntil = -10f;
        private static float _lastShotAudioAt = -10f;
        private static float _lastAmmoSaveAt = -10f;
        private static bool _ammoDirty;

        internal const int AMMO_MODE_556 = 1;
        internal const int AMMO_MODE_762 = 2;
        internal const int AMMO_MODE_50BMG = 3;

        private const int AMMO_ID_556 = 102;
        private const int AMMO_ID_762 = 104;
        private const int AMMO_ID_50BMG = 106;
        private const int SHELL_ID_556 = 1002;
        private const int SHELL_ID_762 = 1004;
        private const int SHELL_ID_50BMG = 1006;

        private static Dictionary<int, int> _ammoToShellCache;
        private static bool _shellCacheBuilt;
        private static readonly List<InventoryData> _rvAmmoInvScratch = new List<InventoryData>(12);
        private static readonly List<string> _rvAmmoUidScratch = new List<string>(12);

        private static GameObject _cachedLightBulletPrefab;
        private static GameObject _cachedHeavyBulletPrefab;
        private static AudioClip _cachedLightGunClip;
        private static AudioClip _cachedHeavyGunClip;
        private static bool _assetsSearched;

        private sealed class TimedTracerFx
        {
            public GameObject Go;
            public LineRenderer Lr;
            public Color BaseCol;
            public float Elapsed;
            public float Duration;
        }

        private static GameObject _vfxRootGo;
        private static GameObject _muzzleRigGo;
        private static ParticleSystem _muzzleSmokePs;
        private static ParticleSystemRenderer _muzzleSmokePsRenderer;
        private static readonly List<ParticleSystem> _muzzleFlameSystems = new List<ParticleSystem>(4);
        private static readonly List<ParticleSystemRenderer> _muzzleFlameRenderers = new List<ParticleSystemRenderer>(4);
        private static GameObject _impactRigGo;
        private static readonly List<ParticleSystem> _impactSystems = new List<ParticleSystem>(4);
        private static readonly List<ParticleSystemRenderer> _impactRenderers = new List<ParticleSystemRenderer>(4);
        private static ParticleSystem _fallbackImpactSparkPs;
        private static ParticleSystemRenderer _fallbackImpactSparkPsRenderer;
        private static Light2D _muzzleLight;
        private static float _baseGunLightIntensity = 0.85f;
        private static float _currentGunLightPeak = 0.85f;
        private static float _gunLightFadeDuration = 0.085f;
        private static float _muzzleLightTimer;
        private static Texture2D _fallbackPuffTex;
        private static Material _fallbackPuffMat;
        private static Material _cachedTracerMat;
        private static Texture2D _cachedTracerWhiteTex;
        private static int _lastExcludeQuadLayerId = -1;
        private static readonly List<TimedTracerFx> _tracers = new List<TimedTracerFx>(16);

        private static readonly Dictionary<string, TurretAnimState> _animByRvUid = new Dictionary<string, TurretAnimState>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RemoteTurretOccupant> _remoteByRvUid = new Dictionary<string, RemoteTurretOccupant>(StringComparer.Ordinal);
        private static readonly Dictionary<string, bool> _ammoBoxLoadedFromPackByRv = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static readonly List<RvVehicleAttachment> _scratchRvs = new List<RvVehicleAttachment>(8);
        private static readonly List<string> _staleUids = new List<string>(8);

        internal static int GetMaxTurretAmmo(RvKind kind) => kind == RvKind.HeavyExpandable ? 600 : 300;

        /// <summary>车顶炮塔紧凑友好碰撞半径，释放车顶两侧宽敞过道，绕行顺畅不卡边。</summary>
        internal static float GetRoofTurretCollisionRadiusBp(RvKind kind)
            => kind == RvKind.HeavyExpandable ? 0.32f : 0.24f;

        internal static bool IsLocalInTurretOf(RvVehicleAttachment rv)
            => IsLocalInTurret && rv != null && LocalTurretRv != null && rv.Pointer == LocalTurretRv.Pointer;

        internal static bool IsAnyPlayerInTurretOf(RvVehicleAttachment rv)
        {
            if (rv == null) return false;
            if (IsLocalInTurretOf(rv)) return true;
            if (!string.IsNullOrEmpty(rv.RvUid) &&
                _remoteByRvUid.TryGetValue(rv.RvUid, out var rem) &&
                rem != null && Time.unscaledTime - rem.LastSeenAt < 12f)
            {
                return true;
            }
            return false;
        }

        private static TurretAnimState GetOrCreateAnim(string rvUid)
        {
            if (string.IsNullOrEmpty(rvUid)) rvUid = "default";
            if (!_animByRvUid.TryGetValue(rvUid, out var st) || st == null)
            {
                st = new TurretAnimState();
                _animByRvUid[rvUid] = st;
            }
            return st;
        }

        internal static void ClearAll()
        {
            var player = GameController.instance?.playerCharacter;
            if (IsLocalInTurret && player != null)
            {
                RestoreTurretPhysicsExit(player, LocalTurretRv);
            }
            IsLocalInTurret = false;
            LocalTurretRv = null;
            _hasLocalGunnerBp = false;
            _hasLocalAimWorld2D = false;
            _remoteByRvUid.Clear();
            _animByRvUid.Clear();
            _ammoBoxLoadedFromPackByRv.Clear();
            _ignoredVehicleColliders.Clear();
            _hasSavedTriggerState = false;
            _ammoDirty = false;
            DisposeTurretVfx();
            RvTurretAudio.Dispose();
        }

        internal static void OnVehicleDisposed(RvVehicleAttachment rv)
        {
            if (rv == null) return;
            if (IsLocalInTurretOf(rv))
            {
                var player = GameController.instance?.playerCharacter;
                if (player != null) RestoreTurretPhysicsExit(player, rv);
                IsLocalInTurret = false;
                LocalTurretRv = null;
                _hasLocalGunnerBp = false;
                _hasLocalAimWorld2D = false;
            }
            if (!string.IsNullOrEmpty(rv.RvUid))
            {
                _remoteByRvUid.Remove(rv.RvUid);
                _animByRvUid.Remove(rv.RvUid);
                _ammoBoxLoadedFromPackByRv.Remove(rv.RvUid);
            }
        }

        // ---------------------------------------------------------------------
        // Enter / Exit Roof Turret Seat
        // ---------------------------------------------------------------------

        internal static bool TryEnterTurret(RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (rv == null || rv.Vehicle == null || rv.Record == null || rv.CabinCtrl == null || player == null)
                return false;

            if (!rv.Record.HasRoofTurret)
            {
                RvManager.ShowToast(RvL10n.L(
                    "该房车尚未安装【车顶可操控重机枪塔】，请先在车内中控终端安装！",
                    "該房車尚未安裝【車頂可操控重機槍塔】，請先在車內中控終端安裝！",
                    "Install [Roof Manned Heavy Turret] at the cabin terminal first!"), true);
                return false;
            }

            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return false;
            }

            if (player.isDriving)
            {
                RvManager.ShowToast(RvL10n.L(
                    "驾驶员无法同时操控车顶机枪塔！请让队友来开，或开启自动驾驶后按 [G] 进车厢再上车顶！",
                    "駕駛員無法同時操控車頂機槍塔！請讓隊友來開，或開啟自動駕駛後按 [G] 進車廂再上車頂！",
                    "Cannot operate turret while driving! Have a teammate drive or engage Autopilot first."), true);
                return false;
            }

            if (!string.IsNullOrEmpty(rv.RvUid) &&
                _remoteByRvUid.TryGetValue(rv.RvUid, out var rem) &&
                rem != null && Time.unscaledTime - rem.LastSeenAt < 10f)
            {
                RvManager.ShowToast(RvL10n.L(
                    "车顶机枪塔目前正有队友在操作！",
                    "車頂機槍塔目前正有隊友在操作！",
                    "A teammate is currently manning this roof turret!"), true);
                return false;
            }

            // If inside cabin or on roof deck, transition smoothly onto the turret without dropping to ground
            if (rv.CabinCtrl.IsLocalInsideOrRoof)
            {
                rv.CabinCtrl.ForceLeaveCabinInternal(player, null);
            }
            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
            RvTurretAudio.EnsureInitialized();

            IsLocalInTurret = true;
            LocalTurretRv = rv;
            LocalTurretAimDeg = ComputeDefaultForwardDeg(rv);
            _hasLocalAimWorld2D = false;
            _nextInteractBlockUntil = Time.unscaledTime + 0.40f;
            _nextAmmoSwitchAt = Time.unscaledTime + 0.50f;

            ApplyTurretPhysicsEntry(player, rv);
            SnapLocalGunnerPosition(player, rv, LocalTurretAimDeg);
            BroadcastSeatNet(rv, true);

            string gunTitle = rv.Kind == RvKind.HeavyExpandable
                ? RvL10n.L("双联重机枪塔", "雙聯重機槍塔", "Twin Heavy MG Turret")
                : RvL10n.L("车顶通用机枪塔", "車頂通用機槍塔", "Roof MG Turret");
            string calTag = GetAmmoModeShortLabel(GetEffectiveAmmoMode(rv));
            RvManager.ShowToast(RvL10n.L(
                $"已坐进【{gunTitle} · {calTag}】！鼠标瞄准+左键扫射 · [C] 切弹种 · [R] 装填 · [F] 离开（前盾 -60%）",
                $"已坐進【{gunTitle} · {calTag}】！滑鼠瞄準+左鍵掃射 · [C] 切彈種 · [R] 裝填 · [F] 離開（前盾 -60%）",
                $"Manned [{gunTitle} · {calTag}]! Aim & LMB fire | [C] Ammo Type | [R] Reload | [F] Dismount (-60% shield)"), true);
            return true;
        }

        internal static void ExitTurret(HumanCharacterController player, bool preferRoofDeck = true)
        {
            if (!IsLocalInTurret) return;
            var rv = LocalTurretRv;
            IsLocalInTurret = false;
            LocalTurretRv = null;
            _hasLocalGunnerBp = false;
            _hasLocalAimWorld2D = false;
            _hasLocalAimWorld2D = false;
            _hasLocalGunnerBp = false;
            _nextInteractBlockUntil = Time.unscaledTime + 0.35f;

            if (_ammoDirty)
            {
                _ammoDirty = false;
                RvStatePersistence.SaveCurrentWorld();
            }

            if (rv != null) BroadcastSeatNet(rv, false);
            if (player != null) RestoreTurretPhysicsExit(player, rv);

            if (player != null && rv != null && rv.Vehicle != null && rv.CabinCtrl != null)
            {
                if (preferRoofDeck && rv.Vehicle.vehicleBodyWorkHP > 0f)
                {
                    rv.CabinCtrl.EnterRoofDeckNearTurret(player);
                    return;
                }

                Vector2 safeGround = (Vector2)rv.Vehicle.transform.position + Vector2.down * (rv.Kind == RvKind.HeavyExpandable ? 3.5f : 2.8f);
                try
                {
                    var meta = rv.CabinCtrl.GetMeta();
                    safeGround = rv.CabinCtrl.CabinBpToWorld2D(meta.DoorOutsideBp + new Vector3(-0.45f, 0f, 0f), 0);
                }
                catch { }
                player.transform.position = new Vector3(safeGround.x, safeGround.y, player.transform.position.z);
                if (player.m_rigidbody != null) player.m_rigidbody.velocity = Vector2.zero;
            }
        }

        private static void ApplyTurretPhysicsEntry(HumanCharacterController player, RvVehicleAttachment rv)
        {
            if (player == null || rv == null || rv.Vehicle == null) return;
            if (player.physicalCollider != null)
            {
                if (!_hasSavedTriggerState)
                {
                    _savedPhysicalTriggerState = player.physicalCollider.isTrigger;
                    _hasSavedTriggerState = true;
                }
                player.physicalCollider.isTrigger = true;
                var vCols = rv.Vehicle.GetComponentsInChildren<Collider2D>(true);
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

        private static void RestoreTurretPhysicsExit(HumanCharacterController player, RvVehicleAttachment rv)
        {
            if (player == null) return;
            bool staysInCabinOrRoof = rv != null && rv.CabinCtrl != null && rv.CabinCtrl.IsLocalInsideOrRoof;
            if (player.physicalCollider != null)
            {
                if (!staysInCabinOrRoof && !player.isDriving)
                    player.physicalCollider.isTrigger = false;
                else
                    player.physicalCollider.isTrigger = _hasSavedTriggerState ? _savedPhysicalTriggerState : false;
                _hasSavedTriggerState = false;
                if (rv != null && rv.Vehicle != null)
                {
                    if (!staysInCabinOrRoof && rv.Vehicle.vehicleCollider2D != null)
                    {
                        try { Physics2D.IgnoreCollision(player.physicalCollider, rv.Vehicle.vehicleCollider2D, false); } catch { }
                    }
                    var vCols = rv.Vehicle.GetComponentsInChildren<Collider2D>(true);
                    if (vCols != null)
                    {
                        for (int i = 0; i < vCols.Length; i++)
                        {
                            var vc = vCols[i];
                            if (vc != null && _ignoredVehicleColliders.Contains(vc.Pointer))
                            {
                                try { Physics2D.IgnoreCollision(player.physicalCollider, vc, false); } catch { }
                            }
                        }
                    }
                }
            }
            _ignoredVehicleColliders.Clear();
            if (!staysInCabinOrRoof)
            {
                rv?.SetExteriorHullIgnoreForPlayer(player, false);
            }
        }

        // ---------------------------------------------------------------------
        // Frame Tick & LateUpdate World Synchronization
        // ---------------------------------------------------------------------

        internal static void Tick(float dt, HumanCharacterController player, bool blockingUi)
        {
            TickTurretVfxTimers(dt);

            // 1. Decay all turret recoils & muzzle flashes + update remote gunner visuals
            float now = Time.unscaledTime;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv == null || rv.Rig == null || rv.Record == null || !rv.Record.HasRoofTurret) continue;

                var anim = GetOrCreateAnim(rv.RvUid);
                anim.RecoilL = Mathf.MoveTowards(anim.RecoilL, 0f, 1.4f * Mathf.Max(0.001f, dt));
                anim.RecoilR = Mathf.MoveTowards(anim.RecoilR, 0f, 1.4f * Mathf.Max(0.001f, dt));

                if (!IsLocalInTurretOf(rv) &&
                    !string.IsNullOrEmpty(rv.RvUid) &&
                    _remoteByRvUid.TryGetValue(rv.RvUid, out var rem) &&
                    rem != null && now - rem.LastSeenAt < 12f)
                {
                    anim.CurrentYawDeg = Mathf.MoveTowardsAngle(anim.CurrentYawDeg, rem.WorldAimDeg, 720f * Mathf.Max(0.001f, dt));
                    ApplyRigTurretTransform(rv, anim.CurrentYawDeg, anim);
                }
                else if (!IsLocalInTurretOf(rv))
                {
                    float defWorld = ComputeDefaultForwardDeg(rv);
                    anim.CurrentYawDeg = defWorld;
                    ApplyRigTurretTransform(rv, anim.CurrentYawDeg, anim);
                }
            }

            // Prune timed-out remote occupants
            if (_remoteByRvUid.Count > 0)
            {
                _staleUids.Clear();
                foreach (var kv in _remoteByRvUid)
                {
                    if (kv.Value == null || now - kv.Value.LastSeenAt > 15f)
                        _staleUids.Add(kv.Key);
                }
                for (int i = 0; i < _staleUids.Count; i++)
                    _remoteByRvUid.Remove(_staleUids[i]);
            }

            // 2. Local Gunner Tick
            if (!IsLocalInTurret) return;

            var turRv = LocalTurretRv;
            if (player == null || player.deadFlag || player.isDriving ||
                turRv == null || turRv.Vehicle == null || turRv.Record == null ||
                !turRv.Record.HasRoofTurret || turRv.Vehicle.vehicleBodyWorkHP <= 0f)
            {
                ExitTurret(player, preferRoofDeck: false);
                return;
            }

            if (blockingUi) return;

            // Press [F] or Esc-free dismount to climb off turret onto roof deck
            if (Time.unscaledTime >= _nextInteractBlockUntil && Input.GetKeyDown(KeyCode.F))
            {
                ExitTurret(player, preferRoofDeck: true);
                return;
            }

            // [C] Cycle Turret Caliber (5.56 / 7.62 / .50 BMG for Heavy)
            if (Input.GetKeyDown(KeyCode.C) && Time.unscaledTime >= _nextAmmoSwitchAt)
            {
                _nextAmmoSwitchAt = Time.unscaledTime + 0.30f;
                CycleTurretAmmoMode(turRv, player);
            }

            // [R] Reload Turret Ammo Box from RV Trunk / 3D Lockers / Backpack
            if (Input.GetKeyDown(KeyCode.R) && Time.unscaledTime >= _nextReloadAt)
            {
                _nextReloadAt = Time.unscaledTime + 0.35f;
                ReloadTurretBox(turRv, player, showToast: true);
            }

            // Compute 360-degree aim direction toward mouse cursor
            Vector2 mountW = GetTurretMountWorld2D(turRv);
            var mainCam = Camera.main;
            if (mainCam != null)
            {
                Vector3 mp = Input.mousePosition;
                mp.z = Mathf.Abs(mainCam.transform.position.z - turRv.Vehicle.transform.position.z);
                Vector3 aimW3 = mainCam.ScreenToWorldPoint(mp);
                Vector2 aimW2 = new Vector2(aimW3.x, aimW3.y);
                _lastLocalAimWorld2D = aimW2;
                _hasLocalAimWorld2D = true;
                Vector2 aimDelta = new Vector2(aimW2.x - mountW.x, aimW2.y - mountW.y);
                if (aimDelta.sqrMagnitude > 0.04f)
                {
                    LocalTurretAimDeg = Mathf.Atan2(aimDelta.y, aimDelta.x) * Mathf.Rad2Deg;
                }
            }

            var localAnim = GetOrCreateAnim(turRv.RvUid);
            localAnim.CurrentYawDeg = LocalTurretAimDeg;
            ApplyRigTurretTransform(turRv, LocalTurretAimDeg, localAnim);
            SnapLocalGunnerPosition(player, turRv, LocalTurretAimDeg);

            if (ZedZone.Net.NetworkManager.isOnline && Time.unscaledTime >= _nextAimSendAt)
            {
                _nextAimSendAt = Time.unscaledTime + 0.065f;
                BroadcastAimNet(turRv, LocalTurretAimDeg);
            }

            // Hold Left Mouse Button to Fire
            bool pointerBlocked = RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive;
            if (!pointerBlocked && Input.GetMouseButton(0) && Time.unscaledTime >= _nextFireAt)
            {
                bool isHeavy = turRv.Kind == RvKind.HeavyExpandable;
                int preMode = ResolveActiveShotAmmoMode(turRv);
                GetTurretBallistics(turRv.Kind, preMode, player,
                    out _, out _, out _, out float interval, out _, out _, out _, out _, out _);
                _nextFireAt = Time.unscaledTime + interval;

                if (!TryConsumeOneTurretAmmo(turRv, player, out int firedAmmoId))
                {
                    PlayEmptyClickSound();
                    if (Time.unscaledTime >= _nextEmptyToastAt)
                    {
                        _nextEmptyToastAt = Time.unscaledTime + 2.4f;
                        string calTxt = GetAmmoModeShortLabel(GetEffectiveAmmoMode(turRv));
                        RvManager.ShowToast(RvL10n.L(
                            $"弹箱、房车仓库与背包内均无【{calTxt}】子弹！可按 [C] 切换其他口径。",
                            $"彈箱、房車倉庫與背包內均無【{calTxt}】子彈！可按 [C] 切換其他口徑。",
                            $"Out of [{calTxt}] ammo in box, RV storage & pack! Press [C] to switch caliber."), true);
                    }
                }
                else
                {
                    int shotMode = firedAmmoId >= 0 ? ClassifyAmmoMode(firedAmmoId) : 0;
                    if (shotMode == 0) shotMode = preMode;
                    FireLocalTurretShot(turRv, player, isHeavy, shotMode, firedAmmoId, localAnim);
                }
            }

            if (_ammoDirty && Time.unscaledTime - _lastAmmoSaveAt > 6.0f)
            {
                _ammoDirty = false;
                _lastAmmoSaveAt = Time.unscaledTime;
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        internal static void TickLateUpdateWorldSync(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Vehicle == null) return;
            var player = GameController.instance?.playerCharacter;
            if (IsLocalInTurretOf(rv) && player != null)
            {
                var anim = GetOrCreateAnim(rv.RvUid);
                ApplyRigTurretTransform(rv, LocalTurretAimDeg, anim);
                SnapLocalGunnerPosition(player, rv, LocalTurretAimDeg);
            }

            if (!string.IsNullOrEmpty(rv.RvUid) &&
                _remoteByRvUid.TryGetValue(rv.RvUid, out var rem) &&
                rem != null && Time.unscaledTime - rem.LastSeenAt < 12f)
            {
                try
                {
                    var nps = ZedZone.Net.NetPlayerSync.instance;
                    if (nps != null && rem.PlayerId > 0 && nps.TryGetRemoteController(rem.PlayerId, out var remChar) && remChar != null)
                    {
                        Vector2 seatW = ComputeGunnerSeatWorld2D(rv, rem.WorldAimDeg);
                        remChar.transform.position = new Vector3(seatW.x, seatW.y, remChar.transform.position.z);
                    }
                }
                catch { }
            }
        }

        // ---------------------------------------------------------------------
        // Coordinate Mapping & Rig Rotation
        // ---------------------------------------------------------------------

        private static float ComputeDefaultForwardDeg(RvVehicleAttachment rv)
        {
            if (rv?.CabinCtrl == null || rv.Rig == null) return 0f;
            Vector3 mbp = rv.Rig.TurretMountBp;
            Vector2 p0 = rv.CabinCtrl.CabinBpToWorld2D(mbp, 3);
            Vector2 p1 = rv.CabinCtrl.CabinBpToWorld2D(mbp + new Vector3(0f, -1.0f, 0f), 3);
            Vector2 d = p1 - p0;
            if (d.sqrMagnitude < 1e-5f) return 0f;
            return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        }

        private static Vector2 GetTurretMountWorld2D(RvVehicleAttachment rv)
        {
            if (rv?.CabinCtrl == null || rv.Rig == null)
                return rv?.Vehicle != null ? (Vector2)rv.Vehicle.transform.position : Vector2.zero;
            return rv.CabinCtrl.CabinBpToWorld2D(rv.Rig.TurretMountBp, 3);
        }

        private static Vector3 ComputeGunnerBpFromWorldAim(RvVehicleAttachment rv, float worldAimDeg, out Vector2 aimBpDir)
        {
            aimBpDir = new Vector2(0f, -1f);
            if (rv?.CabinCtrl == null || rv.Rig == null) return Vector3.zero;
            var meta = rv.CabinCtrl.GetMeta();
            Vector3 mbp = rv.Rig.TurretMountBp;
            Vector2 p0 = rv.CabinCtrl.CabinBpToWorld2D(mbp, 3);
            Vector2 pX = rv.CabinCtrl.CabinBpToWorld2D(mbp + new Vector3(1f, 0f, 0f), 3) - p0;
            Vector2 pY = rv.CabinCtrl.CabinBpToWorld2D(mbp + new Vector3(0f, 1f, 0f), 3) - p0;

            float rad = worldAimDeg * Mathf.Deg2Rad;
            Vector2 aimW = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

            float det = pX.x * pY.y - pX.y * pY.x;
            if (Mathf.Abs(det) > 0.02f)
            {
                aimBpDir = new Vector2(
                    (aimW.x * pY.y - aimW.y * pY.x) / det,
                    (-aimW.x * pX.y + aimW.y * pX.x) / det);
            }
            else
            {
                aimBpDir = new Vector2(Vector2.Dot(aimW, pX), Vector2.Dot(aimW, pY));
            }
            if (aimBpDir.sqrMagnitude > 1e-5f) aimBpDir.Normalize();
            else aimBpDir = new Vector2(0f, -1f);

            float standBackBp = rv.Kind == RvKind.HeavyExpandable ? 0.22f : 0.28f;
            float gx = mbp.x - aimBpDir.x * standBackBp;
            float gy = mbp.y - aimBpDir.y * standBackBp;

            if (meta?.RoofDeckBounds != null)
            {
                gx = Mathf.Clamp(gx, meta.RoofDeckBounds.XMin + 0.10f, meta.RoofDeckBounds.XMax - 0.10f);
                gy = Mathf.Clamp(gy, meta.RoofDeckBounds.YMin + 0.10f, meta.RoofDeckBounds.YMax - 0.10f);
            }
            float gz = rv.CabinCtrl.GetRoofFloorZAtBpY(gy) + 0.14f;
            return new Vector3(gx, gy, gz);
        }

        private static Vector2 ComputeGunnerSeatWorld2D(RvVehicleAttachment rv, float worldAimDeg)
        {
            if (rv?.CabinCtrl == null || rv.Rig == null)
                return rv?.Vehicle != null ? (Vector2)rv.Vehicle.transform.position : Vector2.zero;
            Vector3 seatBp = ComputeGunnerBpFromWorldAim(rv, worldAimDeg, out Vector2 aimBpDir);
            if (IsLocalInTurretOf(rv))
            {
                _lastLocalGunnerBp = seatBp;
                _hasLocalGunnerBp = true;
                _lastLocalAimBpDir = aimBpDir;
            }
            return rv.CabinCtrl.CabinBpToWorld2D(seatBp, 3);
        }

        private static void SnapLocalGunnerPosition(HumanCharacterController player, RvVehicleAttachment rv, float worldAimDeg)
        {
            if (player == null || rv == null) return;
            Vector2 seatW = ComputeGunnerSeatWorld2D(rv, worldAimDeg);
            Vector3 cur = player.transform.position;
            player.transform.position = new Vector3(seatW.x, seatW.y, cur.z);
            if (player.m_rigidbody != null) player.m_rigidbody.velocity = Vector2.zero;
        }

        private static void ApplyRigTurretTransform(RvVehicleAttachment rv, float worldAimDeg, TurretAnimState anim)
        {
            if (rv?.Rig == null || rv.CabinCtrl == null) return;
            Vector3 mbp = rv.Rig.TurretMountBp;
            Vector2 p0 = rv.CabinCtrl.CabinBpToWorld2D(mbp, 3);
            Vector2 pFwd = rv.CabinCtrl.CabinBpToWorld2D(mbp + new Vector3(0f, -1.0f, 0f), 3) - p0;
            Vector2 pRight = rv.CabinCtrl.CabinBpToWorld2D(mbp + new Vector3(-1.0f, 0f, 0f), 3) - p0;

            float localYawDeg = 0f;
            if (pFwd.sqrMagnitude > 1e-5f && pRight.sqrMagnitude > 1e-5f)
            {
                Vector2 fN = pFwd.normalized;
                Vector2 rN = pRight.normalized;
                float rad = worldAimDeg * Mathf.Deg2Rad;
                Vector2 aimW = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                float compR = Vector2.Dot(aimW, rN);
                float compF = Vector2.Dot(aimW, fN);
                localYawDeg = Mathf.Atan2(compR, compF) * Mathf.Rad2Deg;
            }

            float now = Time.unscaledTime;
            bool fl = now <= anim.FlashUntilL;
            bool fr = now <= anim.FlashUntilR;
            rv.Rig.SetTurretLocalYawAndRecoil(localYawDeg, anim.RecoilL, anim.RecoilR, fl, fr);
        }

        // ---------------------------------------------------------------------
        // Firing, Real Ballistics & Audio
        // ---------------------------------------------------------------------

        private static Vector2 GetExactTurretMuzzleWorld2D(RvVehicleAttachment rv, bool isHeavy, bool rightBarrel, Vector2 aimDir)
        {
            Vector2 mountW = GetTurretMountWorld2D(rv);
            Vector2 perp = new Vector2(-aimDir.y, aimDir.x);
            float lateralOff = isHeavy ? (rightBarrel ? -0.26f : +0.26f) : 0f;
            Vector2 fallback = mountW + aimDir * (isHeavy ? 1.35f : 1.05f) + perp * lateralOff;
            if (rv?.Rig == null || rv.CabinCtrl == null) return fallback;

            Transform barrelTf = (rightBarrel && rv.Rig.TurretBarrelRightTf != null)
                ? rv.Rig.TurretBarrelRightTf
                : rv.Rig.TurretBarrelLeftTf;
            Vector3 localMuz = (rightBarrel && rv.Rig.TurretBarrelRightTf != null)
                ? rv.Rig.TurretMuzzleLocalRightU
                : rv.Rig.TurretMuzzleLocalLeftU;
            if (barrelTf != null)
            {
                return rv.CabinCtrl.World3DToMap2D(barrelTf.TransformPoint(localMuz), fallback);
            }
            return fallback;
        }

        private static void FireLocalTurretShot(
            RvVehicleAttachment rv,
            HumanCharacterController player,
            bool isHeavy,
            int ammoMode,
            int firedAmmoId,
            TurretAnimState anim)
        {
            bool useRight = false;
            if (isHeavy)
            {
                useRight = anim.NextRightBarrel;
                anim.NextRightBarrel = !anim.NextRightBarrel;
            }

            float coarseRad = LocalTurretAimDeg * Mathf.Deg2Rad;
            Vector2 coarseDir = new Vector2(Mathf.Cos(coarseRad), Mathf.Sin(coarseRad)).normalized;
            Vector2 muzzleW = GetExactTurretMuzzleWorld2D(rv, isHeavy, useRight, coarseDir);

            // 从真实枪口（含高空视角偏移与重型双联左右偏心）重新向鼠标坐标收敛瞄准，实现指哪打哪
            float baseAimDeg = LocalTurretAimDeg;
            if (_hasLocalAimWorld2D)
            {
                Vector2 toCursor = _lastLocalAimWorld2D - muzzleW;
                if (toCursor.sqrMagnitude > 0.36f)
                    baseAimDeg = Mathf.Atan2(toCursor.y, toCursor.x) * Mathf.Rad2Deg;
            }

            float spread = ammoMode == AMMO_MODE_50BMG ? 0.45f : (isHeavy ? 1.05f : 0.85f);
            float shotDeg = baseAimDeg + UnityEngine.Random.Range(-spread, spread);
            float rad = shotDeg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;

            float recoilAmt = ammoMode == AMMO_MODE_50BMG ? 0.19f : 0.14f;
            if (useRight)
            {
                anim.RecoilR = recoilAmt;
                anim.FlashUntilR = Time.unscaledTime + 0.045f;
            }
            else
            {
                anim.RecoilL = recoilAmt;
                anim.FlashUntilL = Time.unscaledTime + 0.045f;
            }

            SpawnTurretRealBullet(rv, player, muzzleW, dir, isHeavy, ammoMode, visualOnlyRemote: false);
            PlayTurretGunshotSound(muzzleW, isHeavy || ammoMode == AMMO_MODE_50BMG);
            TryReturnSpentShell(rv, player, firedAmmoId > 0 ? firedAmmoId : GetPrimaryAmmoIdForMode(ammoMode));

            try
            {
                var gc = GameController.instance;
                if (gc != null && player != null && rv?.Vehicle != null)
                {
                    float noiseR = ammoMode == AMMO_MODE_50BMG ? 34f : (isHeavy ? 26f : 20f);
                    gc.PlayerNoise(muzzleW, noiseR, false, true, rv.Vehicle.ZLevel, player);
                }
            }
            catch { }

            if (ZedZone.Net.NetworkManager.isOnline)
            {
                BroadcastFireNet(rv, muzzleW, dir, isHeavy, useRight, ammoMode);
            }
        }

        private static bool HasSafeCustomPerk(CharacterData cd, int perkId)
        {
            if (cd == null) return false;
            try { return cd.HasCustomPerk(perkId); } catch { return false; }
        }

        internal static void GetTurretBallistics(
            RvKind kind,
            int ammoMode,
            HumanCharacterController gunner,
            out float finalDmg,
            out float baseDmg,
            out float skillBonusPct,
            out float fireInterval,
            out int penetrate,
            out float critRate,
            out float bulletForce,
            out float bulletSpeed,
            out float bulletRange)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            int effMode = ammoMode;
            if (effMode < AMMO_MODE_556 || effMode > (isHeavy ? AMMO_MODE_50BMG : AMMO_MODE_762))
                effMode = AMMO_MODE_762;

            float baseCrit;
            if (isHeavy)
            {
                switch (effMode)
                {
                    case AMMO_MODE_556:
                        baseDmg = 220f; fireInterval = 0.068f; penetrate = 3; baseCrit = 0.20f;
                        bulletForce = 150f; bulletSpeed = 740f; bulletRange = 44f;
                        break;
                    case AMMO_MODE_50BMG:
                        baseDmg = 600f; fireInterval = 0.110f; penetrate = 8; baseCrit = 0.35f;
                        bulletForce = 420f; bulletSpeed = 940f; bulletRange = 62f;
                        break;
                    default: // 7.62mm
                        baseDmg = 340f; fireInterval = 0.075f; penetrate = 4; baseCrit = 0.22f;
                        bulletForce = 210f; bulletSpeed = 780f; bulletRange = 48f;
                        break;
                }
            }
            else
            {
                if (effMode == AMMO_MODE_556)
                {
                    baseDmg = 180f; fireInterval = 0.082f; penetrate = 2; baseCrit = 0.15f;
                    bulletForce = 120f; bulletSpeed = 700f; bulletRange = 38f;
                }
                else
                {
                    baseDmg = 240f; fireInterval = 0.092f; penetrate = 3; baseCrit = 0.16f;
                    bulletForce = 160f; bulletSpeed = 720f; bulletRange = 42f;
                }
            }

            // 接入角色枪械特质、步枪精通与技能加成（避开原版 perk_gunDamageGain=1.0 初始化导致白板双倍坑，白板=1.0x）
            float totalSkillMul = 1.0f;
            float critAdd = 0f;
            float rofMul = 1.0f;
            var cd = gunner?.characterData;
            if (cd != null)
            {
                float perkGun = cd.perk_gunDamageGain > 0.05f ? Mathf.Clamp(cd.perk_gunDamageGain, 0.5f, 3.0f) : 1.0f;
                float rifleSpec = HasSafeCustomPerk(cd, 6112) ? 1.25f : 1.0f;
                float rifleSkillRaw = cd.skillProperty_RifleDamageFloat;
                float rifleSkill = (rifleSkillRaw >= 0.5f)
                    ? Mathf.Clamp(rifleSkillRaw, 0.5f, 3.0f)
                    : (rifleSkillRaw > 0.001f ? 1f + rifleSkillRaw : 1.0f);
                totalSkillMul = Mathf.Clamp(perkGun * rifleSpec * rifleSkill, 0.5f, 4.0f);
                critAdd = Mathf.Max(0f, cd.skillProperty_RangedWeaponCritFloat);

                float rofRaw = cd.skillProperty_RangedWeaponFireIntervalFloat;
                if (rofRaw > 0.5f && rofRaw < 1.5f) rofMul = Mathf.Clamp(rofRaw, 0.72f, 1.25f);
                else if (rofRaw > 0.001f && rofRaw <= 0.45f) rofMul = Mathf.Clamp(1f - rofRaw, 0.72f, 1.0f);
            }

            float cfgMul = ZedRVPlugin.CfgRoofTurretDamageMultiplier != null
                ? Mathf.Clamp(ZedRVPlugin.CfgRoofTurretDamageMultiplier.Value, 0.25f, 5.0f)
                : 1.0f;

            skillBonusPct = (totalSkillMul - 1.0f) * 100f;
            finalDmg = baseDmg * totalSkillMul * cfgMul;
            critRate = Mathf.Clamp(baseCrit + critAdd, 0.05f, 0.85f);
            fireInterval = Mathf.Clamp(fireInterval * rofMul, 0.045f, 0.30f);
        }

        internal static float GetTurretBulletDamage(bool isHeavy, int ammoMode = AMMO_MODE_762, HumanCharacterController gunner = null)
        {
            GetTurretBallistics(
                isHeavy ? RvKind.HeavyExpandable : RvKind.LightCamper,
                ammoMode,
                gunner,
                out float finalDmg, out _, out _, out _, out _, out _, out _, out _, out _);
            return finalDmg;
        }

        private static void SpawnTurretRealBullet(
            RvVehicleAttachment rv,
            HumanCharacterController shooter,
            Vector2 muzzlePos,
            Vector2 dir,
            bool isHeavy,
            int ammoMode,
            bool visualOnlyRemote)
        {
            var gc = GameController.instance;
            if (rv == null || rv.Vehicle == null || gc == null) return;

            GetTurretBallistics(
                rv.Kind,
                ammoMode,
                shooter,
                out float finalDmg, out _, out _, out _, out int pen, out float critRate, out float bulletForce, out float bulletSpeed, out float bulletRange);

            bool spawned = false;
            try
            {
                var pref = GetOrFindBulletPrefab(isHeavy || ammoMode == AMMO_MODE_50BMG, ammoMode);
                if (pref != null)
                {
                    float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    Transform parentTf = gc.bulletParent != null ? gc.bulletParent : null;
                    Vector3 worldSpawn = new Vector3(muzzlePos.x, muzzlePos.y, rv.Vehicle.transform.position.z);
                    Quaternion worldRot = Quaternion.Euler(0f, 0f, angDeg);
                    GameObject bGo = parentTf != null
                        ? UnityEngine.Object.Instantiate(pref, worldSpawn, worldRot, parentTf)
                        : UnityEngine.Object.Instantiate(pref, worldSpawn, worldRot);
                    if (bGo != null)
                    {
                        if (!bGo.activeSelf) bGo.SetActive(true);
                        var bb = bGo.GetComponent<BasicBullet>();
                        if (bb != null)
                        {
                            float dmg = visualOnlyRemote ? 0f : finalDmg;
                            bb.fireWeapon = null;
                            bb.fireCharacter = shooter;
                            bb.playerSideDeviceSource = true;
                            bb.bulletDamage = dmg;
                            bb.bulletSpeed = bulletSpeed;
                            bb.bulletRange = bulletRange;
                            bb.bulletForce = bulletForce;
                            bb.critHitFlag = !visualOnlyRemote && UnityEngine.Random.value < critRate;
                            bb.bounceTime = 0;
                            bb.penetrateTime = pen;
                            bb.trailStyle = BulletTrailStyle.Heavy;
                            bb.bulletTrailDistanceInterval = ammoMode == AMMO_MODE_50BMG ? 1.15f : (isHeavy ? 0.95f : 0.85f);
                            bb.shooterStandVz = shooter != null ? shooter.standVz : (int)rv.Vehicle.ZLevel;
                            bb.startPos = worldSpawn;

                            bb.Init();
                            RegisterIgnoreIdsOnBullet(bb, rv, shooter);
                            bb.bulletDamage = dmg;
                            bb.penetrateTime = pen;
                            bb.bounceTime = 0;
                            bb.bulletForce = bulletForce;
                            bb.bulletTrailDistanceInterval = ammoMode == AMMO_MODE_50BMG ? 1.15f : (isHeavy ? 0.95f : 0.85f);
                            spawned = true;
                        }
                        else
                        {
                            UnityEngine.Object.Destroy(bGo);
                        }
                    }
                }
            }
            catch { }

            float visualRange = ammoMode == AMMO_MODE_50BMG ? 42f : (isHeavy ? 32f : 26f);
            Vector2 endPoint = muzzlePos + dir * visualRange;
            bool hitAnything = false;

            try
            {
                var hits = Physics2D.RaycastAll(muzzlePos, dir, visualRange);
                if (hits != null && hits.Length > 0)
                {
                    float bestDist = float.MaxValue;
                    RaycastHit2D bestHit = default;
                    bool hasBest = false;

                    for (int i = 0; i < hits.Length; i++)
                    {
                        var col = hits[i].collider;
                        if (col == null || col.isTrigger) continue;
                        if (col.GetComponentInParent<BasicVehicle>() == rv.Vehicle) continue;

                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch != null)
                        {
                            if (ch.isPlayer || ch.deadFlag) continue;
                            if (hits[i].distance < bestDist)
                            {
                                bestDist = hits[i].distance;
                                bestHit = hits[i];
                                hasBest = true;
                            }
                            continue;
                        }

                        var to = col.GetComponentInParent<TerrainObject>();
                        if (to != null && hits[i].distance < bestDist)
                        {
                            bestDist = hits[i].distance;
                            bestHit = hits[i];
                            hasBest = true;
                            continue;
                        }

                        var otherVeh = col.GetComponentInParent<BasicVehicle>();
                        if (otherVeh != null && otherVeh != rv.Vehicle && hits[i].distance < bestDist)
                        {
                            bestDist = hits[i].distance;
                            bestHit = hits[i];
                            hasBest = true;
                        }
                    }

                    if (hasBest)
                    {
                        endPoint = bestHit.point;
                        hitAnything = true;
                        if (!spawned && !visualOnlyRemote)
                        {
                            var hitCh = bestHit.collider != null ? bestHit.collider.GetComponentInParent<BasicCharacterController>() : null;
                            if (hitCh != null && !hitCh.isPlayer && !hitCh.deadFlag)
                            {
                                hitCh.OnHit(finalDmg, bestHit.point, dir * bulletForce, null, 1f, true, true, true, true);
                            }
                        }
                    }
                }
            }
            catch { }

            // 绘制高速曳光弹道 + 枪口火焰/火花/硝烟/Light2D 闪光（.50 BMG 自动加粗炽金高爆曳光）
            SpawnTurretTracerFx(rv, muzzlePos, endPoint, isHeavy, ammoMode);
            EmitTurretMuzzleAndImpactVfx(rv, muzzlePos, dir, endPoint, isHeavy || ammoMode == AMMO_MODE_50BMG, !spawned && hitAnything);
        }

        private static void RegisterIgnoreIdsOnBullet(BasicBullet bb, RvVehicleAttachment rv, HumanCharacterController shooter)
        {
            if (bb == null) return;
            RvCabinBallistics.AddOwnRvCollidersToHitSet(bb.m_hitTargetIdSet, rv, shooter);
        }

        private static GameObject GetOrFindBulletPrefab(bool isHeavy, int ammoMode = AMMO_MODE_762)
        {
            if (ammoMode == AMMO_MODE_50BMG && _cachedHeavyBulletPrefab != null) return _cachedHeavyBulletPrefab;
            if (ammoMode != AMMO_MODE_50BMG && !isHeavy && _cachedLightBulletPrefab != null) return _cachedLightBulletPrefab;

            GameObject found = null;
            string[] names;
            if (ammoMode == AMMO_MODE_50BMG)
                names = new[] { "50BMGBullet", "7.62mmBullet", "5.56mmBullet" };
            else if (ammoMode == AMMO_MODE_556)
                names = new[] { "5.56mmBullet", "7.62mmBullet", "50BMGBullet" };
            else
                names = new[] { "7.62mmBullet", "5.56mmBullet", "50BMGBullet" };

            for (int k = 0; k < names.Length && found == null; k++)
            {
                try { found = DeployableItem_Turret.LoadBulletPrefab(names[k]); } catch { }
                if (found == null)
                {
                    try { found = Resources.Load<GameObject>("Bullets/" + names[k]); } catch { }
                }
            }

            if (found == null)
            {
                try
                {
                    var rw = TryFindVanillaRifleTemplate();
                    if (rw != null && rw.bulletPrefab != null) found = rw.bulletPrefab;
                }
                catch { }
            }

            if (found == null)
            {
                try
                {
                    var all = Resources.FindObjectsOfTypeAll<BasicBullet>();
                    if (all != null)
                    {
                        GameObject fallback = null;
                        for (int i = 0; i < all.Length; i++)
                        {
                            var bb = all[i];
                            if (bb == null || bb.gameObject == null) continue;
                            string n = bb.gameObject.name ?? "";
                            if (n.IndexOf(names[0], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                found = bb.gameObject;
                                break;
                            }
                            if (n.IndexOf(names[1], StringComparison.OrdinalIgnoreCase) >= 0)
                                fallback = bb.gameObject;
                            else if (fallback == null &&
                                     n.IndexOf("Bullet", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                     n.IndexOf("Flare", StringComparison.OrdinalIgnoreCase) < 0)
                                fallback = bb.gameObject;
                        }
                        if (found == null) found = fallback;
                    }
                }
                catch { }
            }

            if (found != null)
            {
                if (isHeavy) _cachedHeavyBulletPrefab = found;
                else _cachedLightBulletPrefab = found;
            }
            return found;
        }

        // ---------------------------------------------------------------------
        // 1:1 机甲加特林式枪口火焰 / 火星 / 硝烟 / Light2D 脉冲 & 曳光弹道
        // ---------------------------------------------------------------------

        private static void EnsureFallbackPuffMaterial()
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
                        cols[y * sz + x] = new Color(1f, 1f, 1f, a * a);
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

        private static Material GetOrCreateTracerMaterial()
        {
            if (_cachedTracerMat != null) return _cachedTracerMat;
            if (_cachedTracerWhiteTex == null)
            {
                _cachedTracerWhiteTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                _cachedTracerWhiteTex.hideFlags = HideFlags.HideAndDontSave;
                _cachedTracerWhiteTex.SetPixels32((Il2CppStructArray<Color32>)new[]
                {
                    new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                    new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                });
                _cachedTracerWhiteTex.Apply(false, false);
            }
            var sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                _cachedTracerMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                _cachedTracerMat.mainTexture = _cachedTracerWhiteTex;
            }
            return _cachedTracerMat;
        }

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
                UnityEngine.Object.Destroy(c);
            }
        }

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

        private static void FilterExcludeSortingLayer(Light2D l2d, int excludeLayerId)
        {
            if (l2d == null) return;
            try
            {
                var arr = l2d.m_ApplyToSortingLayers;
                if (arr != null && arr.Length > 0)
                {
                    var keep = new List<int>(arr.Length);
                    for (int i = 0; i < arr.Length; i++)
                    {
                        if (arr[i] != excludeLayerId) keep.Add(arr[i]);
                    }
                    if (keep.Count != arr.Length)
                    {
                        if (keep.Count > 0)
                            l2d.m_ApplyToSortingLayers = (Il2CppStructArray<int>)keep.ToArray();
                        else if (excludeLayerId != 0)
                            l2d.m_ApplyToSortingLayers = (Il2CppStructArray<int>)new int[] { 0 };
                    }
                }
                else if (excludeLayerId != 0)
                {
                    l2d.m_ApplyToSortingLayers = (Il2CppStructArray<int>)new int[] { 0 };
                }
            }
            catch { }
        }

        private static (ParticleSystem, ParticleSystemRenderer) CreateWorldParticleEmitter(
            string goName, Transform parent, bool fadeExpandSmoke)
        {
            var go = new GameObject(goName);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 256;

            var em = ps.emission;
            em.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.65f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            var curve = fadeExpandSmoke
                ? AnimationCurve.Linear(0f, 0.75f, 1f, 1.55f)
                : AnimationCurve.Linear(0f, 1.0f, 1f, 0.25f);
            sol.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.enabled = true;
                if (psr.sharedMaterial == null && _fallbackPuffMat != null)
                    psr.sharedMaterial = _fallbackPuffMat;
            }
            return (ps, psr);
        }

        private static void ResolveRenderSortLayer(RvVehicleAttachment rv, out int unityLayer, out int sortingLayerId, out int quadSortLayerId)
        {
            unityLayer = 0;
            sortingLayerId = 0;
            quadSortLayerId = 0;
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p?.foot1SR != null)
                {
                    unityLayer = p.foot1SR.gameObject.layer;
                    sortingLayerId = p.foot1SR.sortingLayerID;
                }
                var qMr = rv?.GetQuadMeshRendererPublic();
                if (qMr != null)
                {
                    quadSortLayerId = qMr.sortingLayerID;
                    if (sortingLayerId == 0) sortingLayerId = quadSortLayerId;
                    if (unityLayer == 0) unityLayer = qMr.gameObject.layer;
                }
            }
            catch { }
        }

        private static void EnsureCombatVfxSystems(int excludeQuadLayerId)
        {
            if (_vfxRootGo != null)
            {
                if (_muzzleLight != null && excludeQuadLayerId != _lastExcludeQuadLayerId)
                {
                    _lastExcludeQuadLayerId = excludeQuadLayerId;
                    FilterExcludeSortingLayer(_muzzleLight, excludeQuadLayerId);
                }
                return;
            }
            _lastExcludeQuadLayerId = excludeQuadLayerId;
            EnsureFallbackPuffMaterial();
            _muzzleFlameSystems.Clear();
            _muzzleFlameRenderers.Clear();
            _impactSystems.Clear();
            _impactRenderers.Clear();

            _vfxRootGo = new GameObject("ZedRV_TurretVfxRoot");
            _vfxRootGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_vfxRootGo);

            _muzzleRigGo = new GameObject("ZedRV_TurretMuzzleRig");
            _muzzleRigGo.hideFlags = HideFlags.HideAndDontSave;
            _muzzleRigGo.transform.SetParent(_vfxRootGo.transform, false);

            var w = TryFindVanillaRifleTemplate();
            if (w != null)
            {
                try
                {
                    if (w.fireFlameParticle != null)
                    {
                        var flameGo = UnityEngine.Object.Instantiate(w.fireFlameParticle.gameObject);
                        flameGo.name = "RvTurretFlame";
                        flameGo.hideFlags = HideFlags.HideAndDontSave;
                        flameGo.transform.SetParent(_muzzleRigGo.transform, false);
                        flameGo.transform.localPosition = Vector3.zero;
                        flameGo.transform.localRotation = w.fireFlameParticle.transform.localRotation;
                        flameGo.transform.localScale = w.fireFlameParticle.transform.localScale * 1.25f;
                        StripClonedNonVisualScripts(flameGo, false);
                        flameGo.SetActive(true);
                        ConfigureVanillaParticleNode(flameGo, _muzzleFlameSystems, _muzzleFlameRenderers);
                    }
                    if (w.fireSparkParticle != null &&
                        (w.fireFlameParticle == null || !w.fireSparkParticle.transform.IsChildOf(w.fireFlameParticle.transform)))
                    {
                        var sparkGo = UnityEngine.Object.Instantiate(w.fireSparkParticle.gameObject);
                        sparkGo.name = "RvTurretSpark";
                        sparkGo.hideFlags = HideFlags.HideAndDontSave;
                        sparkGo.transform.SetParent(_muzzleRigGo.transform, false);
                        sparkGo.transform.localPosition = Vector3.zero;
                        sparkGo.transform.localRotation = w.fireSparkParticle.transform.localRotation;
                        sparkGo.transform.localScale = w.fireSparkParticle.transform.localScale;
                        StripClonedNonVisualScripts(sparkGo, false);
                        sparkGo.SetActive(true);
                        ConfigureVanillaParticleNode(sparkGo, _muzzleFlameSystems, _muzzleFlameRenderers);
                    }
                }
                catch { }

                try
                {
                    if (w.smokeParticle != null)
                    {
                        var smokeGo = UnityEngine.Object.Instantiate(w.smokeParticle.gameObject);
                        smokeGo.name = "RvTurretSmoke";
                        smokeGo.hideFlags = HideFlags.HideAndDontSave;
                        smokeGo.transform.SetParent(_muzzleRigGo.transform, false);
                        smokeGo.transform.localPosition = Vector3.zero;
                        smokeGo.transform.localRotation = w.smokeParticle.transform.localRotation;
                        smokeGo.transform.localScale = w.smokeParticle.transform.localScale;
                        StripClonedNonVisualScripts(smokeGo, false);
                        smokeGo.SetActive(true);
                        _muzzleSmokePs = smokeGo.GetComponent<ParticleSystem>();
                        if (_muzzleSmokePs != null)
                        {
                            _muzzleSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            var main = _muzzleSmokePs.main;
                            main.simulationSpace = ParticleSystemSimulationSpace.World;
                            main.loop = false;
                            main.playOnAwake = false;
                            main.maxParticles = Math.Max(main.maxParticles, 256);
                        }
                        _muzzleSmokePsRenderer = smokeGo.GetComponent<ParticleSystemRenderer>();
                        if (_muzzleSmokePsRenderer != null) _muzzleSmokePsRenderer.enabled = true;
                    }
                }
                catch { }

                try
                {
                    if (w.gunLight_ground != null)
                    {
                        var lightGo = UnityEngine.Object.Instantiate(w.gunLight_ground.gameObject);
                        lightGo.name = "RvTurretMuzzleLight";
                        lightGo.hideFlags = HideFlags.HideAndDontSave;
                        lightGo.transform.SetParent(_muzzleRigGo.transform, false);
                        lightGo.transform.localPosition = Vector3.zero;
                        lightGo.transform.localRotation = Quaternion.identity;
                        lightGo.transform.localScale = Vector3.one;
                        StripClonedNonVisualScripts(lightGo, true);
                        lightGo.SetActive(true);
                        _muzzleLight = lightGo.GetComponent<Light2D>();
                        if (_muzzleLight != null)
                        {
                            FilterExcludeSortingLayer(_muzzleLight, excludeQuadLayerId);
                            float rawGroundInt = _muzzleLight.intensity;
                            float rawPeak = w.gunLightPeakIntensity > 0.05f
                                ? w.gunLightPeakIntensity
                                : (rawGroundInt > 0.05f ? rawGroundInt : 1.60f);
                            _baseGunLightIntensity = Mathf.Clamp(rawPeak * 0.45f, 0.45f, 0.95f);
                            _gunLightFadeDuration = Mathf.Min(w.gunLightFadeTime > 0.03f ? w.gunLightFadeTime : 0.12f, 0.085f);
                            _muzzleLight.intensity = 0f;
                            _muzzleLight.enabled = false;
                        }
                    }
                }
                catch { }

                try
                {
                    var bb = w.bulletPrefab != null ? w.bulletPrefab.GetComponent<BasicBullet>() : null;
                    if (bb != null && bb.hitEffectPrefab != null)
                    {
                        _impactRigGo = UnityEngine.Object.Instantiate(bb.hitEffectPrefab);
                        _impactRigGo.name = "RvTurretImpactRig";
                        _impactRigGo.hideFlags = HideFlags.HideAndDontSave;
                        _impactRigGo.transform.SetParent(_vfxRootGo.transform, false);
                        StripClonedNonVisualScripts(_impactRigGo, false);
                        _impactRigGo.SetActive(true);
                        ConfigureVanillaParticleNode(_impactRigGo, _impactSystems, _impactRenderers);
                    }
                }
                catch { }
            }

            if (_muzzleSmokePs == null)
                (_muzzleSmokePs, _muzzleSmokePsRenderer) = CreateWorldParticleEmitter("RvTurretSmokeFallback", _muzzleRigGo.transform, true);
            if (_muzzleFlameSystems.Count == 0)
            {
                var (ps, psr) = CreateWorldParticleEmitter("RvTurretFlameFallback", _muzzleRigGo.transform, false);
                _muzzleFlameSystems.Add(ps);
                _muzzleFlameRenderers.Add(psr);
            }
            if (_impactSystems.Count == 0)
                (_fallbackImpactSparkPs, _fallbackImpactSparkPsRenderer) = CreateWorldParticleEmitter("RvTurretImpactFallback", _vfxRootGo.transform, false);
            if (_muzzleLight == null)
            {
                var lightGo = new GameObject("RvTurretMuzzleLightFallback");
                lightGo.hideFlags = HideFlags.HideAndDontSave;
                lightGo.transform.SetParent(_muzzleRigGo.transform, false);
                _muzzleLight = lightGo.AddComponent<Light2D>();
                _muzzleLight.lightType = Light2D.LightType.Point;
                _muzzleLight.pointLightInnerRadius = 1.0f;
                _muzzleLight.pointLightOuterRadius = 26.0f;
                _muzzleLight.pointLightInnerAngle = 360f;
                _muzzleLight.pointLightOuterAngle = 360f;
                _muzzleLight.falloffIntensity = 0.80f;
                _muzzleLight.color = new Color(0.85f, 0.58f, 0.22f, 1f);
                FilterExcludeSortingLayer(_muzzleLight, excludeQuadLayerId);
                _baseGunLightIntensity = 0.80f;
                _gunLightFadeDuration = 0.085f;
                _muzzleLight.intensity = 0f;
                _muzzleLight.enabled = false;
            }
        }

        private static void SpawnTurretTracerFx(RvVehicleAttachment rv, Vector2 start, Vector2 end, bool isHeavy, int ammoMode = AMMO_MODE_762)
        {
            try
            {
                ResolveRenderSortLayer(rv, out int uLayer, out int sLayerId, out _);
                float wz = rv?.Vehicle != null ? rv.Vehicle.transform.position.z : 0f;
                var go = new GameObject("RvTurretTracer");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = uLayer;
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.numCapVertices = 1;
                lr.sortingLayerID = sLayerId;
                lr.sortingOrder = 32;
                bool is50 = ammoMode == AMMO_MODE_50BMG;
                lr.startWidth = is50 ? 0.145f : (isHeavy ? 0.095f : 0.068f);
                lr.endWidth = is50 ? 0.068f : (isHeavy ? 0.045f : 0.032f);
                var mat = GetOrCreateTracerMaterial();
                if (mat != null) lr.sharedMaterial = mat;
                Color baseCol = is50
                    ? new Color(1.0f, 0.72f, 0.28f, 1.0f)
                    : (isHeavy ? new Color(1.0f, 0.86f, 0.42f, 0.96f) : new Color(1.0f, 0.92f, 0.56f, 0.90f));
                lr.startColor = baseCol;
                lr.endColor = is50 ? new Color(1.0f, 0.45f, 0.12f, 0.25f) : new Color(1.0f, 0.68f, 0.24f, 0.15f);
                lr.SetPosition(0, new Vector3(start.x, start.y, wz));
                lr.SetPosition(1, new Vector3(end.x, end.y, wz));
                _tracers.Add(new TimedTracerFx
                {
                    Go = go,
                    Lr = lr,
                    BaseCol = baseCol,
                    Elapsed = 0f,
                    Duration = is50 ? 0.075f : 0.055f,
                });
            }
            catch { }
        }

        private static void EmitTurretMuzzleAndImpactVfx(
            RvVehicleAttachment rv,
            Vector2 muzzle,
            Vector2 dir,
            Vector2 endPoint,
            bool isHeavy,
            bool spawnManualImpact)
        {
            try
            {
                ResolveRenderSortLayer(rv, out int uLayer, out int sLayerId, out int quadLayerId);
                EnsureCombatVfxSystems(quadLayerId);

                float wz = rv?.Vehicle != null ? rv.Vehicle.transform.position.z : 0f;
                float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                if (_muzzleRigGo != null)
                {
                    _muzzleRigGo.transform.position = new Vector3(muzzle.x, muzzle.y, wz);
                    _muzzleRigGo.transform.rotation = Quaternion.Euler(0f, 0f, angDeg);
                    _muzzleRigGo.transform.localScale = Vector3.one * (isHeavy ? 1.15f : 0.90f);
                }

                if (_muzzleLight != null)
                {
                    float dayScale = 1f;
                    try { dayScale = Mathf.Clamp(BasicVehicle.GetHeadLightDayScale(), 0.06f, 1.0f); } catch { }
                    _currentGunLightPeak = _baseGunLightIntensity * dayScale * UnityEngine.Random.Range(0.84f, 1.08f);
                    _muzzleLight.intensity = _currentGunLightPeak;
                    if (!_muzzleLight.enabled) _muzzleLight.enabled = true;
                    _muzzleLightTimer = _gunLightFadeDuration;
                }

                for (int i = 0; i < _muzzleFlameSystems.Count; i++)
                {
                    var ps = _muzzleFlameSystems[i];
                    var psr = i < _muzzleFlameRenderers.Count ? _muzzleFlameRenderers[i] : null;
                    if (ps == null) continue;
                    if (psr != null)
                    {
                        psr.gameObject.layer = uLayer;
                        psr.sortingLayerID = sLayerId;
                        psr.sortingOrder = 32;
                    }
                    bool isSpark = ps.gameObject.name.IndexOf("Spark", StringComparison.OrdinalIgnoreCase) >= 0;
                    ps.Emit(isSpark ? (isHeavy ? 5 : 3) : 2);
                }

                if (_muzzleSmokePs != null)
                {
                    if (_muzzleSmokePsRenderer != null)
                    {
                        _muzzleSmokePsRenderer.gameObject.layer = uLayer;
                        _muzzleSmokePsRenderer.sortingLayerID = sLayerId;
                        _muzzleSmokePsRenderer.sortingOrder = 31;
                    }
                    _muzzleSmokePs.Emit(2);
                }

                if (spawnManualImpact)
                {
                    if (_impactRigGo != null && _impactSystems.Count > 0)
                    {
                        _impactRigGo.transform.position = new Vector3(endPoint.x, endPoint.y, wz);
                        _impactRigGo.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dir.y, -dir.x) * Mathf.Rad2Deg);
                        if (!_impactRigGo.activeSelf) _impactRigGo.SetActive(true);
                        for (int i = 0; i < _impactSystems.Count; i++)
                        {
                            var ps = _impactSystems[i];
                            var psr = i < _impactRenderers.Count ? _impactRenderers[i] : null;
                            if (ps == null) continue;
                            if (psr != null)
                            {
                                psr.gameObject.layer = uLayer;
                                psr.sortingLayerID = sLayerId;
                                psr.sortingOrder = 32;
                            }
                            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                            ps.Play(false);
                        }
                    }
                    else if (_fallbackImpactSparkPs != null)
                    {
                        if (_fallbackImpactSparkPsRenderer != null)
                        {
                            _fallbackImpactSparkPsRenderer.gameObject.layer = uLayer;
                            _fallbackImpactSparkPsRenderer.sortingLayerID = sLayerId;
                            _fallbackImpactSparkPsRenderer.sortingOrder = 32;
                        }
                        Vector2 backDir = -dir;
                        for (int i = 0; i < 4; i++)
                        {
                            float rd = UnityEngine.Random.Range(-50f, 50f) * Mathf.Deg2Rad;
                            float cs = Mathf.Cos(rd);
                            float sn = Mathf.Sin(rd);
                            Vector2 rDir = new Vector2(backDir.x * cs - backDir.y * sn, backDir.x * sn + backDir.y * cs);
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
            catch { }
        }

        private static void TickTurretVfxTimers(float dt)
        {
            if (_muzzleLightTimer > 0f)
            {
                _muzzleLightTimer = Mathf.Max(0f, _muzzleLightTimer - dt);
                if (_muzzleLight != null)
                {
                    float dur = Mathf.Max(0.02f, _gunLightFadeDuration);
                    float u = Mathf.Clamp01(_muzzleLightTimer / dur);
                    _muzzleLight.intensity = _currentGunLightPeak * u;
                    if (_muzzleLightTimer <= 0f && _muzzleLight.enabled)
                        _muzzleLight.enabled = false;
                }
            }

            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                var tr = _tracers[i];
                tr.Elapsed += dt;
                if (tr.Elapsed >= tr.Duration || tr.Go == null || tr.Lr == null)
                {
                    if (tr.Go != null) UnityEngine.Object.Destroy(tr.Go);
                    _tracers.RemoveAt(i);
                    continue;
                }
                float fade = 1f - Mathf.Clamp01(tr.Elapsed / Mathf.Max(0.01f, tr.Duration));
                Color c0 = tr.BaseCol;
                c0.a *= fade;
                tr.Lr.startColor = c0;
                tr.Lr.endColor = new Color(c0.r, c0.g * 0.72f, c0.b * 0.4f, c0.a * 0.15f);
            }
        }

        private static void DisposeTurretVfx()
        {
            for (int i = 0; i < _tracers.Count; i++)
            {
                try { if (_tracers[i].Go != null) UnityEngine.Object.Destroy(_tracers[i].Go); } catch { }
            }
            _tracers.Clear();
            try { if (_vfxRootGo != null) UnityEngine.Object.Destroy(_vfxRootGo); } catch { }
            _vfxRootGo = null;
            _muzzleRigGo = null;
            _impactRigGo = null;
            _muzzleLight = null;
            _muzzleSmokePs = null;
            _muzzleSmokePsRenderer = null;
            _muzzleFlameSystems.Clear();
            _muzzleFlameRenderers.Clear();
            _impactSystems.Clear();
            _impactRenderers.Clear();
            _fallbackImpactSparkPs = null;
            _fallbackImpactSparkPsRenderer = null;
            _muzzleLightTimer = 0f;
            _lastExcludeQuadLayerId = -1;
        }

        private static void EnsureGunAudioClips()
        {
            if (_assetsSearched) return;
            _assetsSearched = true;
            try
            {
                var im = ItemManager.instance;
                var ac = AudioController.instance;
                string lightClipName = null;
                string heavyClipName = null;
                if (im?.itemAttrDic != null)
                {
                    foreach (var kv in im.itemAttrDic)
                    {
                        var rw = kv.Value != null ? kv.Value.TryCast<ItemAttr_RangedWeapon>() : null;
                        if (rw == null || string.IsNullOrEmpty(rw.fireClip)) continue;
                        string n = (rw.ItemName_EN ?? "") + " " + (rw.ItemName ?? "");
                        if (heavyClipName == null && (n.IndexOf("M249", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      n.IndexOf("PKM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      n.IndexOf("RPK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      n.IndexOf("机枪", StringComparison.Ordinal) >= 0))
                        {
                            heavyClipName = rw.fireClip;
                        }
                        else if (lightClipName == null && (n.IndexOf("AK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                           n.IndexOf("M4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                           n.IndexOf("Rifle", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            lightClipName = rw.fireClip;
                        }
                    }
                }

                var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
                if (clips != null)
                {
                    AudioClip anyGun = null;
                    for (int i = 0; i < clips.Length; i++)
                    {
                        var c = clips[i];
                        if (c == null || string.IsNullOrEmpty(c.name)) continue;
                        if (!string.IsNullOrEmpty(heavyClipName) && string.Equals(c.name, heavyClipName, StringComparison.OrdinalIgnoreCase))
                            _cachedHeavyGunClip = c;
                        if (!string.IsNullOrEmpty(lightClipName) && string.Equals(c.name, lightClipName, StringComparison.OrdinalIgnoreCase))
                            _cachedLightGunClip = c;
                        if (anyGun == null &&
                            (c.name.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             c.name.IndexOf("gun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             c.name.IndexOf("shot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             c.name.IndexOf("ak", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             c.name.IndexOf("m4", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            anyGun = c;
                        }
                    }
                    if (_cachedHeavyGunClip == null) _cachedHeavyGunClip = _cachedLightGunClip ?? anyGun;
                    if (_cachedLightGunClip == null) _cachedLightGunClip = _cachedHeavyGunClip ?? anyGun;
                }
                if (_cachedHeavyGunClip == null && ac != null) _cachedHeavyGunClip = ac.weaponBlastClip;
                if (_cachedLightGunClip == null && ac != null) _cachedLightGunClip = ac.weaponBlastClip;
            }
            catch { }
        }

        private static void PlayTurretGunshotSound(Vector2 pos, bool isHeavy)
        {
            if (Time.unscaledTime - _lastShotAudioAt < 0.045f) return;
            _lastShotAudioAt = Time.unscaledTime;
            try
            {
                if (RvTurretAudio.PlayTurretShot(pos, isHeavy))
                    return;

                EnsureGunAudioClips();
                var ac = AudioController.instance;
                var clip = isHeavy ? _cachedHeavyGunClip : _cachedLightGunClip;
                if (ac != null && clip != null)
                {
                    ac.PlayAt(clip, new Vector3(pos.x, pos.y, 0f), 0.72f, AudioSpatial.Large, 0f, AudioCategory.Sfx);
                }
            }
            catch { }
        }

        private static void PlayEmptyClickSound()
        {
            if (Time.unscaledTime - _lastShotAudioAt < 0.25f) return;
            _lastShotAudioAt = Time.unscaledTime;
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.noAmmoClip != null) ac.Play(ac.noAmmoClip);
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Turret Ammo Economy: Box -> RV Trunk/Lockers -> Player Pack + Shell Recovery
        // ---------------------------------------------------------------------

        internal static int GetEffectiveAmmoMode(RvVehicleAttachment rv)
        {
            if (rv?.Record == null) return AMMO_MODE_762;
            bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
            int mode = rv.Record.TurretAmmoMode;
            if (mode == AMMO_MODE_556 || mode == AMMO_MODE_762 || (isHeavy && mode == AMMO_MODE_50BMG))
                return mode;

            if (rv.Record.TurretAmmoCount > 0 && rv.Record.TurretAmmoItemId >= 0)
            {
                int derived = ClassifyAmmoMode(rv.Record.TurretAmmoItemId);
                if (derived == AMMO_MODE_556 || derived == AMMO_MODE_762 || (isHeavy && derived == AMMO_MODE_50BMG))
                    return derived;
            }
            return AMMO_MODE_762;
        }

        private static int ResolveActiveShotAmmoMode(RvVehicleAttachment rv)
        {
            if (rv?.Record != null && rv.Record.TurretAmmoCount > 0 && rv.Record.TurretAmmoItemId >= 0)
            {
                int boxMode = ClassifyAmmoMode(rv.Record.TurretAmmoItemId);
                if (boxMode != 0)
                {
                    if (rv.Kind == RvKind.HeavyExpandable || boxMode != AMMO_MODE_50BMG)
                        return boxMode;
                }
            }
            return GetEffectiveAmmoMode(rv);
        }

        internal static string GetAmmoModeShortLabel(int ammoMode)
        {
            switch (ammoMode)
            {
                case AMMO_MODE_556: return "5.56mm";
                case AMMO_MODE_50BMG: return ".50 BMG";
                default: return "7.62mm";
            }
        }

        private static int GetPrimaryAmmoIdForMode(int ammoMode)
        {
            switch (ammoMode)
            {
                case AMMO_MODE_556: return AMMO_ID_556;
                case AMMO_MODE_50BMG: return AMMO_ID_50BMG;
                default: return AMMO_ID_762;
            }
        }

        internal static int ClassifyAmmoMode(int itemId)
        {
            if (itemId < 0) return 0;
            if (itemId == AMMO_ID_556) return AMMO_MODE_556;
            if (itemId == AMMO_ID_762) return AMMO_MODE_762;
            if (itemId == AMMO_ID_50BMG) return AMMO_MODE_50BMG;
            try
            {
                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(itemId) : null;
                if (attr == null || attr.itemType != ItemType.Ammo) return 0;
                string all = (attr.ItemName ?? "") + " " + (attr.itemName ?? "") + " " + (attr.ItemName_EN ?? "");
                if (all.IndexOf("壳", StringComparison.Ordinal) >= 0 ||
                    all.IndexOf("casing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    all.IndexOf("shell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    all.IndexOf("气", StringComparison.Ordinal) >= 0 ||
                    all.IndexOf("air", StringComparison.OrdinalIgnoreCase) >= 0)
                    return 0;

                if ((all.IndexOf("50 BMG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     all.IndexOf("50BMG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     all.IndexOf("12.7", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     all.IndexOf("反器材", StringComparison.Ordinal) >= 0) &&
                    all.IndexOf("AE", StringComparison.OrdinalIgnoreCase) < 0 &&
                    all.IndexOf("手枪", StringComparison.Ordinal) < 0 &&
                    all.IndexOf("Pistol", StringComparison.OrdinalIgnoreCase) < 0)
                    return AMMO_MODE_50BMG;

                if (all.IndexOf("5.56", StringComparison.OrdinalIgnoreCase) >= 0)
                    return AMMO_MODE_556;
                if (all.IndexOf("7.62", StringComparison.OrdinalIgnoreCase) >= 0)
                    return AMMO_MODE_762;
                return 0;
            }
            catch { return 0; }
        }

        internal static bool IsAmmoIdMatchingMode(int itemId, int targetMode, RvKind kind)
        {
            int m = ClassifyAmmoMode(itemId);
            if (m == 0) return false;
            if (kind != RvKind.HeavyExpandable && m == AMMO_MODE_50BMG) return false;
            return m == targetMode;
        }

        internal static bool IsTurretCompatibleAmmo(int itemId) => ClassifyAmmoMode(itemId) != 0;

        private static void CollectPlayerPackInventories(CharacterData cd, List<InventoryData> outInvs)
        {
            if (cd == null || outInvs == null) return;
            var visited = new HashSet<IntPtr>();
            void Collect(InventoryData inv, int depth)
            {
                if (inv == null || inv.itemList == null || depth > 2) return;
                if (!visited.Add(inv.Pointer)) return;
                outInvs.Add(inv);
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it != null && it.inventoryData != null && depth < 2)
                        Collect(it.inventoryData, depth + 1);
                }
            }
            Collect(cd.inventoryData, 0);
            try
            {
                var carried = cd.GetCarriedInventoryList();
                if (carried != null)
                    for (int i = 0; i < carried.Count; i++) Collect(carried[i], 0);
            }
            catch { }
        }

        private static void CollectRvAmmoInventories(RvVehicleAttachment rv, List<InventoryData> outInvs, List<string> outFurnUids)
        {
            outInvs.Clear();
            outFurnUids.Clear();
            if (rv == null) return;
            var trunk = rv.Vehicle?.vehicleData?.inventoryData;
            if (trunk != null)
            {
                outInvs.Add(trunk);
                outFurnUids.Add("");
            }
            rv.FurnitureMgr?.CollectTurretAmmoInventories(outInvs, outFurnUids);
        }

        private static int CountAmmoInInventoryList(List<InventoryData> invs, int targetMode, RvKind kind)
        {
            if (invs == null) return 0;
            int total = 0;
            for (int k = 0; k < invs.Count; k++)
            {
                var inv = invs[k];
                if (inv?.itemList == null) continue;
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue;
                    if (IsAmmoIdMatchingMode(it.itemId, targetMode, kind))
                    {
                        int q = Mathf.RoundToInt(Mathf.Max(0f, it.itemNumberFloat));
                        if (q <= 0) q = 1;
                        total += q;
                    }
                }
            }
            return total;
        }

        internal static int CountPackCompatibleAmmo(CharacterData cd, int targetMode, RvKind kind)
        {
            if (cd == null) return 0;
            var list = new List<InventoryData>(8);
            CollectPlayerPackInventories(cd, list);
            return CountAmmoInInventoryList(list, targetMode, kind);
        }

        internal static int CountRvStorageCompatibleAmmo(RvVehicleAttachment rv, int targetMode)
        {
            if (rv == null) return 0;
            CollectRvAmmoInventories(rv, _rvAmmoInvScratch, _rvAmmoUidScratch);
            return CountAmmoInInventoryList(_rvAmmoInvScratch, targetMode, rv.Kind);
        }

        private static int ResolveShellIdForAmmo(int firedAmmoId)
        {
            if (!_shellCacheBuilt)
            {
                var im = ItemManager.instance;
                if (im != null)
                {
                    _ammoToShellCache = new Dictionary<int, int>(32)
                    {
                        [AMMO_ID_556] = SHELL_ID_556,
                        [AMMO_ID_762] = SHELL_ID_762,
                        [AMMO_ID_50BMG] = SHELL_ID_50BMG,
                    };
                    try
                    {
                        var rws = im.rangedWeaponList;
                        if (rws != null)
                        {
                            for (int i = 0; i < rws.Count; i++)
                            {
                                var rw = rws[i];
                                // 严禁 shellId <= 0（原版 ID=0 是木材！）
                                if (rw == null || rw.ammoId < 0 || rw.shellId <= 0) continue;
                                if (!_ammoToShellCache.ContainsKey(rw.ammoId))
                                {
                                    var sAttr = im.FindItemAttrById(rw.shellId);
                                    if (sAttr != null)
                                        _ammoToShellCache[rw.ammoId] = rw.shellId;
                                }
                            }
                        }
                        _shellCacheBuilt = true;
                    }
                    catch { }
                }
            }

            if (_ammoToShellCache != null && _ammoToShellCache.TryGetValue(firedAmmoId, out int cached) && cached > 0)
                return cached;

            int mode = ClassifyAmmoMode(firedAmmoId);
            if (mode == AMMO_MODE_556) return SHELL_ID_556;
            if (mode == AMMO_MODE_50BMG) return SHELL_ID_50BMG;
            if (mode == AMMO_MODE_762) return SHELL_ID_762;
            return -1;
        }

        private static void TryReturnSpentShell(RvVehicleAttachment rv, HumanCharacterController player, int firedAmmoId)
        {
            if (rv == null) return;
            int shellId = ResolveShellIdForAmmo(firedAmmoId);
            if (shellId <= 0) return; // 严格杜绝 0 (木材) 伪空壳

            var im = ItemManager.instance;
            var shellAttr = im != null ? im.FindItemAttrById(shellId) : null;
            if (shellAttr == null) return;

            var shellItem = im.GetRandomDataByAttr(shellAttr, false, false) ?? new ItemData();
            shellItem.itemId = shellId;
            shellItem.itemNumberFloat = 1f;

            CollectRvAmmoInventories(rv, _rvAmmoInvScratch, _rvAmmoUidScratch);
            for (int i = 0; i < _rvAmmoInvScratch.Count; i++)
            {
                var inv = _rvAmmoInvScratch[i];
                if (inv == null) continue;
                bool added = false;
                try { added = inv.TryAddItem(shellItem, true, true); } catch { added = false; }
                if (added)
                {
                    string fUid = _rvAmmoUidScratch[i];
                    if (!string.IsNullOrEmpty(fUid))
                        rv.FurnitureMgr?.NotifyRuntimeContainerMutated(fUid, immediateBroadcast: false);
                    return;
                }
            }

            // 车仓满时，安全掉落在车顶机枪塔甲板旁（自动随 RvDeckItemLayerSystem 绑定车顶）
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    Vector2 dropPos = GetTurretMountWorld2D(rv) + UnityEngine.Random.insideUnitCircle * 0.32f;
                    sbyte z = player != null ? (sbyte)Mathf.Clamp(player.standVz, -128, 127) : (sbyte)0;
                    gc.DropItem(shellItem, dropPos, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(z), 0);
                }
            }
            catch { }
        }

        private static bool TryConsumeOneTurretAmmo(RvVehicleAttachment rv, HumanCharacterController player, out int firedAmmoId)
        {
            firedAmmoId = -1;
            if (rv?.Record == null) return false;
            if (rv.Record.TurretAmmoCount > 0)
            {
                rv.Record.TurretAmmoCount--;
                firedAmmoId = rv.Record.TurretAmmoItemId > 0
                    ? rv.Record.TurretAmmoItemId
                    : GetPrimaryAmmoIdForMode(GetEffectiveAmmoMode(rv));
                _ammoDirty = true;
                return true;
            }

            int targetMode = GetEffectiveAmmoMode(rv);

            // 第2优先：房车后备箱 + 车内 3D 枪柜/吊柜
            CollectRvAmmoInventories(rv, _rvAmmoInvScratch, _rvAmmoUidScratch);
            for (int k = 0; k < _rvAmmoInvScratch.Count; k++)
            {
                var inv = _rvAmmoInvScratch[k];
                if (inv?.itemList == null) continue;
                for (int j = inv.itemList.Count - 1; j >= 0; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || !IsAmmoIdMatchingMode(it.itemId, targetMode, rv.Kind)) continue;
                    firedAmmoId = it.itemId;
                    int qty = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    if (qty <= 1)
                        inv.RemoveItem(it, true);
                    else
                    {
                        it.itemNumberFloat = qty - 1;
                        try { inv.RefreshTotalItemWeight(); inv.NotifyDataChanged(true, it, false); } catch { }
                    }
                    string fUid = _rvAmmoUidScratch[k];
                    if (!string.IsNullOrEmpty(fUid))
                        rv.FurnitureMgr?.NotifyRuntimeContainerMutated(fUid, immediateBroadcast: false);
                    return true;
                }
            }

            // 第3优先：玩家随身背包及携行容器
            if (player?.characterData == null) return false;
            var packInvs = new List<InventoryData>(8);
            CollectPlayerPackInventories(player.characterData, packInvs);
            for (int k = 0; k < packInvs.Count; k++)
            {
                var inv = packInvs[k];
                if (inv?.itemList == null) continue;
                for (int j = inv.itemList.Count - 1; j >= 0; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || !IsAmmoIdMatchingMode(it.itemId, targetMode, rv.Kind)) continue;
                    firedAmmoId = it.itemId;
                    int qty = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    if (qty <= 1)
                        inv.RemoveItem(it, true);
                    else
                    {
                        it.itemNumberFloat = qty - 1;
                        try { inv.RefreshTotalItemWeight(); inv.NotifyDataChanged(true, it, false); } catch { }
                    }
                    return true;
                }
            }
            return false;
        }

        internal static void CycleTurretAmmoMode(RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (rv?.Record == null) return;
            bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
            int curMode = GetEffectiveAmmoMode(rv);
            int nextMode;
            if (isHeavy)
            {
                nextMode = curMode == AMMO_MODE_556 ? AMMO_MODE_762 :
                    (curMode == AMMO_MODE_762 ? AMMO_MODE_50BMG : AMMO_MODE_556);
            }
            else
            {
                nextMode = curMode == AMMO_MODE_556 ? AMMO_MODE_762 : AMMO_MODE_556;
            }

            string rvKey = string.IsNullOrEmpty(rv.RvUid) ? "default" : rv.RvUid;
            bool preferPack = _ammoBoxLoadedFromPackByRv.TryGetValue(rvKey, out bool fromPack) && fromPack;

            int refundedCount = 0;
            int refundedToRv = 0;
            int refundedToPack = 0;
            int refundedDropped = 0;

            if (rv.Record.TurretAmmoCount > 0)
            {
                int retId = rv.Record.TurretAmmoItemId > 0 ? rv.Record.TurretAmmoItemId : GetPrimaryAmmoIdForMode(curMode);
                var im = ItemManager.instance;
                var retAttr = im != null ? im.FindItemAttrById(retId) : null;
                if (retAttr == null)
                {
                    retId = GetPrimaryAmmoIdForMode(curMode);
                    retAttr = im != null ? im.FindItemAttrById(retId) : null;
                }

                int remain = rv.Record.TurretAmmoCount;
                refundedCount = remain;
                rv.Record.TurretAmmoCount = 0;

                if (im != null && retAttr != null && remain > 0)
                {
                    var rvInvs = new List<InventoryData>(12);
                    var rvUids = new List<string>(12);
                    CollectRvAmmoInventories(rv, rvInvs, rvUids);

                    var packInvs = new List<InventoryData>(8);
                    if (player?.characterData != null)
                        CollectPlayerPackInventories(player.characterData, packInvs);

                    var refundTargets = new List<InventoryData>(rvInvs.Count + packInvs.Count);
                    var refundUids = new List<string>(rvInvs.Count + packInvs.Count);
                    var refundIsPack = new List<bool>(rvInvs.Count + packInvs.Count);
                    if (preferPack)
                    {
                        for (int i = 0; i < packInvs.Count; i++) { refundTargets.Add(packInvs[i]); refundUids.Add(""); refundIsPack.Add(true); }
                        for (int i = 0; i < rvInvs.Count; i++) { refundTargets.Add(rvInvs[i]); refundUids.Add(rvUids[i]); refundIsPack.Add(false); }
                    }
                    else
                    {
                        for (int i = 0; i < rvInvs.Count; i++) { refundTargets.Add(rvInvs[i]); refundUids.Add(rvUids[i]); refundIsPack.Add(false); }
                        for (int i = 0; i < packInvs.Count; i++) { refundTargets.Add(packInvs[i]); refundUids.Add(""); refundIsPack.Add(true); }
                    }

                    int maxSt = Mathf.Max(1, retAttr.stackNumber);
                    var modifiedFurnUids = new HashSet<string>(StringComparer.Ordinal);
                    int safetyLoop = 64;
                    while (remain > 0 && safetyLoop-- > 0)
                    {
                        bool anyMovedThisRound = false;
                        for (int i = 0; i < refundTargets.Count && remain > 0; i++)
                        {
                            var targetInv = refundTargets[i];
                            if (targetInv == null) continue;
                            int tryBatch = Mathf.Min(remain, maxSt);
                            var retItem = im.GetRandomDataByAttr(retAttr, false, false) ?? new ItemData();
                            retItem.itemId = retId;
                            retItem.itemNumberFloat = tryBatch;
                            bool partial = false;
                            bool ok = false;
                            try { ok = targetInv.TryAddItem(retItem, out partial, true, true); } catch { ok = false; }
                            int leftAfter = (ok && !partial) ? 0 : Mathf.Clamp(Mathf.RoundToInt(retItem.itemNumberFloat), 0, tryBatch);
                            int moved = tryBatch - leftAfter;
                            if (moved > 0)
                            {
                                remain -= moved;
                                anyMovedThisRound = true;
                                if (refundIsPack[i]) refundedToPack += moved;
                                else refundedToRv += moved;
                                if (!string.IsNullOrEmpty(refundUids[i])) modifiedFurnUids.Add(refundUids[i]);
                                try { targetInv.RefreshTotalItemWeight(); targetInv.NotifyDataChanged(true, null, false); } catch { }
                                if (!partial && remain > 0) break;
                            }
                        }
                        if (!anyMovedThisRound && remain > 0)
                        {
                            // 容器全部塞满：安全掉落至炮塔旁车顶甲板
                            try
                            {
                                var gc = GameController.instance;
                                if (gc != null)
                                {
                                    int dropBatch = Mathf.Min(remain, maxSt);
                                    var dropIt = im.GetRandomDataByAttr(retAttr, false, false) ?? new ItemData();
                                    dropIt.itemId = retId;
                                    dropIt.itemNumberFloat = dropBatch;
                                    Vector2 dropPos = GetTurretMountWorld2D(rv) + UnityEngine.Random.insideUnitCircle * 0.30f;
                                    sbyte z = player != null ? (sbyte)Mathf.Clamp(player.standVz, -128, 127) : (sbyte)0;
                                    gc.DropItem(dropIt, dropPos, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(z), 0);
                                    remain -= dropBatch;
                                    refundedDropped += dropBatch;
                                }
                                else break;
                            }
                            catch { break; }
                        }
                    }

                    foreach (string fUid in modifiedFurnUids)
                    {
                        rv.FurnitureMgr?.NotifyRuntimeContainerMutated(fUid, immediateBroadcast: true);
                    }
                }
            }

            _ammoBoxLoadedFromPackByRv.Remove(rvKey);
            rv.Record.TurretAmmoMode = nextMode;
            rv.Record.TurretAmmoItemId = GetPrimaryAmmoIdForMode(nextMode);
            RvStatePersistence.SaveCurrentWorld();
            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            if (ZedZone.Net.NetworkManager.isOnline) BroadcastAmmoNet(rv);

            GetTurretBallistics(rv.Kind, nextMode, player,
                out float panelDmg, out _, out _, out _, out int pen, out _, out _, out _, out _);
            string oldCalTxt = GetAmmoModeShortLabel(curMode);
            string calTxt = GetAmmoModeShortLabel(nextMode);
            string refundNote = "";
            if (refundedCount > 0)
            {
                string destCn, destTw, destEn;
                if (refundedToRv > 0 && refundedToPack > 0)
                {
                    destCn = "至车仓与背包"; destTw = "至車倉與背包"; destEn = " to RV & bag";
                }
                else if (refundedToPack > 0 && refundedDropped == 0)
                {
                    destCn = "至随身背包"; destTw = "至隨身背包"; destEn = " to bag";
                }
                else if (refundedToRv > 0 && refundedDropped == 0)
                {
                    destCn = "至房车仓"; destTw = "至房車倉"; destEn = " to RV";
                }
                else if (refundedDropped > 0 && refundedToRv == 0 && refundedToPack == 0)
                {
                    destCn = "至车顶甲板"; destTw = "至車頂甲板"; destEn = " onto roof";
                }
                else
                {
                    destCn = "（部分掉落车顶）"; destTw = "（部分掉落車頂）"; destEn = " (partial on roof)";
                }
                refundNote = RvL10n.L(
                    $"，已退回 {refundedCount} 发 {oldCalTxt}{destCn}",
                    $"，已退回 {refundedCount} 發 {oldCalTxt}{destTw}",
                    $", refunded {refundedCount}x {oldCalTxt}{destEn}");
            }
            int nextStorage = CountRvStorageCompatibleAmmo(rv, nextMode);
            int nextPack = player?.characterData != null ? CountPackCompatibleAmmo(player.characterData, nextMode, rv.Kind) : 0;
            RvManager.ShowToast(RvL10n.L(
                $"已切换机枪弹种为【{calTxt}】（单发 {panelDmg:F0} · 穿甲{pen}{refundNote}｜备弹：车仓 {nextStorage} / 背包 {nextPack}，可直接开火或按 [R] 装入弹箱）",
                $"已切換機槍彈種為【{calTxt}】（單發 {panelDmg:F0} · 穿甲{pen}{refundNote}｜備彈：車倉 {nextStorage} / 背包 {nextPack}，可直接開火或按 [R] 裝入彈箱）",
                $"Switched turret to [{calTxt}] (DMG {panelDmg:F0} · PEN {pen}{refundNote} | Reserve: RV {nextStorage} / Bag {nextPack}; fire directly or press [R] to box)"), true);
        }

        internal static int ReloadTurretBox(RvVehicleAttachment rv, HumanCharacterController player, bool showToast)
        {
            if (rv?.Record == null) return 0;
            int cap = GetMaxTurretAmmo(rv.Kind);
            int prevBoxCount = rv.Record.TurretAmmoCount;
            int space = cap - prevBoxCount;
            if (space <= 0)
            {
                if (showToast) RvManager.ShowToast(RvL10n.L("机枪塔弹箱已满！", "機槍塔彈箱已滿！", "Turret ammo box is already full!"), false);
                return 0;
            }

            int targetMode = ResolveActiveShotAmmoMode(rv);
            int want = Mathf.Min(space, 150);

            var invList = new List<InventoryData>(16);
            var invFurnUids = new List<string>(16);
            CollectRvAmmoInventories(rv, invList, invFurnUids);
            int rvInvCount = invList.Count;
            if (player?.characterData != null)
            {
                CollectPlayerPackInventories(player.characterData, invList);
                while (invFurnUids.Count < invList.Count) invFurnUids.Add("");
            }

            int loaded = 0;
            int loadedFromRv = 0;
            int loadedFromPack = 0;
            var touchedFurnUids = new HashSet<string>(StringComparer.Ordinal);
            for (int k = 0; k < invList.Count && loaded < want; k++)
            {
                var inv = invList[k];
                if (inv?.itemList == null) continue;
                bool isRvInv = k < rvInvCount;
                for (int j = inv.itemList.Count - 1; j >= 0 && loaded < want; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || !IsAmmoIdMatchingMode(it.itemId, targetMode, rv.Kind)) continue;
                    int qty = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    int take = Mathf.Min(qty, want - loaded);
                    rv.Record.TurretAmmoItemId = it.itemId;
                    rv.Record.TurretAmmoMode = targetMode;
                    if (qty <= take)
                        inv.RemoveItem(it, true);
                    else
                    {
                        it.itemNumberFloat = qty - take;
                        try { inv.RefreshTotalItemWeight(); inv.NotifyDataChanged(true, it, false); } catch { }
                    }
                    if (!string.IsNullOrEmpty(invFurnUids[k])) touchedFurnUids.Add(invFurnUids[k]);
                    loaded += take;
                    if (isRvInv) loadedFromRv += take;
                    else loadedFromPack += take;
                }
            }

            if (loaded > 0)
            {
                rv.Record.TurretAmmoCount = Mathf.Clamp(prevBoxCount + loaded, 0, cap);
                string rvKey = string.IsNullOrEmpty(rv.RvUid) ? "default" : rv.RvUid;
                if (prevBoxCount <= 0)
                    _ammoBoxLoadedFromPackByRv[rvKey] = loadedFromPack > loadedFromRv;
                else if (loadedFromPack > prevBoxCount + loadedFromRv)
                    _ammoBoxLoadedFromPackByRv[rvKey] = true;

                foreach (string fUid in touchedFurnUids)
                {
                    rv.FurnitureMgr?.NotifyRuntimeContainerMutated(fUid, immediateBroadcast: true);
                }
                RvStatePersistence.SaveCurrentWorld();
                try { GameController.instance?.RefreshInventoryPanels(); } catch { }
                try
                {
                    var ac = AudioController.instance;
                    if (ac != null && ac.loadWeaponClip != null) ac.Play(ac.loadWeaponClip);
                }
                catch { }
                if (ZedZone.Net.NetworkManager.isOnline) BroadcastAmmoNet(rv);
                if (showToast)
                {
                    string srcCn, srcTw, srcEn;
                    if (loadedFromRv > 0 && loadedFromPack > 0)
                    {
                        srcCn = $"车仓 {loadedFromRv} + 背包 {loadedFromPack}";
                        srcTw = $"車倉 {loadedFromRv} + 背包 {loadedFromPack}";
                        srcEn = $"RV {loadedFromRv} + Bag {loadedFromPack}";
                    }
                    else if (loadedFromPack > 0)
                    {
                        srcCn = $"背包 {loadedFromPack}";
                        srcTw = $"背包 {loadedFromPack}";
                        srcEn = $"Bag {loadedFromPack}";
                    }
                    else
                    {
                        srcCn = $"车仓 {loadedFromRv}";
                        srcTw = $"車倉 {loadedFromRv}";
                        srcEn = $"RV {loadedFromRv}";
                    }
                    string cal = GetAmmoModeShortLabel(targetMode);
                    RvManager.ShowToast(RvL10n.L(
                        $"已装填【{cal}】({srcCn})！（弹箱：{rv.Record.TurretAmmoCount}/{cap}）",
                        $"已裝填【{cal}】({srcTw})！（彈箱：{rv.Record.TurretAmmoCount}/{cap}）",
                        $"Loaded [{cal}] ({srcEn})! ({rv.Record.TurretAmmoCount}/{cap})"), false);
                }
            }
            else if (showToast)
            {
                string cal = GetAmmoModeShortLabel(targetMode);
                RvManager.ShowToast(RvL10n.L(
                    $"后备箱、车内枪柜与背包内均未找到【{cal}】子弹！可按 [C] 切换其他口径。",
                    $"後車廂、車內槍櫃與背包內均未找到【{cal}】子彈！可按 [C] 切換其他口徑。",
                    $"No [{cal}] ammo found in RV trunk, lockers or backpack! Press [C] to switch."), true);
            }
            return loaded;
        }

        // ---------------------------------------------------------------------
        // Defensive Upgrades Damage Reduction (Shield / Railings / Shutters)
        // ---------------------------------------------------------------------

        internal static float ModifyPlayerIncomingDamage(HumanCharacterController victim, float dmg, Vector2 hitPoint)
        {
            if (victim == null || dmg <= 0f) return dmg;
            if (victim.isPlayer)
            {
                if (IsLocalInTurret && LocalTurretRv != null)
                {
                    Vector2 pos = victim.transform.position;
                    Vector2 inDir = hitPoint - pos;
                    if (inDir.sqrMagnitude > 1e-4f)
                    {
                        float rad = LocalTurretAimDeg * Mathf.Deg2Rad;
                        Vector2 aimDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                        float dot = Vector2.Dot(inDir.normalized, aimDir);
                        // 机枪塔防弹钢盾覆盖前向 +-65 度，减伤 60%
                        if (dot >= 0.4226f)
                            return dmg * 0.40f;
                    }
                    // 即使侧面/背后流弹，炮塔底座也有车顶护栏掩体加成
                    if (LocalTurretRv.Record != null && LocalTurretRv.Record.HasRoofRailings)
                        return dmg * 0.65f;
                    return dmg;
                }

                var curRv = RvManager.LocalPlayerCurrentRv;
                if (curRv != null && curRv.Record != null && curRv.CabinCtrl != null)
                {
                    if (curRv.CabinCtrl.IsLocalOnRoofDeck && curRv.Record.HasRoofRailings)
                        return dmg * 0.65f;
                    if (curRv.CabinCtrl.IsLocalInsideCabin && curRv.Record.HasWindowShutters && curRv.Record.ShuttersClosed)
                        return dmg * 0.50f;
                }
            }
            return dmg;
        }

        // ---------------------------------------------------------------------
        // Turret Gunner Bottom HUD (Zero GUI.DrawTexture / Zero RectOffset)
        // ---------------------------------------------------------------------

        internal static void DrawTurretHudOnGui(List<Rect> frameRects)
        {
            if (!IsLocalInTurret || LocalTurretRv == null || LocalTurretRv.Record == null) return;
            var rv = LocalTurretRv;
            var rec = rv.Record;
            var player = GameController.instance?.playerCharacter;
            int activeMode = ResolveActiveShotAmmoMode(rv);
            string calTxt = GetAmmoModeShortLabel(activeMode);
            int boxCnt = rec.TurretAmmoCount;
            int boxMax = GetMaxTurretAmmo(rv.Kind);
            int storageCnt = CountRvStorageCompatibleAmmo(rv, activeMode);
            int packCnt = player?.characterData != null ? CountPackCompatibleAmmo(player.characterData, activeMode, rv.Kind) : 0;

            GetTurretBallistics(rv.Kind, activeMode, player,
                out float panelDmg, out _, out float skillPct, out _, out int pen, out float critRate, out _, out _, out _);

            // 放置在底部偏右空白区域（底部快捷栏右侧、右下角枪械槽左侧），随全局 UI 等比缩放
            float logW = RvHudAndUpgradeUI.UiScreenW;
            float logH = RvHudAndUpgradeUI.UiScreenH;
            float rightWeaponReserve = Mathf.Clamp(logW * 0.125f, 198f, 268f);
            float w = Mathf.Clamp(logW * 0.25f, 386f, 456f);
            float h = 110f;
            float x = logW - rightWeaponReserve - w - 14f;
            float minLeft = logW * 0.58f;
            if (x < minLeft)
            {
                x = minLeft;
                w = Mathf.Max(310f, logW - rightWeaponReserve - x - 10f);
            }
            float y = Mathf.Max(16f, logH - h - 22f);

            Rect box = new Rect(x, y, w, h);
            frameRects?.Add(box);

            RvHudAndUpgradeUI.DrawFilledRectPublic(box, RvHudAndUpgradeUI.StPanel);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(box.x, box.y, box.width, 3f), RvHudAndUpgradeUI.StAmberStrip);

            string gunName = rv.Kind == RvKind.HeavyExpandable
                ? RvL10n.L("重型双联重机枪塔", "重型雙聯重機槍塔", "Heavy Twin-MG")
                : RvL10n.L("车顶通用机枪塔", "車頂通用機槍塔", "Roof MG Turret");

            GUI.Label(new Rect(box.x + 10f, box.y + 6f, w - 104f, 22f),
                $"[{gunName} · {calTxt}]",
                RvHudAndUpgradeUI.StTitle);

            GUI.Label(new Rect(box.xMax - 94f, box.y + 6f, 84f, 22f),
                RvL10n.L("前盾 -60%", "前盾 -60%", "Shield -60%"),
                RvHudAndUpgradeUI.StGood);

            float ammoRatio = boxMax > 0 ? Mathf.Clamp01((float)boxCnt / boxMax) : 0f;
            RvHudAndUpgradeUI.DrawProgressBarPublic(
                new Rect(box.x + 10f, box.y + 32f, 96f, 13f),
                ammoRatio,
                boxCnt > 0 ? RvHudAndUpgradeUI.StBarAmber : RvHudAndUpgradeUI.StPanel);

            int totalAvail = boxCnt + storageCnt + packCnt;
            GUIStyle ammoSt = totalAvail > 0 ? RvHudAndUpgradeUI.StGood : RvHudAndUpgradeUI.StBad;
            GUI.Label(new Rect(box.x + 114f, box.y + 28f, w - 124f, 22f),
                RvL10n.L(
                    $"弹箱 {boxCnt}/{boxMax} · 车仓 {storageCnt} · 背包 {packCnt}",
                    $"彈箱 {boxCnt}/{boxMax} · 車倉 {storageCnt} · 背包 {packCnt}",
                    $"Box {boxCnt}/{boxMax} · RV {storageCnt} · Bag {packCnt}"),
                ammoSt);

            int critPctInt = Mathf.RoundToInt(critRate * 100f);
            string skillTxt = skillPct >= 1f
                ? RvL10n.L($"技能+{skillPct:F0}%", $"技能+{skillPct:F0}%", $"Skill+{skillPct:F0}%")
                : RvL10n.L("无技能加成", "無技能加成", "Base");
            GUI.Label(new Rect(box.x + 10f, box.y + 52f, w - 20f, 22f),
                RvL10n.L(
                    $"单发 {panelDmg:F0} ({skillTxt}) · 穿甲{pen} · 暴击{critPctInt}% · 自动收弹壳",
                    $"單發 {panelDmg:F0} ({skillTxt}) · 穿甲{pen} · 暴擊{critPctInt}% · 自動收彈殼",
                    $"DMG {panelDmg:F0} ({skillTxt}) · PEN {pen} · CRIT {critPctInt}% · Auto-Casing"),
                RvHudAndUpgradeUI.StBody);

            float btnY = box.y + 77f;
            float swW = 104f;
            float rlW = 86f;
            if (GUI.Button(new Rect(box.x + 10f, btnY, swW, 24f),
                RvL10n.L("[C] 切弹种", "[C] 切彈種", "[C] Ammo"),
                RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.30f);
                if (Time.unscaledTime >= _nextAmmoSwitchAt)
                {
                    _nextAmmoSwitchAt = Time.unscaledTime + 0.30f;
                    CycleTurretAmmoMode(rv, player);
                }
            }
            if (GUI.Button(new Rect(box.x + 18f + swW, btnY, rlW, 24f),
                RvL10n.L("[R] 装弹", "[R] 裝彈", "[R] Reload"),
                RvHudAndUpgradeUI.StBtnPrimary))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.30f);
                if (Time.unscaledTime >= _nextReloadAt)
                {
                    _nextReloadAt = Time.unscaledTime + 0.35f;
                    ReloadTurretBox(rv, player, showToast: true);
                }
            }
            GUI.Label(new Rect(box.x + 26f + swW + rlW, btnY + 1f, w - (34f + swW + rlW), 22f),
                RvL10n.L("[左键]扫射 · [F]离开", "[左鍵]掃射 · [F]離開", "[LMB]Fire · [F]Exit"),
                RvHudAndUpgradeUI.StSub);
        }

        // ---------------------------------------------------------------------
        // Multiplayer Silent Sync (__ZEDRV_TUR__:)
        // ---------------------------------------------------------------------

        private static void BroadcastSeatNet(RvVehicleAttachment rv, bool enter)
        {
            if (!ZedZone.Net.NetworkManager.isOnline || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            try
            {
                int lid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";
                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}SEAT|{1}|{2}|{3}|{4}", NET_PREFIX, rv.RvUid, sender, lid, enter ? 1 : 0);
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static void BroadcastAimNet(RvVehicleAttachment rv, float yawDeg)
        {
            if (!ZedRvDirectNet.IsOnline() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            try
            {
                int lid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";
                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}AIM|{1}|{2}|{3}|{4:F1}", NET_PREFIX, rv.RvUid, sender, lid, yawDeg);
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static void BroadcastFireNet(RvVehicleAttachment rv, Vector2 muzzle, Vector2 dir, bool isHeavy, bool rightBarrel, int ammoMode)
        {
            if (!ZedRvDirectNet.IsOnline() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            try
            {
                int lid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0;
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";
                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}FIRE|{1}|{2}|{3}|{4:F2}|{5:F2}|{6:F3}|{7:F3}|{8}|{9}|{10}",
                    NET_PREFIX, rv.RvUid, sender, lid, muzzle.x, muzzle.y, dir.x, dir.y, isHeavy ? 1 : 0, rightBarrel ? 1 : 0, ammoMode);
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static void BroadcastAmmoNet(RvVehicleAttachment rv)
        {
            if (!ZedRvDirectNet.IsOnline() || rv?.Record == null || string.IsNullOrEmpty(rv.RvUid)) return;
            try
            {
                string sender = RvSecuritySystem.GetLocalPrimaryKey();
                if (string.IsNullOrEmpty(sender)) sender = "host";
                string payload = string.Format(CultureInfo.InvariantCulture,
                    "{0}AMMO|{1}|{2}|{3}|{4}|{5}",
                    NET_PREFIX, rv.RvUid, sender, rv.Record.TurretAmmoCount, rv.Record.TurretAmmoMode, rv.Record.TurretAmmoItemId);
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        internal static void HandleNetMessage(string rawText, bool isOnHost)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
                string[] parts = rawText.Substring(NET_PREFIX.Length).Split('|');
                if (parts.Length < 3) return;

                string op = parts[0];
                string rvUid = parts[1];
                string senderKey = parts[2];
                if (string.Equals(senderKey, RvSecuritySystem.GetLocalPrimaryKey(), StringComparison.OrdinalIgnoreCase))
                    return;

                var rv = RvManager.FindLiveRvByUid(rvUid);

                if (op == "SEAT" && parts.Length >= 5)
                {
                    int.TryParse(parts[3], out int pid);
                    bool enter = parts[4] == "1";
                    if (enter)
                    {
                        _remoteByRvUid[rvUid] = new RemoteTurretOccupant
                        {
                            SenderKey = senderKey,
                            PlayerId = pid,
                            RvUid = rvUid,
                            WorldAimDeg = rv != null ? ComputeDefaultForwardDeg(rv) : 0f,
                            LastSeenAt = Time.unscaledTime,
                        };
                    }
                    else
                    {
                        _remoteByRvUid.Remove(rvUid);
                    }
                }
                else if (op == "AIM" && parts.Length >= 5)
                {
                    int.TryParse(parts[3], out int pid);
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float yaw);
                    if (!_remoteByRvUid.TryGetValue(rvUid, out var rem) || rem == null)
                    {
                        rem = new RemoteTurretOccupant { SenderKey = senderKey, PlayerId = pid, RvUid = rvUid };
                        _remoteByRvUid[rvUid] = rem;
                    }
                    rem.WorldAimDeg = yaw;
                    rem.LastSeenAt = Time.unscaledTime;
                }
                else if (op == "FIRE" && parts.Length >= 10)
                {
                    int.TryParse(parts[3], out int pid);
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float mx);
                    float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float my);
                    float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float dx);
                    float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float dy);
                    bool isHeavy = parts[8] == "1";
                    bool rightB = parts[9] == "1";
                    int ammoMode = AMMO_MODE_762;
                    if (parts.Length >= 11) int.TryParse(parts[10], out ammoMode);

                    if (rv != null)
                    {
                        var anim = GetOrCreateAnim(rvUid);
                        float recoilAmt = ammoMode == AMMO_MODE_50BMG ? 0.19f : 0.14f;
                        if (rightB) { anim.RecoilR = recoilAmt; anim.FlashUntilR = Time.unscaledTime + 0.045f; }
                        else { anim.RecoilL = recoilAmt; anim.FlashUntilL = Time.unscaledTime + 0.045f; }

                        HumanCharacterController remoteChar = null;
                        try
                        {
                            if (pid > 0 && ZedZone.Net.NetPlayerSync.instance != null)
                                ZedZone.Net.NetPlayerSync.instance.TryGetRemoteController(pid, out remoteChar);
                        }
                        catch { }

                        Vector2 muzzleW = new Vector2(mx, my);
                        Vector2 dir = new Vector2(dx, dy);
                        if (dir.sqrMagnitude < 1e-4f) dir = Vector2.right;
                        dir.Normalize();

                        SpawnTurretRealBullet(rv, remoteChar, muzzleW, dir, isHeavy, ammoMode, visualOnlyRemote: true);
                        PlayTurretGunshotSound(muzzleW, isHeavy || ammoMode == AMMO_MODE_50BMG);
                    }
                }
                else if (op == "AMMO" && parts.Length >= 4)
                {
                    int.TryParse(parts[3], out int cnt);
                    if (rv?.Record != null)
                    {
                        rv.Record.TurretAmmoCount = Mathf.Clamp(cnt, 0, GetMaxTurretAmmo(rv.Kind));
                        if (parts.Length >= 5 && int.TryParse(parts[4], out int am))
                        {
                            int maxMode = rv.Kind == RvKind.HeavyExpandable ? AMMO_MODE_50BMG : AMMO_MODE_762;
                            rv.Record.TurretAmmoMode = Mathf.Clamp(am, 0, maxMode);
                        }
                        if (parts.Length >= 6 && int.TryParse(parts[5], out int aid))
                        {
                            rv.Record.TurretAmmoItemId = aid;
                        }
                    }
                }

                if (isOnHost && ZedZone.Net.NetworkManager.isHost)
                {
                    // Relay from host to all other connected peers silently
                    ZedRvDirectNet.SendText(rawText, ZedRvDirectNet.CurrentRxPeer);
                }
            }
            catch { }
        }
    }
}
