using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ZedTitanMech
{
    /// <summary>
    /// Stage 2B-16：三款座舱专属「上下排版」动态机械仪表盘。
    /// 仅保留顶边极简「折叠」耳标；左区固定胸灯＋三档步速；
    /// 中区固定血量/能量＋座舱专属活仪表＋动态核心/腿部槽；
    /// 右区上下叠放左手(上)与右手(下)专属武器可视化读数窗。
    /// 全程仅用 UnityEngine.UI 零裁剪安全接口（无 Filled/Mask/GUI.DrawTexture）。
    /// </summary>
    internal static class TitanCockpitHud
    {
        private static bool _built;
        private static bool _collapsed;
        private static TitanMechAttachment _currentMech;

        private static GameObject _canvasGo;
        private static GameObject _fullRoot;
        private static GameObject _miniRoot;

        private static Font _uiFont;
        private static Sprite _spWhite;

        // Per-cockpit sprites
        private static Sprite _spBgPanshi;
        private static Sprite _spBgFortress;
        private static Sprite _spBgRecon;
        private static Sprite _spFramePanshi;
        private static Sprite _spFrameFortress;
        private static Sprite _spFrameRecon;
        private static Sprite _spTabPanshi;
        private static Sprite _spTabFortress;
        private static Sprite _spTabRecon;
        private static Sprite _spNeedle;
        private static Sprite _spRadarSweep;
        private static Sprite _spShieldHexOn;
        private static Sprite _spKnobOff;
        private static Sprite _spKnobOn;
        private static readonly List<UnityEngine.Object> _pinnedUiAssets = new List<UnityEngine.Object>(32);

        // Main console + topmost armor frame overlay + collapse tab + engine toggle tabs
        private static Image _consoleBgImg;
        private static Image _consoleFrameImg;
        private static Image _collapseTabImg;
        private static Image _engineTabImg;
        private static Text _engineTabTxt;
        private static Image _audioTabImg;
        private static Text _audioTabTxt;
        private static Image _miniEngineBtnImg;
        private static Text _miniEngineBtnTxt;
        private static Image _miniAudioBtnImg;
        private static Text _miniAudioBtnTxt;
        private static Image _miniAccentImg;
        private static Text _miniTxt;

        // Left fixed zone: Lamp + 3-Gear Speed
        private static Image _knobImg;
        private static Text _lampStateTxt;
        private static readonly Image[] _gearBtnBgs = new Image[3];
        private static readonly Image[] _gearBtnBorders = new Image[3];
        private static readonly Text[] _gearBtnTxts = new Text[3];
        private static Text _speedReadoutTxt;

        // Center top: Armor HP + Core Energy + Reactor Fuel bars
        private const float VitalBarMaxW = 178f;
        private static RectTransform _hpFillRt;
        private static Image _hpFillImg;
        private static Text _hpValTxt;
        private static RectTransform _enFillRt;
        private static Image _enFillImg;
        private static Text _enValTxt;
        private static Text _fuelLblTxt;
        private static RectTransform _fuelFillRt;
        private static Image _fuelFillImg;
        private static Text _fuelValTxt;

        // Center bottom-left: Cockpit exclusive live gauges
        private static GameObject _cxPanshiGo;
        private static RectTransform _panshiPwrNeedleRt;
        private static RectTransform _panshiSpdNeedleRt;

        private static GameObject _cxFortressGo;
        private static Image _fortressShieldImg;
        private static RectTransform _fortressSpdNeedleRt;

        private static GameObject _cxReconGo;
        private static RectTransform _reconSweepRt;
        private static float _radarAngleDeg;

        // Center bottom-right: Dynamic modular leg & core bays
        private const float LegBarMaxW = 128f;
        private static GameObject _legModuleGo;
        private static Image _legBgImg;
        private static Image _legBorderImg;
        private static Text _legTitleTxt;
        private static Text _legSubTxt;
        private static RectTransform _legBarFillRt;
        private static Image _legBarFillImg;

        private static GameObject _coreModuleGo;
        private static Image _coreBgImg;
        private static Image _coreBorderImg;
        private static Text _coreTitleTxt;
        private static Text _coreSubTxt;

        // Right stacked weapon bays (Top = Left Shoulder, Bottom = Right Arm)
        private const float WeaponBarMaxW = 190f;
        private static Image _leftIconImg;
        private static Text _leftNameTxt;
        private static Text _leftStatTxt;
        private static GameObject _leftGrenadeGroup;
        private static readonly Image[] _leftGrenadeCells = new Image[6];
        private static GameObject _leftAcidGroup;
        private static readonly Image[] _leftAcidCells = new Image[4];
        private static GameObject _leftSwarmGroup;
        private static readonly Image[] _leftSwarmCells = new Image[12];
        private static GameObject _leftShieldGroup;
        private static RectTransform _leftShieldFillRt;
        private static Image _leftShieldFillImg;
        private static Text _leftShieldBarTxt;
        private static Text _leftEmptyTxt;

        private static Image _rightIconImg;
        private static Text _rightNameTxt;
        private static Text _rightStatTxt;
        private static GameObject _rightVulcanGroup;
        private static readonly Image[] _rightVulcanCells = new Image[16];
        private static GameObject _rightBarGroup;
        private static RectTransform _rightL1FillRt;
        private static Image _rightL1FillImg;
        private static GameObject _rightL2Go;
        private static RectTransform _rightL2FillRt;
        private static Image _rightL2FillImg;
        private static Image _rightL2SepImg;
        private static Image _rightBarBorderImg;
        private static Text _rightSubTxt;
        private static Text _rightEmptyTxt;

        // Static text references for live language switching
        private static TitanLang _lastHudLang = (TitanLang)(-1);
        private static Text _lampTitleTxt;
        private static Text _hpLblTxt;
        private static Text _enLblTxt;
        private static Text _collapseTabTxt;
        private static Text _panshiPwrLblTxt;
        private static Text _panshiSpdLblTxt;
        private static Text _fortressShieldLblTxt;
        private static Text _fortressSpdLblTxt;
        private static Text _reconRadarLblTxt;
        private static Text _reconCritLblTxt;
        private static Text _miniExpandBtnTxt;

        private static float _smoothedPwrRatio = 0.25f;
        private static float _smoothedSpdRatio;

        internal static void SyncHud(bool visible, TitanMechAttachment mech)
        {
            _currentMech = visible ? mech : null;
            if (!visible || mech == null)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                return;
            }

            if (!_built)
            {
                if (!BuildCanvasHierarchy()) return;
            }

            if (_canvasGo != null && !_canvasGo.activeSelf)
                _canvasGo.SetActive(true);

            RefreshDynamicState(mech);
        }

        internal static void Dispose()
        {
            if (_canvasGo != null)
            {
                try { UnityEngine.Object.Destroy(_canvasGo); } catch { }
                _canvasGo = null;
            }
            _built = false;
            _currentMech = null;
            _audioTabImg = null;
            _audioTabTxt = null;
            _miniAudioBtnImg = null;
            _miniAudioBtnTxt = null;
            _lastHudLang = (TitanLang)(-1);
        }

        private static void RefreshStaticHudTextsIfNeeded()
        {
            if (_lastHudLang == TitanL10n.EffectiveLang) return;
            _lastHudLang = TitanL10n.EffectiveLang;

            if (_lampTitleTxt != null) _lampTitleTxt.text = TitanL10n.L("胸灯 [L]", "胸燈 [L]", "Light [L]");
            string[] gearTitles =
            {
                TitanL10n.L("I · 慢速", "I · 慢速", "I · Slow"),
                TitanL10n.L("II · 标准", "II · 標準", "II · Std"),
                TitanL10n.L("III · 疾走", "III · 疾走", "III · Fast"),
            };
            for (int i = 0; i < 3; i++)
            {
                if (_gearBtnTxts[i] != null) _gearBtnTxts[i].text = gearTitles[i];
            }
            if (_hpLblTxt != null) _hpLblTxt.text = TitanL10n.L("装甲", "裝甲", "ARM");
            if (_enLblTxt != null) _enLblTxt.text = TitanL10n.L("电容", "電容", "CAP");
            if (_collapseTabTxt != null) _collapseTabTxt.text = TitanL10n.L("▼ 折叠", "▼ 折疊", "▼ Hide");
            if (_panshiPwrLblTxt != null) _panshiPwrLblTxt.text = TitanL10n.L("炉心功率", "爐心功率", "CORE PWR");
            if (_panshiSpdLblTxt != null) _panshiSpdLblTxt.text = TitanL10n.L("实测步速", "實測步速", "SPEED");
            if (_fortressShieldLblTxt != null) _fortressShieldLblTxt.text = TitanL10n.L("正面减伤35%", "正面減傷35%", "-35% DMG");
            if (_fortressSpdLblTxt != null) _fortressSpdLblTxt.text = TitanL10n.L("重压步速", "重壓步速", "SPEED");
            if (_reconRadarLblTxt != null) _reconRadarLblTxt.text = TitanL10n.L("相控扫敌", "相控掃敵", "RADAR");
            if (_reconCritLblTxt != null) _reconCritLblTxt.text = TitanL10n.L("暴击+20%", "暴擊+20%", "+20% CRIT");
            if (_leftEmptyTxt != null) _leftEmptyTxt.text = TitanL10n.L("未装配左肩装备", "未裝配左肩裝備", "No Left Shoulder Pod");
            if (_rightEmptyTxt != null) _rightEmptyTxt.text = TitanL10n.L("未装配右臂武器", "未裝配右臂武器", "No Right Arm Weapon");
            if (_miniExpandBtnTxt != null) _miniExpandBtnTxt.text = TitanL10n.L("▲ 展开面板", "▲ 展開面板", "▲ Expand");
        }

        private static void RefreshDynamicState(TitanMechAttachment mech)
        {
            RefreshStaticHudTextsIfNeeded();
            if (_fullRoot != null && _fullRoot.activeSelf != !_collapsed)
                _fullRoot.SetActive(!_collapsed);
            if (_miniRoot != null && _miniRoot.activeSelf != _collapsed)
                _miniRoot.SetActive(_collapsed);

            var veh = mech.GetVehicle();
            var lo = mech.Loadout;
            string torsoId = lo?.TorsoId ?? "torso_standard";
            string rightId = lo?.RightArmId ?? "";
            string leftId = lo?.LeftShoulderId ?? "";
            string legsId = lo?.LegsId ?? "";
            string coreId = lo?.CoreId ?? "core_diesel";

            float hp = Mathf.Max(0f, mech.CurrentHullHp);
            float maxHp = Mathf.Max(1f, mech.MaxHullHp);
            bool armorDisabled = mech.IsArmorDisabled;
            bool fuelDepleted = mech.IsFuelDepleted;
            float fuelRatio = mech.ReactorFuelRatio;
            float curFuel = mech.ReactorFuel;
            float maxFuel = Mathf.Max(1f, mech.MaxReactorFuel);
            bool indFuelMode = TitanPowerFuelSystem.IsIndustryModActive();
            int gear = mech.SpeedGear;
            float actSpd = mech.GetCurrentActualSpeed();
            bool lampOn = mech.IsHeadlightsOn();
            float maxE = Mathf.Max(1f, mech.MaxCoreEnergy);
            float curE = Mathf.Clamp(mech.CoreEnergy, 0f, maxE);

            if (_collapsed)
            {
                if (_miniAccentImg != null)
                {
                    _miniAccentImg.color = torsoId == "torso_recon"
                        ? new Color(0.30f, 0.72f, 0.62f, 1f)
                        : new Color(0.82f, 0.54f, 0.16f, 1f);
                }
                if (_miniEngineBtnImg != null)
                {
                    _miniEngineBtnImg.color = (armorDisabled || fuelDepleted)
                        ? new Color(0.95f, 0.32f, 0.28f, 1f)
                        : (mech.IsEngineRunning
                            ? new Color(0.76f, 0.98f, 0.82f, 1f)
                            : new Color(0.95f, 0.62f, 0.56f, 1f));
                }
                if (_miniEngineBtnTxt != null)
                {
                    _miniEngineBtnTxt.text = armorDisabled
                        ? TitanL10n.L("✖ 装甲瘫痪", "✖ 裝甲癱瘓", "✖ CRIPPLED")
                        : (fuelDepleted
                            ? TitanL10n.L("✖ 能源耗尽", "✖ 能源耗盡", "✖ NO FUEL")
                            : (mech.IsEngineRunning ? TitanL10n.L("● 熄火 [K]", "● 熄火 [K]", "● OFF [K]") : TitanL10n.L("○ 启动 [K]", "○ 啟動 [K]", "○ ON [K]")));
                    _miniEngineBtnTxt.color = (armorDisabled || fuelDepleted)
                        ? new Color(1.0f, 0.42f, 0.36f, 1f)
                        : (mech.IsEngineRunning
                            ? new Color(0.62f, 0.98f, 0.72f, 1f)
                            : new Color(1.0f, 0.68f, 0.58f, 1f));
                }
                if (_miniAudioBtnImg != null)
                {
                    bool audioOpen = TitanAudioSettingsUI.IsOpen;
                    bool mutedAll = TitanAudioSettingsUI.AreAllChannelsMuted();
                    _miniAudioBtnImg.color = audioOpen
                        ? new Color(0.98f, 0.80f, 0.42f, 1f)
                        : (mutedAll ? new Color(0.95f, 0.56f, 0.50f, 1f) : new Color(0.84f, 0.90f, 0.96f, 1f));
                }
                if (_miniAudioBtnTxt != null)
                {
                    bool audioOpen = TitanAudioSettingsUI.IsOpen;
                    bool mutedAll = TitanAudioSettingsUI.AreAllChannelsMuted();
                    _miniAudioBtnTxt.text = mutedAll
                        ? TitanL10n.L("♪ 静音", "♪ 靜音", "♪ MUTE")
                        : TitanL10n.L("♪ 音效", "♪ 音效", "♪ SFX");
                    _miniAudioBtnTxt.color = audioOpen
                        ? new Color(1.0f, 0.88f, 0.46f, 1f)
                        : (mutedAll ? new Color(1.0f, 0.58f, 0.50f, 1f) : new Color(0.86f, 0.93f, 0.98f, 1f));
                }
                if (_miniTxt != null)
                {
                    string secLbl = mech.GetSecondaryButtonLabel();
                    string gStr = mech.GrenadeCooldown > 0.05f ? $"{secLbl}:{mech.GrenadeCooldown:F1}s" : TitanL10n.L($"{secLbl}:就绪", $"{secLbl}:就緒", $"{secLbl}:RDY");
                    string primStr = mech.GetPrimaryAmmoReadout();
                    string fuelStr = fuelDepleted ? TitanL10n.L("燃:空!", "燃:空!", "F:0!") : TitanL10n.L($"燃:{fuelRatio * 100f:F0}%", $"燃:{fuelRatio * 100f:F0}%", $"F:{fuelRatio * 100f:F0}%");
                    string engStr = armorDisabled
                        ? TitanL10n.L("装甲瘫痪", "裝甲癱瘓", "CRIPPLED")
                        : (fuelDepleted ? TitanL10n.L("无燃料", "無燃料", "EMPTY") : (mech.IsEngineRunning ? TitanL10n.L($"{gear}档", $"{gear}檔", $"G{gear}") : TitanL10n.L("熄火", "熄火", "OFF")));
                    _miniTxt.text = TitanL10n.L($"泰坦 | 甲 {hp:F0} | {fuelStr} | {engStr} | {gStr} | {primStr}", $"泰坦 | 甲 {hp:F0} | {fuelStr} | {engStr} | {gStr} | {primStr}", $"TITAN | HP {hp:F0} | {fuelStr} | {engStr} | {gStr} | {primStr}");
                }
                return;
            }

            // 1. Switch cockpit visual skin + exclusive live gauge group
            bool isFortress = string.Equals(torsoId, "torso_fortress", StringComparison.Ordinal);
            bool isRecon = string.Equals(torsoId, "torso_recon", StringComparison.Ordinal);

            if (_consoleBgImg != null)
            {
                Sprite targetBg = isFortress ? _spBgFortress : (isRecon ? _spBgRecon : _spBgPanshi);
                if (targetBg != null && _consoleBgImg.sprite != targetBg)
                    _consoleBgImg.sprite = targetBg;
            }
            if (_consoleFrameImg != null)
            {
                Sprite targetFrame = isFortress ? _spFrameFortress : (isRecon ? _spFrameRecon : _spFramePanshi);
                if (targetFrame != null && _consoleFrameImg.sprite != targetFrame)
                    _consoleFrameImg.sprite = targetFrame;
            }
            if (_collapseTabImg != null || _engineTabImg != null || _audioTabImg != null)
            {
                Sprite targetTab = isFortress ? _spTabFortress : (isRecon ? _spTabRecon : _spTabPanshi);
                if (targetTab != null)
                {
                    if (_collapseTabImg != null && _collapseTabImg.sprite != targetTab)
                        _collapseTabImg.sprite = targetTab;
                    if (_engineTabImg != null && _engineTabImg.sprite != targetTab)
                        _engineTabImg.sprite = targetTab;
                    if (_audioTabImg != null && _audioTabImg.sprite != targetTab)
                        _audioTabImg.sprite = targetTab;
                }
            }

            bool engineOn = mech.IsEngineRunning && !armorDisabled && !fuelDepleted;
            if (_engineTabImg != null)
            {
                _engineTabImg.color = (armorDisabled || fuelDepleted)
                    ? new Color(0.86f, 0.28f, 0.28f, 1f)
                    : (engineOn
                        ? new Color(0.86f, 1.0f, 0.90f, 1f)
                        : new Color(0.68f, 0.45f, 0.45f, 1f));
            }
            if (_engineTabTxt != null)
            {
                _engineTabTxt.text = armorDisabled
                    ? TitanL10n.L("✖ 装甲瘫痪 [需焊补]", "✖ 裝甲癱瘓 [需焊補]", "✖ CRIPPLED [Weld]")
                    : (fuelDepleted
                        ? TitanL10n.L("✖ 能源耗尽 [需补能]", "✖ 能源耗盡 [需補能]", "✖ NO FUEL [Refuel]")
                        : (engineOn ? TitanL10n.L("● 引擎运行 [K]", "● 引擎運行 [K]", "● ENGINE ON [K]") : TitanL10n.L("○ 引擎熄火 [K]", "○ 引擎熄火 [K]", "○ ENGINE OFF [K]")));
                _engineTabTxt.color = (armorDisabled || fuelDepleted)
                    ? new Color(1.0f, 0.40f, 0.36f, 1f)
                    : (engineOn
                        ? new Color(0.55f, 0.98f, 0.68f, 1f)
                        : new Color(1.0f, 0.56f, 0.48f, 1f));
            }
            if (_audioTabImg != null)
            {
                bool audioOpen = TitanAudioSettingsUI.IsOpen;
                bool mutedAll = TitanAudioSettingsUI.AreAllChannelsMuted();
                _audioTabImg.color = audioOpen
                    ? new Color(0.98f, 0.80f, 0.42f, 1f)
                    : (mutedAll ? new Color(0.92f, 0.56f, 0.50f, 1f) : new Color(0.86f, 0.92f, 0.98f, 1f));
            }
            if (_audioTabTxt != null)
            {
                bool audioOpen = TitanAudioSettingsUI.IsOpen;
                bool mutedAll = TitanAudioSettingsUI.AreAllChannelsMuted();
                _audioTabTxt.text = mutedAll
                    ? TitanL10n.L("♪ 静音", "♪ 靜音", "♪ MUTE")
                    : TitanL10n.L("♪ 音效", "♪ 音效", "♪ SFX");
                _audioTabTxt.color = audioOpen
                    ? new Color(1.0f, 0.88f, 0.46f, 1f)
                    : (mutedAll ? new Color(1.0f, 0.56f, 0.48f, 1f) : new Color(0.86f, 0.93f, 0.98f, 1f));
            }

            // 2. Left fixed zone: Lamp + 3-Gear Speed
            if (_knobImg != null)
            {
                Sprite kSp = lampOn ? _spKnobOn : _spKnobOff;
                if (kSp != null) _knobImg.sprite = kSp;
            }
            if (_lampStateTxt != null)
            {
                _lampStateTxt.text = lampOn ? TitanL10n.L("已开启", "已開啟", "ON") : TitanL10n.L("已关闭", "已關閉", "OFF");
                _lampStateTxt.color = lampOn ? new Color(1.0f, 0.88f, 0.50f, 1f) : new Color(0.60f, 0.64f, 0.70f, 1f);
            }

            for (int i = 0; i < 3; i++)
            {
                bool activeGear = gear == (i + 1);
                if (_gearBtnBgs[i] != null)
                {
                    _gearBtnBgs[i].color = activeGear
                        ? (isRecon ? new Color(0.14f, 0.34f, 0.31f, 0.96f) : new Color(0.36f, 0.25f, 0.10f, 0.96f))
                        : new Color(0.13f, 0.15f, 0.17f, 0.94f);
                }
                if (_gearBtnBorders[i] != null)
                {
                    _gearBtnBorders[i].color = activeGear
                        ? (isRecon ? new Color(0.42f, 0.86f, 0.76f, 1f) : new Color(0.90f, 0.66f, 0.24f, 1f))
                        : new Color(0.28f, 0.31f, 0.35f, 1f);
                }
                if (_gearBtnTxts[i] != null)
                {
                    _gearBtnTxts[i].color = activeGear
                        ? new Color(0.99f, 0.93f, 0.76f, 1f)
                        : new Color(0.62f, 0.66f, 0.70f, 1f);
                }
            }
            if (_speedReadoutTxt != null)
                _speedReadoutTxt.text = armorDisabled
                    ? TitanL10n.L("结构瘫痪 · 需焊补", "結構癱瘓 · 需焊補", "CRIPPLED · WELD")
                    : (fuelDepleted
                        ? TitanL10n.L("能源耗尽 · 需加注", "能源耗盡 · 需加註", "NO FUEL · REFUEL")
                        : (engineOn ? TitanL10n.L($"实时 {actSpd:F1}m/s", $"實時 {actSpd:F1}m/s", $"SPD {actSpd:F1}m/s") : TitanL10n.L("已熄火 · 静音", "已熄火 · 靜音", "ENGINE OFF")));

            // 3. Center top: Fixed Armor HP, Core Capacitor & Reactor Fuel
            float hpRatio = Mathf.Clamp01(hp / maxHp);
            if (_hpFillRt != null) _hpFillRt.sizeDelta = new Vector2((VitalBarMaxW - 2f) * hpRatio, 10f);
            if (_hpFillImg != null)
            {
                _hpFillImg.color = hpRatio > 0.50f
                    ? new Color(0.35f, 0.78f, 0.42f, 1f)
                    : (hpRatio > 0.25f ? new Color(0.88f, 0.56f, 0.18f, 1f) : new Color(0.88f, 0.26f, 0.22f, 1f));
            }
            if (_hpValTxt != null)
            {
                _hpValTxt.text = armorDisabled ? TitanL10n.L($"{hp:F0}/{maxHp:F0} [瘫痪]", $"{hp:F0}/{maxHp:F0} [癱瘓]", $"{hp:F0}/{maxHp:F0} [FAIL]") : $"{hp:F0}/{maxHp:F0}";
                _hpValTxt.color = hpRatio > 0.30f ? new Color(0.58f, 0.91f, 0.58f, 1f) : new Color(0.96f, 0.44f, 0.38f, 1f);
            }

            float enRatio = Mathf.Clamp01(curE / maxE);
            bool isFusion = string.Equals(coreId, "core_fusion", StringComparison.Ordinal);
            if (_enFillRt != null) _enFillRt.sizeDelta = new Vector2((VitalBarMaxW - 2f) * enRatio, 7f);
            if (_enFillImg != null)
            {
                _enFillImg.color = isFusion
                    ? new Color(0.28f, 0.80f, 0.74f, 1f)
                    : new Color(0.86f, 0.60f, 0.19f, 1f);
            }
            if (_enValTxt != null)
                _enValTxt.text = $"{curE:F0}/{maxE:F0}";

            if (_fuelLblTxt != null)
                _fuelLblTxt.text = indFuelMode ? TitanL10n.L("油核", "油核", "NUC") : TitanL10n.L("能源", "能源", "FUEL");
            if (_fuelFillRt != null)
                _fuelFillRt.sizeDelta = new Vector2((VitalBarMaxW - 2f) * fuelRatio, 7f);
            if (_fuelFillImg != null)
            {
                _fuelFillImg.color = fuelRatio > 0.30f
                    ? (indFuelMode ? new Color(0.36f, 0.92f, 0.64f, 1f) : new Color(0.95f, 0.68f, 0.24f, 1f))
                    : (fuelRatio > 0.15f ? new Color(0.94f, 0.54f, 0.18f, 1f) : new Color(0.92f, 0.28f, 0.24f, 1f));
            }
            if (_fuelValTxt != null)
            {
                _fuelValTxt.text = fuelDepleted ? TitanL10n.L("耗尽!", "耗盡!", "EMPTY!") : $"{curFuel:F0}/{maxFuel:F0} ({fuelRatio * 100f:F0}%)";
                _fuelValTxt.color = fuelRatio > 0.20f
                    ? (indFuelMode ? new Color(0.52f, 0.94f, 0.72f, 1f) : new Color(0.96f, 0.80f, 0.44f, 1f))
                    : new Color(0.98f, 0.42f, 0.36f, 1f);
            }

            // 4. Center bottom-left: Cockpit exclusive gauges
            float dt = Time.deltaTime;
            float targetSpd = Mathf.Clamp01(actSpd / 7.5f);
            _smoothedPwrRatio = Mathf.MoveTowards(_smoothedPwrRatio, enRatio, dt * 3.2f);
            _smoothedSpdRatio = Mathf.MoveTowards(_smoothedSpdRatio, targetSpd, dt * 3.6f);

            if (_cxPanshiGo != null) _cxPanshiGo.SetActive(!isFortress && !isRecon);
            if (_cxFortressGo != null) _cxFortressGo.SetActive(isFortress);
            if (_cxReconGo != null) _cxReconGo.SetActive(isRecon);

            if (!isFortress && !isRecon)
            {
                if (_panshiPwrNeedleRt != null)
                    _panshiPwrNeedleRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(135f, -135f, _smoothedPwrRatio));
                if (_panshiSpdNeedleRt != null)
                    _panshiSpdNeedleRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(135f, -135f, _smoothedSpdRatio));
            }
            else if (isFortress)
            {
                if (_fortressSpdNeedleRt != null)
                    _fortressSpdNeedleRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Lerp(135f, -135f, _smoothedSpdRatio));
                if (_fortressShieldImg != null)
                {
                    bool empOn = mech.EmpShieldRemaining > 0.05f;
                    float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 5.0f);
                    _fortressShieldImg.color = empOn
                        ? new Color(0.68f, 0.94f, 1.0f, 1f)
                        : new Color(pulse, pulse * 0.95f, 0.85f, 1f);
                }
            }
            else
            {
                _radarAngleDeg = (_radarAngleDeg - 95f * dt) % 360f;
                if (_reconSweepRt != null)
                    _reconSweepRt.localEulerAngles = new Vector3(0f, 0f, _radarAngleDeg);
            }

            // 5. Center bottom-right: Dynamic Leg & Core slots
            RefreshDynamicAccessoryModules(mech, legsId, coreId);

            // 6. Right stacked weapon bays (Top = Left Hand, Bottom = Right Hand)
            RefreshLeftWeaponBay(mech, leftId, dt);
            RefreshRightWeaponBay(mech, rightId, dt);
        }

        private static void RefreshDynamicAccessoryModules(TitanMechAttachment mech, string legsId, string coreId)
        {
            // Leg skill block (hidden only if legs somehow missing)
            bool hasLegs = !string.IsNullOrEmpty(legsId);
            if (_legModuleGo != null && _legModuleGo.activeSelf != hasLegs)
                _legModuleGo.SetActive(hasLegs);

            if (hasLegs)
            {
                float sCd = mech.StompCooldown;
                bool activeNow = mech.RamChargeRemaining > 0.05f || mech.JetLeapRemaining > 0.05f;
                bool ready = sCd <= 0.05f;
                string legName = mech.GetLegButtonLabel();
                if (_legTitleTxt != null) _legTitleTxt.text = $"{legName} [Space]";

                float maxCd = legsId == "legs_tracked" ? 9.0f : (legsId == "legs_thruster" ? 6.5f : 7.0f);
                float cost = legsId == "legs_tracked" ? 25f : (legsId == "legs_thruster" ? 18f : 20f);
                if (string.Equals(coreId, "core_fusion", StringComparison.Ordinal)) cost *= 0.5f;

                if (_legSubTxt != null)
                {
                    if (activeNow)
                        _legSubTxt.text = legsId == "legs_tracked"
                            ? TitanL10n.L($"冲锋中 {mech.RamChargeRemaining:F1}s", $"衝鋒中 {mech.RamChargeRemaining:F1}s", $"Charge {mech.RamChargeRemaining:F1}s")
                            : TitanL10n.L($"喷跃中 {mech.JetLeapRemaining:F1}s", $"噴躍中 {mech.JetLeapRemaining:F1}s", $"Leap {mech.JetLeapRemaining:F1}s");
                    else if (!ready)
                        _legSubTxt.text = TitanL10n.L($"冷却中 {sCd:F1}s", $"冷卻中 {sCd:F1}s", $"CD {sCd:F1}s");
                    else if (mech.CoreEnergy < cost)
                        _legSubTxt.text = TitanL10n.L($"能量不足 (需{cost:F0})", $"能量不足 (需{cost:F0})", $"Low EN ({cost:F0})");
                    else
                        _legSubTxt.text = TitanL10n.L($"已就绪 · 耗{cost:F0}能", $"已就緒 · 耗{cost:F0}能", $"Ready · {cost:F0} EN");

                    _legSubTxt.color = activeNow
                        ? new Color(1.0f, 0.86f, 0.42f, 1f)
                        : (ready && mech.CoreEnergy >= cost ? new Color(0.65f, 0.86f, 0.68f, 1f) : new Color(0.62f, 0.66f, 0.72f, 1f));
                }

                float ratio = activeNow ? 1f : (ready ? 1f : Mathf.Clamp01(1f - sCd / maxCd));
                if (_legBarFillRt != null) _legBarFillRt.sizeDelta = new Vector2(LegBarMaxW * ratio, 4f);
                if (_legBarFillImg != null)
                {
                    _legBarFillImg.color = activeNow
                        ? new Color(0.98f, 0.72f, 0.24f, 1f)
                        : (ready ? new Color(0.86f, 0.60f, 0.19f, 1f) : new Color(0.40f, 0.48f, 0.54f, 1f));
                }
                if (_legBgImg != null)
                    _legBgImg.color = ready ? new Color(0.14f, 0.16f, 0.18f, 0.96f) : new Color(0.10f, 0.12f, 0.14f, 0.96f);
                if (_legBorderImg != null)
                    _legBorderImg.color = activeNow ? new Color(0.96f, 0.72f, 0.24f, 1f) : (ready ? new Color(0.56f, 0.58f, 0.62f, 1f) : new Color(0.30f, 0.34f, 0.38f, 1f));
            }

            // Core passive block (dynamically appears ONLY for high-tier cores; core_diesel stays cleanly hidden)
            bool showCoreCard = string.Equals(coreId, "core_fusion", StringComparison.Ordinal) ||
                                string.Equals(coreId, "core_autoloader", StringComparison.Ordinal);
            if (_coreModuleGo != null && _coreModuleGo.activeSelf != showCoreCard)
                _coreModuleGo.SetActive(showCoreCard);

            if (showCoreCard)
            {
                if (string.Equals(coreId, "core_fusion", StringComparison.Ordinal))
                {
                    if (_coreBgImg != null) _coreBgImg.color = new Color(0.10f, 0.16f, 0.19f, 0.96f);
                    if (_coreBorderImg != null) _coreBorderImg.color = new Color(0.32f, 0.68f, 0.78f, 1f);
                    if (_coreTitleTxt != null)
                    {
                        _coreTitleTxt.text = TitanL10n.L("冷核聚变增幅", "冷核聚變增幅", "Cold Fusion Boost");
                        _coreTitleTxt.color = new Color(0.56f, 0.89f, 0.97f, 1f);
                    }
                    if (_coreSubTxt != null)
                    {
                        _coreSubTxt.text = TitanL10n.L("射速+20% · 免EMP", "射速+20% · 免EMP", "+20% ROF · EMP Shield");
                        _coreSubTxt.color = new Color(0.76f, 0.86f, 0.86f, 1f);
                    }
                }
                else
                {
                    bool repairing = mech.IsNanoRepairingNow;
                    float pulse = repairing ? (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f)) : 1f;
                    if (_coreBgImg != null)
                        _coreBgImg.color = repairing ? new Color(0.10f, 0.20f, 0.15f, 0.96f) : new Color(0.12f, 0.16f, 0.15f, 0.96f);
                    if (_coreBorderImg != null)
                        _coreBorderImg.color = repairing ? new Color(0.35f * pulse, 0.82f * pulse, 0.54f * pulse, 1f) : new Color(0.36f, 0.62f, 0.50f, 1f);
                    if (_coreTitleTxt != null)
                    {
                        _coreTitleTxt.text = TitanL10n.L("纳米自修供弹囊", "奈米自修供彈囊", "Nanite Autoloader");
                        _coreTitleTxt.color = repairing ? new Color(0.60f, 0.95f, 0.72f, 1f) : new Color(0.66f, 0.86f, 0.74f, 1f);
                    }
                    if (_coreSubTxt != null)
                    {
                        if (repairing)
                        {
                            float rate = mech.MaxHullHp * 0.008f;
                            _coreSubTxt.text = TitanL10n.L($"纳米自修中 +{rate:F0}/s", $"奈米自修中 +{rate:F0}/s", $"Nanite +{rate:F0}/s");
                            _coreSubTxt.color = new Color(0.54f, 0.96f, 0.66f, 1f);
                        }
                        else
                        {
                            _coreSubTxt.text = TitanL10n.L("25%省弹 · 脱战自修", "25%省彈 · 脫戰自修", "25% Save · OOC Heal");
                            _coreSubTxt.color = new Color(0.76f, 0.84f, 0.80f, 1f);
                        }
                    }
                }
            }
        }

        private static void RefreshLeftWeaponBay(TitanMechAttachment mech, string leftId, float dt)
        {
            bool empty = string.IsNullOrEmpty(leftId);
            TitanModularCatalog.PartsById.TryGetValue(leftId ?? "", out var partDef);

            if (_leftIconImg != null)
            {
                bool hasIcon = !empty && partDef?.IconSprite != null;
                _leftIconImg.enabled = hasIcon;
                if (hasIcon && _leftIconImg.sprite != partDef.IconSprite)
                    _leftIconImg.sprite = partDef.IconSprite;
            }

            if (_leftEmptyTxt != null) _leftEmptyTxt.gameObject.SetActive(empty);
            if (_leftGrenadeGroup != null) _leftGrenadeGroup.SetActive(leftId == "left_grenade");
            if (_leftAcidGroup != null) _leftAcidGroup.SetActive(leftId == "left_acid_mortar");
            if (_leftSwarmGroup != null) _leftSwarmGroup.SetActive(leftId == "left_swarm");
            if (_leftShieldGroup != null) _leftShieldGroup.SetActive(leftId == "left_emp_shield");

            if (empty)
            {
                if (_leftNameTxt != null) _leftNameTxt.text = TitanL10n.L("左肩武器", "左肩武器", "Left Mount");
                if (_leftStatTxt != null) _leftStatTxt.text = TitanL10n.L("未装配", "未裝配", "Empty");
                return;
            }

            float cd = mech.GrenadeCooldown;
            int pending = mech.PendingSalvoShots;
            int ammo60 = mech.Loadout != null ? mech.Loadout.GetTotalAmmo("ammo_60mm_ordnance") : 0;

            if (leftId == "left_grenade")
            {
                if (_leftNameTxt != null) _leftNameTxt.text = TitanL10n.L("6联高爆榴弹", "6聯高爆榴彈", "6x HE Grenade");
                if (_leftStatTxt != null)
                {
                    _leftStatTxt.text = cd > 0.05f ? TitanL10n.L($"装填 {cd:F1}s · 弹{ammo60}", $"裝填 {cd:F1}s · 彈{ammo60}", $"Reload {cd:F1}s · {ammo60}") : TitanL10n.L($"备弹 {ammo60}", $"備彈 {ammo60}", $"Ammo {ammo60}");
                    _leftStatTxt.color = ammo60 > 0 ? new Color(0.94f, 0.84f, 0.56f, 1f) : new Color(0.94f, 0.42f, 0.36f, 1f);
                }
                int litCount = pending > 0 ? Mathf.Clamp(pending, 0, 6) : (cd > 0.05f ? 0 : Mathf.Min(6, ammo60));
                for (int i = 0; i < 6; i++)
                {
                    if (_leftGrenadeCells[i] != null)
                        _leftGrenadeCells[i].color = i < litCount
                            ? new Color(0.84f, 0.62f, 0.24f, 1f)
                            : new Color(0.16f, 0.18f, 0.21f, 1f);
                }
            }
            else if (leftId == "left_acid_mortar")
            {
                if (_leftNameTxt != null) _leftNameTxt.text = TitanL10n.L("4联强酸迫击", "4聯強酸迫擊", "4x Acid Mortar");
                if (_leftStatTxt != null)
                {
                    _leftStatTxt.text = cd > 0.05f ? TitanL10n.L($"装填 {cd:F1}s · 弹{ammo60}", $"裝填 {cd:F1}s · 彈{ammo60}", $"Reload {cd:F1}s · {ammo60}") : TitanL10n.L($"备弹 {ammo60}", $"備彈 {ammo60}", $"Ammo {ammo60}");
                    _leftStatTxt.color = ammo60 > 0 ? new Color(0.62f, 0.92f, 0.48f, 1f) : new Color(0.94f, 0.42f, 0.36f, 1f);
                }
                int litCount = pending > 0 ? Mathf.Clamp(pending, 0, 4) : (cd > 0.05f ? 0 : Mathf.Min(4, ammo60));
                for (int i = 0; i < 4; i++)
                {
                    if (_leftAcidCells[i] != null)
                        _leftAcidCells[i].color = i < litCount
                            ? new Color(0.45f, 0.82f, 0.30f, 1f)
                            : new Color(0.16f, 0.19f, 0.16f, 1f);
                }
            }
            else if (leftId == "left_swarm")
            {
                if (_leftNameTxt != null) _leftNameTxt.text = TitanL10n.L("12联蜂群飞弹", "12聯蜂群飛彈", "12x Swarm Pod");
                if (_leftStatTxt != null)
                {
                    _leftStatTxt.text = cd > 0.05f ? TitanL10n.L($"装填 {cd:F1}s · 弹{ammo60}", $"裝填 {cd:F1}s · 彈{ammo60}", $"Reload {cd:F1}s · {ammo60}") : TitanL10n.L($"备弹 {ammo60}", $"備彈 {ammo60}", $"Ammo {ammo60}");
                    _leftStatTxt.color = ammo60 > 0 ? new Color(0.96f, 0.78f, 0.44f, 1f) : new Color(0.94f, 0.42f, 0.36f, 1f);
                }
                int litCount = pending > 0 ? Mathf.Clamp(pending, 0, 12) : (cd > 0.05f ? 0 : Mathf.Min(12, ammo60 * 2));
                for (int i = 0; i < 12; i++)
                {
                    if (_leftSwarmCells[i] != null)
                        _leftSwarmCells[i].color = i < litCount
                            ? new Color(0.92f, 0.62f, 0.22f, 1f)
                            : new Color(0.16f, 0.18f, 0.21f, 1f);
                }
            }
            else if (leftId == "left_emp_shield")
            {
                float shieldRem = mech.EmpShieldRemaining;
                bool active = shieldRem > 0.05f;
                bool ready = cd <= 0.05f;
                if (_leftNameTxt != null) _leftNameTxt.text = TitanL10n.L("伏特能量盾", "伏特能量盾", "Volt Aegis");
                if (_leftStatTxt != null)
                {
                    _leftStatTxt.text = active
                        ? TitanL10n.L($"开启 {shieldRem:F1}s", $"開啟 {shieldRem:F1}s", $"ON {shieldRem:F1}s")
                        : (ready ? TitanL10n.L("就绪 · 耗32能", "就緒 · 耗32能", "RDY · 32 EN") : TitanL10n.L($"冷却 {cd:F1}s", $"冷卻 {cd:F1}s", $"CD {cd:F1}s"));
                    _leftStatTxt.color = active
                        ? new Color(0.44f, 0.88f, 1.0f, 1f)
                        : (ready ? new Color(0.66f, 0.88f, 0.96f, 1f) : new Color(0.62f, 0.66f, 0.72f, 1f));
                }

                float ratio = active ? Mathf.Clamp01(shieldRem / 5.0f) : (ready ? 1f : Mathf.Clamp01(1f - cd / 12.0f));
                if (_leftShieldFillRt != null) _leftShieldFillRt.sizeDelta = new Vector2((WeaponBarMaxW - 2f) * ratio, 20f);
                if (_leftShieldFillImg != null)
                {
                    _leftShieldFillImg.color = active
                        ? new Color(0.24f, 0.80f, 0.98f, 1f)
                        : (ready ? new Color(0.18f, 0.46f, 0.62f, 1f) : new Color(0.24f, 0.30f, 0.36f, 1f));
                }
                if (_leftShieldBarTxt != null)
                {
                    _leftShieldBarTxt.text = active
                        ? TitanL10n.L($"偏转力场 80%减伤 ({shieldRem:F1}s)", $"偏轉力場 80%減傷 ({shieldRem:F1}s)", $"Deflector Shield 80% ({shieldRem:F1}s)")
                        : (ready ? TitanL10n.L("右键开启 5秒80%力场盾+EMP", "右鍵開啟 5秒80%力場盾+EMP", "RMB: 5s 80% Shield + EMP") : TitanL10n.L($"充能恢复中 ({cd:F1}s)", $"充能恢復中 ({cd:F1}s)", $"Recharging ({cd:F1}s)"));
                    _leftShieldBarTxt.color = active ? new Color(0.06f, 0.10f, 0.14f, 1f) : new Color(0.84f, 0.90f, 0.96f, 1f);
                }
            }
        }

        private static void RefreshRightWeaponBay(TitanMechAttachment mech, string rightId, float dt)
        {
            bool empty = string.IsNullOrEmpty(rightId);
            TitanModularCatalog.PartsById.TryGetValue(rightId ?? "", out var partDef);

            if (_rightIconImg != null)
            {
                bool hasIcon = !empty && partDef?.IconSprite != null;
                _rightIconImg.enabled = hasIcon;
                if (hasIcon && _rightIconImg.sprite != partDef.IconSprite)
                    _rightIconImg.sprite = partDef.IconSprite;
            }

            if (_rightEmptyTxt != null) _rightEmptyTxt.gameObject.SetActive(empty);
            if (_rightVulcanGroup != null) _rightVulcanGroup.SetActive(rightId == "arm_vulcan");
            bool usesBar = rightId == "arm_railgun" || rightId == "arm_flamer" || rightId == "arm_blade";
            if (_rightBarGroup != null) _rightBarGroup.SetActive(usesBar);
            if (_rightSubTxt != null) _rightSubTxt.gameObject.SetActive(!empty);

            if (empty)
            {
                if (_rightNameTxt != null) _rightNameTxt.text = TitanL10n.L("右臂武器", "右臂武器", "Right Weapon");
                if (_rightStatTxt != null) _rightStatTxt.text = TitanL10n.L("未装配", "未裝配", "Empty");
                return;
            }

            var lo = mech.Loadout;
            if (rightId == "arm_vulcan")
            {
                int ammo = lo != null ? lo.GetTotalAmmo("ammo_30mm_box") : 0;
                if (_rightNameTxt != null) _rightNameTxt.text = TitanL10n.L("30mm火神机炮", "30mm火神機砲", "30mm Vulcan");
                if (_rightStatTxt != null)
                {
                    _rightStatTxt.text = TitanL10n.L($"备弹 {ammo}", $"備彈 {ammo}", $"Ammo {ammo}");
                    _rightStatTxt.color = ammo > 40 ? new Color(0.94f, 0.80f, 0.44f, 1f) : new Color(0.95f, 0.42f, 0.36f, 1f);
                }
                // 16 bullet belt cells represent rounds up to 240 (1 full box) or multi-box fill
                int litCells = ammo <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt((ammo % 240 == 0 && ammo > 0 ? 240 : (ammo % 240)) / 15f), 1, 16);
                bool firing = mech.IsFiringOrBusy() && mech.FireCooldownRemaining > 0f;
                for (int i = 0; i < 16; i++)
                {
                    if (_rightVulcanCells[i] != null)
                    {
                        bool isTailFlash = firing && (i == litCells - 1);
                        _rightVulcanCells[i].color = i < litCells
                            ? (isTailFlash ? new Color(1.0f, 0.88f, 0.48f, 1f) : new Color(0.84f, 0.65f, 0.25f, 1f))
                            : new Color(0.15f, 0.17f, 0.20f, 1f);
                    }
                }
                if (_rightSubTxt != null)
                {
                    _rightSubTxt.text = ammo > 0
                        ? TitanL10n.L("30mm 穿甲弹链供弹中", "30mm 穿甲彈鏈供彈中", "30mm AP Belt Feeding")
                        : TitanL10n.L("弹链耗尽 · 请于货舱补弹", "彈鏈耗盡 · 請於貨艙補彈", "Out of Ammo · Reload Bay");
                    _rightSubTxt.color = ammo > 0 ? new Color(0.82f, 0.74f, 0.54f, 1f) : new Color(0.94f, 0.44f, 0.38f, 1f);
                }
            }
            else if (rightId == "arm_railgun")
            {
                int ammo = lo != null ? lo.GetTotalAmmo("ammo_105mm_apfsds") : 0;
                bool overheated = mech.RailgunOverheated;
                bool charging = mech.RailgunCharging;
                float l1 = mech.RailgunChargeRatio;
                float l2 = mech.RailgunOverloadRatio;

                if (_rightNameTxt != null) _rightNameTxt.text = TitanL10n.L("105mm电磁重炮", "105mm電磁重砲", "105mm Railgun");
                if (_rightStatTxt != null)
                {
                    if (overheated)
                    {
                        _rightStatTxt.text = TitanL10n.L($"过热 {mech.RailgunOverheatRemaining:F1}s", $"過熱 {mech.RailgunOverheatRemaining:F1}s", $"HOT {mech.RailgunOverheatRemaining:F1}s");
                        _rightStatTxt.color = new Color(0.98f, 0.36f, 0.32f, 1f);
                    }
                    else if (charging)
                    {
                        _rightStatTxt.text = l2 > 0.001f ? TitanL10n.L("满蓄!过载警", "滿蓄!過載警", "MAX! OVERLOAD") : TitanL10n.L($"蓄力 {l1 * 100f:F0}%", $"蓄力 {l1 * 100f:F0}%", $"Charge {l1 * 100f:F0}%");
                        _rightStatTxt.color = l2 > 0.001f ? new Color(0.98f, 0.56f, 0.30f, 1f) : new Color(0.38f, 0.88f, 0.96f, 1f);
                    }
                    else
                    {
                        _rightStatTxt.text = TitanL10n.L($"弹束 {ammo}", $"彈束 {ammo}", $"Rods {ammo}");
                        _rightStatTxt.color = ammo > 0 ? new Color(0.48f, 0.86f, 0.94f, 1f) : new Color(0.94f, 0.42f, 0.36f, 1f);
                    }
                }

                // Layer 1 (0~2s charge bar)
                float showL1 = overheated ? 1.0f : (charging ? l1 : 0f);
                if (_rightL1FillRt != null) _rightL1FillRt.sizeDelta = new Vector2((WeaponBarMaxW - 2f) * showL1, 18f);
                if (_rightL1FillImg != null)
                {
                    _rightL1FillImg.color = overheated
                        ? new Color(0.32f, 0.16f, 0.17f, 1f)
                        : (l1 >= 0.99f ? new Color(0.28f, 0.88f, 0.98f, 1f) : new Color(0.20f, 0.72f, 0.86f, 1f));
                }

                // Layer 2 (2~4s overload warning OR 10s overheat cooldown decay)
                bool showL2 = overheated || l2 > 0.001f;
                if (_rightL2Go != null && _rightL2Go.activeSelf != showL2)
                    _rightL2Go.SetActive(showL2);
                if (showL2)
                {
                    float w2 = (WeaponBarMaxW - 2f) * Mathf.Clamp01(l2);
                    if (_rightL2FillRt != null)
                        _rightL2FillRt.sizeDelta = new Vector2(w2, overheated ? 18f : 10f);
                    if (_rightL2FillImg != null)
                    {
                        _rightL2FillImg.color = overheated
                            ? new Color(0.86f, 0.20f, 0.18f, 0.95f)
                            : new Color(0.96f, 0.40f, 0.16f, 0.95f);
                    }
                    if (_rightL2SepImg != null)
                    {
                        _rightL2SepImg.enabled = !overheated;
                        _rightL2SepImg.rectTransform.sizeDelta = new Vector2(w2, 1f);
                    }
                }

                if (_rightBarBorderImg != null)
                {
                    _rightBarBorderImg.color = overheated
                        ? new Color(0.92f, 0.28f, 0.26f, 1f)
                        : (l2 > 0.001f ? new Color(0.96f, 0.56f, 0.24f, 1f) : new Color(0.34f, 0.42f, 0.48f, 1f));
                }

                if (_rightSubTxt != null)
                {
                    if (overheated)
                    {
                        _rightSubTxt.text = TitanL10n.L($"过热瘫痪退热中 ({mech.RailgunOverheatRemaining:F1}s)", $"過熱癱瘓退熱中 ({mech.RailgunOverheatRemaining:F1}s)", $"Cooling Down ({mech.RailgunOverheatRemaining:F1}s)");
                        _rightSubTxt.color = new Color(0.98f, 0.42f, 0.36f, 1f);
                    }
                    else if (l2 > 0.001f)
                    {
                        float leftSec = Mathf.Max(0f, (1f - l2) * 2.0f);
                        _rightSubTxt.text = TitanL10n.L($"第2层过载警! {leftSec:F1}s后炸膛", $"第2層過載警! {leftSec:F1}s後炸膛", $"OVERLOAD! {leftSec:F1}s to Trip");
                        _rightSubTxt.color = new Color(0.98f, 0.58f, 0.34f, 1f);
                    }
                    else if (charging)
                    {
                        float estDmg = Mathf.Lerp(1440f, 4800f, l1);
                        int estPierce = Mathf.Max(2, Mathf.RoundToInt(Mathf.Lerp(2f, 10f, l1)));
                        _rightSubTxt.text = TitanL10n.L($"蓄力中: 约{estDmg:F0}伤 · 穿{estPierce}体", $"蓄力中: 約{estDmg:F0}傷 · 穿{estPierce}體", $"Charging: ~{estDmg:F0} DMG · {estPierce}x");
                        _rightSubTxt.color = new Color(0.56f, 0.90f, 0.98f, 1f);
                    }
                    else
                    {
                        _rightSubTxt.text = ammo > 0
                            ? TitanL10n.L("长按左键蓄力(2s满威 · 超4s过热)", "長按左鍵蓄力(2s滿威 · 超4s過熱)", "Hold LMB Charge (2s Max · >4s Hot)")
                            : TitanL10n.L("穿甲弹束耗尽 · 请于货舱补弹", "穿甲彈束耗盡 · 請於貨艙補彈", "No 105mm Rods · Reload Bay");
                        _rightSubTxt.color = ammo > 0 ? new Color(0.68f, 0.80f, 0.86f, 1f) : new Color(0.94f, 0.44f, 0.38f, 1f);
                    }
                }
            }
            else if (rightId == "arm_flamer")
            {
                int fuel = lo != null ? lo.GetTotalAmmo("ammo_thermite_tank") : 0;
                float tankFrac = fuel <= 0 ? 0f : Mathf.Clamp01(((fuel % 250 == 0 ? 250 : fuel % 250)) / 250f);
                if (_rightNameTxt != null) _rightNameTxt.text = TitanL10n.L("双联铝热喷火", "雙聯鋁熱噴火", "Twin Flamer");
                if (_rightStatTxt != null)
                {
                    _rightStatTxt.text = TitanL10n.L($"燃油 {fuel}", $"燃油 {fuel}", $"Fuel {fuel}");
                    _rightStatTxt.color = fuel > 0 ? new Color(0.98f, 0.72f, 0.28f, 1f) : new Color(0.94f, 0.42f, 0.36f, 1f);
                }
                if (_rightL2Go != null && _rightL2Go.activeSelf) _rightL2Go.SetActive(false);
                if (_rightL1FillRt != null) _rightL1FillRt.sizeDelta = new Vector2((WeaponBarMaxW - 2f) * tankFrac, 18f);
                if (_rightL1FillImg != null) _rightL1FillImg.color = new Color(0.96f, 0.56f, 0.16f, 1f);
                if (_rightBarBorderImg != null) _rightBarBorderImg.color = new Color(0.64f, 0.44f, 0.24f, 1f);
                if (_rightSubTxt != null)
                {
                    _rightSubTxt.text = fuel > 0
                        ? TitanL10n.L($"当前油罐液位 {tankFrac * 100f:F0}% (无视盾牌)", $"當前油罐液位 {tankFrac * 100f:F0}% (無視盾牌)", $"Tank {tankFrac * 100f:F0}% (Ignores Armor)")
                        : TitanL10n.L("铝热燃油耗尽 · 请装罐", "鋁熱燃油耗盡 · 請裝罐", "Thermite Empty · Reload Tank");
                    _rightSubTxt.color = fuel > 0 ? new Color(0.94f, 0.76f, 0.48f, 1f) : new Color(0.94f, 0.44f, 0.38f, 1f);
                }
            }
            else if (rightId == "arm_blade")
            {
                float temp = Mathf.Clamp(mech.ChainsawTemp, 0f, 100f);
                bool hot = mech.ChainsawOverheated;
                if (_rightNameTxt != null) _rightNameTxt.text = TitanL10n.L("高频热能链锯", "高頻熱能鏈鋸", "Thermite Chainsaw");
                if (_rightStatTxt != null)
                {
                    _rightStatTxt.text = hot ? TitanL10n.L($"过热 {temp:F0}%", $"過熱 {temp:F0}%", $"HOT {temp:F0}%") : TitanL10n.L($"温度 {temp:F0}%", $"溫度 {temp:F0}%", $"Temp {temp:F0}%");
                    _rightStatTxt.color = hot
                        ? new Color(0.98f, 0.34f, 0.30f, 1f)
                        : (temp >= 40f ? new Color(0.98f, 0.60f, 0.24f, 1f) : new Color(0.94f, 0.80f, 0.48f, 1f));
                }
                if (_rightL2Go != null && _rightL2Go.activeSelf) _rightL2Go.SetActive(false);
                if (_rightL1FillRt != null) _rightL1FillRt.sizeDelta = new Vector2((WeaponBarMaxW - 2f) * (temp / 100f), 18f);
                if (_rightL1FillImg != null)
                {
                    _rightL1FillImg.color = hot
                        ? new Color(0.88f, 0.20f, 0.18f, 1f)
                        : (temp >= 40f ? new Color(0.94f, 0.46f, 0.18f, 1f) : new Color(0.86f, 0.64f, 0.24f, 1f));
                }
                if (_rightBarBorderImg != null)
                {
                    _rightBarBorderImg.color = hot ? new Color(0.92f, 0.28f, 0.26f, 1f) : new Color(0.58f, 0.38f, 0.26f, 1f);
                }
                if (_rightSubTxt != null)
                {
                    _rightSubTxt.text = hot
                        ? TitanL10n.L("链锯过热锁死！冷却至35%解锁", "鏈鋸過熱鎖死！冷卻至35%解鎖", "Overheated! Cool down <35%")
                        : (temp >= 40f
                            ? TitanL10n.L("高温增伤激活 (小心过热)", "高溫增傷激活 (小心過熱)", "Thermal Boost (+DMG)")
                            : TitanL10n.L("0弹药近战锯齿 · 高效伐木", "0彈藥近戰鋸齒 · 高效伐木", "0-Ammo Melee Saw · Logging"));
                    _rightSubTxt.color = hot
                        ? new Color(0.98f, 0.42f, 0.36f, 1f)
                        : (temp >= 40f ? new Color(0.96f, 0.70f, 0.40f, 1f) : new Color(0.84f, 0.78f, 0.64f, 1f));
                }
            }
        }

        private static bool BuildCanvasHierarchy()
        {
            try
            {
                LoadUiSprites();

                try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
                if (_uiFont == null)
                    _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                _canvasGo = new GameObject("ZedTitanCockpitCanvas");
                _canvasGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

                var canvas = _canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 90;

                var scaler = _canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                _canvasGo.AddComponent<GraphicRaycaster>();

                BuildFullConsole(_canvasGo.transform);
                BuildCollapsedMiniBar(_canvasGo.transform);

                _built = true;
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogError("[ZedTitanMech] 构建可交互座舱 uGUI v2 失败: " + ex);
                return false;
            }
        }

        private static void BuildFullConsole(Transform canvasTf)
        {
            _fullRoot = new GameObject("FullConsoleRoot");
            var fullRt = _fullRoot.AddComponent<RectTransform>();
            fullRt.SetParent(canvasTf, false);
            fullRt.anchorMin = new Vector2(0.5f, 0f);
            fullRt.anchorMax = new Vector2(0.5f, 0f);
            fullRt.pivot = new Vector2(0.5f, 0f);
            fullRt.anchoredPosition = new Vector2(0f, 12f);
            fullRt.sizeDelta = new Vector2(768f, 208f);

            _consoleBgImg = _fullRoot.AddComponent<Image>();
            if (_spBgPanshi != null) _consoleBgImg.sprite = _spBgPanshi;
            else _consoleBgImg.color = new Color(0.11f, 0.12f, 0.14f, 0.96f);
            _consoleBgImg.type = Image.Type.Simple;
            _consoleBgImg.preserveAspect = false;
            _consoleBgImg.raycastTarget = true;

            // Left Fixed Zone: Lamp rotary knob + 3-Gear Speed
            var knobGo = new GameObject("BtnKnobLamp");
            var knobRt = knobGo.AddComponent<RectTransform>();
            knobRt.SetParent(fullRt, false);
            knobRt.anchorMin = new Vector2(0f, 1f);
            knobRt.anchorMax = new Vector2(0f, 1f);
            knobRt.pivot = new Vector2(0.5f, 0.5f);
            knobRt.anchoredPosition = new Vector2(48f, -57f);
            knobRt.sizeDelta = new Vector2(46f, 46f);
            _knobImg = knobGo.AddComponent<Image>();
            if (_spKnobOff != null) _knobImg.sprite = _spKnobOff;
            else _knobImg.color = new Color(0.3f, 0.34f, 0.38f, 1f);
            _knobImg.raycastTarget = true;
            var knobBtn = knobGo.AddComponent<Button>();
            knobBtn.targetGraphic = _knobImg;
            knobBtn.onClick.AddListener((UnityAction)new Action(() => _currentMech?.ToggleHeadlights()));

            _lampTitleTxt = CreateLabel(fullRt, "LblLampTitle", 75f, 36f, 56f, 18f, "胸灯 [L]", 11,
                new Color(0.92f, 0.68f, 0.28f, 1f), TextAnchor.MiddleLeft);
            _lampStateTxt = CreateLabel(fullRt, "LblLampState", 75f, 56f, 56f, 22f, "已关闭", 13,
                new Color(0.62f, 0.66f, 0.72f, 1f), TextAnchor.MiddleLeft);

            string[] gearTitles = { "I · 慢速", "II · 标准", "III · 疾走" };
            for (int i = 0; i < 3; i++)
            {
                int gearNum = i + 1;
                float gy = 98f + i * 20f;
                (_gearBtnBgs[i], _gearBtnBorders[i], _gearBtnTxts[i]) = CreateFramedButton(
                    fullRt, $"BtnGear{gearNum}", 26f, gy, 102f, 17f, gearTitles[i], 11,
                    () => _currentMech?.SetSpeedGear(gearNum));
            }
            _speedReadoutTxt = CreateLabel(fullRt, "LblSpeed", 34f, 160f, 94f, 18f, "实时 0.0m/s", 11,
                new Color(0.72f, 0.84f, 0.78f, 1f), TextAnchor.MiddleCenter);

            // Center Top: Armor HP + Core Capacitor + Reactor Fuel triple stack (Y=16..70)
            _hpLblTxt = CreateLabel(fullRt, "LblHp", 150f, 16f, 32f, 17f, "装甲", 11, new Color(0.78f, 0.85f, 0.76f, 1f), TextAnchor.MiddleLeft);
            (_, _, _hpFillImg, _hpFillRt) = CreateProgressBar(fullRt, "HpBar", 184f, 18f, VitalBarMaxW, 12f,
                new Color(0.08f, 0.10f, 0.11f, 1f), new Color(0.28f, 0.31f, 0.33f, 1f), new Color(0.35f, 0.78f, 0.42f, 1f), 8);
            _hpValTxt = CreateLabel(fullRt, "ValHp", 364f, 16f, 84f, 17f, "25000/25000", 10,
                new Color(0.58f, 0.91f, 0.58f, 1f), TextAnchor.MiddleRight);

            _enLblTxt = CreateLabel(fullRt, "LblEn", 150f, 35f, 32f, 16f, "电容", 11, new Color(0.84f, 0.76f, 0.58f, 1f), TextAnchor.MiddleLeft);
            (_, _, _enFillImg, _enFillRt) = CreateProgressBar(fullRt, "EnBar", 184f, 38f, VitalBarMaxW, 9f,
                new Color(0.08f, 0.10f, 0.11f, 1f), new Color(0.28f, 0.31f, 0.33f, 1f), new Color(0.86f, 0.60f, 0.19f, 1f), 0);
            _enValTxt = CreateLabel(fullRt, "ValEn", 364f, 35f, 84f, 16f, "100/100", 10,
                new Color(0.94f, 0.80f, 0.52f, 1f), TextAnchor.MiddleRight);

            _fuelLblTxt = CreateLabel(fullRt, "LblFuel", 150f, 52f, 32f, 16f, "能源", 11, new Color(0.95f, 0.72f, 0.34f, 1f), TextAnchor.MiddleLeft);
            (_, _, _fuelFillImg, _fuelFillRt) = CreateProgressBar(fullRt, "FuelBar", 184f, 55f, VitalBarMaxW, 9f,
                new Color(0.08f, 0.10f, 0.11f, 1f), new Color(0.28f, 0.31f, 0.33f, 1f), new Color(0.95f, 0.68f, 0.24f, 1f), 5);
            _fuelValTxt = CreateLabel(fullRt, "ValFuel", 364f, 52f, 84f, 16f, "1000/1000 (100%)", 10,
                new Color(0.96f, 0.80f, 0.44f, 1f), TextAnchor.MiddleRight);

            // Center Bottom-Left: Cockpit Exclusive Groups (Panshi / Fortress / Recon)
            BuildExclusiveGauges(fullRt);

            // Center Bottom-Right: Dynamic Accessory Modules (Legs + High-Tier Core)
            (_legModuleGo, _legBgImg, _legBorderImg) = CreateFramedContainer(fullRt, "LegModule", 308f, 82f, 140f, 46f,
                () => _currentMech?.TriggerCockpitStomp());
            _legTitleTxt = CreateLabel(_legModuleGo.GetComponent<RectTransform>(), "LegTitle", 6f, 3f, 128f, 18f,
                "震地重踏 [Space]", 11, new Color(0.95f, 0.84f, 0.58f, 1f), TextAnchor.MiddleLeft);
            _legSubTxt = CreateLabel(_legModuleGo.GetComponent<RectTransform>(), "LegSub", 6f, 20f, 128f, 16f,
                "已就绪", 10, new Color(0.65f, 0.86f, 0.68f, 1f), TextAnchor.MiddleLeft);
            (_, _, _legBarFillImg, _legBarFillRt) = CreateProgressBar(_legModuleGo.GetComponent<RectTransform>(), "LegBar",
                6f, 38f, LegBarMaxW, 4f, new Color(0.08f, 0.10f, 0.12f, 1f), new Color(0.20f, 0.24f, 0.28f, 1f), new Color(0.86f, 0.60f, 0.19f, 1f), 0);

            (_coreModuleGo, _coreBgImg, _coreBorderImg) = CreateFramedContainer(fullRt, "CoreModule", 308f, 134f, 140f, 46f, null);
            _coreTitleTxt = CreateLabel(_coreModuleGo.GetComponent<RectTransform>(), "CoreTitle", 6f, 5f, 128f, 18f,
                "冷核聚变", 11, new Color(0.56f, 0.89f, 0.97f, 1f), TextAnchor.MiddleLeft);
            _coreSubTxt = CreateLabel(_coreModuleGo.GetComponent<RectTransform>(), "CoreSub", 6f, 24f, 128f, 18f,
                "射速+20% · 免EMP", 10, new Color(0.76f, 0.86f, 0.86f, 1f), TextAnchor.MiddleLeft);
            _coreModuleGo.SetActive(false);

            // Right Stacked Weapon Bays (Top = Left Hand, Bottom = Right Hand)
            BuildRightWeaponBays(fullRt);

            // Topmost Independent Outer Armor Frame Overlay (chamfered corners cleanly cover inner rectangular wells!)
            var frameGo = new GameObject("ConsoleFrameOverlay");
            var frameRt = frameGo.AddComponent<RectTransform>();
            frameRt.SetParent(fullRt, false);
            frameRt.anchorMin = new Vector2(0f, 1f);
            frameRt.anchorMax = new Vector2(0f, 1f);
            frameRt.pivot = new Vector2(0f, 1f);
            frameRt.anchoredPosition = Vector2.zero;
            frameRt.sizeDelta = new Vector2(768f, 208f);
            _consoleFrameImg = frameGo.AddComponent<Image>();
            if (_spFramePanshi != null) _consoleFrameImg.sprite = _spFramePanshi;
            else _consoleFrameImg.color = new Color(0f, 0f, 0f, 0f);
            _consoleFrameImg.type = Image.Type.Simple;
            _consoleFrameImg.preserveAspect = false;
            _consoleFrameImg.raycastTarget = false;

            // Top-center symmetric ear tabs above outer frame: Engine Toggle [K] + Audio Settings + Collapse
            (_engineTabImg, _engineTabTxt) = CreateImageButton(fullRt, "BtnEngineToggle", _spTabPanshi, 243f, -21f, 122f, 24f,
                "● 引擎运行 [K]", 11, new Color(0.55f, 0.98f, 0.68f, 1f),
                () => { _currentMech?.ToggleEngine(); });

            (_audioTabImg, _audioTabTxt) = CreateImageButton(fullRt, "BtnAudio", _spTabPanshi, 371f, -21f, 74f, 24f,
                "♪ 音效", 11, new Color(0.86f, 0.93f, 0.98f, 1f),
                () => { TitanAudioSettingsUI.Toggle(); _currentMech?.PlayUiClick(); });

            (_collapseTabImg, _collapseTabTxt) = CreateImageButton(fullRt, "BtnCollapse", _spTabPanshi, 451f, -21f, 74f, 24f,
                "▼ 折叠", 11, new Color(0.88f, 0.91f, 0.94f, 1f),
                () => { _collapsed = true; _currentMech?.PlayUiClick(); });
        }

        private static void BuildExclusiveGauges(RectTransform fullRt)
        {
            // 1. Panshi: Dual Analog Dials
            _cxPanshiGo = CreateChildPanel(fullRt, "ExclusivePanshi");
            var pRt = _cxPanshiGo.GetComponent<RectTransform>();
            _panshiPwrNeedleRt = CreateNeedle(pRt, "PanshiPwrNeedle", 186f, 126f);
            _panshiSpdNeedleRt = CreateNeedle(pRt, "PanshiSpdNeedle", 258f, 126f);
            _panshiPwrLblTxt = CreateLabel(pRt, "LblPwr", 156f, 162f, 60f, 18f, "炉心功率", 10, new Color(0.72f, 0.76f, 0.80f, 1f), TextAnchor.MiddleCenter);
            _panshiSpdLblTxt = CreateLabel(pRt, "LblSpd", 228f, 162f, 60f, 18f, "实测步速", 10, new Color(0.72f, 0.76f, 0.80f, 1f), TextAnchor.MiddleCenter);

            // 2. Fortress: Hex Frontal Shield + Speed Dial
            _cxFortressGo = CreateChildPanel(fullRt, "ExclusiveFortress");
            var fRt = _cxFortressGo.GetComponent<RectTransform>();
            var shGo = new GameObject("ShieldHex");
            var shRt = shGo.AddComponent<RectTransform>();
            shRt.SetParent(fRt, false);
            shRt.anchorMin = new Vector2(0f, 1f);
            shRt.anchorMax = new Vector2(0f, 1f);
            shRt.pivot = new Vector2(0.5f, 0.5f);
            shRt.anchoredPosition = new Vector2(186f, -120f);
            shRt.sizeDelta = new Vector2(52f, 52f);
            _fortressShieldImg = shGo.AddComponent<Image>();
            if (_spShieldHexOn != null) _fortressShieldImg.sprite = _spShieldHexOn;
            else _fortressShieldImg.color = new Color(0.92f, 0.65f, 0.22f, 1f);
            _fortressShieldImg.raycastTarget = false;
            _fortressShieldLblTxt = CreateLabel(fRt, "LblShield", 148f, 158f, 76f, 20f, "正面减伤35%", 10, new Color(0.96f, 0.80f, 0.45f, 1f), TextAnchor.MiddleCenter);

            _fortressSpdNeedleRt = CreateNeedle(fRt, "FortressSpdNeedle", 258f, 126f);
            _fortressSpdLblTxt = CreateLabel(fRt, "LblSpdF", 228f, 162f, 60f, 18f, "重压步速", 10, new Color(0.74f, 0.72f, 0.66f, 1f), TextAnchor.MiddleCenter);
            _cxFortressGo.SetActive(false);

            // 3. Recon: Phased-Array Radar Sweep + Crit Lock Emblem
            _cxReconGo = CreateChildPanel(fullRt, "ExclusiveRecon");
            var rRt = _cxReconGo.GetComponent<RectTransform>();
            var swGo = new GameObject("RadarSweep");
            _reconSweepRt = swGo.AddComponent<RectTransform>();
            _reconSweepRt.SetParent(rRt, false);
            _reconSweepRt.anchorMin = new Vector2(0f, 1f);
            _reconSweepRt.anchorMax = new Vector2(0f, 1f);
            _reconSweepRt.pivot = new Vector2(0.5f, 0.5f);
            _reconSweepRt.anchoredPosition = new Vector2(192f, -130f);
            _reconSweepRt.sizeDelta = new Vector2(64f, 64f);
            var swImg = swGo.AddComponent<Image>();
            if (_spRadarSweep != null) swImg.sprite = _spRadarSweep;
            else swImg.color = new Color(0.36f, 0.90f, 0.72f, 0.35f);
            swImg.raycastTarget = false;

            _reconRadarLblTxt = CreateLabel(rRt, "LblRadar", 158f, 164f, 68f, 18f, "相控扫敌", 10, new Color(0.48f, 0.88f, 0.74f, 1f), TextAnchor.MiddleCenter);
            _reconCritLblTxt = CreateLabel(rRt, "LblCrit", 230f, 154f, 64f, 22f, "暴击+20%", 10, new Color(0.55f, 0.92f, 0.78f, 1f), TextAnchor.MiddleCenter);
            _cxReconGo.SetActive(false);
        }

        private static void BuildRightWeaponBays(RectTransform fullRt)
        {
            // Top Bay (Left Shoulder Skill - clickable)
            var leftBtnGo = new GameObject("BtnLeftWeaponBay");
            var leftRt = leftBtnGo.AddComponent<RectTransform>();
            leftRt.SetParent(fullRt, false);
            leftRt.anchorMin = new Vector2(0f, 1f);
            leftRt.anchorMax = new Vector2(0f, 1f);
            leftRt.pivot = new Vector2(0f, 1f);
            leftRt.anchoredPosition = new Vector2(466f, -24f);
            leftRt.sizeDelta = new Vector2(282f, 76f);
            var leftHitImg = leftBtnGo.AddComponent<Image>();
            leftHitImg.sprite = _spWhite;
            leftHitImg.color = new Color(0f, 0f, 0f, 0.01f);
            leftHitImg.raycastTarget = true;
            var leftBtn = leftBtnGo.AddComponent<Button>();
            leftBtn.targetGraphic = leftHitImg;
            leftBtn.onClick.AddListener((UnityAction)new Action(() => _currentMech?.TriggerCockpitSalvo()));

            _leftIconImg = CreateRawImage(fullRt, "LeftWpnIcon", 476f, 36f, 52f, 52f);
            _leftNameTxt = CreateLabel(fullRt, "LeftWpnName", 540f, 28f, 114f, 20f, "左肩装备", 12,
                new Color(0.94f, 0.88f, 0.76f, 1f), TextAnchor.MiddleLeft);
            _leftStatTxt = CreateLabel(fullRt, "LeftWpnStat", 646f, 28f, 86f, 20f, "备弹 0", 11,
                new Color(0.60f, 0.85f, 0.94f, 1f), TextAnchor.MiddleRight);
            _leftEmptyTxt = CreateLabel(fullRt, "LeftEmpty", 540f, 54f, 190f, 28f, "未装配左肩装备", 11,
                new Color(0.52f, 0.56f, 0.62f, 1f), TextAnchor.MiddleLeft);

            // Left sub-groups (at x=540, y=54)
            _leftGrenadeGroup = CreateChildPanel(fullRt, "LeftGrenadeGroup");
            var lgRt = _leftGrenadeGroup.GetComponent<RectTransform>();
            for (int i = 0; i < 6; i++)
                _leftGrenadeCells[i] = CreateCell(lgRt, $"GrenadeCell{i}", 540f + i * 31f, 56f, 26f, 26f, new Color(0.84f, 0.62f, 0.24f, 1f));

            _leftAcidGroup = CreateChildPanel(fullRt, "LeftAcidGroup");
            var laRt = _leftAcidGroup.GetComponent<RectTransform>();
            for (int i = 0; i < 4; i++)
                _leftAcidCells[i] = CreateCell(laRt, $"AcidCell{i}", 540f + i * 48f, 56f, 42f, 26f, new Color(0.45f, 0.82f, 0.30f, 1f));

            _leftSwarmGroup = CreateChildPanel(fullRt, "LeftSwarmGroup");
            var lsRt = _leftSwarmGroup.GetComponent<RectTransform>();
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 6; c++)
                {
                    int idx = r * 6 + c;
                    _leftSwarmCells[idx] = CreateCell(lsRt, $"SwarmCell{idx}", 540f + c * 31f, 54f + r * 16f, 26f, 12f, new Color(0.92f, 0.62f, 0.22f, 1f));
                }
            }

            _leftShieldGroup = CreateChildPanel(fullRt, "LeftShieldGroup");
            var lshRt = _leftShieldGroup.GetComponent<RectTransform>();
            (_, _, _leftShieldFillImg, _leftShieldFillRt) = CreateProgressBar(lshRt, "ShieldBar", 540f, 56f, WeaponBarMaxW, 22f,
                new Color(0.08f, 0.11f, 0.14f, 1f), new Color(0.34f, 0.64f, 0.86f, 1f), new Color(0.24f, 0.80f, 0.98f, 1f), 0);
            _leftShieldBarTxt = CreateLabel(lshRt, "ShieldBarTxt", 544f, 57f, WeaponBarMaxW - 8f, 20f, "偏转力场盾", 11,
                new Color(0.86f, 0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);

            // Bottom Bay (Right Arm Primary Weapon)
            _rightIconImg = CreateRawImage(fullRt, "RightWpnIcon", 476f, 120f, 52f, 52f);
            _rightNameTxt = CreateLabel(fullRt, "RightWpnName", 540f, 112f, 114f, 20f, "右臂主武器", 12,
                new Color(0.95f, 0.88f, 0.74f, 1f), TextAnchor.MiddleLeft);
            _rightStatTxt = CreateLabel(fullRt, "RightWpnStat", 646f, 112f, 86f, 20f, "备弹 0", 11,
                new Color(0.94f, 0.80f, 0.44f, 1f), TextAnchor.MiddleRight);
            _rightEmptyTxt = CreateLabel(fullRt, "RightEmpty", 540f, 138f, 190f, 28f, "未装配右臂武器", 11,
                new Color(0.52f, 0.56f, 0.62f, 1f), TextAnchor.MiddleLeft);

            // Vulcan 16-cell belt
            _rightVulcanGroup = CreateChildPanel(fullRt, "RightVulcanGroup");
            var rvRt = _rightVulcanGroup.GetComponent<RectTransform>();
            for (int i = 0; i < 16; i++)
                _rightVulcanCells[i] = CreateCell(rvRt, $"VulcanCell{i}", 540f + i * 12f, 138f, 9f, 20f, new Color(0.84f, 0.65f, 0.25f, 1f));

            // Shared Two-Layer Bar (Railgun Layer 1 + Layer 2, or single-layer Flamer / Blade)
            _rightBarGroup = CreateChildPanel(fullRt, "RightBarGroup");
            var rbRt = _rightBarGroup.GetComponent<RectTransform>();
            (_, _rightBarBorderImg, _rightL1FillImg, _rightL1FillRt) = CreateProgressBar(rbRt, "RightBarL1", 540f, 138f, WeaponBarMaxW, 20f,
                new Color(0.08f, 0.10f, 0.12f, 1f), new Color(0.34f, 0.42f, 0.48f, 1f), new Color(0.24f, 0.78f, 0.90f, 1f), 0);

            _rightL2Go = new GameObject("RightBarL2Overlay");
            var l2Rt = _rightL2Go.AddComponent<RectTransform>();
            l2Rt.SetParent(rbRt, false);
            l2Rt.anchorMin = new Vector2(0f, 1f);
            l2Rt.anchorMax = new Vector2(0f, 1f);
            l2Rt.pivot = new Vector2(0f, 1f);
            l2Rt.anchoredPosition = new Vector2(541f, -139f);
            l2Rt.sizeDelta = new Vector2(WeaponBarMaxW - 2f, 10f);
            _rightL2FillRt = l2Rt;
            _rightL2FillImg = _rightL2Go.AddComponent<Image>();
            _rightL2FillImg.sprite = _spWhite;
            _rightL2FillImg.color = new Color(0.96f, 0.40f, 0.16f, 0.95f);
            _rightL2FillImg.raycastTarget = false;

            var sepGo = new GameObject("L2SepLine");
            var sepRt = sepGo.AddComponent<RectTransform>();
            sepRt.SetParent(rbRt, false);
            sepRt.anchorMin = new Vector2(0f, 1f);
            sepRt.anchorMax = new Vector2(0f, 1f);
            sepRt.pivot = new Vector2(0f, 1f);
            sepRt.anchoredPosition = new Vector2(541f, -149f);
            sepRt.sizeDelta = new Vector2(WeaponBarMaxW - 2f, 1f);
            _rightL2SepImg = sepGo.AddComponent<Image>();
            _rightL2SepImg.sprite = _spWhite;
            _rightL2SepImg.color = new Color(1.0f, 0.89f, 0.71f, 0.95f);
            _rightL2SepImg.raycastTarget = false;
            _rightL2Go.SetActive(false);

            _rightSubTxt = CreateLabel(fullRt, "RightSubTxt", 540f, 162f, 198f, 18f, "", 10,
                new Color(0.76f, 0.80f, 0.84f, 1f), TextAnchor.MiddleLeft);
        }

        private static void BuildCollapsedMiniBar(Transform canvasTf)
        {
            _miniRoot = new GameObject("CollapsedMiniRoot");
            var mRt = _miniRoot.AddComponent<RectTransform>();
            mRt.SetParent(canvasTf, false);
            mRt.anchorMin = new Vector2(0.5f, 0f);
            mRt.anchorMax = new Vector2(0.5f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = new Vector2(0f, 12f);
            mRt.sizeDelta = new Vector2(706f, 38f);

            var bg = _miniRoot.AddComponent<Image>();
            bg.sprite = _spWhite;
            bg.color = new Color(0.085f, 0.092f, 0.105f, 0.95f);
            bg.raycastTarget = true;

            var trimGo = new GameObject("TopAccentLine");
            var tRt = trimGo.AddComponent<RectTransform>();
            tRt.SetParent(mRt, false);
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0.5f, 1f);
            tRt.anchoredPosition = Vector2.zero;
            tRt.sizeDelta = new Vector2(0f, 2f);
            _miniAccentImg = trimGo.AddComponent<Image>();
            _miniAccentImg.sprite = _spWhite;
            _miniAccentImg.color = new Color(0.82f, 0.54f, 0.16f, 1f);
            _miniAccentImg.raycastTarget = false;

            _miniTxt = CreateLabel(mRt, "MiniInfo", 12f, 5f, 416f, 28f,
                "重装泰坦 | 待命中", 12, new Color(0.93f, 0.95f, 0.97f, 1f), TextAnchor.MiddleLeft);

            (_miniEngineBtnImg, _miniEngineBtnTxt) = CreateImageButton(mRt, "BtnMiniEngine", _spTabPanshi, 434f, 6f, 90f, 26f,
                "● 熄火 [K]", 11, new Color(0.62f, 0.98f, 0.72f, 1f),
                () => { _currentMech?.ToggleEngine(); });

            (_miniAudioBtnImg, _miniAudioBtnTxt) = CreateImageButton(mRt, "BtnMiniAudio", _spTabPanshi, 530f, 6f, 74f, 26f,
                "♪ 音效", 11, new Color(0.86f, 0.93f, 0.98f, 1f),
                () => { TitanAudioSettingsUI.Toggle(); _currentMech?.PlayUiClick(); });

            (_, _miniExpandBtnTxt) = CreateImageButton(mRt, "BtnExpand", _spTabPanshi, 610f, 6f, 86f, 26f,
                "▲ 展开面板", 11, new Color(0.97f, 0.86f, 0.58f, 1f),
                () => { _collapsed = false; _currentMech?.PlayUiClick(); });

            _miniRoot.SetActive(false);
        }

        private static GameObject CreateChildPanel(RectTransform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(768f, 208f);
            return go;
        }

        private static RectTransform CreateNeedle(RectTransform parent, string name, float cx, float cy)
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
            if (_spNeedle != null) img.sprite = _spNeedle;
            else img.color = new Color(0.92f, 0.38f, 0.18f, 1f);
            img.raycastTarget = false;
            return rt;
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
            borderImg.color = new Color(0.36f, 0.40f, 0.44f, 1f);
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
            bgImg.color = new Color(0.12f, 0.14f, 0.16f, 0.96f);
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
            var txt = CreateLabel(go.GetComponent<RectTransform>(), "Lbl", 4f, 0f, w - 8f, h,
                caption, fontSize, new Color(0.92f, 0.88f, 0.78f, 1f), TextAnchor.MiddleCenter);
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

            var txt = CreateLabel(rt, "Label", 4f, 0f, w - 8f, h, caption, fontSize, txtColor, TextAnchor.MiddleCenter);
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
                _pinnedUiAssets.Add(wtex);
                _pinnedUiAssets.Add(_spWhite);
            }

            string uiDir = Path.Combine(ZedTitanMechPlugin.ModDirectory, "assets", "ui");
            _spBgPanshi = _spBgPanshi ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_bg_panshi.png"), new Vector2(0.5f, 0.5f));
            _spBgFortress = _spBgFortress ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_bg_fortress.png"), new Vector2(0.5f, 0.5f));
            _spBgRecon = _spBgRecon ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_bg_recon.png"), new Vector2(0.5f, 0.5f));
            _spFramePanshi = _spFramePanshi ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_frame_panshi.png"), new Vector2(0.5f, 0.5f));
            _spFrameFortress = _spFrameFortress ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_frame_fortress.png"), new Vector2(0.5f, 0.5f));
            _spFrameRecon = _spFrameRecon ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_frame_recon.png"), new Vector2(0.5f, 0.5f));
            _spTabPanshi = _spTabPanshi ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_tab_panshi.png"), new Vector2(0.5f, 0.5f));
            _spTabFortress = _spTabFortress ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_tab_fortress.png"), new Vector2(0.5f, 0.5f));
            _spTabRecon = _spTabRecon ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_tab_recon.png"), new Vector2(0.5f, 0.5f));
            _spNeedle = _spNeedle ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_needle.png"), new Vector2(0.5f, 0.175f));
            _spRadarSweep = _spRadarSweep ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_radar_sweep.png"), new Vector2(0.5f, 0.5f));
            _spShieldHexOn = _spShieldHexOn ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_shield_hex_on.png"), new Vector2(0.5f, 0.5f));
            _spKnobOff = _spKnobOff ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_knob_off.png"), new Vector2(0.5f, 0.5f));
            _spKnobOn = _spKnobOn ?? LoadSprite(Path.Combine(uiDir, "cockpit_v2_knob_on.png"), new Vector2(0.5f, 0.5f));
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
                _pinnedUiAssets.Add(tex);
                _pinnedUiAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }
    }
}
