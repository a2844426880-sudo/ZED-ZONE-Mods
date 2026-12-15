using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ZedRV
{
    /// <summary>
    /// Stage 5.1：双款房车专属升级版驾驶仪表盘（轻型复古木纹黄铜 & 重型重工钢甲黑黄警示）。
    /// 全程仅使用 UnityEngine.UI 零裁剪安全接口，并完全兼容简体中文 / 繁體中文 / English 实时热切换。
    /// 驾驶房车时自动接管并抑制原版 DrivingPanel，集成车控开关、故障灯、双圆机械指针表、
    /// 水电/太阳能、车载智驾([G]进舱)、车顶重机枪塔状态以及一体化车载音响屏。
    /// </summary>
    internal static class RvDashboardHud
    {
        private const float FULL_W = 880f;
        private const float FULL_H = 228f;
        private const float MINI_W = 760f;
        private const float MINI_H = 34f;
        private const float FULL_SCALE_SPEED_KMH = 120f;

        private static bool _built;
        private static bool _collapsed;
        private static bool _active;
        private static int _lastLang = -1;
        private static RvKind _lastAppliedSkin = (RvKind)(-1);
        private static float _lastAppliedDashScale = -1f;
        private static bool _loggedRefreshErr;

        private static RvVehicleAttachment _currentRv;
        private static HumanCharacterController _currentPlayer;
        private static readonly Dictionary<IntPtr, Vector2> _lastAutopilotDestByVeh = new Dictionary<IntPtr, Vector2>(8);

        private static GameObject _canvasGo;
        private static CanvasScaler _canvasScaler;
        private static GameObject _fullRoot;
        private static GameObject _miniRoot;

        private static Font _uiFont;
        private static Sprite _spWhite;

        // Skin sprites (light / heavy) & controls
        private static Sprite _spBgLight, _spBgHeavy;
        private static Sprite _spFrameLight, _spFrameHeavy;
        private static Sprite _spTabLight, _spTabHeavy;
        private static Sprite _spNeedleLight, _spNeedleHeavy;
        private static Sprite _spIgnOff, _spIgnOn;
        private static Sprite _spLampOff, _spLampOn;
        private static Sprite _spHazardOff, _spHazardOn;
        private static Sprite _spIconSolar, _spIconMusic;
        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(32);

        // Main shell + overlay + collapse tab
        private static Image _consoleBgImg;
        private static Image _consoleFrameImg;
        private static Image _collapseTabImg;
        private static Text _collapseTabTxt;

        // Mini collapsed bar
        private static Image _miniBorderImg;
        private static Image _miniBgImg;
        private static Image _miniAccentImg;
        private static Image _miniSolarIconImg;
        private static Image _miniMusicIconImg;
        private static Text _miniLeftTxt;
        private static Text _miniSolarTxt;
        private static Text _miniMusicTxt;
        private static Text _miniExpandTxt;

        // Zone 1: Controls, 5 warning lamps, time, gear, handbrake
        private static Image _ignImg;
        private static Text _ignStateTxt;
        private static Image _lampImg;
        private static Text _lampLblTxt;
        private static Image _hazardImg;
        private static Text _hazardLblTxt;
        private static readonly Image[] _warnBgs = new Image[5];
        private static readonly Image[] _warnBorders = new Image[5];
        private static readonly Text[] _warnTxts = new Text[5];
        private static Text _timeTxt;
        private static Image _gearBorderImg;
        private static Text _gearTxt;
        private static Image _hbBgImg;
        private static Image _hbBorderImg;
        private static Text _hbTxt;

        // Zone 2: Dual Analog Gauges + RPM
        private static Image _spdNeedleImg;
        private static RectTransform _spdNeedleRt;
        private static Text _spdValTxt;
        private static Image _fuelNeedleImg;
        private static RectTransform _fuelNeedleRt;
        private static Text _fuelValTxt;
        private static RectTransform _rpmFillRt;
        private static Image _rpmFillImg;
        private static float _smoothedSpdRatio;
        private static float _smoothedFuelRatio = 0.75f;

        // Zone 3: Vitals + Autopilot + Turret / Quick Cabin Badges
        private static Text _armorLblTxt, _batLblTxt, _waterLblTxt;
        private static RectTransform _armorFillRt, _batFillRt, _waterFillRt;
        private static Image _armorFillImg, _batFillImg, _waterFillImg;
        private static Text _armorValTxt, _batValTxt, _waterValTxt;
        private static Image _solarIconImg;

        private static Image _apBtnBg, _apBtnBorder;
        private static Text _apBtnTopTxt, _apBtnSubTxt;
        private static Text _apStatusTopTxt, _apStatusSubTxt;
        private static GameObject _gCruiseGo;
        private static Image _gCruiseBg, _gCruiseBorder;
        private static Text _gCruiseTopTxt, _gCruiseSubTxt;

        private static GameObject _turretGroupGo;
        private static Text _turretTitleTxt, _turretAmmoTxt;
        private static RectTransform _turretFillRt;
        private static Image _turretFillImg;

        private static GameObject _cabinBadgesGroupGo;
        private static Text _cabinBadgesHeaderTxt;
        private static readonly Image[] _badgeBgs = new Image[3];
        private static readonly Image[] _badgeBorders = new Image[3];
        private static readonly Text[] _badgeTxts = new Text[3];

        // Zone 4: Integrated Car Audio Screen
        private static Image _audioMusicIconImg;
        private static Text _audioTitleTxt;
        private static Text _audioBadgeTxt;
        private static RectTransform _audioProgFillRt;
        private static Image _audioProgFillImg;
        private static Text _audioLrcMainTxt;
        private static Text _audioLrcSubTxt;
        private static Text _audioPrevTxt, _audioPlayTxt, _audioNextTxt, _audioVolTxt, _audioLrcBtnTxt, _audioHallTxt;
        private static Image _audioPlayBg, _audioPlayBorder, _audioLrcBg, _audioLrcBorder;

        internal static bool IsActive => _active && _canvasGo != null && _canvasGo.activeSelf;

        internal static void SyncHud(bool visible, RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (!visible || rv == null || rv.Vehicle == null || player == null ||
                RvManager.IsVanillaBlockingUIOpen() || RvHudAndUpgradeUI.IsAnyModalOpen)
            {
                _active = false;
                _currentRv = null;
                _currentPlayer = null;
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                return;
            }

            if (!_built)
            {
                if (!BuildCanvasHierarchy()) return;
            }

            _currentRv = rv;
            _currentPlayer = player;
            _active = true;

            if (_canvasGo != null && !_canvasGo.activeSelf)
                _canvasGo.SetActive(true);

            RefreshDynamicState(rv, player);
        }

        internal static void Dispose()
        {
            _active = false;
            _currentRv = null;
            _currentPlayer = null;
            _built = false;
            _lastLang = -1;
            _lastAppliedSkin = (RvKind)(-1);
            _lastAppliedDashScale = -1f;
            _canvasScaler = null;

            if (_canvasGo != null)
            {
                try { UnityEngine.Object.Destroy(_canvasGo); } catch { }
                _canvasGo = null;
            }
            for (int i = 0; i < _pinnedAssets.Count; i++)
            {
                try
                {
                    if (_pinnedAssets[i] != null) UnityEngine.Object.Destroy(_pinnedAssets[i]);
                }
                catch { }
            }
            _pinnedAssets.Clear();
            _spWhite = null;
            _spBgLight = _spBgHeavy = null;
            _spFrameLight = _spFrameHeavy = null;
            _spTabLight = _spTabHeavy = null;
            _spNeedleLight = _spNeedleHeavy = null;
            _spIgnOff = _spIgnOn = null;
            _spLampOff = _spLampOn = null;
            _spHazardOff = _spHazardOn = null;
            _spIconSolar = _spIconMusic = null;
            _gCruiseGo = null;
            _gCruiseBg = _gCruiseBorder = null;
            _gCruiseTopTxt = _gCruiseSubTxt = null;
        }

        // ---------------------------------------------------------------------
        // Live Dynamic Refresh + Multi-Language Hot Update
        // ---------------------------------------------------------------------

        private static void RefreshDynamicState(RvVehicleAttachment rv, HumanCharacterController player)
        {
            try
            {
                RefreshDynamicStateCore(rv, player);
            }
            catch (Exception ex)
            {
                if (!_loggedRefreshErr)
                {
                    _loggedRefreshErr = true;
                    ZedRVPlugin.LogWarn("[RvDashboardHud] 刷新异常: " + ex);
                }
            }
        }

        private static void RefreshDynamicStateCore(RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (_fullRoot != null && _fullRoot.activeSelf != !_collapsed)
                _fullRoot.SetActive(!_collapsed);
            if (_miniRoot != null && _miniRoot.activeSelf != _collapsed)
                _miniRoot.SetActive(_collapsed);

            var v = rv.Vehicle;
            var vd = v.vehicleData;
            var rec = rv.Record;
            if (v == null || rec == null) return;

            int curLang = RvL10n.EffectiveLang;
            bool langChanged = curLang != _lastLang;
            if (langChanged)
            {
                _lastLang = curLang;
                ApplyStaticLanguageLabels();
            }

            if (_lastAppliedSkin != rv.Kind)
            {
                _lastAppliedSkin = rv.Kind;
                ApplyVehicleSkin(rv.Kind);
            }

            if (_canvasScaler != null)
            {
                int scaleMode = RvHudAndUpgradeUI.GetConfiguredUiScaleMode();
                float dashMul = scaleMode == 0
                    ? 1.0f
                    : Mathf.Clamp(RvHudAndUpgradeUI.GetBaseUiScale(), 0.85f, 1.35f);
                if (Mathf.Abs(dashMul - _lastAppliedDashScale) > 0.005f)
                {
                    _lastAppliedDashScale = dashMul;
                    _canvasScaler.referenceResolution = new Vector2(1920f / dashMul, 1080f / dashMul);
                }
            }

            // Collect shared live telemetry
            bool engOn = false;
            float rpmRatio = 0f;
            try
            {
                if (v.engine != null)
                {
                    engOn = v.engine.engineRunningFlag;
                    float maxRpm = v.engine.maxRpm > 10f ? v.engine.maxRpm : 6000f;
                    rpmRatio = engOn ? Mathf.Clamp01(v.engine.rpm / maxRpm) : 0f;
                }
            }
            catch { }

            bool headOn = vd != null && vd.isHeadLightOn;
            bool warnOn = vd != null && vd.isWarningLightOn;
            bool handbrake = v.isHandbrakeEngaged;

            float rawSpd = v.speedFloat;
            float absKmh = Mathf.Abs(rawSpd) * 3.6f;
            float forwardSign = 1f;
            try
            {
                if (v.m_rigidbody != null)
                {
                    Vector2 vel = v.m_rigidbody.velocity;
                    if (vel.sqrMagnitude > 0.08f)
                    {
                        float dot = Vector2.Dot(vel, (Vector2)v.transform.up);
                        if (dot < -0.25f) forwardSign = -1f;
                    }
                }
            }
            catch { }

            string gearStr = !engOn
                ? "P"
                : (handbrake && absKmh < 1.2f ? "P" : (forwardSign < 0f && absKmh >= 1.2f ? "R" : (absKmh < 0.8f ? "N" : "D")));

            float fuelPct = 0f;
            try
            {
                if (v.fuelTankData != null && v.vehicleFuelTankSize > 0.5f)
                    fuelPct = Mathf.Clamp01(v.fuelTankData.fuel / v.vehicleFuelTankSize);
            }
            catch { }

            float armorPct = 1f;
            try
            {
                float maxBw = (v.bodyworkData != null && v.bodyworkData.maxhp > 1f) ? v.bodyworkData.maxhp : 100f;
                armorPct = Mathf.Clamp01(v.vehicleBodyWorkHP / maxBw);
            }
            catch { }

            float maxBat = Mathf.Max(1f, rv.EffectiveMaxBatteryWh);
            float batPct = Mathf.Clamp01(rec.BatteryWh / maxBat);
            bool solarActive = rv.TotalGenerationWatts > 2.0f;

            float maxWater = Mathf.Max(1f, rec.MaxWaterLiters);
            float waterPct = Mathf.Clamp01(rec.CleanWaterLiters / maxWater);

            var ch = RvMusicSystem.GetChannel(rv.Uid, createIfMissing: false);

            if (_collapsed)
            {
                RefreshCollapsedMiniBar(rv, ch, gearStr, absKmh, fuelPct, rec, solarActive);
                return;
            }

            // -------- Zone 1: Engine, Lights, 5 Warning Lamps, Time, Gear, Handbrake --------
            if (_ignImg != null)
            {
                Sprite sp = engOn ? _spIgnOn : _spIgnOff;
                if (sp != null) _ignImg.sprite = sp;
            }
            if (_ignStateTxt != null)
            {
                _ignStateTxt.text = engOn
                    ? RvL10n.L("已启动", "已啟動", "RUN")
                    : RvL10n.L("已熄火", "已熄火", "OFF");
                _ignStateTxt.color = engOn ? new Color(0.48f, 0.92f, 0.58f, 1f) : new Color(0.60f, 0.63f, 0.66f, 1f);
            }

            if (_lampImg != null)
            {
                Sprite sp = headOn ? _spLampOn : _spLampOff;
                if (sp != null) _lampImg.sprite = sp;
            }
            if (_lampLblTxt != null)
            {
                _lampLblTxt.color = headOn ? new Color(1.0f, 0.85f, 0.49f, 1f) : new Color(0.59f, 0.61f, 0.64f, 1f);
            }

            if (_hazardImg != null)
            {
                Sprite sp = warnOn ? _spHazardOn : _spHazardOff;
                if (sp != null) _hazardImg.sprite = sp;
            }
            if (_hazardLblTxt != null)
            {
                _hazardLblTxt.color = warnOn ? new Color(0.98f, 0.53f, 0.40f, 1f) : new Color(0.59f, 0.61f, 0.64f, 1f);
            }

            RefreshWarningLamps(v, vd);

            if (_timeTxt != null)
            {
                _timeTxt.text = FormatGameClock();
            }
            if (_gearTxt != null && _gearBorderImg != null)
            {
                _gearTxt.text = gearStr;
                Color gCol = gearStr == "D"
                    ? new Color(0.95f, 0.72f, 0.28f, 1f)
                    : (gearStr == "R" ? new Color(0.93f, 0.42f, 0.31f, 1f) : new Color(0.62f, 0.67f, 0.72f, 1f));
                _gearTxt.color = gCol;
                _gearBorderImg.color = gCol;
            }
            if (_hbTxt != null && _hbBgImg != null && _hbBorderImg != null)
            {
                if (handbrake)
                {
                    _hbBgImg.color = new Color(0.38f, 0.11f, 0.09f, 0.96f);
                    _hbBorderImg.color = new Color(0.93f, 0.36f, 0.27f, 1f);
                    _hbTxt.text = RvL10n.L("手刹", "手煞", "PARK");
                    _hbTxt.color = new Color(1.0f, 0.78f, 0.69f, 1f);
                }
                else
                {
                    _hbBgImg.color = new Color(0.11f, 0.12f, 0.14f, 0.75f);
                    _hbBorderImg.color = new Color(0.24f, 0.26f, 0.29f, 0.85f);
                    _hbTxt.text = RvL10n.L("手刹松", "手煞鬆", "REL");
                    _hbTxt.color = new Color(0.45f, 0.48f, 0.52f, 1f);
                }
            }

            // -------- Zone 2: Dual Analog Needles + Digital Boxes + RPM Bar --------
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.1f);
            float spdTarget = Mathf.Clamp01(absKmh / FULL_SCALE_SPEED_KMH);
            _smoothedSpdRatio = Mathf.Lerp(_smoothedSpdRatio, spdTarget, 1f - Mathf.Exp(-10f * dt));
            _smoothedFuelRatio = Mathf.Lerp(_smoothedFuelRatio, fuelPct, 1f - Mathf.Exp(-8f * dt));

            if (_spdNeedleRt != null)
            {
                float spdDeg = Mathf.Lerp(135f, -135f, _smoothedSpdRatio);
                _spdNeedleRt.localRotation = Quaternion.Euler(0f, 0f, spdDeg);
            }
            if (_spdValTxt != null)
            {
                _spdValTxt.text = $"{Mathf.RoundToInt(absKmh)} km/h";
            }

            if (_fuelNeedleRt != null)
            {
                float fuelDeg = Mathf.Lerp(135f, -135f, _smoothedFuelRatio);
                _fuelNeedleRt.localRotation = Quaternion.Euler(0f, 0f, fuelDeg);
            }
            if (_fuelValTxt != null)
            {
                int fInt = Mathf.RoundToInt(fuelPct * 100f);
                string fuelWord = RvL10n.L("油", "油", "FUEL");
                _fuelValTxt.text = $"{fuelWord} {fInt}%";
                _fuelValTxt.color = fInt <= 20
                    ? new Color(0.96f, 0.48f, 0.34f, 1f)
                    : new Color(0.73f, 0.88f, 0.68f, 1f);
            }

            if (_rpmFillRt != null && _rpmFillImg != null)
            {
                _rpmFillRt.sizeDelta = new Vector2(Mathf.Max(0f, 146f * rpmRatio), 6f);
                _rpmFillImg.color = rpmRatio > 0.72f
                    ? new Color(0.91f, 0.52f, 0.19f, 1f)
                    : new Color(0.37f, 0.76f, 0.45f, 1f);
            }

            // -------- Zone 3: Vitals + Autopilot + Turret / Cabin Badges --------
            if (_armorFillRt != null && _armorValTxt != null)
            {
                _armorFillRt.sizeDelta = new Vector2(90f * armorPct, 8f);
                _armorFillImg.color = armorPct < 0.35f
                    ? new Color(0.88f, 0.36f, 0.28f, 1f)
                    : new Color(0.35f, 0.78f, 0.42f, 1f);
                _armorValTxt.text = $"{Mathf.RoundToInt(armorPct * 100f)}%";
                _armorValTxt.color = armorPct < 0.35f
                    ? new Color(0.96f, 0.56f, 0.48f, 1f)
                    : new Color(0.61f, 0.91f, 0.64f, 1f);
            }

            if (_batFillRt != null && _batValTxt != null)
            {
                _batFillRt.sizeDelta = new Vector2(90f * batPct, 8f);
                _batValTxt.text = $"{rec.BatteryWh:F0}Wh";
                if (_solarIconImg != null)
                {
                    _solarIconImg.gameObject.SetActive(rec.HasSolarArray || solarActive);
                    _solarIconImg.color = solarActive ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.55f);
                }
            }

            if (_waterFillRt != null && _waterValTxt != null)
            {
                _waterFillRt.sizeDelta = new Vector2(90f * waterPct, 8f);
                _waterValTxt.text = $"{rec.CleanWaterLiters:F0}L";
            }

            RefreshAutopilotBay(rv);
            RefreshTurretOrCabinBay(rv, rec);

            // -------- Zone 4: Integrated Car Audio Screen --------
            RefreshAudioBay(rv, rec, ch);
        }

        private static void RefreshWarningLamps(BasicVehicle v, VehicleData vd)
        {
            float engDur = GetPartDurabilitySafe(vd != null ? vd.GetPartDataByPartType(VehiclePartType.Engine) : null);
            float transDur = GetPartDurabilitySafe(vd != null ? vd.GetPartDataByPartType(VehiclePartType.Transmission) : null);
            float batDur = GetPartDurabilitySafe(v.batteryData ?? (vd != null ? vd.GetPartDataByPartType(VehiclePartType.Battery) : null));
            float fuelDur = GetPartDurabilitySafe(v.fuelTankData ?? (vd != null ? vd.GetPartDataByPartType(VehiclePartType.FuelTank) : null));

            float minTire = 1f;
            if (vd != null)
            {
                minTire = Mathf.Min(
                    Mathf.Min(
                        GetPartDurabilitySafe(vd.GetPartDataByPartType(VehiclePartType.Tire_FrontLeft)),
                        GetPartDurabilitySafe(vd.GetPartDataByPartType(VehiclePartType.Tire_FrontRight))),
                    Mathf.Min(
                        GetPartDurabilitySafe(vd.GetPartDataByPartType(VehiclePartType.Tire_RearLeft)),
                        GetPartDurabilitySafe(vd.GetPartDataByPartType(VehiclePartType.Tire_RearRight))));
            }

            float[] durs = { engDur, transDur, batDur, fuelDur, minTire };
            for (int i = 0; i < 5; i++)
            {
                bool bad = durs[i] < 0.35f;
                if (_warnBgs[i] != null)
                    _warnBgs[i].color = bad ? new Color(0.45f, 0.12f, 0.09f, 1f) : new Color(0.11f, 0.12f, 0.13f, 1f);
                if (_warnBorders[i] != null)
                    _warnBorders[i].color = bad ? new Color(0.95f, 0.36f, 0.27f, 1f) : new Color(0.23f, 0.24f, 0.27f, 1f);
                if (_warnTxts[i] != null)
                    _warnTxts[i].color = bad ? new Color(1.0f, 0.78f, 0.70f, 1f) : new Color(0.38f, 0.40f, 0.43f, 1f);
            }
        }

        private static float GetPartDurabilitySafe(VehiclePartData part)
        {
            if (part == null) return 0f;
            try { return Mathf.Clamp01(part.durability); }
            catch { return 1f; }
        }

        internal static bool TryResolveAutopilotDestination(
            VehicleAutopilot ap,
            RvVehicleAttachment rv,
            out Vector2 dest,
            out bool needsSyncToAp)
        {
            dest = Vector2.zero;
            needsSyncToAp = false;

            try
            {
                if (PlayerWaypoint.TryGetLocal(out Vector2 wp, out _))
                {
                    dest = wp;
                    bool apHasSame = ap != null && ap.destination != null && ap.destination.HasValue &&
                                     (ap.destination.Value - wp).sqrMagnitude <= 0.25f;
                    needsSyncToAp = !apHasSame;
                    return true;
                }
            }
            catch { }

            try
            {
                if (ap != null && ap.destination != null && ap.destination.HasValue)
                {
                    dest = ap.destination.Value;
                    needsSyncToAp = false;
                    return true;
                }
            }
            catch { }

            if (rv != null && rv.Vehicle != null &&
                _lastAutopilotDestByVeh.TryGetValue(rv.Vehicle.Pointer, out Vector2 saved))
            {
                if (Vector2.Distance((Vector2)rv.Vehicle.transform.position, saved) > 5.0f)
                {
                    dest = saved;
                    needsSyncToAp = true;
                    return true;
                }
            }

            return false;
        }

        internal static void RememberAutopilotDestination(RvVehicleAttachment rv, Vector2 dest)
        {
            if (rv == null || rv.Vehicle == null) return;
            if (_lastAutopilotDestByVeh.Count > 32) _lastAutopilotDestByVeh.Clear();
            _lastAutopilotDestByVeh[rv.Vehicle.Pointer] = dest;
        }

        private static void RefreshAutopilotBay(RvVehicleAttachment rv)
        {
            VehicleAutopilot ap = null;
            try { ap = rv.Vehicle != null ? rv.Vehicle.autopilot : null; } catch { }

            bool apEnabled = false;
            var st = VehicleAutopilot.State.Off;
            try
            {
                apEnabled = ap != null && ap.IsEnabled;
                if (ap != null && ap.destination != null && ap.destination.HasValue)
                {
                    RememberAutopilotDestination(rv, ap.destination.Value);
                }
                if (ap != null) st = ap.CurrentState;
            }
            catch { }

            bool hasDest = TryResolveAutopilotDestination(ap, rv, out Vector2 resolvedDest, out _);

            if (_apBtnBg != null && _apBtnBorder != null && _apBtnTopTxt != null && _apBtnSubTxt != null)
            {
                if (apEnabled)
                {
                    _apBtnBg.color = new Color(0.11f, 0.31f, 0.27f, 1f);
                    _apBtnBorder.color = new Color(0.34f, 0.84f, 0.73f, 1f);
                    _apBtnTopTxt.text = RvL10n.L("智驾ON", "智駕ON", "AUTO");
                    _apBtnTopTxt.color = new Color(0.64f, 0.98f, 0.88f, 1f);
                    _apBtnSubTxt.text = hasDest
                        ? RvL10n.L("巡航", "巡航", "ON")
                        : RvL10n.L("待命", "待命", "RDY");
                    _apBtnSubTxt.color = new Color(0.53f, 0.89f, 0.78f, 1f);
                }
                else
                {
                    _apBtnBg.color = new Color(0.16f, 0.18f, 0.20f, 1f);
                    _apBtnBorder.color = new Color(0.32f, 0.34f, 0.37f, 1f);
                    _apBtnTopTxt.text = RvL10n.L("智驾", "智駕", "AUTO");
                    _apBtnTopTxt.color = new Color(0.73f, 0.75f, 0.78f, 1f);
                    _apBtnSubTxt.text = RvL10n.L("关闭", "關閉", "OFF");
                    _apBtnSubTxt.color = new Color(0.51f, 0.53f, 0.56f, 1f);
                }
            }

            if (_apStatusTopTxt != null && _apStatusSubTxt != null)
            {
                if (apEnabled && hasDest)
                {
                    float rem = 0f;
                    try { rem = ap.RemainingDistance; } catch { }
                    if (rem <= 0.1f && rv.Vehicle != null)
                    {
                        rem = Vector2.Distance((Vector2)rv.Vehicle.transform.position, resolvedDest);
                    }
                    string stateTop;
                    switch (st)
                    {
                        case VehicleAutopilot.State.Planning:
                            stateTop = RvL10n.L("算路规划中...", "算路規劃中...", "Planning...");
                            break;
                        case VehicleAutopilot.State.Recovering:
                            stateTop = RvL10n.L($"绕障脱困 {rem:F0}m", $"繞障脫困 {rem:F0}m", $"Avoid {rem:F0}m");
                            break;
                        default:
                            stateTop = RvL10n.L($"剩 {rem:F0}m", $"剩 {rem:F0}m", $"{rem:F0}m left");
                            break;
                    }
                    _apStatusTopTxt.text = stateTop;
                    _apStatusTopTxt.color = new Color(0.56f, 0.93f, 0.83f, 1f);
                    _apStatusSubTxt.text = RvL10n.L("自动导航中", "自動導航中", "Auto-nav");
                    _apStatusSubTxt.color = new Color(0.56f, 0.70f, 0.66f, 1f);
                }
                else if (hasDest)
                {
                    float rem = 0f;
                    try { rem = ap != null ? ap.RemainingDistance : 0f; } catch { }
                    if (rem <= 0.1f && rv.Vehicle != null)
                    {
                        rem = Vector2.Distance((Vector2)rv.Vehicle.transform.position, resolvedDest);
                    }
                    _apStatusTopTxt.text = RvL10n.L($"目标 {rem:F0}m", $"目標 {rem:F0}m", $"Goal {rem:F0}m");
                    _apStatusTopTxt.color = new Color(0.78f, 0.80f, 0.84f, 1f);
                    _apStatusSubTxt.text = RvL10n.L("点左侧启航", "點左側啟航", "Click AUTO");
                    _apStatusSubTxt.color = new Color(0.48f, 0.51f, 0.55f, 1f);
                }
                else if (apEnabled)
                {
                    _apStatusTopTxt.text = RvL10n.L("智驾已开·待命", "智駕已開·待命", "AP ON · Ready");
                    _apStatusTopTxt.color = new Color(0.56f, 0.93f, 0.83f, 1f);
                    _apStatusSubTxt.text = RvL10n.L("[M]图右键标点", "[M]圖右鍵標點", "Map[M] RMB");
                    _apStatusSubTxt.color = new Color(0.56f, 0.70f, 0.66f, 1f);
                }
                else
                {
                    _apStatusTopTxt.text = RvL10n.L("智驾已关闭", "智駕已關閉", "AP OFF");
                    _apStatusTopTxt.color = new Color(0.66f, 0.68f, 0.71f, 1f);
                    _apStatusSubTxt.text = RvL10n.L("点左侧开智驾", "點左側開智駕", "Click AUTO");
                    _apStatusSubTxt.color = new Color(0.46f, 0.49f, 0.52f, 1f);
                }
            }

            if (_gCruiseGo != null)
            {
                bool showEnter = rv.CabinCtrl != null;
                if (_gCruiseGo.activeSelf != showEnter)
                    _gCruiseGo.SetActive(showEnter);
                if (showEnter)
                {
                    string gKey = RvManager.GetDeployPackKeyDisplayName();
                    bool cruising = apEnabled && hasDest;
                    if (_gCruiseTopTxt != null)
                    {
                        _gCruiseTopTxt.text = $"[{gKey}]";
                        _gCruiseTopTxt.color = cruising
                            ? new Color(1.0f, 0.88f, 0.60f, 1f)
                            : new Color(0.84f, 0.92f, 0.96f, 1f);
                    }
                    if (_gCruiseSubTxt != null)
                    {
                        _gCruiseSubTxt.text = cruising
                            ? RvL10n.L("巡航舱", "巡航艙", "CRUISE")
                            : RvL10n.L("进车舱", "進車艙", "CABIN");
                        _gCruiseSubTxt.color = cruising
                            ? new Color(0.99f, 0.91f, 0.71f, 1f)
                            : new Color(0.75f, 0.86f, 0.91f, 1f);
                    }
                    if (_gCruiseBg != null)
                    {
                        _gCruiseBg.color = cruising
                            ? new Color(0.41f, 0.26f, 0.09f, 1f)
                            : new Color(0.16f, 0.21f, 0.24f, 1f);
                    }
                    if (_gCruiseBorder != null)
                    {
                        _gCruiseBorder.color = cruising
                            ? new Color(0.92f, 0.65f, 0.23f, 1f)
                            : new Color(0.42f, 0.56f, 0.62f, 1f);
                    }
                }
            }
        }

        private static void RefreshTurretOrCabinBay(RvVehicleAttachment rv, RvPersistentRecord rec)
        {
            bool hasTurret = rec.HasRoofTurret;
            if (_turretGroupGo != null && _turretGroupGo.activeSelf != hasTurret)
                _turretGroupGo.SetActive(hasTurret);
            if (_cabinBadgesGroupGo != null && _cabinBadgesGroupGo.activeSelf != !hasTurret)
                _cabinBadgesGroupGo.SetActive(!hasTurret);

            if (hasTurret)
            {
                bool manned = RvRoofTurretSystem.IsAnyPlayerInTurretOf(rv);
                int maxAmmo = RvRoofTurretSystem.GetMaxTurretAmmo(rv.Kind);
                int curAmmo = Mathf.Clamp(rec.TurretAmmoCount, 0, maxAmmo);
                float ratio = maxAmmo > 0 ? Mathf.Clamp01((float)curAmmo / maxAmmo) : 0f;

                string cal = RvRoofTurretSystem.GetAmmoModeShortLabel(RvRoofTurretSystem.GetEffectiveAmmoMode(rv));
                if (_turretTitleTxt != null)
                {
                    if (manned)
                    {
                        _turretTitleTxt.text = rv.Kind == RvKind.HeavyExpandable
                            ? RvL10n.L($"双联({cal})·操炮中", $"雙聯({cal})·操砲中", $"Twin({cal})·Manned")
                            : RvL10n.L($"机枪({cal})·操炮中", $"機槍({cal})·操砲中", $"MG({cal})·Manned");
                        _turretTitleTxt.color = new Color(1.0f, 0.78f, 0.36f, 1f);
                    }
                    else
                    {
                        _turretTitleTxt.text = rv.Kind == RvKind.HeavyExpandable
                            ? RvL10n.L($"双联重机枪·{cal}", $"雙聯重機槍·{cal}", $"Twin MG·{cal}")
                            : RvL10n.L($"车顶机枪·{cal}", $"車頂機槍·{cal}", $"Roof MG·{cal}");
                        _turretTitleTxt.color = new Color(0.75f, 0.85f, 0.78f, 1f);
                    }
                }
                if (_turretAmmoTxt != null)
                {
                    _turretAmmoTxt.text = RvL10n.L($"{curAmmo}/{maxAmmo}发", $"{curAmmo}/{maxAmmo}發", $"{curAmmo}/{maxAmmo}");
                    _turretAmmoTxt.color = curAmmo <= 0
                        ? new Color(0.95f, 0.45f, 0.35f, 1f)
                        : new Color(0.96f, 0.82f, 0.50f, 1f);
                }
                if (_turretFillRt != null && _turretFillImg != null)
                {
                    _turretFillRt.sizeDelta = new Vector2(199f * ratio, 10f);
                    _turretFillImg.color = curAmmo <= 0
                        ? new Color(0.78f, 0.25f, 0.20f, 1f)
                        : new Color(0.88f, 0.61f, 0.19f, 1f);
                }
            }
            else
            {
                bool locked = rec.IsSecurityLocked;
                SetCabinBadge(0,
                    locked ? RvL10n.L("门已锁", "門已鎖", "Locked") : RvL10n.L("未锁门", "未鎖門", "Open"),
                    locked);

                bool hasShutters = rec.HasWindowShutters;
                bool closed = hasShutters && rec.ShuttersClosed;
                SetCabinBadge(1,
                    !hasShutters ? RvL10n.L("无百叶", "無百葉", "No Shtr")
                                 : (closed ? RvL10n.L("百叶关", "百葉關", "Shuttered") : RvL10n.L("百叶开", "百葉開", "Win Open")),
                    closed);

                bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
                bool exp = isHeavy && rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
                SetCabinBadge(2,
                    !isHeavy ? RvL10n.L("一体舱", "一體艙", "Compact")
                             : (exp ? RvL10n.L("已展开", "已展開", "Extended") : RvL10n.L("已收起", "已收起", "Stowed")),
                    exp);
            }
        }

        private static void SetCabinBadge(int idx, string txt, bool on)
        {
            if (_badgeBgs[idx] != null)
                _badgeBgs[idx].color = on ? new Color(0.13f, 0.21f, 0.16f, 1f) : new Color(0.13f, 0.15f, 0.17f, 1f);
            if (_badgeBorders[idx] != null)
                _badgeBorders[idx].color = on ? new Color(0.38f, 0.77f, 0.50f, 1f) : new Color(0.29f, 0.31f, 0.34f, 1f);
            if (_badgeTxts[idx] != null)
            {
                _badgeTxts[idx].text = txt;
                _badgeTxts[idx].color = on ? new Color(0.67f, 0.95f, 0.73f, 1f) : new Color(0.56f, 0.58f, 0.61f, 1f);
            }
        }

        private static void RefreshAudioBay(RvVehicleAttachment rv, RvPersistentRecord rec, RvMusicChannel ch)
        {
            bool playing = ch != null && ch.State == RvPlayState.Playing;
            bool loading = ch != null && ch.State == RvPlayState.Loading;
            bool paused = ch != null && ch.State == RvPlayState.Paused;
            float curSec = RvMusicSystem.GetCurrentPlaybackSeconds(ch);
            float durSec = RvMusicSystem.GetCurrentTrackDurationSeconds(ch);
            float ratio = durSec > 0.2f ? Mathf.Clamp01(curSec / durSec) : 0f;

            if (_audioTitleTxt != null)
            {
                if (ch != null && ch.CurrentTrack != null && ch.State != RvPlayState.Stopped)
                {
                    string art = string.IsNullOrEmpty(ch.CurrentTrack.Artist) ? "" : (" - " + ch.CurrentTrack.Artist);
                    _audioTitleTxt.text = TruncateText(ch.CurrentTrack.Title + art, RvL10n.IsEn ? 22 : 15);
                    _audioTitleTxt.color = playing ? new Color(0.64f, 0.91f, 0.67f, 1f) : new Color(0.88f, 0.86f, 0.82f, 1f);
                }
                else
                {
                    _audioTitleTxt.text = RvL10n.L("车载音响待机", "車載音響待機", "Audio Standby");
                    _audioTitleTxt.color = new Color(0.68f, 0.70f, 0.72f, 1f);
                }
            }

            if (_audioBadgeTxt != null)
            {
                string badge = "";
                bool isOnline = false;
                try { isOnline = ZedZone.Net.NetworkManager.instance != null && ZedZone.Net.NetworkManager.isOnline; } catch { }
                if (loading) badge = RvL10n.L("缓冲", "緩衝", "Load");
                else if (ch != null && ch.State == RvPlayState.Error) badge = RvL10n.L("失败", "失敗", "Err");
                else if (rec.MusicAttractZombies && playing) badge = RvL10n.L("引怪", "引怪", "Lure");
                else if (isOnline) badge = RvL10n.L("联机", "連線", "Sync");
                _audioBadgeTxt.text = badge;
            }

            if (_audioProgFillRt != null)
            {
                _audioProgFillRt.sizeDelta = new Vector2(218f * ratio, 5f);
            }

            if (_audioLrcMainTxt != null && _audioLrcSubTxt != null)
            {
                if (playing && ch.Lyrics != null)
                {
                    ch.Lyrics.GetLineAt(curSec, out string lrcMain, out string lrcTrans);
                    _audioLrcMainTxt.text = TruncateText(lrcMain, RvL10n.IsEn ? 28 : 18);
                    _audioLrcSubTxt.text = !string.IsNullOrEmpty(lrcTrans)
                        ? TruncateText(lrcTrans, RvL10n.IsEn ? 34 : 22)
                        : $"{FormatSec(curSec)} / {FormatSec(durSec)}";
                }
                else if (loading)
                {
                    _audioLrcMainTxt.text = RvL10n.L("正在缓冲音频...", "正在緩衝音訊...", "Buffering track...");
                    _audioLrcSubTxt.text = TruncateText(ch.StatusHint, 28);
                }
                else if (paused)
                {
                    _audioLrcMainTxt.text = RvL10n.L("播放已暂停", "播放已暫停", "Playback Paused");
                    _audioLrcSubTxt.text = $"{FormatSec(curSec)} / {FormatSec(durSec)}";
                }
                else if (playing)
                {
                    _audioLrcMainTxt.text = TruncateText(ch.CurrentTrack?.Title ?? "", RvL10n.IsEn ? 28 : 18);
                    _audioLrcSubTxt.text = $"{FormatSec(curSec)} / {FormatSec(durSec)}";
                }
                else
                {
                    _audioLrcMainTxt.text = RvL10n.L("暂无正在播放曲目", "暫無正在播放曲目", "No Track Playing");
                    _audioLrcSubTxt.text = RvL10n.L("按 [U] 或点右下【点歌台】", "按 [U] 或點右下【點歌台】", "Press [U] or click [MUSIC]");
                }
            }

            if (_audioPlayTxt != null && _audioPlayBg != null && _audioPlayBorder != null)
            {
                _audioPlayTxt.text = playing
                    ? RvL10n.L("暂停", "暫停", "STOP")
                    : RvL10n.L("播放", "播放", "PLAY");
                _audioPlayBg.color = playing ? new Color(0.32f, 0.21f, 0.09f, 1f) : new Color(0.16f, 0.17f, 0.20f, 1f);
                _audioPlayBorder.color = playing ? new Color(0.87f, 0.60f, 0.22f, 1f) : new Color(0.30f, 0.32f, 0.36f, 1f);
                _audioPlayTxt.color = playing ? new Color(1.0f, 0.88f, 0.61f, 1f) : new Color(0.89f, 0.89f, 0.86f, 1f);
            }

            if (_audioVolTxt != null)
            {
                int volPct = Mathf.RoundToInt(rec.MusicVolume * 100f);
                _audioVolTxt.text = volPct == 0
                    ? RvL10n.L("静音", "靜音", "MUTE")
                    : RvL10n.L($"音{volPct}%", $"音{volPct}%", $"V{volPct}%");
            }

            if (_audioLrcBg != null && _audioLrcBorder != null && _audioLrcBtnTxt != null)
            {
                bool on = rec.MusicShowLyrics;
                _audioLrcBg.color = on ? new Color(0.32f, 0.21f, 0.09f, 1f) : new Color(0.16f, 0.17f, 0.20f, 1f);
                _audioLrcBorder.color = on ? new Color(0.87f, 0.60f, 0.22f, 1f) : new Color(0.30f, 0.32f, 0.36f, 1f);
                _audioLrcBtnTxt.color = on ? new Color(1.0f, 0.88f, 0.61f, 1f) : new Color(0.80f, 0.80f, 0.78f, 1f);
            }
        }

        private static void RefreshCollapsedMiniBar(
            RvVehicleAttachment rv, RvMusicChannel ch,
            string gearStr, float absKmh, float fuelPct, RvPersistentRecord rec, bool solarActive)
        {
            if (_miniAccentImg != null && _miniBgImg != null && _miniBorderImg != null)
            {
                bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
                _miniBgImg.color = isHeavy ? new Color(0.09f, 0.09f, 0.11f, 0.94f) : new Color(0.13f, 0.12f, 0.10f, 0.94f);
                _miniBorderImg.color = isHeavy ? new Color(0.31f, 0.32f, 0.35f, 1f) : new Color(0.46f, 0.36f, 0.23f, 1f);
                _miniAccentImg.color = isHeavy ? new Color(0.85f, 0.50f, 0.16f, 1f) : new Color(0.76f, 0.57f, 0.27f, 1f);
            }

            if (_miniLeftTxt != null)
            {
                string prefix = rv.Kind == RvKind.HeavyExpandable
                    ? RvL10n.L("重型房车", "重型房車", "Heavy RV")
                    : RvL10n.L("轻型房车", "輕型房車", "Light RV");
                string gWord = RvL10n.L($"{gearStr}档", $"{gearStr}檔", gearStr);
                string fWord = RvL10n.L($"油{Mathf.RoundToInt(fuelPct * 100f)}%", $"油{Mathf.RoundToInt(fuelPct * 100f)}%", $"F:{Mathf.RoundToInt(fuelPct * 100f)}%");
                string extra = rec.HasRoofTurret
                    ? RvL10n.L(
                        $" | 机枪 {rec.TurretAmmoCount}/{RvRoofTurretSystem.GetMaxTurretAmmo(rv.Kind)}",
                        $" | 機槍 {rec.TurretAmmoCount}/{RvRoofTurretSystem.GetMaxTurretAmmo(rv.Kind)}",
                        $" | MG {rec.TurretAmmoCount}")
                    : RvL10n.L($" | 电{rec.BatteryWh:F0}Wh", $" | 電{rec.BatteryWh:F0}Wh", $" | {rec.BatteryWh:F0}Wh");
                _miniLeftTxt.text = $"{prefix} | {gWord} {Mathf.RoundToInt(absKmh)}km/h | {fWord}{extra}";
            }

            if (_miniSolarIconImg != null && _miniSolarTxt != null)
            {
                _miniSolarIconImg.gameObject.SetActive(solarActive);
                _miniSolarTxt.gameObject.SetActive(solarActive);
                if (solarActive)
                {
                    _miniSolarTxt.text = rv.IsBaseGridCharging
                        ? RvL10n.L("市电", "市電", "GRID")
                        : (rv.IsEmergencyFuelGenActive
                            ? RvL10n.L("油电", "油電", "GEN")
                            : RvL10n.L("日充", "日充", "SOLAR"));
                }
            }

            if (_miniMusicTxt != null)
            {
                if (ch != null && ch.CurrentTrack != null && ch.State != RvPlayState.Stopped)
                    _miniMusicTxt.text = TruncateText(ch.CurrentTrack.Title, 14);
                else
                    _miniMusicTxt.text = RvL10n.L("待机", "待機", "Idle");
            }

            if (_miniExpandTxt != null)
            {
                _miniExpandTxt.text = RvL10n.L("[展开仪表盘]", "[展開儀表板]", "[Expand]");
            }
        }

        private static void ApplyVehicleSkin(RvKind kind)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            if (_consoleBgImg != null)
            {
                Sprite sp = isHeavy ? _spBgHeavy : _spBgLight;
                if (sp != null) _consoleBgImg.sprite = sp;
            }
            if (_consoleFrameImg != null)
            {
                Sprite sp = isHeavy ? _spFrameHeavy : _spFrameLight;
                if (sp != null) _consoleFrameImg.sprite = sp;
            }
            if (_collapseTabImg != null)
            {
                Sprite sp = isHeavy ? _spTabHeavy : _spTabLight;
                if (sp != null) _collapseTabImg.sprite = sp;
            }
            if (_spdNeedleImg != null)
            {
                Sprite sp = isHeavy ? _spNeedleHeavy : _spNeedleLight;
                if (sp != null) _spdNeedleImg.sprite = sp;
            }
            if (_fuelNeedleImg != null)
            {
                Sprite sp = isHeavy ? _spNeedleHeavy : _spNeedleLight;
                if (sp != null) _fuelNeedleImg.sprite = sp;
            }
        }

        private static void ApplyStaticLanguageLabels()
        {
            if (_collapseTabTxt != null)
                _collapseTabTxt.text = RvL10n.L("▼ 折叠", "▼ 摺疊", "▼ HIDE");

            if (_lampLblTxt != null)
                _lampLblTxt.text = RvL10n.L("大灯", "大燈", "LAMP");

            if (_hazardLblTxt != null)
                _hazardLblTxt.text = RvL10n.L("双闪", "雙閃", "WARN");

            string[] warnLabels =
            {
                RvL10n.L("引", "引", "E"),
                RvL10n.L("变", "變", "G"),
                RvL10n.L("电", "電", "B"),
                RvL10n.L("油", "油", "F"),
                RvL10n.L("胎", "胎", "T"),
            };
            for (int i = 0; i < 5; i++)
            {
                if (_warnTxts[i] != null) _warnTxts[i].text = warnLabels[i];
            }

            if (_armorLblTxt != null) _armorLblTxt.text = RvL10n.L("车甲", "車甲", "ARM");
            if (_batLblTxt != null) _batLblTxt.text = RvL10n.L("蓄电", "蓄電", "PWR");
            if (_waterLblTxt != null) _waterLblTxt.text = RvL10n.L("净水", "淨水", "H2O");

            if (_gCruiseSubTxt != null) _gCruiseSubTxt.text = RvL10n.L("进车舱", "進車艙", "CABIN");
            if (_cabinBadgesHeaderTxt != null) _cabinBadgesHeaderTxt.text = RvL10n.L("车舱安防与随车外设", "車艙安防與隨車外設", "Cabin Security & Kit");

            if (_audioPrevTxt != null) _audioPrevTxt.text = "|<";
            if (_audioNextTxt != null) _audioNextTxt.text = ">|";
            if (_audioLrcBtnTxt != null) _audioLrcBtnTxt.text = RvL10n.L("词", "詞", "L");
            if (_audioHallTxt != null) _audioHallTxt.text = RvL10n.L("点歌台", "點歌台", "MUSIC");
        }

        // ---------------------------------------------------------------------
        // Button Actions (Zero Click-Through + Safety Guards)
        // ---------------------------------------------------------------------

        private static void OnClickIgnition()
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            var v = _currentRv?.Vehicle;
            if (v == null) return;
            try
            {
                bool engOn = v.engine != null && v.engine.engineRunningFlag;
                if (engOn) v.StopEngine();
                else v.StartEngine();
            }
            catch { }
        }

        private static void OnClickHeadlight()
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            _currentRv?.ToggleRemoteHeadlights();
        }

        private static void OnClickHazard()
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            _currentRv?.ToggleRemoteWarningLights();
        }

        private static void OnClickAutopilotToggle()
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            if (_currentRv == null || _currentRv.Vehicle == null) return;
            var ap = _currentRv.EnsureNativeAutopilotConfigured();
            if (ap == null) return;

            bool isCurrentlyOn = false;
            try
            {
                isCurrentlyOn = ap.IsEnabled;
            }
            catch { }

            if (isCurrentlyOn)
            {
                if (TryResolveAutopilotDestination(ap, _currentRv, out Vector2 curDest, out _))
                {
                    RememberAutopilotDestination(_currentRv, curDest);
                }
                try
                {
                    ap.SetEnabled(false);
                }
                catch { }
                if (_currentRv.IsRemoteAutopilotActive)
                {
                    _currentRv.IsRemoteAutopilotActive = false;
                }
                RvManager.ShowToast(RvL10n.L("已关闭车载自动驾驶", "已關閉車載自動駕駛", "Autopilot disabled"), false);
                return;
            }

            if (_currentRv.CabinCtrl != null && _currentRv.CabinCtrl.IsSlideOutExpanded)
            {
                _currentRv.CabinCtrl.AutoRetractSlideOutForDriving();
            }

            bool hasDest = TryResolveAutopilotDestination(ap, _currentRv, out Vector2 dest, out bool needsSync);
            if (hasDest)
            {
                if (_currentRv.Vehicle.engine != null && !_currentRv.Vehicle.engine.engineRunningFlag)
                {
                    try { _currentRv.Vehicle.StartEngine(); } catch { }
                }

                RememberAutopilotDestination(_currentRv, dest);

                try
                {
                    if (needsSync) ap.SetDestination(dest);
                    ap.SetEnabled(true);
                    if (ap.CurrentState == VehicleAutopilot.State.Standby || ap.CurrentState == VehicleAutopilot.State.Off)
                    {
                        ap.StartPlan();
                    }
                }
                catch { }
            }
            else
            {
                try
                {
                    ap.SetEnabled(true);
                }
                catch { }
                RvManager.ShowToast(RvL10n.L(
                    "车载智驾已开启（待命）：按 [M] 打开大地图右键点击路面即可自动启航！",
                    "車載智駕已開啟（待命）：按 [M] 打開大地圖右鍵點擊路面即可自動啟航！",
                    "Autopilot ON (Standby): press [M] and right-click a road on the map to navigate!"), false);
            }
        }

        private static void OnClickCruiseEnterCabin()
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            if (_currentRv == null || _currentRv.CabinCtrl == null || _currentPlayer == null) return;
            var ap = _currentRv.Vehicle != null ? _currentRv.Vehicle.autopilot : null;
            bool keepCruise = ap != null && ap.IsEnabled && TryResolveAutopilotDestination(ap, _currentRv, out _, out _);
            _currentRv.CabinCtrl.EnterCabinFromDriverSeat(_currentPlayer, keepAutopilotCruise: keepCruise);
        }

        private static void OnClickCabinBadge(int index)
        {
            RvHudAndUpgradeUI.ArmClickBlock(0.25f);
            if (_currentRv == null || _currentRv.Record == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(_currentRv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }
            if (index == 0)
            {
                RvSecuritySystem.SetLockState(_currentRv, !_currentRv.Record.IsSecurityLocked, out string msg);
                RvManager.ShowToast(msg, true);
            }
            else if (index == 1)
            {
                if (!_currentRv.Record.HasWindowShutters)
                {
                    RvManager.ShowToast(RvL10n.L(
                        "尚未安装【车窗装甲百叶护板】，请进车内中控终端安装！",
                        "尚未安裝【車窗裝甲百葉護板】，請進車內中控終端安裝！",
                        "Install [Armored Window Shutters] at the cabin terminal first!"), true);
                    return;
                }
                if (_currentRv.CabinCtrl != null) _currentRv.CabinCtrl.ToggleShutters();
                else
                {
                    _currentRv.Record.ShuttersClosed = !_currentRv.Record.ShuttersClosed;
                    _currentRv.SyncUpgradesAndVisuals();
                }
            }
            else if (index == 2)
            {
                if (_currentRv.Kind != RvKind.HeavyExpandable)
                {
                    RvManager.ShowToast(RvL10n.L(
                        "轻型一体车厢免展开，下车后在车侧门按 [F] 即可直接进出！",
                        "輕型一體車廂免展開，下車後在車側門按 [F] 即可直接進出！",
                        "Light RV has an integrated cabin — exit and press [F] at the side door!"), false);
                    return;
                }
                RvManager.ShowToast(RvL10n.L(
                    "驾驶行驶中请先停车下车后再按 [G] 展开重型 3D 拓展舱！",
                    "駕駛行駛中請先停車下車後再按 [G] 展開重型 3D 拓展艙！",
                    "Exit the driver seat while stopped and press [G] to extend slide-outs!"), false);
            }
        }

        // ---------------------------------------------------------------------
        // uGUI Hierarchy Construction (Zero-Stripping API)
        // ---------------------------------------------------------------------

        private static bool BuildCanvasHierarchy()
        {
            try
            {
                LoadUiSprites();

                try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
                if (_uiFont == null)
                    _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                _canvasGo = new GameObject("ZedRVDashboardCanvas");
                _canvasGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

                var canvas = _canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 2;

                var scaler = _canvasGo.AddComponent<CanvasScaler>();
                _canvasScaler = scaler;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                _canvasGo.AddComponent<GraphicRaycaster>();

                BuildFullConsole(_canvasGo.transform);
                BuildCollapsedMiniBar(_canvasGo.transform);
                ApplyStaticLanguageLabels();

                _built = true;
                return true;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("[ZedRV] 构建升级版房车驾驶仪表盘失败: " + ex);
                return false;
            }
        }

        private static void BuildFullConsole(Transform canvasTf)
        {
            _fullRoot = new GameObject("RvDashboardFullRoot");
            var fullRt = _fullRoot.AddComponent<RectTransform>();
            fullRt.SetParent(canvasTf, false);
            fullRt.anchorMin = new Vector2(0.5f, 0f);
            fullRt.anchorMax = new Vector2(0.5f, 0f);
            fullRt.pivot = new Vector2(0.5f, 0f);
            fullRt.anchoredPosition = new Vector2(0f, 12f);
            fullRt.sizeDelta = new Vector2(FULL_W, FULL_H);

            _consoleBgImg = _fullRoot.AddComponent<Image>();
            if (_spBgLight != null) _consoleBgImg.sprite = _spBgLight;
            else _consoleBgImg.color = new Color(0.11f, 0.11f, 0.12f, 0.96f);
            _consoleBgImg.type = Image.Type.Simple;
            _consoleBgImg.preserveAspect = false;
            _consoleBgImg.raycastTarget = true;

            BuildZone1Controls(fullRt);
            BuildZone2Gauges(fullRt);
            BuildZone3VitalsAutopilotTurret(fullRt);
            BuildZone4AudioScreen(fullRt);

            // Topmost Outer Bezel Frame Overlay (covers inner seam corners)
            var frameGo = new GameObject("RvConsoleFrameOverlay");
            var frameRt = frameGo.AddComponent<RectTransform>();
            frameRt.SetParent(fullRt, false);
            frameRt.anchorMin = new Vector2(0f, 1f);
            frameRt.anchorMax = new Vector2(0f, 1f);
            frameRt.pivot = new Vector2(0f, 1f);
            frameRt.anchoredPosition = Vector2.zero;
            frameRt.sizeDelta = new Vector2(FULL_W, FULL_H);

            _consoleFrameImg = frameGo.AddComponent<Image>();
            if (_spFrameLight != null) _consoleFrameImg.sprite = _spFrameLight;
            else _consoleFrameImg.color = new Color(0f, 0f, 0f, 0f);
            _consoleFrameImg.type = Image.Type.Simple;
            _consoleFrameImg.preserveAspect = false;
            _consoleFrameImg.raycastTarget = false;

            // Top-center collapse tab (above outer bezel)
            (_collapseTabImg, _collapseTabTxt) = CreateImageButton(
                fullRt, "BtnRvCollapse", _spTabLight, (FULL_W - 76f) * 0.5f, -21f, 76f, 24f,
                "▼ 折叠", 11, new Color(0.93f, 0.93f, 0.91f, 1f),
                () => { RvHudAndUpgradeUI.ArmClickBlock(0.25f); _collapsed = true; });
        }

        private static void BuildZone1Controls(RectTransform fullRt)
        {
            // Big Ignition Button (top-left of Z1)
            (_ignImg, _) = CreateImageButton(
                fullRt, "BtnIgnition", _spIgnOff, 34f, 34f, 48f, 48f,
                "", 10, Color.white, OnClickIgnition);
            _ignStateTxt = CreateLabel(fullRt, "LblIgnState", 28f, 84f, 60f, 18f, "已熄火", 11,
                new Color(0.60f, 0.63f, 0.66f, 1f), TextAnchor.MiddleCenter);

            // Headlight Toggle
            (_lampImg, _) = CreateImageButton(
                fullRt, "BtnLamp", _spLampOff, 100f, 32f, 34f, 34f,
                "", 10, Color.white, OnClickHeadlight);
            _lampLblTxt = CreateLabel(fullRt, "LblLamp", 136f, 39f, 34f, 20f, "大灯", 11,
                new Color(0.59f, 0.61f, 0.64f, 1f), TextAnchor.MiddleLeft);

            // Hazard Warning Light Toggle
            (_hazardImg, _) = CreateImageButton(
                fullRt, "BtnHazard", _spHazardOff, 100f, 70f, 34f, 34f,
                "", 10, Color.white, OnClickHazard);
            _hazardLblTxt = CreateLabel(fullRt, "LblHazard", 136f, 77f, 34f, 20f, "双闪", 11,
                new Color(0.59f, 0.61f, 0.64f, 1f), TextAnchor.MiddleLeft);

            // 5 Vanilla Warning Lamps (x=36..152, y=120)
            string[] defL = { "引", "变", "电", "油", "胎" };
            for (int i = 0; i < 5; i++)
            {
                float lx = 36f + i * 24f;
                var (_, bgImg, bdImg) = CreateFramedContainer(fullRt, $"WarnLamp{i}", lx, 120f, 19f, 19f, null);
                _warnBgs[i] = bgImg;
                _warnBorders[i] = bdImg;
                _warnTxts[i] = CreateLabel(bdImg.GetComponent<RectTransform>(), "Lbl", 0f, 0f, 19f, 19f,
                    defL[i], 11, new Color(0.38f, 0.40f, 0.43f, 1f), TextAnchor.MiddleCenter);
            }

            // Bottom: Clock + Gear + Handbrake
            _timeTxt = CreateLabel(fullRt, "LblTime", 30f, 168f, 54f, 22f, "12:00", 13,
                new Color(0.89f, 0.85f, 0.77f, 1f), TextAnchor.MiddleLeft);

            var (_, _, gBorder) = CreateFramedContainer(fullRt, "GearBox", 89f, 166f, 26f, 26f, null);
            _gearBorderImg = gBorder;
            _gearTxt = CreateLabel(gBorder.GetComponent<RectTransform>(), "LblGear", 0f, 0f, 26f, 26f,
                "P", 15, new Color(0.62f, 0.67f, 0.72f, 1f), TextAnchor.MiddleCenter);

            var (_, hbBg, hbBorder) = CreateFramedContainer(fullRt, "HandbrakeBox", 120f, 168f, 39f, 22f, null);
            _hbBgImg = hbBg;
            _hbBorderImg = hbBorder;
            _hbTxt = CreateLabel(hbBorder.GetComponent<RectTransform>(), "LblHb", 0f, 0f, 39f, 22f,
                "手刹", 10, new Color(0.75f, 0.78f, 0.80f, 1f), TextAnchor.MiddleCenter);
        }

        private static void BuildZone2Gauges(RectTransform fullRt)
        {
            // Speed Needle at (224, 88), Fuel Needle at (324, 88)
            (_spdNeedleRt, _spdNeedleImg) = CreateNeedle(fullRt, "SpdNeedle", 224f, 88f);
            (_fuelNeedleRt, _fuelNeedleImg) = CreateNeedle(fullRt, "FuelNeedle", 324f, 88f);

            _spdValTxt = CreateLabel(fullRt, "ValSpeed", 184f, 144f, 80f, 24f, "0 km/h", 13,
                new Color(0.96f, 0.89f, 0.68f, 1f), TextAnchor.MiddleCenter);
            _fuelValTxt = CreateLabel(fullRt, "ValFuel", 284f, 144f, 80f, 24f, "油 0%", 13,
                new Color(0.73f, 0.88f, 0.68f, 1f), TextAnchor.MiddleCenter);

            CreateLabel(fullRt, "LblRpm", 182f, 174f, 32f, 18f, "RPM", 10,
                new Color(0.60f, 0.61f, 0.64f, 1f), TextAnchor.MiddleLeft);
            (_, _, _rpmFillImg, _rpmFillRt) = CreateProgressBar(
                fullRt, "RpmBar", 216f, 179f, 148f, 8f,
                new Color(0.07f, 0.08f, 0.09f, 1f), new Color(0.26f, 0.27f, 0.31f, 1f),
                new Color(0.37f, 0.76f, 0.45f, 1f), 0);
        }

        private static void BuildZone3VitalsAutopilotTurret(RectTransform fullRt)
        {
            // 3a Top Vitals (Armor / Battery / Water)
            _armorLblTxt = CreateLabel(fullRt, "LblArmor", 392f, 25f, 34f, 18f, "车甲", 11, new Color(0.74f, 0.75f, 0.77f, 1f), TextAnchor.MiddleLeft);
            (_, _, _armorFillImg, _armorFillRt) = CreateProgressBar(fullRt, "ArmorBar", 426f, 29f, 92f, 10f,
                new Color(0.06f, 0.07f, 0.09f, 1f), new Color(0.25f, 0.27f, 0.29f, 1f), new Color(0.35f, 0.78f, 0.42f, 1f), 6);
            _armorValTxt = CreateLabel(fullRt, "ValArmor", 522f, 25f, 52f, 18f, "100%", 11, new Color(0.61f, 0.91f, 0.64f, 1f), TextAnchor.MiddleLeft);

            _batLblTxt = CreateLabel(fullRt, "LblBat", 392f, 44f, 34f, 18f, "蓄电", 11, new Color(0.74f, 0.75f, 0.77f, 1f), TextAnchor.MiddleLeft);
            (_, _, _batFillImg, _batFillRt) = CreateProgressBar(fullRt, "BatBar", 426f, 48f, 92f, 10f,
                new Color(0.06f, 0.07f, 0.09f, 1f), new Color(0.25f, 0.27f, 0.29f, 1f), new Color(0.89f, 0.60f, 0.18f, 1f), 0);
            _batValTxt = CreateLabel(fullRt, "ValBat", 522f, 44f, 56f, 18f, "0Wh", 11, new Color(0.96f, 0.82f, 0.49f, 1f), TextAnchor.MiddleLeft);
            _solarIconImg = CreateRawImage(fullRt, "SolarIcon", 580f, 46f, 14f, 14f);
            if (_spIconSolar != null) _solarIconImg.sprite = _spIconSolar;
            _solarIconImg.gameObject.SetActive(false);

            _waterLblTxt = CreateLabel(fullRt, "LblWater", 392f, 63f, 34f, 18f, "净水", 11, new Color(0.74f, 0.75f, 0.77f, 1f), TextAnchor.MiddleLeft);
            (_, _, _waterFillImg, _waterFillRt) = CreateProgressBar(fullRt, "WaterBar", 426f, 67f, 92f, 10f,
                new Color(0.06f, 0.07f, 0.09f, 1f), new Color(0.25f, 0.27f, 0.29f, 1f), new Color(0.25f, 0.67f, 0.88f, 1f), 0);
            _waterValTxt = CreateLabel(fullRt, "ValWater", 522f, 63f, 56f, 18f, "0L", 11, new Color(0.56f, 0.84f, 0.96f, 1f), TextAnchor.MiddleLeft);

            // 3b Mid Autopilot Module
            var (apGo, apBg, apBd) = CreateFramedContainer(fullRt, "BtnAutopilot", 392f, 98f, 64f, 40f, OnClickAutopilotToggle);
            _apBtnBg = apBg;
            _apBtnBorder = apBd;
            _apBtnTopTxt = CreateLabel(apGo.GetComponent<RectTransform>(), "Top", 2f, 3f, 60f, 18f, "智驾", 12,
                new Color(0.73f, 0.75f, 0.78f, 1f), TextAnchor.MiddleCenter);
            _apBtnSubTxt = CreateLabel(apGo.GetComponent<RectTransform>(), "Sub", 2f, 20f, 60f, 16f, "关闭", 10,
                new Color(0.51f, 0.53f, 0.56f, 1f), TextAnchor.MiddleCenter);

            _apStatusTopTxt = CreateLabel(fullRt, "ApStatusTop", 463f, 98f, 80f, 20f, "智驾待命", 11,
                new Color(0.66f, 0.68f, 0.71f, 1f), TextAnchor.MiddleLeft);
            _apStatusSubTxt = CreateLabel(fullRt, "ApStatusSub", 463f, 118f, 80f, 18f, "点左侧开智驾", 10,
                new Color(0.46f, 0.49f, 0.52f, 1f), TextAnchor.MiddleLeft);

            var (gcGo, gcBg, gcBd) = CreateFramedContainer(fullRt, "BtnGCruiseCabin", 545f, 99f, 50f, 38f, OnClickCruiseEnterCabin);
            _gCruiseGo = gcGo;
            _gCruiseBg = gcBg;
            _gCruiseBorder = gcBd;
            gcBg.color = new Color(0.16f, 0.21f, 0.24f, 1f);
            gcBd.color = new Color(0.42f, 0.56f, 0.62f, 1f);
            _gCruiseTopTxt = CreateLabel(gcGo.GetComponent<RectTransform>(), "Key", 2f, 3f, 46f, 16f, "[G]", 11,
                new Color(0.84f, 0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);
            _gCruiseSubTxt = CreateLabel(gcGo.GetComponent<RectTransform>(), "Txt", 2f, 18f, 46f, 16f, "进车舱", 11,
                new Color(0.75f, 0.86f, 0.91f, 1f), TextAnchor.MiddleCenter);
            _gCruiseGo.SetActive(false);

            // 3c Bot Dynamic Slot A: Roof Turret
            _turretGroupGo = CreateChildPanel(fullRt, "TurretGroup");
            var tRt = _turretGroupGo.GetComponent<RectTransform>();
            _turretTitleTxt = CreateLabel(tRt, "TurTitle", 392f, 154f, 134f, 20f, "车顶机枪塔", 11,
                new Color(0.75f, 0.85f, 0.78f, 1f), TextAnchor.MiddleLeft);
            _turretAmmoTxt = CreateLabel(tRt, "TurAmmo", 522f, 154f, 74f, 20f, "0/300", 11,
                new Color(0.96f, 0.82f, 0.50f, 1f), TextAnchor.MiddleRight);
            (_, _, _turretFillImg, _turretFillRt) = CreateProgressBar(tRt, "TurBar", 392f, 178f, 201f, 12f,
                new Color(0.07f, 0.08f, 0.09f, 1f), new Color(0.36f, 0.32f, 0.24f, 1f), new Color(0.88f, 0.61f, 0.19f, 1f), 0);

            // 3c Bot Dynamic Slot B: Quick Cabin Badges (Door Lock / Shutters / Slide-Out)
            _cabinBadgesGroupGo = CreateChildPanel(fullRt, "CabinBadgesGroup");
            var bRt = _cabinBadgesGroupGo.GetComponent<RectTransform>();
            _cabinBadgesHeaderTxt = CreateLabel(bRt, "BadgesHdr", 392f, 153f, 200f, 18f, "车舱安防与随车外设", 11,
                new Color(0.71f, 0.73f, 0.75f, 1f), TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float bx = 392f + i * 68f;
                (_badgeBgs[i], _badgeBorders[i], _badgeTxts[i]) = CreateFramedButton(
                    bRt, $"CabinBadge{i}", bx, 174f, 64f, 22f, "--", 11, () => OnClickCabinBadge(idx));
            }
        }

        private static void BuildZone4AudioScreen(RectTransform fullRt)
        {
            _audioMusicIconImg = CreateRawImage(fullRt, "AudioNoteIcon", 622f, 29f, 14f, 14f);
            if (_spIconMusic != null) _audioMusicIconImg.sprite = _spIconMusic;

            _audioTitleTxt = CreateLabel(fullRt, "AudioTitle", 640f, 25f, 152f, 20f, "车载音响待机", 12,
                new Color(0.68f, 0.70f, 0.72f, 1f), TextAnchor.MiddleLeft);
            _audioBadgeTxt = CreateLabel(fullRt, "AudioBadge", 792f, 26f, 48f, 18f, "", 10,
                new Color(0.93f, 0.67f, 0.29f, 1f), TextAnchor.MiddleRight);

            (_, _, _audioProgFillImg, _audioProgFillRt) = CreateProgressBar(fullRt, "AudioProgBar", 622f, 51f, 220f, 7f,
                new Color(0.07f, 0.08f, 0.09f, 1f), new Color(0.23f, 0.24f, 0.27f, 1f), new Color(0.87f, 0.58f, 0.19f, 1f), 0);

            _audioLrcMainTxt = CreateLabel(fullRt, "AudioLrcMain", 630f, 74f, 204f, 24f, "--", 13,
                new Color(1.0f, 0.89f, 0.60f, 1f), TextAnchor.MiddleLeft);
            _audioLrcSubTxt = CreateLabel(fullRt, "AudioLrcSub", 630f, 108f, 204f, 20f, "--", 11,
                new Color(0.70f, 0.73f, 0.71f, 1f), TextAnchor.MiddleLeft);

            float bx = 622f;
            float by = 158f;
            float bh = 32f;

            (_, _, _audioPrevTxt) = CreateFramedButton(fullRt, "BtnAudioPrev", bx, by, 28f, bh, "|<", 11, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv != null) RvMusicSystem.PrevTrack(_currentRv, broadcast: true);
            });
            bx += 30f;

            (_audioPlayBg, _audioPlayBorder, _audioPlayTxt) = CreateFramedButton(fullRt, "BtnAudioPlay", bx, by, 44f, bh, "播放", 11, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv != null) RvMusicSystem.TogglePlayPause(_currentRv, broadcast: true);
            });
            bx += 46f;

            (_, _, _audioNextTxt) = CreateFramedButton(fullRt, "BtnAudioNext", bx, by, 28f, bh, ">|", 11, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv != null) RvMusicSystem.NextTrack(_currentRv, broadcast: true);
            });
            bx += 30f;

            (_, _, _audioVolTxt) = CreateFramedButton(fullRt, "BtnAudioVol", bx, by, 42f, bh, "音80%", 10, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv != null) RvMusicSystem.CycleVolumePreset(_currentRv);
            });
            bx += 44f;

            (_audioLrcBg, _audioLrcBorder, _audioLrcBtnTxt) = CreateFramedButton(fullRt, "BtnAudioLrc", bx, by, 22f, bh, "词", 11, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv != null) RvMusicSystem.ToggleShowLyrics(_currentRv);
            });
            bx += 24f;

            var (_, hallBd, hallTxt) = CreateFramedButton(fullRt, "BtnAudioHall", bx, by, 46f, bh, "点歌台", 11, () =>
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (_currentRv == null) return;
                if (RvHudAndUpgradeUI.MusicPanelOpen) RvHudAndUpgradeUI.CloseAllModals();
                else RvHudAndUpgradeUI.OpenMusicPanel(_currentRv);
            });
            hallBd.color = new Color(0.87f, 0.60f, 0.22f, 1f);
            hallTxt.color = new Color(1.0f, 0.88f, 0.61f, 1f);
            _audioHallTxt = hallTxt;
        }

        private static void BuildCollapsedMiniBar(Transform canvasTf)
        {
            var (go, bgImg, bdImg) = CreateFramedContainer(
                canvasTf.GetComponent<RectTransform>() ?? EnsureRootRect(canvasTf),
                "RvDashboardMiniBar", 0f, 0f, MINI_W, MINI_H,
                () => { RvHudAndUpgradeUI.ArmClickBlock(0.25f); _collapsed = false; });

            _miniRoot = go;
            _miniBgImg = bgImg;
            _miniBorderImg = bdImg;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 10f);
            rt.sizeDelta = new Vector2(MINI_W, MINI_H);

            _miniAccentImg = CreateCell(rt, "MiniAccent", 2f, 2f, 5f, MINI_H - 4f, new Color(0.85f, 0.50f, 0.16f, 1f));
            _miniLeftTxt = CreateLabel(rt, "MiniLeft", 16f, 0f, 380f, MINI_H, "--", 12,
                new Color(0.95f, 0.92f, 0.84f, 1f), TextAnchor.MiddleLeft);

            _miniSolarIconImg = CreateRawImage(rt, "MiniSolarIcon", 402f, 10f, 14f, 14f);
            if (_spIconSolar != null) _miniSolarIconImg.sprite = _spIconSolar;
            _miniSolarTxt = CreateLabel(rt, "MiniSolarTxt", 420f, 0f, 44f, MINI_H, "日充", 12,
                new Color(0.97f, 0.83f, 0.44f, 1f), TextAnchor.MiddleLeft);

            _miniMusicIconImg = CreateRawImage(rt, "MiniMusicIcon", 470f, 10f, 14f, 14f);
            if (_spIconMusic != null) _miniMusicIconImg.sprite = _spIconMusic;
            _miniMusicTxt = CreateLabel(rt, "MiniMusicTxt", 488f, 0f, 160f, MINI_H, "--", 12,
                new Color(0.67f, 0.92f, 0.71f, 1f), TextAnchor.MiddleLeft);

            _miniExpandTxt = CreateLabel(rt, "MiniExpand", MINI_W - 110f, 0f, 98f, MINI_H, "[展开仪表盘]", 12,
                new Color(1.0f, 0.86f, 0.54f, 1f), TextAnchor.MiddleRight);

            _miniRoot.SetActive(false);
        }

        private static RectTransform EnsureRootRect(Transform tf)
        {
            var rt = tf.GetComponent<RectTransform>();
            return rt;
        }

        // ---------------------------------------------------------------------
        // uGUI Primitive Helpers (Exact Copy of Zero-Stripping Pattern)
        // ---------------------------------------------------------------------

        private static GameObject CreateChildPanel(RectTransform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(FULL_W, FULL_H);
            return go;
        }

        private static (RectTransform rt, Image img) CreateNeedle(RectTransform parent, string name, float cx, float cy)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.175f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            rt.sizeDelta = new Vector2(22f, 74f);

            var img = go.AddComponent<Image>();
            if (_spNeedleLight != null) img.sprite = _spNeedleLight;
            else img.color = new Color(0.92f, 0.38f, 0.18f, 1f);
            img.raycastTarget = false;
            return (rt, img);
        }

        private static Image CreateRawImage(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateCell(RectTransform parent, string name, float x, float y, float w, float h, Color col)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.AddComponent<Image>();
            img.sprite = _spWhite;
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        private static (GameObject, Image, Image) CreateFramedContainer(
            RectTransform parent, string name, float x, float y, float w, float h, Action onClick)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);

            var borderImg = go.AddComponent<Image>();
            borderImg.sprite = _spWhite;
            borderImg.color = new Color(0.32f, 0.34f, 0.38f, 1f);
            borderImg.raycastTarget = onClick != null;

            var innerGo = new GameObject("InnerBg");
            var innerRt = innerGo.AddComponent<RectTransform>();
            innerRt.SetParent(rt, false);
            innerRt.anchorMin = new Vector2(0f, 1f);
            innerRt.anchorMax = new Vector2(0f, 1f);
            innerRt.pivot = new Vector2(0f, 1f);
            innerRt.anchoredPosition = new Vector2(1f, -1f);
            innerRt.sizeDelta = new Vector2(w - 2f, h - 2f);
            var bgImg = innerGo.AddComponent<Image>();
            bgImg.sprite = _spWhite;
            bgImg.color = new Color(0.14f, 0.15f, 0.18f, 0.96f);
            bgImg.raycastTarget = false;

            if (onClick != null)
            {
                var btn = go.AddComponent<Button>();
                btn.targetGraphic = borderImg;
                btn.onClick.AddListener((UnityAction)onClick);
            }

            return (go, bgImg, borderImg);
        }

        private static (Image bg, Image border, Text txt) CreateFramedButton(
            RectTransform parent, string name, float x, float y, float w, float h,
            string caption, int fontSize, Action onClick)
        {
            var (go, bgImg, borderImg) = CreateFramedContainer(parent, name, x, y, w, h, onClick);
            var txt = CreateLabel(go.GetComponent<RectTransform>(), "Lbl", 2f, 0f, w - 4f, h,
                caption, fontSize, new Color(0.92f, 0.89f, 0.82f, 1f), TextAnchor.MiddleCenter);
            return (bgImg, borderImg, txt);
        }

        private static (RectTransform root, Image border, Image fill, RectTransform fillRt) CreateProgressBar(
            RectTransform parent, string name, float x, float y, float w, float h,
            Color bgCol, Color borderCol, Color fillCol, int segments)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);

            var borderImg = go.AddComponent<Image>();
            borderImg.sprite = _spWhite;
            borderImg.color = borderCol;
            borderImg.raycastTarget = false;

            var bgGo = new GameObject("Bg");
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.SetParent(rt, false);
            bgRt.anchorMin = new Vector2(0f, 1f);
            bgRt.anchorMax = new Vector2(0f, 1f);
            bgRt.pivot = new Vector2(0f, 1f);
            bgRt.anchoredPosition = new Vector2(1f, -1f);
            bgRt.sizeDelta = new Vector2(w - 2f, h - 2f);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = _spWhite;
            bgImg.color = bgCol;
            bgImg.raycastTarget = false;

            var fillGo = new GameObject("Fill");
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.SetParent(rt, false);
            fillRt.anchorMin = new Vector2(0f, 1f);
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.pivot = new Vector2(0f, 1f);
            fillRt.anchoredPosition = new Vector2(1f, -1f);
            fillRt.sizeDelta = new Vector2(w - 2f, h - 2f);
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = _spWhite;
            fillImg.color = fillCol;
            fillImg.raycastTarget = false;

            if (segments > 1)
            {
                for (int s = 1; s < segments; s++)
                {
                    float sx = Mathf.Round(w * s / segments);
                    CreateCell(rt, $"Seg{s}", sx, 1f, 1f, h - 2f, new Color(0.06f, 0.08f, 0.09f, 0.85f));
                }
            }

            return (rt, borderImg, fillImg, fillRt);
        }

        private static (Image, Text) CreateImageButton(
            RectTransform parent, string name, Sprite sprite,
            float x, float y, float w, float h,
            string caption, int fontSize, Color txtColor, Action onClick)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);

            var img = go.AddComponent<Image>();
            if (sprite != null) img.sprite = sprite;
            else
            {
                img.sprite = _spWhite;
                img.color = new Color(0.22f, 0.25f, 0.29f, 0.96f);
            }
            img.type = Image.Type.Simple;
            img.preserveAspect = false;
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            if (onClick != null)
                btn.onClick.AddListener((UnityAction)onClick);

            var txt = CreateLabel(rt, "Label", 2f, 0f, w - 4f, h, caption, fontSize, txtColor, TextAnchor.MiddleCenter);
            return (img, txt);
        }

        private static Text CreateLabel(
            RectTransform parent, string name,
            float x, float y, float w, float h,
            string content, int fontSize, Color color, TextAnchor align)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);

            var txt = go.AddComponent<Text>();
            if (_uiFont != null) txt.font = _uiFont;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.text = content;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        // ---------------------------------------------------------------------
        // Sprite Asset Loading & Text Formatting Helpers
        // ---------------------------------------------------------------------

        private static string FindUiDirectory()
        {
            string modDir = ZedRVPlugin.ModDirectory;
            if (!string.IsNullOrEmpty(modDir))
            {
                string deployed = Path.Combine(modDir, "assets", "ui");
                if (Directory.Exists(deployed)) return deployed;

                string staging = Path.Combine(modDir, "..", "..", "ZedModKit", "assets_staging", "rv_ui");
                if (Directory.Exists(staging)) return staging;
            }
            return null;
        }

        private static void LoadUiSprites()
        {
            if (_spWhite == null)
            {
                var wtex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                wtex.hideFlags = HideFlags.HideAndDontSave;
                var cols = new Color[16];
                for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
                wtex.SetPixels(cols);
                wtex.Apply();
                wtex.filterMode = FilterMode.Point;
                _spWhite = Sprite.Create(wtex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
                _spWhite.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(wtex);
                _pinnedAssets.Add(_spWhite);
            }

            string uiDir = FindUiDirectory();
            if (string.IsNullOrEmpty(uiDir)) return;

            _spBgLight = _spBgLight ?? LoadSprite(Path.Combine(uiDir, "rv_dash_bg_light.png"), new Vector2(0.5f, 0.5f));
            _spBgHeavy = _spBgHeavy ?? LoadSprite(Path.Combine(uiDir, "rv_dash_bg_heavy.png"), new Vector2(0.5f, 0.5f));
            _spFrameLight = _spFrameLight ?? LoadSprite(Path.Combine(uiDir, "rv_dash_frame_light.png"), new Vector2(0.5f, 0.5f));
            _spFrameHeavy = _spFrameHeavy ?? LoadSprite(Path.Combine(uiDir, "rv_dash_frame_heavy.png"), new Vector2(0.5f, 0.5f));
            _spTabLight = _spTabLight ?? LoadSprite(Path.Combine(uiDir, "rv_dash_tab_light.png"), new Vector2(0.5f, 0.5f));
            _spTabHeavy = _spTabHeavy ?? LoadSprite(Path.Combine(uiDir, "rv_dash_tab_heavy.png"), new Vector2(0.5f, 0.5f));
            _spNeedleLight = _spNeedleLight ?? LoadSprite(Path.Combine(uiDir, "rv_dash_needle_light.png"), new Vector2(0.5f, 0.175f));
            _spNeedleHeavy = _spNeedleHeavy ?? LoadSprite(Path.Combine(uiDir, "rv_dash_needle_heavy.png"), new Vector2(0.5f, 0.175f));
            _spIgnOff = _spIgnOff ?? LoadSprite(Path.Combine(uiDir, "rv_dash_ignition_off.png"), new Vector2(0.5f, 0.5f));
            _spIgnOn = _spIgnOn ?? LoadSprite(Path.Combine(uiDir, "rv_dash_ignition_on.png"), new Vector2(0.5f, 0.5f));
            _spLampOff = _spLampOff ?? LoadSprite(Path.Combine(uiDir, "rv_dash_lamp_off.png"), new Vector2(0.5f, 0.5f));
            _spLampOn = _spLampOn ?? LoadSprite(Path.Combine(uiDir, "rv_dash_lamp_on.png"), new Vector2(0.5f, 0.5f));
            _spHazardOff = _spHazardOff ?? LoadSprite(Path.Combine(uiDir, "rv_dash_hazard_off.png"), new Vector2(0.5f, 0.5f));
            _spHazardOn = _spHazardOn ?? LoadSprite(Path.Combine(uiDir, "rv_dash_hazard_on.png"), new Vector2(0.5f, 0.5f));
            _spIconSolar = _spIconSolar ?? LoadSprite(Path.Combine(uiDir, "rv_dash_icon_solar.png"), new Vector2(0.5f, 0.5f));
            _spIconMusic = _spIconMusic ?? LoadSprite(Path.Combine(uiDir, "rv_dash_icon_music.png"), new Vector2(0.5f, 0.5f));
        }

        private static Sprite LoadSprite(string pngPath, Vector2 pivot)
        {
            if (!File.Exists(pngPath)) return null;
            try
            {
                byte[] raw = File.ReadAllBytes(pngPath);
                var il2cppBytes = new Il2CppStructArray<byte>(raw.Length);
                for (int i = 0; i < raw.Length; i++) il2cppBytes[i] = raw[i];

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, il2cppBytes, false)) return null;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;

                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, 100f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(tex);
                _pinnedAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        private static string FormatGameClock()
        {
            try
            {
                var gd = GameController.instance?.gameData;
                if (gd != null)
                {
                    float tod = gd.inGameTime - Mathf.Floor(gd.inGameTime);
                    if (tod < 0f) tod += 1f;
                    int mins = Mathf.FloorToInt(tod * 1440f) % 1440;
                    return $"{mins / 60:D2}:{mins % 60:D2}";
                }
            }
            catch { }
            return "12:00";
        }

        private static string FormatSec(float sec)
        {
            if (sec <= 0f || float.IsNaN(sec)) return "00:00";
            int total = Mathf.FloorToInt(sec);
            return $"{total / 60:D2}:{total % 60:D2}";
        }

        private static string TruncateText(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxChars ? s : (s.Substring(0, Math.Max(1, maxChars - 1)) + "...");
        }
    }
}
