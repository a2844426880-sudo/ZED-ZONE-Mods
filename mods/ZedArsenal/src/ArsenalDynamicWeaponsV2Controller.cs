using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedArsenal
{
    /// <summary>
    /// ZedArsenal v2.0 Stage 2B 核心动态控制器：
    /// 1) 39 张官方同款 1:1 逐像素动态状态换片子渲染器引擎（夜黑高亮自发光 + 跟随持枪翻转，绝不覆盖原版挂件与瞄具）；
    /// 2) RPG-7 实弹 / 空筒即时外观切换；
    /// 3) M-99 与 PLX-9 绝地潜兵式「按紧蓄力 / 松开发射 / 右下角快慢机切SAFE-UNSAFE / 0.80s临界红警反应窗 / 超时炸膛爆破」系统；
    /// 4) 连射枪管发红与旋转散热统计，并向战术微 HUD 提供无分配只读快照。
    /// </summary>
    internal static class ArsenalDynamicWeaponsV2Controller
    {
        private const string OVERLAY_GO_PRIMARY = "ZedArsenal_VfxOverlay_SR";
        private const string OVERLAY_GO_SECONDARY = "ZedArsenal_VfxOverlay2_SR";
        private const string PROP_CHARGE_UNSAFE = "za_charge_unsafe";
        private const float SAFE_CAP_RATIO = 0.75f;
        private const float OVERHEAT_LOCK_SECONDS = 2.40f;

        internal struct ChargeHudSnapshot
        {
            public bool IsChargeWeapon;
            public bool IsPlasma;
            public bool IsUnsafeMode;
            public bool IsCharging;
            public float ChargeRatio;       // 0.0 ~ 1.0
            public bool InCritWindow;
            public float CritRemainingSec;  // 0.80 -> 0.0
            public float CritTotalSec;
            public bool InOverheatLock;
            public float LockRemainingSec;
        }

        private sealed class WeaponDynamicState
        {
            public float Heat;           // 0..1 枪管/转管热量（随开火上升，停火衰减）
            public float SpinVelocity;   // 0..1 转管惯性速度
            public float SpinPhase;      // 转管帧累加相位
            public float LastFireTime = -10f;
        }

        private static readonly Dictionary<string, Sprite> _overlaySprites = new Dictionary<string, Sprite>(44);
        private static readonly Dictionary<IntPtr, bool> _unsafeModeByWeaponData = new Dictionary<IntPtr, bool>();
        private static readonly Dictionary<IntPtr, float> _overheatUntilByWeaponData = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, WeaponDynamicState> _dynStateByWeaponData = new Dictionary<IntPtr, WeaponDynamicState>();
        private static readonly HashSet<IntPtr> _missingOverlayNames = new HashSet<IntPtr>(); // 未使用仅占位

        private static Material _unlitSpriteMat;
        private static bool _matChecked;

        private static Sprite _rpgLoadedSprite;
        private static Sprite _rpgEmptySprite;
        private static bool _rpgSpritesChecked;

        private static AudioClip _clipChargeLoop;
        private static AudioClip _clipModeSwitch;
        private static AudioClip _clipCritBeep;
        private static AudioClip _clipOverloadExplode;
        private static bool _audioClipsChecked;

        private static GameObject _audioHostGo;
        private static AudioSource _chargeAudioSource;
        private static AudioSource _fxAudioSource;

        private static SpriteRenderer _activeOverlayPrimary;
        private static SpriteRenderer _activeOverlaySecondary;

        // 绝地潜兵蓄力状态机
        private static IntPtr _chargingWeaponPtr = IntPtr.Zero;
        private static IntPtr _chargingWeaponDataPtr = IntPtr.Zero;
        private static float _chargeRatio;
        private static bool _inCritWindow;
        private static float _critElapsed;
        private static float _lastCritBeepTime = -10f;
        private static float _lastSparkTime = -10f;
        private static bool _bypassChargeFireHook;

        // 发射瞬间供 ArsenalCrossoverVfx 读取的蓄力强度与配色档位快照（75% 蓝 / 100% 紫）
        private static IntPtr _pendingChargeWeaponPtr = IntPtr.Zero;
        private static float _pendingChargeExpiry = -10f;
        private static float _pendingChargeRatio = 0.75f;
        private static bool _pendingChargeIsPurple;
        private static float _lastFireFailWarnTime = -10f;

        private static bool IsOverlaysEnabled =>
            ZedArsenalPlugin.CfgEnableDynamicWeaponOverlays == null || ZedArsenalPlugin.CfgEnableDynamicWeaponOverlays.Value;

        internal static bool IsHelldiverChargeEnabled =>
            ZedArsenalPlugin.CfgEnableHelldiverChargeMode == null || ZedArsenalPlugin.CfgEnableHelldiverChargeMode.Value;

        private static float ChargeFullSeconds =>
            Mathf.Clamp(ZedArsenalPlugin.CfgChargeFullSeconds != null ? ZedArsenalPlugin.CfgChargeFullSeconds.Value : 1.15f, 0.45f, 3.0f);

        private static float ChargeCritWindowSeconds =>
            Mathf.Clamp(ZedArsenalPlugin.CfgChargeCritWindowSeconds != null ? ZedArsenalPlugin.CfgChargeCritWindowSeconds.Value : 0.80f, 0.25f, 2.5f);

        internal static bool IsWeaponUnsafeMode(ItemData weaponData)
        {
            if (weaponData == null) return false;
            IntPtr ptr = weaponData.Pointer;
            if (ptr != IntPtr.Zero && _unsafeModeByWeaponData.TryGetValue(ptr, out bool cached))
            {
                return cached;
            }
            bool persisted = false;
            try { persisted = weaponData.GetProperty(PROP_CHARGE_UNSAFE) == "1"; } catch { }
            if (ptr != IntPtr.Zero)
            {
                if (_unsafeModeByWeaponData.Count > 256) _unsafeModeByWeaponData.Clear();
                _unsafeModeByWeaponData[ptr] = persisted;
            }
            return persisted;
        }

        internal static bool IsHelldiverChargeWeaponId(int weaponId)
        {
            if (weaponId < 10000) return false;
            return (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndGaussRail) && weaponId == Phase2PilotContent.IdGunIndGaussRail) ||
                   (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPlasmaPlx9) && weaponId == Phase2PilotContent.IdGunIndPlasmaPlx9);
        }

        internal static void ResetSession()
        {
            StopChargingState(stopAudio: true);
            HideActiveOverlays();
            _unsafeModeByWeaponData.Clear();
            _overheatUntilByWeaponData.Clear();
            _dynStateByWeaponData.Clear();
            _pendingChargeWeaponPtr = IntPtr.Zero;
            _pendingChargeExpiry = -10f;
            _pendingChargeRatio = 0.75f;
            _pendingChargeIsPurple = false;
        }

        internal static void NotifyWeaponFired(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.weaponData == null) return;
            IntPtr wdPtr = weapon.weaponData.Pointer;
            if (wdPtr == IntPtr.Zero) return;

            if (!_dynStateByWeaponData.TryGetValue(wdPtr, out var st))
            {
                st = new WeaponDynamicState();
                _dynStateByWeaponData[wdPtr] = st;
            }
            st.LastFireTime = Time.unscaledTime;

            int wid = weapon.weaponAttr != null ? weapon.weaponAttr.itemId : weapon.weaponData.itemId;
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndMinigunVulcan) && wid == Phase2PilotContent.IdGunIndMinigunVulcan)
            {
                st.SpinVelocity = 1.0f;
                st.Heat = Mathf.Clamp01(st.Heat + 0.036f);
            }
            else if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndThermiteFlamer) && wid == Phase2PilotContent.IdGunIndThermiteFlamer)
            {
                st.Heat = Mathf.Clamp01(st.Heat + 0.085f);
            }
            else if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunQbz191) && wid == Phase2PilotContent.IdGunQbz191) ||
                     (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunHk416) && wid == Phase2PilotContent.IdGunHk416))
            {
                st.Heat = Mathf.Clamp01(st.Heat + 0.052f);
            }
        }

        internal static bool ConsumeChargedShot(BasicRangedWeapon weapon, out float chargeRatio, out bool isPurple)
        {
            chargeRatio = 0.75f;
            isPurple = false;
            if (weapon == null) return false;
            if (weapon.Pointer == _pendingChargeWeaponPtr && Time.unscaledTime <= _pendingChargeExpiry)
            {
                chargeRatio = _pendingChargeRatio;
                isPurple = _pendingChargeIsPurple;
                _pendingChargeWeaponPtr = IntPtr.Zero;
                _pendingChargeExpiry = -10f;
                return true;
            }
            return false;
        }

        internal static bool ConsumeOverchargedShot(BasicRangedWeapon weapon, out float chargeRatio)
        {
            return ConsumeChargedShot(weapon, out chargeRatio, out bool isPurple) && isPurple;
        }

        private static bool HasAmmoOrFreeFire(BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null) return false;
            if (BasicRangedWeapon.GetLoadedAmmo(rw.weaponData) > 0) return true;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.weaponTestMode) return true;
            }
            catch { }

            float savedFlag = rw.fireTimeFlag;
            try
            {
                // 通过临时清零上次开火时间戳调用 CanFire()，穿透探测 F4 调试台【无限弹药】等外部免弹模式
                rw.fireTimeFlag = Time.time - 10f;
                return rw.CanFire();
            }
            catch
            {
                return false;
            }
            finally
            {
                rw.fireTimeFlag = savedFlag;
            }
        }

        internal static bool TryGetChargeHudSnapshot(BasicRangedWeapon rw, out ChargeHudSnapshot snap)
        {
            snap = default;
            if (!IsHelldiverChargeEnabled || rw == null || rw.weaponData == null || rw.weaponAttr == null) return false;
            int wid = rw.weaponAttr.itemId;
            if (!IsHelldiverChargeWeaponId(wid)) return false;

            IntPtr wdPtr = rw.weaponData.Pointer;
            float now = Time.unscaledTime;
            float lockRem = 0f;
            if (_overheatUntilByWeaponData.TryGetValue(wdPtr, out float until) && now < until)
            {
                lockRem = until - now;
            }

            bool isChargingThis = (_chargingWeaponPtr == rw.Pointer && _chargingWeaponDataPtr == wdPtr);
            snap.IsChargeWeapon = true;
            snap.IsPlasma = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPlasmaPlx9) && wid == Phase2PilotContent.IdGunIndPlasmaPlx9;
            snap.IsUnsafeMode = IsWeaponUnsafeMode(rw.weaponData);
            snap.IsCharging = isChargingThis;
            snap.ChargeRatio = isChargingThis ? _chargeRatio : 0f;
            snap.InCritWindow = isChargingThis && _inCritWindow;
            snap.CritTotalSec = ChargeCritWindowSeconds;
            snap.CritRemainingSec = snap.InCritWindow ? Mathf.Max(0f, ChargeCritWindowSeconds - _critElapsed) : 0f;
            snap.InOverheatLock = lockRem > 0.01f;
            snap.LockRemainingSec = lockRem;
            return true;
        }

        // ======================================================================
        // 1. 绝地潜兵蓄力与开火控制钩子
        // ======================================================================

        internal static bool OnPlayerMouseDown(HumanCharacterController hc, int mouseButton)
        {
            if (mouseButton != 0 || _bypassChargeFireHook || !IsHelldiverChargeEnabled || hc == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.Pointer != hc.Pointer || player.deadFlag) return true;

            try
            {
                if (hc.exoskeleton != null && hc.exoskeleton.BlocksWeaponInput) return true;
            }
            catch { }

            if (hc.holsterWeapon || hc.weaponHolsteredByRunning || hc.weaponHolsteredByBackpack ||
                hc.weaponHolsteredByVoxelBuild || hc.weaponHolsteredByJumpOver || hc.weaponHolsteredByDowned ||
                hc.weaponHolsteredByAid || IsAnyUiScreenBlockingInput())
            {
                return true;
            }

            var rw = hc.rangedWeapon;
            if (rw == null || rw.gameObject == null || !rw.gameObject.activeInHierarchy ||
                rw.weaponData == null || rw.weaponAttr == null || !IsHelldiverChargeWeaponId(rw.weaponAttr.itemId))
            {
                return true;
            }

            if (rw.isReloading || rw.isMalfunction || !HasAmmoOrFreeFire(rw))
            {
                return true;
            }

            OnBeforeFireButtonDown(rw);
            return false;
        }

        internal static bool OnPlayerMouseHold(HumanCharacterController hc, int mouseButton)
        {
            if (mouseButton != 0 || _bypassChargeFireHook || !IsHelldiverChargeEnabled || hc == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.Pointer != hc.Pointer || player.deadFlag) return true;

            var rw = hc.rangedWeapon;
            if (rw == null || rw.weaponData == null || rw.weaponAttr == null || !IsHelldiverChargeWeaponId(rw.weaponAttr.itemId))
            {
                return true;
            }

            if (_chargingWeaponPtr == rw.Pointer || IsWeaponOverheatLocked(rw.weaponData))
            {
                return false;
            }
            return true;
        }

        internal static bool OnPlayerMouseUp(HumanCharacterController hc, int mouseButton)
        {
            if (mouseButton != 0 || _bypassChargeFireHook || !IsHelldiverChargeEnabled || hc == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.Pointer != hc.Pointer || player.deadFlag) return true;

            var rw = hc.rangedWeapon;
            if (rw == null || rw.weaponAttr == null || !IsHelldiverChargeWeaponId(rw.weaponAttr.itemId))
            {
                return true;
            }

            if (_chargingWeaponPtr != rw.Pointer)
            {
                return true;
            }

            OnBeforeFireRelease(rw);
            return false;
        }

        internal static bool OnBeforeWeaponFire(BasicRangedWeapon rw)
        {
            if (_bypassChargeFireHook || !IsHelldiverChargeEnabled || rw == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.rangedWeapon == null || player.rangedWeapon.Pointer != rw.Pointer) return true;

            var wd = rw.weaponData;
            var attr = rw.weaponAttr;
            if (wd == null || attr == null || !IsHelldiverChargeWeaponId(attr.itemId)) return true;

            if (rw.isReloading || rw.isMalfunction || !HasAmmoOrFreeFire(rw)) return true;

            // 严禁 M-99 / PLX-9 未经蓄力释放流程直接偷跑单发
            return false;
        }

        internal static void CancelChargeForWeapon(BasicRangedWeapon rw)
        {
            if (rw != null && rw.Pointer == _chargingWeaponPtr)
            {
                StopChargingState(stopAudio: true);
            }
        }

        internal static bool OnBeforeFireButtonDown(BasicRangedWeapon weapon)
        {
            if (_bypassChargeFireHook || !IsHelldiverChargeEnabled || weapon == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.rangedWeapon == null || player.rangedWeapon.Pointer != weapon.Pointer) return true;

            var wd = weapon.weaponData;
            var attr = weapon.weaponAttr;
            if (wd == null || attr == null || !IsHelldiverChargeWeaponId(attr.itemId)) return true;

            if (weapon.isReloading || weapon.isMalfunction) return true;
            if (!HasAmmoOrFreeFire(weapon)) return true; // 放行原版空仓咔哒提示音

            float now = Time.unscaledTime;
            if (_overheatUntilByWeaponData.TryGetValue(wd.Pointer, out float lockUntil) && now < lockUntil)
            {
                float rem = Mathf.Max(0.1f, lockUntil - now);
                ShowHintCnEn(
                    $"【超载散热锁定】电磁/聚变膛室过热冷却中（剩余 {rem:0.0} 秒）",
                    $"[OVERHEAT LOCK] Cooling down ({rem:0.0}s remaining)");
                return false;
            }

            if (Time.time < weapon.fireTimeFlag + 0.18f) return false;

            _chargingWeaponPtr = weapon.Pointer;
            _chargingWeaponDataPtr = wd.Pointer;
            _chargeRatio = 0.04f;
            _inCritWindow = false;
            _critElapsed = 0f;
            _lastCritBeepTime = -10f;
            _lastSparkTime = -10f;
            StartChargeLoopAudio();
            return false;
        }

        internal static bool OnBeforeFireHold(BasicRangedWeapon weapon)
        {
            if (_bypassChargeFireHook || !IsHelldiverChargeEnabled || weapon == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.rangedWeapon == null || player.rangedWeapon.Pointer != weapon.Pointer) return true;
            if (weapon.weaponAttr == null || !IsHelldiverChargeWeaponId(weapon.weaponAttr.itemId)) return true;

            // 在蓄力武器按住左键期间拦截原生自动/充能触发，全程交由 Tick + OnBeforeFireRelease 接管
            if (_chargingWeaponPtr == weapon.Pointer || IsWeaponOverheatLocked(weapon.weaponData))
            {
                return false;
            }
            return true;
        }

        internal static bool OnBeforeFireRelease(BasicRangedWeapon weapon)
        {
            if (_bypassChargeFireHook || !IsHelldiverChargeEnabled || weapon == null) return true;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.rangedWeapon == null || player.rangedWeapon.Pointer != weapon.Pointer) return true;
            if (weapon.weaponAttr == null || !IsHelldiverChargeWeaponId(weapon.weaponAttr.itemId)) return true;

            if (_chargingWeaponPtr != weapon.Pointer)
            {
                return false;
            }

            ReleaseChargedShot(player, weapon);
            return false;
        }

        private static void ReleaseChargedShot(HumanCharacterController player, BasicRangedWeapon rw)
        {
            float ratio = _chargeRatio;
            bool inCrit = _inCritWindow;
            var wd = rw != null ? rw.weaponData : null;
            bool isUnsafe = IsWeaponUnsafeMode(wd);
            StopChargingState(stopAudio: true);

            if (rw == null || wd == null || rw.isReloading || rw.isMalfunction) return;
            if (!HasAmmoOrFreeFire(rw)) return;

            float dmgMult;
            if (inCrit || (isUnsafe && ratio >= 0.96f))
            {
                dmgMult = 1.65f;
            }
            else if (ratio >= SAFE_CAP_RATIO)
            {
                float t = (ratio - SAFE_CAP_RATIO) / (1.0f - SAFE_CAP_RATIO);
                dmgMult = Mathf.Lerp(1.18f, 1.48f, Mathf.Clamp01(t));
            }
            else
            {
                float t = ratio / SAFE_CAP_RATIO;
                dmgMult = Mathf.Lerp(0.58f, 1.18f, Mathf.Clamp01(t));
            }

            bool isPurple = inCrit || (isUnsafe && ratio >= 0.88f);
            _pendingChargeWeaponPtr = rw.Pointer;
            _pendingChargeExpiry = Time.unscaledTime + 0.35f;
            _pendingChargeRatio = ratio;
            _pendingChargeIsPurple = isPurple;

            bool prevBypass = _bypassChargeFireHook;
            try
            {
                _bypassChargeFireHook = true;
                // 原版 CanFire() 判断 fireTimeFlag + fireInterval*mult > Time.time，必须大幅后退上次开火时间戳才能放行本发
                rw.fireTimeFlag = Time.time - 10f;
                if (rw.fireFrameFlag == Time.frameCount) rw.fireFrameFlag = Time.frameCount - 1;
                int beforeFrame = rw.fireFrameFlag;

                if (player != null)
                {
                    player.Fire_Gun(dmgMult);
                }
                else
                {
                    rw.Fire(dmgMult);
                }

                if (rw.fireFrameFlag == beforeFrame && player != null && !player.deadFlag && !rw.isReloading && !rw.isMalfunction)
                {
                    rw.fireTimeFlag = Time.time - 10f;
                    if (rw.fireFrameFlag == Time.frameCount) rw.fireFrameFlag = Time.frameCount - 1;
                    rw.Fire(dmgMult);
                }

                if (rw.fireFrameFlag == beforeFrame && (Time.unscaledTime - _lastFireFailWarnTime) > 1.5f)
                {
                    _lastFireFailWarnTime = Time.unscaledTime;
                    int wid = rw.weaponAttr != null ? rw.weaponAttr.itemId : -1;
                    ZedArsenalPlugin.LogSource?.LogWarning(
                        $"[ZedArsenal] 蓄力释放未击发: weaponId={wid}, loaded={BasicRangedWeapon.GetLoadedAmmo(wd)}, fireInterval={rw.fireIntervalFloat:0.00}");
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 蓄力释放开火异常: " + ex.Message);
            }
            finally
            {
                _bypassChargeFireHook = prevBypass;
            }
        }

        // ======================================================================
        // 2. 帧驱动（按键切换模式、蓄力计时与0.80s炸膛判定、自然冷却）
        // ======================================================================

        internal static void Tick()
        {
            var gc = GameController.instance;
            if (gc == null || !GameController.initFinishFlag || gc.isSoftPaused || Time.timeScale <= 0.01f)
            {
                StopChargingState(stopAudio: true);
                return;
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
            DecayDynamicStates(dt);

            var player = gc.playerCharacter;
            if (player == null || player.deadFlag)
            {
                StopChargingState(stopAudio: true);
                return;
            }

            var rw = player.rangedWeapon;
            bool weaponActive = rw != null && rw.weaponData != null && rw.weaponAttr != null &&
                                rw.gameObject != null && rw.gameObject.activeInHierarchy &&
                                !player.holsterWeapon && !player.weaponHolsteredByRunning &&
                                !player.weaponHolsteredByBackpack && !player.weaponHolsteredByVoxelBuild &&
                                !player.weaponHolsteredByJumpOver && !player.weaponHolsteredByDowned && !player.weaponHolsteredByAid;

            // 更新当前正在蓄力的状态机（SAFE/UNSAFE 模式切换已整合至右下角原版快慢机按钮，不再占用 B 键）
            if (_chargingWeaponPtr == IntPtr.Zero) return;

            if (!weaponActive || rw.Pointer != _chargingWeaponPtr || rw.weaponData.Pointer != _chargingWeaponDataPtr ||
                rw.isReloading || rw.isMalfunction || IsAnyUiScreenBlockingInput() || !HasAmmoOrFreeFire(rw))
            {
                StopChargingState(stopAudio: true);
                return;
            }

            // 防左键松开事件被界面吞掉造成永久蓄力死锁
            if (!Input.GetMouseButton(0))
            {
                ReleaseChargedShot(player, rw);
                return;
            }

            bool isUnsafe = IsWeaponUnsafeMode(rw.weaponData);
            float maxCap = isUnsafe ? 1.00f : SAFE_CAP_RATIO;

            if (!_inCritWindow)
            {
                _chargeRatio = Mathf.Min(maxCap, _chargeRatio + dt / ChargeFullSeconds);
                if (isUnsafe && _chargeRatio >= 1.00f)
                {
                    _inCritWindow = true;
                    _critElapsed = 0f;
                    PlayCritBeep();
                    _lastCritBeepTime = Time.unscaledTime;
                }
            }
            else
            {
                _critElapsed += dt;
                float now = Time.unscaledTime;
                if (now - _lastCritBeepTime >= 0.18f)
                {
                    PlayCritBeep();
                    _lastCritBeepTime = now;
                }
                if (now - _lastSparkTime >= 0.12f)
                {
                    EmitCritSparks(rw);
                    _lastSparkTime = now;
                }

                if (_critElapsed >= ChargeCritWindowSeconds)
                {
                    TriggerOverloadExplosion(player, rw);
                    return;
                }
            }

            UpdateChargeLoopPitch(_chargeRatio, _inCritWindow);
        }

        internal static void ToggleFireSafetyMode(BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null) return;
            IntPtr wdPtr = rw.weaponData.Pointer;
            bool cur = IsWeaponUnsafeMode(rw.weaponData);
            bool next = !cur;
            _unsafeModeByWeaponData[wdPtr] = next;
            try { rw.weaponData.SetProperty(PROP_CHARGE_UNSAFE, next ? "1" : "0"); } catch { }
            PlayModeSwitchAudio();

            // 如果原本正处于超载红警中突然切回 SAFE，立即限制上限并解除红警防止炸膛
            if (!next && _chargingWeaponDataPtr == wdPtr)
            {
                _inCritWindow = false;
                _critElapsed = 0f;
                if (_chargeRatio > SAFE_CAP_RATIO) _chargeRatio = SAFE_CAP_RATIO;
            }

            ShowHintCnEn(
                next ? "【保险解除 · UNSAFE】蓄力可突破 100% 强击，满蓄后 0.80 秒不松手将炸膛！"
                     : "【安全锁定 · SAFE】蓄力稳妥封顶 75%，绝不炸膛过载。",
                next ? "[UNSAFE MODE] Unlocked 100% overcharge — release within 0.80s at max or blow up!"
                     : "[SAFE MODE] Charge capped safely at 75% — zero overload risk.");
            ArsenalNetSync.MarkLocalStateDirty();
        }

        private static void TriggerOverloadExplosion(HumanCharacterController player, BasicRangedWeapon rw)
        {
            var wd = rw != null ? rw.weaponData : null;
            IntPtr wdPtr = wd != null ? wd.Pointer : IntPtr.Zero;
            Vector3 boomPos = rw != null && rw.gunPoint != null
                ? rw.gunPoint.position
                : (player != null ? player.transform.position + new Vector3(0.4f, 0.6f, 0f) : Vector3.zero);

            StopChargingState(stopAudio: true);
            PlayOverloadExplodeAudio();

            if (wdPtr != IntPtr.Zero)
            {
                _overheatUntilByWeaponData[wdPtr] = Time.unscaledTime + OVERHEAT_LOCK_SECONDS;
            }

            // 1. 强力视觉爆发（借助跨模组粒子/火光/贴花）与 4 号专线联机同步
            try
            {
                ArsenalCrossoverVfx.TriggerOverloadBlowupEffect(boomPos, rw);
            }
            catch { }
            ArsenalNetSync.BroadcastOverloadBlowup((Vector2)boomPos);

            // 2. 扣除膛内 1 发弹药并消耗武器耐久
            if (wd != null)
            {
                ConsumeOneAmmoSafe(rw, wd);
                try { player?.CostItemDurability(wd, 18f); } catch { }
            }

            // 3. 对使用者施加可控安全炸膛自伤与短暂灼烧（护甲与无敌帧遵守规则）
            if (player != null && !player.deadFlag)
            {
                bool allowKill = ZedArsenalPlugin.CfgOverloadAllowSelfKill != null && ZedArsenalPlugin.CfgOverloadAllowSelfKill.Value;
                float beforeHp = player.hp;
                float rawDmg = 46f;
                float targetDmg = allowKill ? rawDmg : Mathf.Min(rawDmg, Mathf.Max(0f, beforeHp - 1.5f));
                if (targetDmg >= 1f)
                {
                    CharacterBodyPart bp = null;
                    try
                    {
                        var bps = player.characterBodyParts;
                        if (bps != null && bps.Length > 0) bp = bps[0];
                    }
                    catch { }

                    Vector2 hitPt = new Vector2(player.transform.position.x, player.transform.position.y + 0.5f);
                    Vector2 pushDir = rw != null && rw.weaponSpriteRenderer != null && rw.weaponSpriteRenderer.flipX
                        ? new Vector2(180f, 35f)
                        : new Vector2(-180f, 35f);
                    try
                    {
                        player.OnHit(targetDmg, hitPt, pushDir, bp, 1.0f, false, true, true, allowKill);
                    }
                    catch { }

                    if (!allowKill && player.hp < 1f) player.hp = 1f;
                }
                try { player.AddBuff_Overlay(1, 0.006f); } catch { }
            }

            ShowHintCnEn(
                "【严重炸膛！】蓄力超时自爆，手部灼伤且膛室过热锁定 2.4 秒！",
                "[OVERLOAD DETONATION!] Held too long! Weapon locked for 2.4s cooling!");
        }

        private static void ConsumeOneAmmoSafe(BasicRangedWeapon rw, ItemData wd)
        {
            if (wd == null) return;
            try
            {
                int before = BasicRangedWeapon.GetLoadedAmmo(wd);
                if (before <= 0) return;
                var props = wd.properties;
                if (props != null)
                {
                    if (props.Length > 2 && Mathf.RoundToInt(props[2]) == before)
                    {
                        props[2] = Mathf.Max(0, before - 1);
                        rw?.RefreshWeaponAttrs();
                        return;
                    }
                    if (props.Length > 0 && Mathf.RoundToInt(props[0]) == before)
                    {
                        props[0] = Mathf.Max(0, before - 1);
                        rw?.RefreshWeaponAttrs();
                        return;
                    }
                }
                if (rw != null && rw.weaponAttr != null && ItemAttr_RangedWeapon.HasChamberedRound(wd))
                {
                    var gc = GameController.instance;
                    var cd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
                    ItemAttr_RangedWeapon.EjectChamberedRound(wd, rw.weaponAttr, cd, false);
                }
            }
            catch { }
        }

        // ======================================================================
        // 3. 帧尾视觉更新：39 张 1:1 动态换片子渲染器 + RPG-7 实空切换
        // ======================================================================

        internal static void LateTick()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null || player.deadFlag)
            {
                HideActiveOverlays();
                return;
            }

            var rw = player.rangedWeapon;
            bool weaponVisible = rw != null && rw.weaponData != null && rw.weaponAttr != null &&
                                 rw.weaponSpriteRenderer != null && rw.gameObject != null &&
                                 rw.gameObject.activeInHierarchy && rw.weaponSpriteRenderer.enabled &&
                                 !player.holsterWeapon && !player.weaponHolsteredByRunning &&
                                 !player.weaponHolsteredByBackpack && !player.weaponHolsteredByVoxelBuild &&
                                 !player.weaponHolsteredByJumpOver && !player.weaponHolsteredByDowned && !player.weaponHolsteredByAid;

            if (!weaponVisible)
            {
                HideActiveOverlays();
                return;
            }

            int wid = rw.weaponAttr.itemId;

            // RPG-7 实弹 / 空筒双态即时切换
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunRpg7) && wid == Phase2PilotContent.IdGunRpg7)
            {
                ApplyRpg7StateSprite(rw);
            }

            if (!IsOverlaysEnabled)
            {
                HideActiveOverlays();
                return;
            }

            if (!ResolveOverlaySpritesForWeapon(rw, wid, out Sprite sp1, out Color col1, out Sprite sp2, out Color col2))
            {
                HideActiveOverlays();
                return;
            }

            ApplyOverlayRenderers(rw, sp1, col1, sp2, col2);
        }

        internal static void OnAfterRefreshWeaponSprite(BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null || rw.weaponAttr == null) return;
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunRpg7) && rw.weaponAttr.itemId == Phase2PilotContent.IdGunRpg7)
            {
                ApplyRpg7StateSprite(rw);
            }
        }

        private static void ApplyRpg7StateSprite(BasicRangedWeapon rw, bool? overrideHasRocket = null)
        {
            int ppu = 64;
            try
            {
                if (rw != null && rw.weaponSprite != null && rw.weaponSprite.pixelsPerUnit >= 8f)
                    ppu = Mathf.RoundToInt(rw.weaponSprite.pixelsPerUnit);
            }
            catch { ppu = 64; }
            EnsureRpgSpritesLoaded(ppu);
            var sr = rw.weaponSpriteRenderer;
            if (sr == null) return;
            bool hasRocket = overrideHasRocket.HasValue
                ? overrideHasRocket.Value
                : (rw.weaponData != null && BasicRangedWeapon.GetLoadedAmmo(rw.weaponData) > 0);
            Sprite target = hasRocket ? _rpgLoadedSprite : _rpgEmptySprite;
            if (target != null && sr.sprite != target)
            {
                sr.sprite = target;
            }
        }

        internal static void GetLocalWeaponDynamicSnapshot(
            BasicRangedWeapon rw,
            out bool isCharging,
            out bool inCritWindow,
            out float chargeRatio,
            out bool isUnsafe,
            out float heat,
            out float spinVel,
            out bool hasRpgLoaded)
        {
            isCharging = false;
            inCritWindow = false;
            chargeRatio = 0f;
            isUnsafe = false;
            heat = 0f;
            spinVel = 0f;
            hasRpgLoaded = false;

            if (rw == null || rw.weaponData == null) return;
            IntPtr wdPtr = rw.weaponData.Pointer;
            isCharging = (_chargingWeaponPtr == rw.Pointer && _chargingWeaponDataPtr == wdPtr);
            if (isCharging)
            {
                inCritWindow = _inCritWindow;
                chargeRatio = _chargeRatio;
            }
            isUnsafe = IsWeaponUnsafeMode(rw.weaponData);
            if (_dynStateByWeaponData.TryGetValue(wdPtr, out var dyn) && dyn != null)
            {
                heat = dyn.Heat;
                spinVel = dyn.SpinVelocity;
            }
            if (rw.weaponAttr != null &&
                Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunRpg7) &&
                rw.weaponAttr.itemId == Phase2PilotContent.IdGunRpg7)
            {
                hasRpgLoaded = BasicRangedWeapon.GetLoadedAmmo(rw.weaponData) > 0;
            }
        }

        private static bool ResolveOverlaySpritesForWeapon(
            BasicRangedWeapon rw, int wid,
            out Sprite sp1, out Color col1,
            out Sprite sp2, out Color col2)
        {
            var wd = rw.weaponData;
            IntPtr wdPtr = wd.Pointer;
            float now = Time.unscaledTime;
            _dynStateByWeaponData.TryGetValue(wdPtr, out var dyn);
            float heat = dyn != null ? dyn.Heat : 0f;
            float spinVel = dyn != null ? dyn.SpinVelocity : 0f;
            float spinPhase = dyn != null ? dyn.SpinPhase : 0f;
            float sinceFire = dyn != null ? (now - dyn.LastFireTime) : 99f;
            bool isCharging = (_chargingWeaponPtr == rw.Pointer && _chargingWeaponDataPtr == wdPtr);
            bool isUnsafe = _unsafeModeByWeaponData.TryGetValue(wdPtr, out bool u) && u;
            bool isLocked = IsWeaponOverheatLocked(wd);
            int loaded = BasicRangedWeapon.GetLoadedAmmo(wd);
            int maxCap = rw.weaponAttr != null ? rw.weaponAttr.magazineSize : 0;

            return ResolveOverlaySpritesCore(
                rw, wid, now,
                isCharging, _inCritWindow, _chargeRatio, isUnsafe, isLocked,
                heat, spinVel, spinPhase, sinceFire, loaded, maxCap,
                updateGlowLight: true,
                out sp1, out col1, out sp2, out col2);
        }

        private static bool ResolveOverlaySpritesCore(
            BasicRangedWeapon rw, int wid, float now,
            bool isCharging, bool inCritWindow, float chargeRatio,
            bool isUnsafe, bool isLocked,
            float heat, float spinVel, float spinPhase, float sinceFire,
            int loadedAmmo, int magCap, bool updateGlowLight,
            out Sprite sp1, out Color col1,
            out Sprite sp2, out Color col2)
        {
            sp1 = null; col1 = Color.white;
            sp2 = null; col2 = Color.white;

            // 1. M-99 电磁高斯狙 (7张：idle, s1..s5, crit)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndGaussRail) && wid == Phase2PilotContent.IdGunIndGaussRail)
            {
                string key = "vfx_m99_idle";
                if (isLocked)
                {
                    key = ((int)(now * 8f) % 2 == 0) ? "vfx_m99_crit" : "vfx_m99_idle";
                    col1 = new Color(1f, 0.45f, 0.45f, 0.85f);
                }
                else if (isCharging)
                {
                    if (inCritWindow)
                    {
                        key = ((int)(now * 16f) % 2 == 0) ? "vfx_m99_crit" : "vfx_m99_s5";
                        if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(1f, 0.25f, 0.28f, 1f), 1.35f);
                    }
                    else
                    {
                        int stage = Mathf.Clamp(Mathf.CeilToInt(chargeRatio * 5f), 1, 5);
                        key = $"vfx_m99_s{stage}";
                        if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(0.25f, 0.82f, 1f, 1f), 0.55f + 0.45f * chargeRatio);
                    }
                }
                else if (sinceFire < 0.22f)
                {
                    key = "vfx_m99_s3";
                    col1 = new Color(1f, 1f, 1f, 1f - sinceFire / 0.22f * 0.5f);
                }
                sp1 = GetOverlaySprite(key);
                return sp1 != null;
            }

            // 2. PLX-9 重型等离子电浆炮 (4张：idle, safe, unsafe, crit)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPlasmaPlx9) && wid == Phase2PilotContent.IdGunIndPlasmaPlx9)
            {
                string key = "vfx_plx9_idle";
                if (isLocked)
                {
                    key = ((int)(now * 10f) % 2 == 0) ? "vfx_plx9_crit" : "vfx_plx9_idle";
                    col1 = new Color(1f, 0.4f, 0.35f, 0.90f);
                }
                else if (isCharging)
                {
                    if (inCritWindow)
                    {
                        key = ((int)(now * 16f) % 2 == 0) ? "vfx_plx9_crit" : "vfx_plx9_unsafe";
                        if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(1f, 0.22f, 0.38f, 1f), 1.45f);
                    }
                    else if (isUnsafe && chargeRatio > SAFE_CAP_RATIO)
                    {
                        key = "vfx_plx9_unsafe";
                        if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(0.92f, 0.32f, 1f, 1f), 1.05f);
                    }
                    else
                    {
                        key = "vfx_plx9_safe";
                        float a = Mathf.Lerp(0.55f, 1.0f, chargeRatio / SAFE_CAP_RATIO);
                        col1 = new Color(1f, 1f, 1f, a);
                        if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(0.28f, 0.92f, 1f, 1f), 0.75f);
                    }
                }
                else
                {
                    float pulse = 0.78f + 0.22f * Mathf.Sin(now * 4.5f);
                    col1 = isUnsafe ? new Color(1f, 0.76f, 0.95f, pulse) : new Color(0.88f, 0.98f, 1f, pulse);
                }
                sp1 = GetOverlaySprite(key);
                return sp1 != null;
            }

            // 3. ARC-7 磁暴电弧链式投射枪 (4张：idle_0/1, fire_0/1)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndArcCannon) && wid == Phase2PilotContent.IdGunIndArcCannon)
            {
                if (sinceFire < 0.22f)
                {
                    int frame = ((int)(now * 18f)) % 2;
                    sp1 = GetOverlaySprite(frame == 0 ? "vfx_arc7_fire_0" : "vfx_arc7_fire_1");
                    if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(0.36f, 0.88f, 1f, 1f), 1.15f);
                }
                else
                {
                    int frame = ((int)(now * 6f)) % 2;
                    sp1 = GetOverlaySprite(frame == 0 ? "vfx_arc7_idle_0" : "vfx_arc7_idle_1");
                }
                return sp1 != null;
            }

            // 4. 炎狱 铝热熔岩喷射器 (6张：3帧常燃引火苗 + 3阶热管叠加)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndThermiteFlamer) && wid == Phase2PilotContent.IdGunIndThermiteFlamer)
            {
                bool hasFuel = loadedAmmo > 0;
                if (hasFuel)
                {
                    int pf = ((int)(now * 11f)) % 3;
                    sp1 = GetOverlaySprite($"vfx_flamer_pilot_{pf}");
                }
                if (heat > 0.14f)
                {
                    int hTier = heat >= 0.70f ? 3 : (heat >= 0.40f ? 2 : 1);
                    Sprite hSp = GetOverlaySprite($"vfx_flamer_heat_{hTier}");
                    if (sp1 == null)
                    {
                        sp1 = hSp;
                        col1 = new Color(1f, 1f, 1f, Mathf.Clamp01((heat - 0.10f) * 1.35f));
                    }
                    else
                    {
                        sp2 = hSp;
                        col2 = new Color(1f, 1f, 1f, Mathf.Clamp01((heat - 0.10f) * 1.35f));
                    }
                    if (updateGlowLight) SyncWeaponGlowLight(rw, new Color(1f, 0.52f, 0.18f, 1f), 0.45f + heat * 0.75f);
                }
                return sp1 != null;
            }

            // 5. M134 火神转管机枪 (6张：spin_0/1/2 + hot_0/1/2)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndMinigunVulcan) && wid == Phase2PilotContent.IdGunIndMinigunVulcan)
            {
                bool spinning = spinVel > 0.04f;
                if (!spinning && heat < 0.25f) return false;
                int spinIdx = ((int)spinPhase) % 3;
                if (spinIdx < 0) spinIdx += 3;
                bool isHot = heat >= 0.45f;
                sp1 = GetOverlaySprite(isHot ? $"vfx_m134_hot_{spinIdx}" : $"vfx_m134_spin_{spinIdx}");
                if (!spinning && isHot)
                {
                    col1 = new Color(1f, 1f, 1f, Mathf.Clamp01((heat - 0.25f) * 1.4f));
                }
                return sp1 != null;
            }

            // 6. AER-12 脉冲激光步枪 (5张：vfx_aer12_0..4 余弹灯)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPulseLaser) && wid == Phase2PilotContent.IdGunIndPulseLaser)
            {
                int maxCap = magCap > 0 ? magCap : 40;
                int bars;
                if (loadedAmmo <= 0) bars = 0;
                else
                {
                    float r = Mathf.Clamp01((float)loadedAmmo / maxCap);
                    if (r > 0.75f) bars = 4;
                    else if (r > 0.50f) bars = 3;
                    else if (r > 0.25f) bars = 2;
                    else bars = 1;
                }
                sp1 = GetOverlaySprite($"vfx_aer12_{bars}");
                return sp1 != null;
            }

            // 7. 强酸喷射器 (5张：full_0/1, half_0/1, low)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndAcidThrower) && wid == Phase2PilotContent.IdGunIndAcidThrower)
            {
                int maxCap = magCap > 0 ? magCap : 25;
                float r = maxCap > 0 ? (float)loadedAmmo / maxCap : 0f;
                int f = ((int)(now * 5f)) % 2;
                if (r > 0.60f) sp1 = GetOverlaySprite(f == 0 ? "vfx_acid_full_0" : "vfx_acid_full_1");
                else if (r > 0.16f) sp1 = GetOverlaySprite(f == 0 ? "vfx_acid_half_0" : "vfx_acid_half_1");
                else
                {
                    sp1 = GetOverlaySprite("vfx_acid_low");
                    if (loadedAmmo <= 0) col1 = new Color(0.75f, 0.85f, 0.72f, 0.45f);
                }
                return sp1 != null;
            }

            // 8. QBZ-191 & HK416 护木连射发热溢光 (2张)
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunQbz191) && wid == Phase2PilotContent.IdGunQbz191)
            {
                if (heat <= 0.26f) return false;
                sp1 = GetOverlaySprite("vfx_qbz191_hot");
                col1 = new Color(1f, 1f, 1f, Mathf.Clamp01((heat - 0.26f) / 0.74f));
                return sp1 != null;
            }
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunHk416) && wid == Phase2PilotContent.IdGunHk416)
            {
                if (heat <= 0.26f) return false;
                sp1 = GetOverlaySprite("vfx_hk416_hot");
                col1 = new Color(1f, 1f, 1f, Mathf.Clamp01((heat - 0.26f) / 0.74f));
                return sp1 != null;
            }

            return false;
        }

        private const string REMOTE_OVERLAY_PRIMARY = "ZedArsenal_RemoteVfx1";
        private const string REMOTE_OVERLAY_SECONDARY = "ZedArsenal_RemoteVfx2";

        internal static void ApplyRemoteWeaponVisuals(HumanCharacterController remoteHc, ArsenalNetSync.RemoteTacticalState st)
        {
            if (remoteHc == null || st == null) return;
            var rw = remoteHc.rangedWeapon;
            if (rw == null || rw.weaponSpriteRenderer == null) return;

            bool weaponVisible = rw.gameObject != null && rw.gameObject.activeInHierarchy &&
                                 rw.weaponSpriteRenderer.enabled && !remoteHc.holsterWeapon && !remoteHc.deadFlag;

            if (!weaponVisible)
            {
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_PRIMARY, false);
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_SECONDARY, false);
                return;
            }

            int wid = st.WeaponId;
            if (wid <= 0 && rw.weaponAttr != null) wid = rw.weaponAttr.itemId;
            if (wid <= 0)
            {
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_PRIMARY, false);
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_SECONDARY, false);
                return;
            }

            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunRpg7) && wid == Phase2PilotContent.IdGunRpg7)
            {
                ApplyRpg7StateSprite(rw, st.HasRpgLoaded);
            }

            if (!IsOverlaysEnabled)
            {
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_PRIMARY, false);
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_SECONDARY, false);
                return;
            }

            int remoteCap = rw.weaponAttr != null && rw.weaponAttr.magazineSize > 0 ? rw.weaponAttr.magazineSize : 40;
            bool hasOverlay = ResolveOverlaySpritesCore(
                rw, wid, Time.unscaledTime,
                st.IsCharging, st.InCritWindow, Mathf.Clamp01(st.ChargePct / 100f),
                st.UnsafeMode, false,
                Mathf.Clamp01(st.HeatPct / 100f), st.SpinVel, st.RemoteSpinPhase, 99f,
                remoteCap, remoteCap, updateGlowLight: false,
                out Sprite sp1, out Color col1, out Sprite sp2, out Color col2);

            if (!hasOverlay)
            {
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_PRIMARY, false);
                SetRemoteChildOverlayEnabled(rw.weaponSpriteRenderer.transform, REMOTE_OVERLAY_SECONDARY, false);
                return;
            }

            Transform parent = rw.weaponSpriteRenderer.transform;
            ApplyOverlayToNamedChild(rw.weaponSpriteRenderer, parent, REMOTE_OVERLAY_PRIMARY, sp1, col1, 1);
            if (sp2 != null)
            {
                ApplyOverlayToNamedChild(rw.weaponSpriteRenderer, parent, REMOTE_OVERLAY_SECONDARY, sp2, col2, 2);
            }
            else
            {
                SetRemoteChildOverlayEnabled(parent, REMOTE_OVERLAY_SECONDARY, false);
            }
        }

        private static void SetRemoteChildOverlayEnabled(Transform parent, string childName, bool enabled)
        {
            if (parent == null) return;
            try
            {
                var ch = parent.Find(childName);
                if (ch != null)
                {
                    var sr = ch.GetComponent<SpriteRenderer>();
                    if (sr != null && sr.enabled != enabled) sr.enabled = enabled;
                }
            }
            catch { }
        }

        private static void ApplyOverlayToNamedChild(
            SpriteRenderer baseSr, Transform parent, string childName, Sprite sp, Color col, int orderOffset)
        {
            var sr = GetOrCreateChildRenderer(parent, childName);
            if (sr == null) return;
            sr.sprite = sp;
            sr.color = col;
            sr.flipX = baseSr.flipX;
            sr.flipY = baseSr.flipY;
            sr.sortingLayerID = baseSr.sortingLayerID;
            sr.sortingOrder = baseSr.sortingOrder + orderOffset;
            var mat = GetUnlitSpriteMaterial();
            if (mat != null && sr.sharedMaterial != mat) sr.sharedMaterial = mat;
            if (!sr.enabled) sr.enabled = true;
        }

        private static void ApplyOverlayRenderers(BasicRangedWeapon rw, Sprite sp1, Color col1, Sprite sp2, Color col2)
        {
            var baseSr = rw.weaponSpriteRenderer;
            if (baseSr == null) return;
            Transform parent = baseSr.transform;

            var sr1 = GetOrCreateChildRenderer(parent, OVERLAY_GO_PRIMARY);
            if (sr1 != null)
            {
                if (_activeOverlayPrimary != null && _activeOverlayPrimary.Pointer != sr1.Pointer)
                {
                    _activeOverlayPrimary.enabled = false;
                }
                _activeOverlayPrimary = sr1;

                sr1.sprite = sp1;
                sr1.color = col1;
                sr1.flipX = baseSr.flipX;
                sr1.flipY = baseSr.flipY;
                sr1.sortingLayerID = baseSr.sortingLayerID;
                sr1.sortingOrder = baseSr.sortingOrder + 1;
                var mat = GetUnlitSpriteMaterial();
                if (mat != null && sr1.sharedMaterial != mat) sr1.sharedMaterial = mat;
                if (!sr1.enabled) sr1.enabled = true;
            }

            if (sp2 != null)
            {
                var sr2 = GetOrCreateChildRenderer(parent, OVERLAY_GO_SECONDARY);
                if (sr2 != null)
                {
                    if (_activeOverlaySecondary != null && _activeOverlaySecondary.Pointer != sr2.Pointer)
                    {
                        _activeOverlaySecondary.enabled = false;
                    }
                    _activeOverlaySecondary = sr2;
                    sr2.sprite = sp2;
                    sr2.color = col2;
                    sr2.flipX = baseSr.flipX;
                    sr2.flipY = baseSr.flipY;
                    sr2.sortingLayerID = baseSr.sortingLayerID;
                    sr2.sortingOrder = baseSr.sortingOrder + 2;
                    var mat = GetUnlitSpriteMaterial();
                    if (mat != null && sr2.sharedMaterial != mat) sr2.sharedMaterial = mat;
                    if (!sr2.enabled) sr2.enabled = true;
                }
            }
            else if (_activeOverlaySecondary != null)
            {
                _activeOverlaySecondary.enabled = false;
            }
        }

        private static SpriteRenderer GetOrCreateChildRenderer(Transform parent, string childName)
        {
            if (parent == null) return null;
            var existing = parent.Find(childName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(childName);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();
            return sr;
        }

        private static void HideActiveOverlays()
        {
            try
            {
                if (_activeOverlayPrimary != null && _activeOverlayPrimary.enabled) _activeOverlayPrimary.enabled = false;
                if (_activeOverlaySecondary != null && _activeOverlaySecondary.enabled) _activeOverlaySecondary.enabled = false;
            }
            catch { }
        }

        private static void SyncWeaponGlowLight(BasicRangedWeapon rw, Color c, float peakIntensity)
        {
            try
            {
                var l2d = rw.gunLight_character;
                if (l2d == null) return;
                l2d.color = c;
                l2d.intensity = Mathf.Max(l2d.intensity, peakIntensity);
            }
            catch { }
        }

        private static void EmitCritSparks(BasicRangedWeapon rw)
        {
            if (rw == null || rw.gunPoint == null) return;
            try
            {
                ArsenalCrossoverVfx.TriggerCritSparkBurst(rw.gunPoint.position);
            }
            catch { }
        }

        // ======================================================================
        // 4. 辅助计算、音频播控与资源钉死加载
        // ======================================================================

        private static void DecayDynamicStates(float dt)
        {
            if (_dynStateByWeaponData.Count == 0 || dt <= 0f) return;
            foreach (var kv in _dynStateByWeaponData)
            {
                var st = kv.Value;
                if (st.Heat > 0f) st.Heat = Mathf.Max(0f, st.Heat - dt * 0.22f);
                if (st.SpinVelocity > 0f)
                {
                    st.SpinPhase += dt * 24f * st.SpinVelocity;
                    st.SpinVelocity = Mathf.Max(0f, st.SpinVelocity - dt * 2.8f);
                }
            }
        }

        private static bool IsWeaponOverheatLocked(ItemData wd)
        {
            if (wd == null) return false;
            return _overheatUntilByWeaponData.TryGetValue(wd.Pointer, out float until) && Time.unscaledTime < until;
        }

        private static void StopChargingState(bool stopAudio)
        {
            _chargingWeaponPtr = IntPtr.Zero;
            _chargingWeaponDataPtr = IntPtr.Zero;
            _chargeRatio = 0f;
            _inCritWindow = false;
            _critElapsed = 0f;
            if (stopAudio)
            {
                try
                {
                    if (_chargeAudioSource != null && _chargeAudioSource.isPlaying)
                    {
                        _chargeAudioSource.Stop();
                    }
                }
                catch { }
            }
        }

        private static Material GetUnlitSpriteMaterial()
        {
            if (_matChecked) return _unlitSpriteMat;
            _matChecked = true;
            try
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _unlitSpriteMat = new Material(shader);
                    _unlitSpriteMat.hideFlags = HideFlags.HideAndDontSave;
                    Phase2PilotContent.PinUnityObject(_unlitSpriteMat);
                }
            }
            catch { }
            return _unlitSpriteMat;
        }

        private static Sprite GetOverlaySprite(string nameNoExt)
        {
            if (string.IsNullOrEmpty(nameNoExt)) return null;
            if (_overlaySprites.TryGetValue(nameNoExt, out var sp)) return sp;

            string assetsDir = Phase2PilotContent.ResolveAssetsDirPath();
            string pngPath = Path.Combine(assetsDir, "vfx_overlays", nameNoExt + ".png");
            if (!File.Exists(pngPath))
            {
                _overlaySprites[nameNoExt] = null;
                return null;
            }

            sp = Phase2PilotContent.LoadPngSprite(pngPath, 64, new Vector2(0.5f, 0.5f));
            if (sp != null) Phase2PilotContent.PinUnityObject(sp);
            _overlaySprites[nameNoExt] = sp;
            return sp;
        }

        private static void EnsureRpgSpritesLoaded(int ppu = 64)
        {
            if (_rpgSpritesChecked) return;
            _rpgSpritesChecked = true;
            int safePpu = ppu >= 8 ? ppu : 64;
            string assetsDir = Phase2PilotContent.ResolveAssetsDirPath();
            string loadedPath = Path.Combine(assetsDir, "rpg7_loaded_128x40.png");
            string emptyPath = Path.Combine(assetsDir, "rpg7_empty_128x40.png");
            if (File.Exists(loadedPath))
            {
                _rpgLoadedSprite = Phase2PilotContent.LoadPngSprite(loadedPath, safePpu, new Vector2(0.5f, 0.5f));
                if (_rpgLoadedSprite != null) Phase2PilotContent.PinUnityObject(_rpgLoadedSprite);
            }
            if (File.Exists(emptyPath))
            {
                _rpgEmptySprite = Phase2PilotContent.LoadPngSprite(emptyPath, safePpu, new Vector2(0.5f, 0.5f));
                if (_rpgEmptySprite != null) Phase2PilotContent.PinUnityObject(_rpgEmptySprite);
            }
        }

        private static void EnsureAudioReady()
        {
            if (!_audioClipsChecked)
            {
                _audioClipsChecked = true;
                string sfxDir = Path.Combine(Phase2PilotContent.ResolveAssetsDirPath(), "sfx");
                _clipChargeLoop = LoadSfxClip(sfxDir, "v2_charge_loop.wav");
                _clipModeSwitch = LoadSfxClip(sfxDir, "v2_mode_switch.wav");
                _clipCritBeep = LoadSfxClip(sfxDir, "v2_crit_beep.wav");
                _clipOverloadExplode = LoadSfxClip(sfxDir, "v2_overload_explode.wav");
            }
            if (_audioHostGo == null)
            {
                _audioHostGo = new GameObject("ZedArsenal_DynamicV2Audio");
                _audioHostGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_audioHostGo);
                Phase2PilotContent.PinUnityObject(_audioHostGo);

                _chargeAudioSource = _audioHostGo.AddComponent<AudioSource>();
                _chargeAudioSource.playOnAwake = false;
                _chargeAudioSource.loop = true;
                _chargeAudioSource.spatialBlend = 0f;

                _fxAudioSource = _audioHostGo.AddComponent<AudioSource>();
                _fxAudioSource.playOnAwake = false;
                _fxAudioSource.loop = false;
                _fxAudioSource.spatialBlend = 0f;
            }
        }

        private static AudioClip LoadSfxClip(string sfxDir, string fn)
        {
            string p = Path.Combine(sfxDir, fn);
            if (!File.Exists(p)) return null;
            try
            {
                AudioClip clip = ModAudioRegistry.LoadClipFromFile(p, 1.0f, 1.0f, true, out _);
                if (clip != null) Phase2PilotContent.PinUnityObject(clip);
                return clip;
            }
            catch
            {
                return null;
            }
        }

        private static float SoundVol => GameController.instance != null ? Mathf.Clamp(GameController.instance.soundVolume, 0.2f, 1f) : 0.8f;

        private static void StartChargeLoopAudio()
        {
            EnsureAudioReady();
            if (_chargeAudioSource == null || _clipChargeLoop == null) return;
            try
            {
                _chargeAudioSource.clip = _clipChargeLoop;
                _chargeAudioSource.volume = SoundVol * 0.65f;
                _chargeAudioSource.pitch = 0.88f;
                _chargeAudioSource.Play();
            }
            catch { }
        }

        private static void UpdateChargeLoopPitch(float ratio, bool inCrit)
        {
            if (_chargeAudioSource == null) return;
            try
            {
                if (_chargeAudioSource.isPlaying)
                {
                    _chargeAudioSource.pitch = inCrit ? 1.38f : Mathf.Lerp(0.88f, 1.28f, ratio);
                    _chargeAudioSource.volume = SoundVol * (inCrit ? 0.72f : 0.60f);
                }
            }
            catch { }
        }

        private static void PlayModeSwitchAudio()
        {
            EnsureAudioReady();
            if (_fxAudioSource != null && _clipModeSwitch != null)
            {
                try { _fxAudioSource.PlayOneShot(_clipModeSwitch, SoundVol * 0.85f); } catch { }
            }
        }

        private static void PlayCritBeep()
        {
            EnsureAudioReady();
            if (_fxAudioSource != null && _clipCritBeep != null)
            {
                try { _fxAudioSource.PlayOneShot(_clipCritBeep, SoundVol * 0.90f); } catch { }
            }
        }

        private static void PlayOverloadExplodeAudio()
        {
            EnsureAudioReady();
            if (_fxAudioSource != null && _clipOverloadExplode != null)
            {
                try { _fxAudioSource.PlayOneShot(_clipOverloadExplode, SoundVol * 1.0f); } catch { }
            }
        }

        internal static void PlayOverloadExplodeAudioAt(Vector2 pos)
        {
            EnsureAudioReady();
            if (_clipOverloadExplode == null) return;
            try
            {
                var ac = AudioController.instance;
                if (ac != null)
                {
                    ac.PlayAt(_clipOverloadExplode, new Vector3(pos.x, pos.y, 0f), SoundVol * 1.0f, AudioSpatial.Large, 0f, AudioCategory.Sfx);
                    return;
                }
            }
            catch { }
            if (_fxAudioSource != null)
            {
                try { _fxAudioSource.PlayOneShot(_clipOverloadExplode, SoundVol * 0.90f); } catch { }
            }
        }

        private static void ShowHintCnEn(string cn, string en)
        {
            try
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                SystemNotificationPanel.ShowNotificationSafe(zh ? cn : en, true);
            }
            catch { }
        }

        private static bool IsAnyUiScreenBlockingInput()
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null || gc.isSoftPaused || Time.timeScale <= 0.01f) return true;
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy) return true;
                var wmp = WeaponModifyPanel._instance;
                if (wmp != null && wmp.gameObject != null && wmp.gameObject.activeInHierarchy) return true;
                var bp = BuildPanel._instance;
                if (bp != null && bp.gameObject != null && bp.gameObject.activeInHierarchy) return true;
                var conp = ConstructionPanel._instance;
                if (conp != null && conp.gameObject != null && conp.gameObject.activeInHierarchy) return true;
                var crp = CraftPanel._instance;
                if (crp != null && crp.gameObject != null && crp.gameObject.activeInHierarchy) return true;
                if (ArsenalArmorModifyUI.IsOpen || ArsenalDevSupplyUI.IsOpen) return true;
            }
            catch { }
            return false;
        }
    }
}
