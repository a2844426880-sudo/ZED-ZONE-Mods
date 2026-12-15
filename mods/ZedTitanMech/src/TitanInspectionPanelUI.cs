using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace ZedTitanMech
{
    /// <summary>
    /// Stage 2B-33：泰坦机甲专属《检视面板》模块化像素框架图（复用原版 VehicleInspectionPanel）。
    /// 严格对齐原版极简设计：
    /// - 检视机甲时：替换标题与 6 行真实机甲参数，在下方黑框居中显示当前装配（17 款配件 + 空载槽）的机甲结构图；
    /// - 鼠标悬停：在部件左侧弹出原版 DescriptionTipPanel（仅展示「部件名称」与「部件完好度」）；
    /// - 左键点击：仅提供原版风格「维修」菜单项，不含任何额外功能；
    /// - 检视普通车辆/房车时：立即隐藏机甲覆盖层并完整还原原版车架子物体与文本，零串扰。
    /// 全程仅使用零裁剪安全 UGUI（Image / RawImage / RectTransform），绝不继承 MonoBehaviour。
    /// </summary>
    internal static class TitanInspectionPanelUI
    {
        internal const int CanvasW = 144;
        internal const int CanvasH = 176;

        internal enum DiagPart : byte
        {
            None = 0,
            Torso = 1,
            RightArm = 2,
            LeftShoulder = 3,
            Legs = 4,
            Core = 5,
            Headlights = 6,
        }

        internal struct StateColorSet
        {
            public Color32 Fill;
            public Color32 Inner;
            public Color32 Hover;
        }

        private struct PartPixelBounds
        {
            public bool Valid;
            public int MinX;
            public int MinY;
            public int MaxX;
            public int MaxY;
        }

        internal static bool SuppressDefaultMechToolInjection = false;

        private static bool _mechOverlayActive;
        private static string _lastFingerprint = "";
        private static DiagPart _hoverPart = DiagPart.None;

        private static VehicleInspectionPanel _boundPanel;
        private static Text _cachedTitleTxt;
        private static string _cachedVanillaTitleText = "";
        private static bool _hasCachedTitle;

        private static GameObject _overlayRootGo;
        private static RectTransform _overlayRootRt;
        private static RectTransform _diagRt;
        private static RawImage _diagRaw;
        private static RectTransform _tipAnchorRt;
        private static bool _tipShown;
        private static DiagPart _lastShownTipPart = DiagPart.None;
        private static string _lastShownTipText = "";

        private static readonly List<GameObject> _hiddenVanillaChildren = new List<GameObject>(24);
        private static readonly List<Action> _pinnedButtonActions = new List<Action>(4);
        private static int _suppressClickUntilFrame = -1;

        private static Texture2D _diagTex;
        private static Color32[] _pixels;
        private static Il2CppStructArray<Color32> _ilPixels;
        private static byte[] _partMask;
        private static byte[] _strokeSrcMask;
        private static readonly PartPixelBounds[] _partBounds = new PartPixelBounds[7];

        private static readonly Color32 ColSkeleton = new Color32(114, 120, 128, 255);
        private static readonly Color32 ColSkeletonDark = new Color32(42, 46, 52, 255);
        private static readonly Color32 ColEmptyBorder = new Color32(78, 84, 94, 255);
        private static readonly Color32 ColEmptyFill = new Color32(34, 37, 42, 255);
        private static readonly Color32 ColHoverOutline = new Color32(226, 234, 244, 255);
        private static readonly Color32 ColStandbyAccent = new Color32(102, 188, 232, 255);

        private static readonly StateColorSet ColGood = new StateColorSet
        {
            Fill = new Color32(104, 190, 30, 255),
            Inner = new Color32(60, 118, 16, 255),
            Hover = new Color32(142, 224, 64, 255),
        };

        private static readonly StateColorSet ColWarn = new StateColorSet
        {
            Fill = new Color32(216, 114, 22, 255),
            Inner = new Color32(138, 68, 10, 255),
            Hover = new Color32(244, 148, 56, 255),
        };

        private static readonly StateColorSet ColCrit = new StateColorSet
        {
            Fill = new Color32(194, 26, 26, 255),
            Inner = new Color32(112, 12, 12, 255),
            Hover = new Color32(236, 60, 60, 255),
        };

        private static readonly StateColorSet ColDead = new StateColorSet
        {
            Fill = new Color32(146, 18, 18, 255),
            Inner = new Color32(78, 8, 8, 255),
            Hover = new Color32(196, 40, 40, 255),
        };

        internal static void MarkDirtyImmediate()
        {
            _lastFingerprint = "";
        }

        internal static void OnInspectionPanelOpenOrRefresh(VehicleInspectionPanel panel)
        {
            try
            {
                if (panel == null || panel.vehicle == null)
                {
                    RestoreVanillaPanel(panel);
                    return;
                }

                if (!TitanMechAttachment.TryGet(panel.vehicle, out var mech))
                {
                    RestoreVanillaPanel(panel);
                    return;
                }

                _mechOverlayActive = true;
                EnsureOverlayBuilt(panel);
                ApplyTitleOverride(panel, true);
                ApplyMechDescriptionText(panel, mech);
                SyncDiagRectLayout();
                RefreshVisualIfNeeded(mech, force: true);
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogError("[TitanInspectionPanelUI] OnOpenOrRefresh 异常: " + ex.Message);
            }
        }

        internal static void TickUpdate()
        {
            try
            {
                var panel = VehicleInspectionPanel._instance;
                if (panel == null || !panel.gameObject.activeInHierarchy || panel.vehicle == null)
                {
                    if (_mechOverlayActive || _tipShown)
                    {
                        RestoreVanillaPanel(panel);
                    }
                    return;
                }

                if (!TitanMechAttachment.TryGet(panel.vehicle, out var mech))
                {
                    if (_mechOverlayActive || _tipShown)
                    {
                        RestoreVanillaPanel(panel);
                    }
                    return;
                }

                if (!_mechOverlayActive || _overlayRootGo == null || !_overlayRootGo.activeSelf || _boundPanel != panel)
                {
                    OnInspectionPanelOpenOrRefresh(panel);
                    return;
                }

                HideVanillaConditionChildren(panel.vehicleConditionUI);
                SyncDiagRectLayout();

                UpdatePointerHoverAndClick(panel, mech);
                RefreshVisualIfNeeded(mech, force: false);
                SyncPartHoverTip(mech);
            }
            catch { }
        }

        internal static void Dispose()
        {
            try
            {
                ClosePartTip();
                CloseButtonsPanelIfOwned();
                RestoreVanillaPanel(_boundPanel);
            }
            catch { }

            if (_overlayRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_overlayRootGo); } catch { }
                _overlayRootGo = null;
            }
            _overlayRootRt = null;
            _diagRt = null;
            _diagRaw = null;
            _tipAnchorRt = null;

            if (_diagTex != null)
            {
                try { UnityEngine.Object.Destroy(_diagTex); } catch { }
                _diagTex = null;
            }
            _pixels = null;
            _ilPixels = null;
            _partMask = null;
            _strokeSrcMask = null;

            _pinnedButtonActions.Clear();
            _suppressClickUntilFrame = -1;
            _hiddenVanillaChildren.Clear();
            _boundPanel = null;
            _cachedTitleTxt = null;
            _cachedVanillaTitleText = "";
            _hasCachedTitle = false;
            _mechOverlayActive = false;
            _lastFingerprint = "";
            _hoverPart = DiagPart.None;
        }

        private static void RestoreVanillaPanel(VehicleInspectionPanel panel)
        {
            ClosePartTip();
            CloseButtonsPanelIfOwned();
            _mechOverlayActive = false;
            _lastFingerprint = "";
            _hoverPart = DiagPart.None;

            if (_overlayRootGo != null && _overlayRootGo.activeSelf)
            {
                _overlayRootGo.SetActive(false);
            }

            for (int i = 0; i < _hiddenVanillaChildren.Count; i++)
            {
                var go = _hiddenVanillaChildren[i];
                if (go != null)
                {
                    try { go.SetActive(true); } catch { }
                }
            }
            _hiddenVanillaChildren.Clear();

            if (panel != null)
            {
                ApplyTitleOverride(panel, false);
                try { panel.vehicleConditionUI?.RefreshVehicleConditionDisplay(); } catch { }
            }
            else if (_cachedTitleTxt != null && _hasCachedTitle)
            {
                try { _cachedTitleTxt.text = _cachedVanillaTitleText; } catch { }
            }
        }

        private static void ApplyTitleOverride(VehicleInspectionPanel panel, bool mechMode)
        {
            if (panel == null) return;
            if (_cachedTitleTxt == null || _boundPanel != panel)
            {
                _cachedTitleTxt = FindPanelHeaderTitleText(panel);
                _hasCachedTitle = _cachedTitleTxt != null;
                if (_hasCachedTitle)
                    _cachedVanillaTitleText = _cachedTitleTxt.text ?? "车辆信息";
            }

            if (_cachedTitleTxt == null) return;
            if (mechMode)
            {
                string mechTitle = TitanL10n.L("机甲信息", "機甲資訊", "Mech Info");
                if (!string.Equals(_cachedTitleTxt.text, mechTitle, StringComparison.Ordinal))
                {
                    if (_cachedVanillaTitleText == "机甲信息" || _cachedVanillaTitleText == "機甲資訊" || _cachedVanillaTitleText == "Mech Info")
                        _cachedVanillaTitleText = TitanL10n.L("车辆信息", "車輛資訊", "Vehicle Info");
                    _cachedTitleTxt.text = mechTitle;
                }
            }
            else if (_hasCachedTitle && !string.IsNullOrEmpty(_cachedVanillaTitleText))
            {
                _cachedTitleTxt.text = _cachedVanillaTitleText;
            }
        }

        private static Text FindPanelHeaderTitleText(VehicleInspectionPanel panel)
        {
            try
            {
                var texts = panel.GetComponentsInChildren<Text>(true);
                if (texts == null) return null;

                Text best = null;
                int bestScore = int.MinValue;
                Transform vcuTf = panel.vehicleConditionUI != null ? panel.vehicleConditionUI.transform : null;

                for (int i = 0; i < texts.Length; i++)
                {
                    var t = texts[i];
                    if (t == null || t == panel.vehicleDescriptionText) continue;
                    if (vcuTf != null && t.transform.IsChildOf(vcuTf)) continue;
                    if (_overlayRootGo != null && t.transform.IsChildOf(_overlayRootGo.transform)) continue;

                    string s = (t.text ?? "").Trim();
                    int score = t.fontSize * 4;
                    if (s.IndexOf("车辆", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.IndexOf("信息", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("机甲", StringComparison.Ordinal) >= 0)
                    {
                        score += 100;
                    }
                    if (t.rectTransform != null)
                        score += Mathf.RoundToInt(t.rectTransform.position.y * 0.05f);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = t;
                    }
                }
                return best;
            }
            catch { return null; }
        }

        private static void EnsureOverlayBuilt(VehicleInspectionPanel panel)
        {
            if (panel == null || panel.vehicleConditionUI == null) return;

            var vcu = panel.vehicleConditionUI;
            var vcuRt = vcu.GetComponent<RectTransform>();
            if (vcuRt == null) return;

            if (_overlayRootGo != null && _boundPanel == panel)
            {
                if (!_overlayRootGo.activeSelf) _overlayRootGo.SetActive(true);
                HideVanillaConditionChildren(vcu);
                return;
            }

            if (_overlayRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_overlayRootGo); } catch { }
                _overlayRootGo = null;
            }

            _boundPanel = panel;
            _hiddenVanillaChildren.Clear();
            HideVanillaConditionChildren(vcu);

            _overlayRootGo = new GameObject("ZedTitan_MechInspectionRoot");
            _overlayRootGo.hideFlags = HideFlags.HideAndDontSave;
            _overlayRootRt = _overlayRootGo.AddComponent<RectTransform>();
            _overlayRootRt.SetParent(vcuRt, false);
            _overlayRootRt.anchorMin = new Vector2(0f, 0f);
            _overlayRootRt.anchorMax = new Vector2(1f, 1f);
            _overlayRootRt.pivot = new Vector2(0.5f, 0.5f);
            _overlayRootRt.anchoredPosition = Vector2.zero;
            _overlayRootRt.sizeDelta = Vector2.zero;

            EnsureDiagTextureInitialized();

            var diagGo = new GameObject("DiagSprite");
            diagGo.hideFlags = HideFlags.HideAndDontSave;
            _diagRt = diagGo.AddComponent<RectTransform>();
            _diagRt.SetParent(_overlayRootRt, false);
            _diagRt.anchorMin = new Vector2(0.5f, 0.5f);
            _diagRt.anchorMax = new Vector2(0.5f, 0.5f);
            _diagRt.pivot = new Vector2(0.5f, 0.5f);
            _diagRaw = diagGo.AddComponent<RawImage>();
            _diagRaw.texture = _diagTex;
            _diagRaw.color = Color.white;
            _diagRaw.raycastTarget = false;

            var anchorGo = new GameObject("PartTipAnchor");
            anchorGo.hideFlags = HideFlags.HideAndDontSave;
            _tipAnchorRt = anchorGo.AddComponent<RectTransform>();
            _tipAnchorRt.SetParent(_diagRt, false);
            _tipAnchorRt.anchorMin = new Vector2(0.25f, 0.25f);
            _tipAnchorRt.anchorMax = new Vector2(0.75f, 0.75f);
            _tipAnchorRt.pivot = new Vector2(0.5f, 0.5f);
            _tipAnchorRt.offsetMin = Vector2.zero;
            _tipAnchorRt.offsetMax = Vector2.zero;

            SyncDiagRectLayout();
        }

        private static void HideVanillaConditionChildren(VehicleConditionUI vcu)
        {
            if (vcu == null) return;
            var tf = vcu.transform;
            int cnt = tf.childCount;
            for (int i = 0; i < cnt; i++)
            {
                var child = tf.GetChild(i);
                if (child == null) continue;
                var go = child.gameObject;
                if (go == null || go == _overlayRootGo) continue;
                if (go.activeSelf)
                {
                    if (!_hiddenVanillaChildren.Contains(go))
                        _hiddenVanillaChildren.Add(go);
                    go.SetActive(false);
                }
            }
        }

        private static void SyncDiagRectLayout()
        {
            if (_overlayRootRt == null || _diagRt == null) return;
            Rect r = _overlayRootRt.rect;
            float w = r.width > 120f ? r.width : 340f;
            float h = r.height > 160f ? r.height : 420f;

            float availW = Mathf.Max(120f, w - 20f);
            float availH = Mathf.Max(150f, h - 20f);
            float scale = Mathf.Min(availW / CanvasW, availH / CanvasH);

            Vector2 targetSize = new Vector2(CanvasW * scale, CanvasH * scale);
            Vector2 targetPos = Vector2.zero;
            if ((_diagRt.sizeDelta - targetSize).sqrMagnitude > 0.25f)
                _diagRt.sizeDelta = targetSize;
            if ((_diagRt.anchoredPosition - targetPos).sqrMagnitude > 0.25f)
                _diagRt.anchoredPosition = targetPos;
        }

        private static void ApplyMechDescriptionText(VehicleInspectionPanel panel, TitanMechAttachment mech)
        {
            if (panel == null || panel.vehicleDescriptionText == null || mech == null) return;
            var lo = mech.Loadout ?? new TitanLoadoutState();

            string title = TitanModularCatalog.BuildMechDisplayTitle(lo);
            if (mech.IsArmorDisabled) title += TitanL10n.L(" [装甲瘫痪]", " [裝甲癱瘓]", " [CRIPPLED]");
            else if (mech.IsFuelDepleted) title += TitanL10n.L(" [能源耗尽]", " [能源耗盡]", " [NO FUEL]");

            float weightKg = ComputeTotalMechWeightKg(lo);
            Vector2Int cargoSz = TitanModularCatalog.ComputeCargoGridSize(lo, out _);
            int cargoCells = cargoSz.x * cargoSz.y;

            float hp = Mathf.Max(0f, mech.CurrentHullHp);
            float maxHp = Mathf.Max(1f, mech.MaxHullHp);
            int hpPct = mech.IsArmorDisabled ? 0 : Mathf.Clamp(Mathf.RoundToInt(hp * 100f / maxHp), 0, 100);
            string torsoTrait = lo.TorsoId == "torso_fortress"
                ? TitanL10n.L("正面减伤+35%", "正面減傷+35%", "-35% Frontal DMG")
                : (lo.TorsoId == "torso_recon"
                    ? TitanL10n.L("相控雷达·穿甲+20%", "相控雷達·穿甲+20%", "Radar · +20% Crit/AP")
                    : TitanL10n.L("均衡防护", "均衡防護", "Balanced Armor"));

            string coreShort = lo.CoreId == "core_fusion"
                ? TitanL10n.L("冷核聚变", "冷核聚變", "Cold Fusion")
                : (lo.CoreId == "core_autoloader"
                    ? TitanL10n.L("自装填自修", "自裝填自修", "Autoloader/Nano")
                    : TitanL10n.L("涡轮柴电", "渦輪柴電", "Diesel Hybrid"));
            string engState = mech.IsArmorDisabled
                ? TitanL10n.L("瘫痪锁定", "癱瘓鎖定", "Crippled")
                : (mech.IsFuelDepleted
                    ? TitanL10n.L("无燃料", "無燃料", "Empty")
                    : (mech.IsEngineRunning ? TitanL10n.L("运行中", "運行中", "Running") : TitanL10n.L("已熄火", "已熄火", "Off")));

            float fuel = Mathf.Max(0f, mech.ReactorFuel);
            float maxFuel = Mathf.Max(1f, mech.MaxReactorFuel);
            int fuelPct = Mathf.Clamp(Mathf.RoundToInt(fuel * 100f / maxFuel), 0, 100);
            string fuelMode = TitanPowerFuelSystem.GetActiveFuelModeLabel();

            GetThreeGearSpeeds(lo, out float s1, out float s2, out float s3);
            int usedAmmoSlots = lo.AmmoRack != null ? lo.AmmoRack.Count : 0;
            int maxAmmoSlots = lo.MaxAmmoCrateSlots;

            string desc = TitanL10n.L(
                $"机甲名称: {title}\n" +
                $"机甲总重: {weightKg:F0} kg  |  战术货舱: {cargoSz.x}×{cargoSz.y} ({cargoCells}格)\n" +
                $"核心装甲: {hp:F0}/{maxHp:F0} ({hpPct}%)  |  {torsoTrait}\n" +
                $"动力核心: {coreShort} [{engState}]  |  电容: {mech.CoreEnergy:F0}/{mech.MaxCoreEnergy:F0}\n" +
                $"能源储量: {fuel:F0}/{maxFuel:F0} ({fuelPct}%)  [{fuelMode}]\n" +
                $"行军步速: {s1:F1}/{s2:F1}/{s3:F1} m/s  |  弹药仓: {usedAmmoSlots}/{maxAmmoSlots}格",
                $"機甲名稱: {title}\n" +
                $"機甲總重: {weightKg:F0} kg  |  戰術貨艙: {cargoSz.x}×{cargoSz.y} ({cargoCells}格)\n" +
                $"核心裝甲: {hp:F0}/{maxHp:F0} ({hpPct}%)  |  {torsoTrait}\n" +
                $"動力核心: {coreShort} [{engState}]  |  電容: {mech.CoreEnergy:F0}/{mech.MaxCoreEnergy:F0}\n" +
                $"能源儲量: {fuel:F0}/{maxFuel:F0} ({fuelPct}%)  [{fuelMode}]\n" +
                $"行軍步速: {s1:F1}/{s2:F1}/{s3:F1} m/s  |  彈藥倉: {usedAmmoSlots}/{maxAmmoSlots}格",
                $"Mech Name: {title}\n" +
                $"Weight: {weightKg:F0} kg  |  Cargo Bay: {cargoSz.x}×{cargoSz.y} ({cargoCells} cells)\n" +
                $"Core Armor: {hp:F0}/{maxHp:F0} ({hpPct}%)  |  {torsoTrait}\n" +
                $"Reactor: {coreShort} [{engState}]  |  Cap: {mech.CoreEnergy:F0}/{mech.MaxCoreEnergy:F0}\n" +
                $"Fuel Reserve: {fuel:F0}/{maxFuel:F0} ({fuelPct}%)  [{fuelMode}]\n" +
                $"Speed: {s1:F1}/{s2:F1}/{s3:F1} m/s  |  Ammo Bay: {usedAmmoSlots}/{maxAmmoSlots} slots");

            if (!string.Equals(panel.vehicleDescriptionText.text, desc, StringComparison.Ordinal))
            {
                panel.vehicleDescriptionText.text = desc;
            }
        }

        private static float ComputeTotalMechWeightKg(TitanLoadoutState lo)
        {
            float w = 1600f;
            if (lo == null) return w + 1200f;
            void AddPart(string id)
            {
                if (!string.IsNullOrEmpty(id) && TitanModularCatalog.PartsById.TryGetValue(id, out var pd) && pd != null)
                    w += pd.WeightKg * 8f;
            }
            AddPart(lo.TorsoId);
            AddPart(lo.RightArmId);
            AddPart(lo.LeftShoulderId);
            AddPart(lo.LegsId);
            AddPart(lo.CoreId);
            return w;
        }

        private static void GetThreeGearSpeeds(TitanLoadoutState lo, out float s1, out float s2, out float s3)
        {
            bool tracked = lo != null && string.Equals(lo.LegsId, "legs_tracked", StringComparison.Ordinal);
            float base1 = tracked ? 3.4f : 2.8f;
            float base2 = tracked ? 5.0f : (ZedTitanMechPlugin.CfgWalkSpeed != null ? ZedTitanMechPlugin.CfgWalkSpeed.Value : 4.2f);
            float base3 = tracked ? 6.8f : 5.4f;
            float mul = 1f;
            if (lo != null)
            {
                if (string.Equals(lo.TorsoId, "torso_fortress", StringComparison.Ordinal)) mul = 0.88f;
                else if (string.Equals(lo.TorsoId, "torso_recon", StringComparison.Ordinal)) mul = 1.25f;
            }
            s1 = base1 * mul;
            s2 = base2 * mul;
            s3 = base3 * mul;
        }

        private static bool IsPopupMenuOpen()
        {
            var bp = ButtonsPanel._instance;
            if (bp != null && bp.gameObject != null && bp.gameObject.activeInHierarchy)
                return true;
            var tsp = ToolSelectPanel._instance;
            if (tsp != null && tsp.gameObject != null && tsp.gameObject.activeInHierarchy)
                return true;
            return false;
        }

        private static void CloseButtonsPanelIfOwned()
        {
            try
            {
                var bp = ButtonsPanel._instance;
                if (bp != null && bp.gameObject != null && bp.gameObject.activeInHierarchy)
                    bp.ClosePanel();
            }
            catch { }
        }

        private static void UpdatePointerHoverAndClick(VehicleInspectionPanel panel, TitanMechAttachment mech)
        {
            if (_diagRt == null || _partMask == null) return;
            if (IsPopupMenuOpen())
            {
                _hoverPart = DiagPart.None;
                ClosePartTip();
                _suppressClickUntilFrame = Time.frameCount + 1;
                return;
            }

            DiagPart hit = HitTestPointerPart(_diagRt);
            if (hit != _hoverPart)
            {
                _hoverPart = hit;
            }

            if (hit != DiagPart.None && Time.frameCount > _suppressClickUntilFrame && Input.GetMouseButtonDown(0))
            {
                HandlePartClicked(panel, mech, hit);
                _lastFingerprint = "";
            }
        }

        private static DiagPart HitTestPointerPart(RectTransform diagRt)
        {
            try
            {
                var canvas = diagRt.GetComponentInParent<Canvas>();
                Camera uiCam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    ? canvas.worldCamera
                    : null;

                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(diagRt, Input.mousePosition, uiCam, out Vector2 localPt))
                    return DiagPart.None;

                Rect r = diagRt.rect;
                if (r.width <= 1f || r.height <= 1f) return DiagPart.None;

                float u = (localPt.x - r.x) / r.width;
                float v = (localPt.y - r.y) / r.height;
                if (u < 0f || u >= 1f || v < 0f || v >= 1f) return DiagPart.None;

                int px = Mathf.Clamp(Mathf.FloorToInt(u * CanvasW), 0, CanvasW - 1);
                int py = Mathf.Clamp(Mathf.FloorToInt(v * CanvasH), 0, CanvasH - 1);

                byte direct = _partMask[py * CanvasW + px];
                if (direct != 0) return (DiagPart)direct;

                // 2px 舒适容差（方便点中胸口探照灯与细炮管）
                for (int radius = 1; radius <= 2; radius++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int ny = py + dy;
                        if (ny < 0 || ny >= CanvasH) continue;
                        for (int dx = -radius; dx <= radius; dx++)
                        {
                            int nx = px + dx;
                            if (nx < 0 || nx >= CanvasW) continue;
                            byte m = _partMask[ny * CanvasW + nx];
                            if (m != 0) return (DiagPart)m;
                        }
                    }
                }
                return DiagPart.None;
            }
            catch { return DiagPart.None; }
        }

        private static bool TryResolvePartMeta(
            TitanLoadoutState lo, DiagPart part, out string partName, out bool isEquipped, out Sprite iconSprite)
        {
            partName = "";
            isEquipped = false;
            iconSprite = null;
            if (part == DiagPart.None) return false;

            if (part == DiagPart.Headlights)
            {
                partName = TitanL10n.L("胸口探照大灯", "胸口探照大燈", "Chest Floodlights");
                isEquipped = true;
                return true;
            }

            string partId = "";
            string emptyLabel = "";
            switch (part)
            {
                case DiagPart.Torso:
                    partId = lo?.TorsoId ?? "";
                    emptyLabel = TitanL10n.L("躯干座舱", "軀幹座艙", "Torso Chassis");
                    break;
                case DiagPart.RightArm:
                    partId = lo?.RightArmId ?? "";
                    emptyLabel = TitanL10n.L("右臂主武器", "右臂主武器", "Right Weapon");
                    break;
                case DiagPart.LeftShoulder:
                    partId = lo?.LeftShoulderId ?? "";
                    emptyLabel = TitanL10n.L("左肩战术挂点", "左肩戰術掛點", "Left Shoulder");
                    break;
                case DiagPart.Legs:
                    partId = lo?.LegsId ?? "";
                    emptyLabel = TitanL10n.L("下肢底盘", "下肢底盤", "Leg Propulsion");
                    break;
                case DiagPart.Core:
                    partId = lo?.CoreId ?? "";
                    emptyLabel = TitanL10n.L("背部动力炉心", "背部動力爐心", "Reactor Core");
                    break;
            }

            if (!string.IsNullOrEmpty(partId) &&
                TitanModularCatalog.PartsById.TryGetValue(partId, out var pdef) && pdef != null)
            {
                partName = TitanModularCatalog.GetPartDisplayName(pdef);
                iconSprite = pdef.IconSprite;
                isEquipped = true;
                return true;
            }

            partName = emptyLabel + TitanL10n.L(" (未装配)", " (未裝配)", " (Empty)");
            isEquipped = false;
            return true;
        }

        private static string BuildVanillaPartTipText(TitanMechAttachment mech, DiagPart part)
        {
            var lo = mech.Loadout ?? new TitanLoadoutState();
            if (!TryResolvePartMeta(lo, part, out string partName, out bool isEquipped, out _))
                return "";

            if (!isEquipped)
                return TitanL10n.L($"部件名称: {partName}\n部件完好度: 未装配", $"部件名稱: {partName}\n部件完好度: 未裝配", $"Part: {partName}\nCondition: Empty");

            float hpPctF = mech.IsArmorDisabled
                ? 0f
                : Mathf.Clamp01(mech.CurrentHullHp / Mathf.Max(1f, mech.MaxHullHp)) * 100f;
            int hpPct = Mathf.Clamp(Mathf.RoundToInt(hpPctF), 0, 100);
            return TitanL10n.L($"部件名称: {partName}\n部件完好度: {hpPct}%", $"部件名稱: {partName}\n部件完好度: {hpPct}%", $"Part: {partName}\nCondition: {hpPct}%");
        }

        private static void SyncPartHoverTip(TitanMechAttachment mech)
        {
            if (mech == null || _tipAnchorRt == null)
            {
                ClosePartTip();
                return;
            }

            if (IsPopupMenuOpen() || _hoverPart == DiagPart.None)
            {
                ClosePartTip();
                return;
            }

            string tipText = BuildVanillaPartTipText(mech, _hoverPart);
            if (string.IsNullOrEmpty(tipText))
            {
                ClosePartTip();
                return;
            }

            PartPixelBounds b = _partBounds[(int)_hoverPart];
            if (b.Valid)
            {
                _tipAnchorRt.anchorMin = new Vector2((float)b.MinX / CanvasW, (float)b.MinY / CanvasH);
                _tipAnchorRt.anchorMax = new Vector2((float)(b.MaxX + 1) / CanvasW, (float)(b.MaxY + 1) / CanvasH);
                _tipAnchorRt.offsetMin = Vector2.zero;
                _tipAnchorRt.offsetMax = Vector2.zero;
            }

            try
            {
                var inst = DescriptionTipPanel._instance;
                if (_tipShown &&
                    _lastShownTipPart == _hoverPart &&
                    inst != null &&
                    inst.gameObject.activeInHierarchy)
                {
                    if (!string.Equals(_lastShownTipText, tipText, StringComparison.Ordinal))
                    {
                        if (!inst.RefreshTextIfTarget(_tipAnchorRt, tipText))
                            inst.ShowDescription(_tipAnchorRt, tipText, new Vector2(-1f, 0f), false);
                        _lastShownTipText = tipText;
                    }
                    return;
                }

                var dtp = DescriptionTipPanel.instance;
                if (dtp != null)
                {
                    dtp.ShowDescription(_tipAnchorRt, tipText, new Vector2(-1f, 0f), false);
                    _tipShown = true;
                    _lastShownTipPart = _hoverPart;
                    _lastShownTipText = tipText;
                }
            }
            catch { }
        }

        private static void ClosePartTip()
        {
            if (_tipAnchorRt != null && DescriptionTipPanel._instance != null)
            {
                try { DescriptionTipPanel.CloseIfTarget(_tipAnchorRt); } catch { }
            }
            _tipShown = false;
            _lastShownTipPart = DiagPart.None;
            _lastShownTipText = "";
        }

        private static GameObject BuildFallbackOptionButton()
        {
            var go = new GameObject("TM_InspectRepairBtn");
            var rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(120f, 32f);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.14f, 0.14f, 0.15f, 0.96f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            var txtGo = new GameObject("Text");
            var txtRt = txtGo.AddComponent<RectTransform>();
            txtRt.SetParent(rt, false);
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;
            var txt = txtGo.AddComponent<Text>();
            Font uiFont = VehicleInspectionPanel._instance?.vehicleDescriptionText?.font;
            if (uiFont != null) txt.font = uiFont;
            txt.fontSize = 16;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            return go;
        }

        private static void HandlePartClicked(VehicleInspectionPanel panel, TitanMechAttachment mech, DiagPart part)
        {
            if (mech == null || _tipAnchorRt == null) return;
            var lo = mech.Loadout ?? new TitanLoadoutState();
            if (!TryResolvePartMeta(lo, part, out _, out bool isEquipped, out _))
                return;

            // 未装配空槽点击不做多余动作
            if (!isEquipped) return;

            PartPixelBounds b = _partBounds[(int)part];
            if (b.Valid)
            {
                _tipAnchorRt.anchorMin = new Vector2((float)b.MinX / CanvasW, (float)b.MinY / CanvasH);
                _tipAnchorRt.anchorMax = new Vector2((float)(b.MaxX + 1) / CanvasW, (float)(b.MaxY + 1) / CanvasH);
                _tipAnchorRt.offsetMin = Vector2.zero;
                _tipAnchorRt.offsetMax = Vector2.zero;
            }

            ClosePartTip();
            CloseButtonsPanelIfOwned();
            mech.PlayUiClick();

            try
            {
                var bp = ButtonsPanel.instance;
                if (bp == null) return;

                var prefab = Resources.Load<GameObject>("UI/DefaultButton");
                GameObject btnGo = prefab != null ? UnityEngine.Object.Instantiate(prefab) : BuildFallbackOptionButton();
                if (btnGo == null) return;

                btnGo.name = "TM_InspectRepairBtn";
                btnGo.transform.localScale = Vector3.one;
                if (!btnGo.activeSelf) btnGo.SetActive(true);

                var btn = btnGo.GetComponent<Button>();
                if (btn == null)
                {
                    UnityEngine.Object.Destroy(btnGo);
                    return;
                }

                Text txt = btnGo.transform.Find("Text")?.GetComponent<Text>() ?? btnGo.GetComponentInChildren<Text>(true);
                if (txt != null)
                {
                    txt.text = TitanL10n.L("维修", "維修", "Repair");
                }

                _pinnedButtonActions.Clear();
                Action onRepair = () =>
                {
                    _suppressClickUntilFrame = Time.frameCount + 2;
                    CloseButtonsPanelIfOwned();
                    try { mech.TryFieldEmergencyRepair(); } catch { }
                    MarkDirtyImmediate();
                    try
                    {
                        var vp = VehicleInspectionPanel._instance;
                        if (vp != null && vp.gameObject.activeInHierarchy)
                            OnInspectionPanelOpenOrRefresh(vp);
                    }
                    catch { }
                };
                _pinnedButtonActions.Add(onRepair);
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(onRepair));

                var btnList = new Il2CppSystem.Collections.Generic.List<Button>();
                btnList.Add(btn);
                bp.ShowButtons(_tipAnchorRt, btnList);
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogError("[TitanInspectionPanelUI] HandlePartClicked 异常: " + ex.Message);
            }
        }

        private static void RefreshVisualIfNeeded(TitanMechAttachment mech, bool force)
        {
            if (mech == null) return;
            var lo = mech.Loadout ?? new TitanLoadoutState();

            float maxHp = Mathf.Max(1f, mech.MaxHullHp);
            int hpBucket = mech.IsArmorDisabled ? 0 : Mathf.Clamp(Mathf.RoundToInt(mech.CurrentHullHp * 100f / maxHp), 0, 100);
            int fuelBucket = Mathf.Clamp(Mathf.RoundToInt(mech.ReactorFuelRatio * 100f), 0, 100);
            int energyBucket = Mathf.Clamp(Mathf.RoundToInt(mech.CoreEnergy * 100f / Mathf.Max(1f, mech.MaxCoreEnergy)), 0, 100);

            string fp =
                $"{lo.TorsoId}|{lo.RightArmId}|{lo.LeftShoulderId}|{lo.LegsId}|{lo.CoreId}|" +
                $"{lo.LiveryId}|{lo.CustomThemeId}|{lo.PaintUid}|" +
                $"{hpBucket}|{fuelBucket}|{energyBucket}|" +
                $"{(mech.IsArmorDisabled ? 1 : 0)}{(mech.IsEngineRunning ? 1 : 0)}{(mech.IsHeadlightsOn() ? 1 : 0)}|" +
                $"{(int)_hoverPart}|{lo.AmmoRack.Count}";

            if (!force && string.Equals(fp, _lastFingerprint, StringComparison.Ordinal))
                return;

            _lastFingerprint = fp;
            if (_boundPanel != null)
                ApplyMechDescriptionText(_boundPanel, mech);

            StateColorSet armorCol = ResolveArmorStateColor(mech);
            RenderBlueprintToBuffer(
                lo,
                armorCol, armorCol, armorCol, armorCol, armorCol, armorCol,
                mech.IsEngineRunning && !mech.IsFuelDepleted && !mech.IsArmorDisabled,
                mech.IsHeadlightsOn() && !mech.IsArmorDisabled,
                _hoverPart, DiagPart.None);

            UploadBufferToTexture();
        }

        private static StateColorSet ResolveArmorStateColor(TitanMechAttachment mech)
        {
            float ratio = Mathf.Clamp01(mech.CurrentHullHp / Mathf.Max(1f, mech.MaxHullHp));
            if (mech.IsArmorDisabled || ratio <= 0.01f) return ColDead;
            if (ratio >= 0.70f) return ColGood;
            if (ratio >= 0.35f) return ColWarn;
            return ColCrit;
        }

        // =====================================================================
        // 纯像素光栅核心（144 × 176）—— 极简废土工业诊断蓝图风格
        // =====================================================================

        private static void EnsureDiagTextureInitialized()
        {
            int len = CanvasW * CanvasH;
            if (_pixels == null || _pixels.Length != len) _pixels = new Color32[len];
            if (_ilPixels == null || _ilPixels.Length != len) _ilPixels = new Il2CppStructArray<Color32>(len);
            if (_partMask == null || _partMask.Length != len) _partMask = new byte[len];
            if (_strokeSrcMask == null || _strokeSrcMask.Length != len) _strokeSrcMask = new byte[len];

            if (_diagTex == null)
            {
                _diagTex = new Texture2D(CanvasW, CanvasH, TextureFormat.RGBA32, false);
                _diagTex.hideFlags = HideFlags.HideAndDontSave;
                _diagTex.filterMode = FilterMode.Point;
                _diagTex.wrapMode = TextureWrapMode.Clamp;
            }
        }

        private static void UploadBufferToTexture()
        {
            EnsureDiagTextureInitialized();
            if (_pixels == null || _ilPixels == null || _diagTex == null) return;
            _pixels.AsSpan().CopyTo(_ilPixels.AsSpan());
            _diagTex.SetPixels32(_ilPixels);
            _diagTex.Apply(false, false);
        }

        internal static void RenderBlueprintToBuffer(
            TitanLoadoutState lo,
            StateColorSet torsoCol,
            StateColorSet rightCol,
            StateColorSet leftCol,
            StateColorSet legsCol,
            StateColorSet coreCol,
            StateColorSet lampCol,
            bool engineRunning,
            bool lampOn,
            DiagPart hoverPart,
            DiagPart selectedPart)
        {
            EnsureDiagTextureInitialized();
            Array.Clear(_pixels, 0, _pixels.Length);
            Array.Clear(_partMask, 0, _partMask.Length);
            for (int i = 0; i < _partBounds.Length; i++)
                _partBounds[i] = default;

            string torsoId = lo?.TorsoId ?? "torso_standard";
            string rightId = lo?.RightArmId ?? "";
            string leftId = lo?.LeftShoulderId ?? "";
            string legsId = lo?.LegsId ?? "legs_hydraulic";
            string coreId = lo?.CoreId ?? "core_diesel";

            // 1. 底层灰色机械骨架与联动导轨（无掩码，不遮挡鼠标点击各模块）
            DrawMechanicalSkeleton(torsoId, rightId, leftId, legsId, coreId);

            // 2. 下肢底盘 (Legs)
            DrawLegsModule(legsId, legsCol, hoverPart == DiagPart.Legs);

            // 3. 背部动力炉心 (Core)
            DrawCoreModule(coreId, coreCol, engineRunning, hoverPart == DiagPart.Core);

            // 4. 躯干主座舱 (Torso) + 胸口探照灯 (Headlights)
            DrawTorsoModule(torsoId, torsoCol, hoverPart == DiagPart.Torso);
            DrawChestHeadlights(torsoId, lampCol, lampOn, hoverPart == DiagPart.Headlights);

            // 5. 左肩战术挂点 (LeftShoulder)
            DrawLeftShoulderModule(leftId, leftCol, hoverPart == DiagPart.LeftShoulder);

            // 6. 右臂主武器 (RightArm)
            DrawRightArmModule(rightId, rightCol, hoverPart == DiagPart.RightArm);

            // 7. 悬停白色像素外轮廓
            if (hoverPart != DiagPart.None)
                ApplyOutlineForPart((byte)hoverPart, ColHoverOutline);
        }

        private static void DrawMechanicalSkeleton(string torsoId, string rightId, string leftId, string legsId, string coreId)
        {
            // 背部炉心 -> 躯干双高压动力导管（拉出清晰呼吸间隙）
            FillRect(56, 121, 60, 140, ColSkeleton, DiagPart.None);
            FillRect(84, 121, 88, 140, ColSkeleton, DiagPart.None);
            FillRect(57, 125, 59, 137, ColSkeletonDark, DiagPart.None);
            FillRect(85, 125, 87, 137, ColSkeletonDark, DiagPart.None);

            // 左肩横梁挂架
            int leftAnchorX = torsoId == "torso_fortress" ? 37 : (torsoId == "torso_recon" ? 46 : 42);
            FillRect(26, 102, leftAnchorX + 1, 107, ColSkeleton, DiagPart.None);
            FillRect(31, 103, 35, 106, ColSkeletonDark, DiagPart.None);

            // 右肩手臂主枢轴连杆
            int rightAnchorX = torsoId == "torso_fortress" ? 107 : (torsoId == "torso_recon" ? 98 : 102);
            FillRect(rightAnchorX - 1, 101, 117, 108, ColSkeleton, DiagPart.None);
            FillRect(108, 103, 113, 106, ColSkeletonDark, DiagPart.None);

            // 中央腰脊柱 -> 骨盆驱动桥
            FillRect(68, 69, 76, 82, ColSkeleton, DiagPart.None);
            FillRect(70, 72, 74, 78, ColSkeletonDark, DiagPart.None);
            FillRect(48, 64, 96, 70, ColSkeleton, DiagPart.None);
            FillRect(63, 65, 81, 69, ColSkeletonDark, DiagPart.None);

            // 双腿关节内置承重传动杆
            if (legsId == "legs_tracked")
            {
                FillRect(44, 53, 56, 59, ColSkeleton, DiagPart.None);
                FillRect(88, 53, 100, 59, ColSkeleton, DiagPart.None);
                FillRect(52, 29, 92, 34, ColSkeleton, DiagPart.None);
                FillRect(68, 28, 76, 35, ColSkeletonDark, DiagPart.None);
            }
            else if (legsId == "legs_thruster")
            {
                DrawThickLine(53, 65, 42, 46, 4, ColSkeleton, DiagPart.None);
                DrawThickLine(91, 65, 102, 46, 4, ColSkeleton, DiagPart.None);
                DrawThickLine(42, 46, 49, 19, 3, ColSkeleton, DiagPart.None);
                DrawThickLine(102, 46, 95, 19, 3, ColSkeleton, DiagPart.None);
            }
            else
            {
                FillRect(51, 35, 57, 65, ColSkeleton, DiagPart.None);
                FillRect(87, 35, 93, 65, ColSkeleton, DiagPart.None);
                FillRect(50, 14, 58, 36, ColSkeleton, DiagPart.None);
                FillRect(86, 14, 94, 36, ColSkeleton, DiagPart.None);
            }
        }

        private static void DrawCoreModule(string coreId, StateColorSet col, bool engineRunning, bool hovered)
        {
            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 dark = col.Inner;

            if (coreId == "core_fusion")
            {
                // 两侧聚变散热翼片 (左右各两块斜翼，上抬 y:138..169 留出腰部呼吸缝)
                FillRect(35, 143, 47, 150, main, DiagPart.Core);
                FillRect(35, 154, 47, 161, main, DiagPart.Core);
                FillRect(37, 145, 45, 148, dark, DiagPart.Core);
                FillRect(37, 156, 45, 159, dark, DiagPart.Core);

                FillRect(97, 143, 109, 150, main, DiagPart.Core);
                FillRect(97, 154, 109, 161, main, DiagPart.Core);
                FillRect(99, 145, 107, 148, dark, DiagPart.Core);
                FillRect(99, 156, 107, 159, dark, DiagPart.Core);

                // 八角磁约束中心反应舱
                FillBevelRect(50, 138, 94, 169, 5, main, DiagPart.Core);
                FillCircle(72, 153, 10, dark, DiagPart.Core);
                Color32 coreEye = engineRunning ? ColStandbyAccent : ColSkeletonDark;
                FillCircle(72, 153, 5, coreEye, DiagPart.Core);
                FillRect(70, 138, 74, 143, ColSkeletonDark, DiagPart.Core);
                FillRect(70, 164, 74, 169, ColSkeletonDark, DiagPart.Core);
            }
            else if (coreId == "core_autoloader")
            {
                // 左右双联加宽大型圆形供弹仓 + 中央纳米维修桥（上抬至 y:139..168）
                FillBevelRect(36, 139, 56, 166, 4, main, DiagPart.Core);
                FillBevelRect(88, 139, 108, 166, 4, main, DiagPart.Core);
                FillCircle(46, 152, 6, dark, DiagPart.Core);
                FillCircle(98, 152, 6, dark, DiagPart.Core);
                FillRect(44, 150, 48, 154, main, DiagPart.Core);
                FillRect(96, 150, 100, 154, main, DiagPart.Core);

                // 中央纳米自修主机箱
                FillBevelRect(58, 140, 86, 168, 3, main, DiagPart.Core);
                FillRect(62, 144, 82, 164, dark, DiagPart.Core);
                Color32 crossCol = engineRunning ? main : ColSkeleton;
                FillRect(70, 147, 74, 161, crossCol, DiagPart.Core);
                FillRect(65, 151, 79, 157, crossCol, DiagPart.Core);
            }
            else
            {
                // 制式双涡轮柴电核心：宽箱体 + 左右双高耸排气管大烟囱
                FillRect(38, 143, 46, 170, ColSkeleton, DiagPart.Core);
                FillRect(35, 167, 44, 173, main, DiagPart.Core);
                FillRect(40, 147, 44, 164, dark, DiagPart.Core);

                FillRect(98, 143, 106, 170, ColSkeleton, DiagPart.Core);
                FillRect(100, 167, 109, 173, main, DiagPart.Core);
                FillRect(100, 147, 104, 164, dark, DiagPart.Core);

                FillBevelRect(48, 138, 96, 165, 3, main, DiagPart.Core);
                FillRect(54, 154, 90, 158, dark, DiagPart.Core);
                FillRect(54, 145, 90, 149, dark, DiagPart.Core);
                Color32 statusDot = engineRunning ? main : ColSkeletonDark;
                FillRect(69, 141, 75, 162, statusDot, DiagPart.Core);
                FillRect(70, 150, 74, 153, ColSkeletonDark, DiagPart.Core);
            }
        }

        private static void DrawTorsoModule(string torsoId, StateColorSet col, bool hovered)
        {
            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 dark = col.Inner;

            if (torsoId == "torso_fortress")
            {
                // 超宽双层重装斜肩护盾
                FillBevelRect(36, 94, 47, 127, 3, main, DiagPart.Torso);
                FillBevelRect(97, 94, 108, 127, 3, main, DiagPart.Torso);
                FillRect(39, 100, 44, 121, dark, DiagPart.Torso);
                FillRect(100, 100, 105, 121, dark, DiagPart.Torso);

                // 超厚实爆反装甲方正胸膛
                FillBevelRect(46, 78, 98, 126, 4, main, DiagPart.Torso);
                // 顶部防滚横梁
                FillRect(56, 126, 88, 131, main, DiagPart.Torso);
                FillRect(60, 127, 84, 129, dark, DiagPart.Torso);

                // 3x2 爆反装甲独立反应块暗线格纹
                FillRect(49, 111, 95, 113, dark, DiagPart.Torso);
                FillRect(49, 98, 95, 100, dark, DiagPart.Torso);
                FillRect(64, 99, 66, 122, dark, DiagPart.Torso);
                FillRect(78, 99, 80, 122, dark, DiagPart.Torso);

                // 中央窄缝观测窗
                FillRect(62, 115, 82, 120, dark, DiagPart.Torso);
            }
            else if (torsoId == "torso_recon")
            {
                // 顶部宽阔“猎坦”相控阵雷达横梁天线（与背部核芯完全错开不撞边）
                FillRect(68, 118, 76, 124, ColSkeleton, DiagPart.Torso);
                FillBevelRect(40, 123, 104, 130, 2, main, DiagPart.Torso);
                FillRect(45, 125, 99, 128, dark, DiagPart.Torso);
                // 左右两侧短雷达侧耳尖刺（y=130..135 不遮挡背部炉心）
                FillRect(42, 130, 45, 135, ColSkeleton, DiagPart.Torso);
                FillRect(99, 130, 102, 135, ColSkeleton, DiagPart.Torso);

                // 窄肩敏捷收腰流线棱角座舱
                FillTrapezoid(46, 98, 119, 52, 92, 80, main, DiagPart.Torso);
                // 前凸菱形核心雷达玻璃窗
                FillTrapezoid(56, 88, 113, 62, 82, 102, dark, DiagPart.Torso);
                // 收腰下腹肋条
                FillRect(59, 84, 85, 88, dark, DiagPart.Torso);
                FillRect(62, 91, 82, 94, dark, DiagPart.Torso);
            }
            else
            {
                // 制式楔形重装座舱：顶部双护栏突耳 + 倒梯形重甲
                FillRect(49, 124, 57, 130, main, DiagPart.Torso);
                FillRect(87, 124, 95, 130, main, DiagPart.Torso);

                // 方形护肩垫
                FillBevelRect(40, 102, 50, 122, 2, main, DiagPart.Torso);
                FillBevelRect(94, 102, 104, 122, 2, main, DiagPart.Torso);

                // 楔形主胸甲
                FillTrapezoid(47, 97, 124, 52, 92, 79, main, DiagPart.Torso);
                // 顶盖检修舱板
                FillRect(60, 118, 84, 123, dark, DiagPart.Torso);
                // 驾驶视窗长条
                FillRect(55, 107, 89, 113, dark, DiagPart.Torso);
                // 腰甲分隔槽
                FillRect(57, 83, 87, 86, dark, DiagPart.Torso);
            }
        }

        private static void DrawChestHeadlights(string torsoId, StateColorSet col, bool lampOn, bool hovered)
        {
            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 core = hovered ? col.Hover : (lampOn ? new Color32(214, 255, 152, 255) : col.Inner);

            int lx0 = 49, rx0 = 86, y0 = 91;
            if (torsoId == "torso_fortress")
            {
                lx0 = 46; rx0 = 89; y0 = 87;
            }
            else if (torsoId == "torso_recon")
            {
                lx0 = 52; rx0 = 83; y0 = 93;
            }

            // 1px 暗槽抠出灯位，极似原版小车车头双椭圆灯！
            FillRect(lx0 - 1, y0 - 1, lx0 + 10, y0 + 7, ColSkeletonDark, DiagPart.Headlights);
            FillBevelRect(lx0, y0, lx0 + 9, y0 + 6, 1, main, DiagPart.Headlights);
            FillRect(lx0 + 2, y0 + 2, lx0 + 7, y0 + 4, core, DiagPart.Headlights);

            FillRect(rx0 - 1, y0 - 1, rx0 + 10, y0 + 7, ColSkeletonDark, DiagPart.Headlights);
            FillBevelRect(rx0, y0, rx0 + 9, y0 + 6, 1, main, DiagPart.Headlights);
            FillRect(rx0 + 2, y0 + 2, rx0 + 7, y0 + 4, core, DiagPart.Headlights);
        }

        private static void DrawLeftShoulderModule(string leftId, StateColorSet col, bool hovered)
        {
            if (string.IsNullOrEmpty(leftId))
            {
                DrawDashedEmptySlot(7, 82, 31, 122, DiagPart.LeftShoulder, hovered);
                return;
            }

            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 dark = col.Inner;

            if (leftId == "left_acid_mortar")
            {
                // 四联阶梯式强酸迫击炮管阵列（每管留出 2px 暗隔，辨识度拉满）
                FillRect(7, 96, 30, 102, dark, DiagPart.LeftShoulder);
                for (int i = 0; i < 4; i++)
                {
                    int bx = 5 + i * 7;
                    int topY = 128 - i * 3;
                    int botY = 98 - i * 1;
                    FillRect(bx, botY, bx + 4, topY, main, DiagPart.LeftShoulder);
                    FillRect(bx + 1, topY - 4, bx + 3, topY - 1, dark, DiagPart.LeftShoulder);
                }
                // 下方横置加压酸液贮罐
                FillBevelRect(8, 77, 29, 93, 3, main, DiagPart.LeftShoulder);
                FillRect(13, 79, 16, 91, dark, DiagPart.LeftShoulder);
                FillRect(21, 79, 24, 91, dark, DiagPart.LeftShoulder);
            }
            else if (leftId == "left_emp_shield")
            {
                // 盾顶尖刺特斯拉磁暴线圈塔
                FillRect(16, 120, 20, 134, ColSkeleton, DiagPart.LeftShoulder);
                FillRect(13, 124, 23, 126, main, DiagPart.LeftShoulder);
                FillRect(14, 129, 22, 131, main, DiagPart.LeftShoulder);
                FillCircle(18, 136, 3, hovered ? ColHoverOutline : main, DiagPart.LeftShoulder);

                // 高耸重型大盾主体
                FillBevelRect(6, 74, 30, 121, 4, main, DiagPart.LeftShoulder);
                FillRect(10, 80, 26, 115, dark, DiagPart.LeftShoulder);
                // 盾面能量芯柱与十字格框
                FillRect(16, 83, 20, 112, main, DiagPart.LeftShoulder);
                FillRect(12, 96, 24, 100, main, DiagPart.LeftShoulder);
            }
            else if (leftId == "left_swarm")
            {
                // 12 联“蜂群”密集微型制导飞弹蜂巢 (4列 x 3行)
                FillBevelRect(5, 88, 33, 125, 3, main, DiagPart.LeftShoulder);
                FillRect(8, 121, 30, 123, dark, DiagPart.LeftShoulder);
                for (int row = 0; row < 3; row++)
                {
                    int py = 92 + row * 9;
                    for (int c = 0; c < 4; c++)
                    {
                        int px = 8 + c * 6;
                        FillRect(px, py, px + 4, py + 6, dark, DiagPart.LeftShoulder);
                        SetPixel(px + 2, py + 3, main, DiagPart.LeftShoulder);
                    }
                }
                // 下部托架
                FillRect(13, 78, 25, 87, ColSkeleton, DiagPart.LeftShoulder);
            }
            else
            {
                // 六联装高爆榴弹巢 (3列 x 2行) + 三指机械盾爪
                FillBevelRect(6, 97, 32, 124, 2, main, DiagPart.LeftShoulder);
                for (int row = 0; row < 2; row++)
                {
                    int py = 101 + row * 10;
                    for (int c = 0; c < 3; c++)
                    {
                        int px = 9 + c * 7;
                        FillRect(px, py, px + 5, py + 7, dark, DiagPart.LeftShoulder);
                    }
                }
                // 下方盾爪掌座与三趾爪
                FillRect(12, 86, 26, 95, main, DiagPart.LeftShoulder);
                FillRect(10, 75, 14, 86, main, DiagPart.LeftShoulder);
                FillRect(17, 73, 21, 86, main, DiagPart.LeftShoulder);
                FillRect(24, 75, 28, 86, main, DiagPart.LeftShoulder);
            }
        }

        private static void DrawRightArmModule(string rightId, StateColorSet col, bool hovered)
        {
            if (string.IsNullOrEmpty(rightId))
            {
                DrawDashedEmptySlot(113, 82, 137, 122, DiagPart.RightArm, hovered);
                return;
            }

            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 dark = col.Inner;

            if (rightId == "arm_railgun")
            {
                // 105mm 超长电磁重炮：宽大尾部储能电容匣 + 长双轨镂空导轨炮管
                FillBevelRect(111, 88, 138, 122, 3, main, DiagPart.RightArm);
                for (int i = 0; i < 3; i++)
                    FillRect(115 + i * 7, 94, 119 + i * 7, 116, dark, DiagPart.RightArm);

                // 炮尾箍环
                FillRect(114, 81, 135, 88, main, DiagPart.RightArm);
                // 双轨长炮管一直探到 y=34（中间镂空槽清晰帅气）
                FillRect(115, 36, 121, 82, main, DiagPart.RightArm);
                FillRect(128, 36, 134, 82, main, DiagPart.RightArm);
                FillRect(121, 56, 128, 60, dark, DiagPart.RightArm); // 中段加速磁圈桥
                FillRect(121, 34, 128, 39, ColSkeletonDark, DiagPart.RightArm);
            }
            else if (rightId == "arm_flamer")
            {
                // “炼狱”双联喷火炮：双立式压力燃油瓶 + 双粗口喷火管
                FillBevelRect(111, 91, 122, 121, 3, main, DiagPart.RightArm);
                FillBevelRect(126, 91, 137, 121, 3, main, DiagPart.RightArm);
                FillRect(114, 102, 119, 112, dark, DiagPart.RightArm);
                FillRect(129, 102, 134, 112, dark, DiagPart.RightArm);

                FillRect(113, 83, 135, 90, main, DiagPart.RightArm);
                // 双喷管（中间留 2px 缝分离双筒）
                FillRect(113, 52, 121, 83, main, DiagPart.RightArm);
                FillRect(127, 52, 135, 83, main, DiagPart.RightArm);
                // 防护穿孔暗槽
                for (int y = 58; y <= 76; y += 6)
                {
                    FillRect(115, y, 119, y + 3, dark, DiagPart.RightArm);
                    FillRect(129, y, 133, y + 3, dark, DiagPart.RightArm);
                }
                // 枪口细小深灰点火钩
                FillRect(122, 48, 126, 53, ColSkeletonDark, DiagPart.RightArm);
                FillRect(123, 47, 125, 50, ColSkeleton, DiagPart.RightArm);
            }
            else if (rightId == "arm_blade")
            {
                // “赤电”高频链锯巨刃：驱动电机护手 + 宽刃带锯齿锯条
                FillBevelRect(112, 92, 135, 119, 3, main, DiagPart.RightArm);
                FillCircle(123, 106, 6, dark, DiagPart.RightArm);

                // 剑刃主体
                FillRect(116, 40, 128, 92, main, DiagPart.RightArm);
                FillTrapezoid(116, 128, 40, 120, 124, 31, main, DiagPart.RightArm);
                // 居中灼热能量导槽
                FillRect(120, 44, 124, 88, dark, DiagPart.RightArm);
                // 右侧一列尖锐锯齿 + 左侧补齿
                for (int y = 44; y <= 88; y += 7)
                {
                    FillRect(128, y, 133, y + 4, main, DiagPart.RightArm);
                    FillRect(113, y + 2, 116, y + 5, main, DiagPart.RightArm);
                }
            }
            else
            {
                // 30mm 六管火神机炮：供弹匣 + 旋转电机 + 三列平行加特林长炮管束
                FillBevelRect(112, 89, 137, 119, 3, main, DiagPart.RightArm);
                FillRect(116, 98, 133, 112, dark, DiagPart.RightArm);

                // 三道并行长管
                FillRect(115, 42, 119, 89, main, DiagPart.RightArm);
                FillRect(122, 42, 126, 89, main, DiagPart.RightArm);
                FillRect(129, 42, 133, 89, main, DiagPart.RightArm);
                // 两道加厚旋转固定箍环
                FillRect(113, 72, 135, 78, dark, DiagPart.RightArm);
                FillRect(113, 52, 135, 58, dark, DiagPart.RightArm);
                FillRect(114, 73, 134, 77, main, DiagPart.RightArm);
                FillRect(114, 53, 134, 57, main, DiagPart.RightArm);
            }
        }

        private static void DrawLegsModule(string legsId, StateColorSet col, bool hovered)
        {
            Color32 main = hovered ? col.Hover : col.Fill;
            Color32 dark = col.Inner;

            if (legsId == "legs_tracked")
            {
                // “巨犀”重装坦克双履带底盘（左、右履带总成 + 4组负重轮暗孔）
                for (int side = 0; side < 2; side++)
                {
                    int x0 = side == 0 ? 34 : 86;
                    int x1 = side == 0 ? 58 : 110;
                    FillBevelRect(x0, 12, x1, 61, 4, main, DiagPart.Legs);
                    // 履带内侧压槽与 4 个圆负重轮暗孔
                    FillRect(x0 + 3, 15, x1 - 3, 58, dark, DiagPart.Legs);
                    for (int w = 0; w < 4; w++)
                    {
                        int wy = 20 + w * 11;
                        FillCircle((x0 + x1) / 2, wy, 4, main, DiagPart.Legs);
                        SetPixel((x0 + x1) / 2, wy, dark, DiagPart.Legs);
                    }
                    // 外侧清晰履带齿块
                    for (int ty = 14; ty <= 57; ty += 5)
                    {
                        int notchX0 = side == 0 ? x0 - 2 : x1;
                        FillRect(notchX0, ty, notchX0 + 2, ty + 3, main, DiagPart.Legs);
                    }
                }
                // 中央连接裙板
                FillRect(58, 42, 86, 58, main, DiagPart.Legs);
                FillRect(63, 45, 81, 55, dark, DiagPart.Legs);
            }
            else if (legsId == "legs_thruster")
            {
                // “白隼”矢量喷射逆足：饱满逆关节折角 + 双外挂矢量推进翼 + 尖锐双趾
                for (int side = 0; side < 2; side++)
                {
                    int s = side == 0 ? -1 : 1;
                    int cx = 72 + s * 22;

                    // 倾斜外展装甲大腿
                    DrawThickLine(72 + s * 16, 65, 72 + s * 29, 46, 6, main, DiagPart.Legs);
                    DrawThickLine(72 + s * 16, 63, 72 + s * 27, 48, 2, dark, DiagPart.Legs);
                    // 反关节膝盘与外挂矢量推进翼喷口
                    FillCircle(72 + s * 29, 44, 5, main, DiagPart.Legs);
                    FillCircle(72 + s * 29, 44, 2, dark, DiagPart.Legs);
                    int jetX0 = side == 0 ? 31 : 102;
                    FillBevelRect(jetX0, 26, jetX0 + 11, 47, 2, main, DiagPart.Legs);
                    FillRect(jetX0 + 2, 23, jetX0 + 9, 31, dark, DiagPart.Legs);

                    // 向内收束小腿
                    DrawThickLine(72 + s * 28, 42, 72 + s * 21, 18, 5, main, DiagPart.Legs);

                    // 敏捷双趾尖爪
                    int fx = 72 + s * 21;
                    FillRect(fx - 8, 13, fx + 8, 19, main, DiagPart.Legs);
                    FillRect(fx - 9, 8, fx - 2, 14, main, DiagPart.Legs);
                    FillRect(fx + 2, 8, fx + 9, 14, main, DiagPart.Legs);
                    FillRect(cx - 2, 15, cx + 2, 17, dark, DiagPart.Legs);
                }
            }
            else
            {
                // 制式液压双足：宽大腿甲 + 圆膝轴 + 厚小腿甲 + 三趾攻城爪
                for (int side = 0; side < 2; side++)
                {
                    int cx = side == 0 ? 52 : 92;
                    // 大腿
                    FillBevelRect(cx - 10, 44, cx + 10, 65, 2, main, DiagPart.Legs);
                    FillRect(cx - 6, 49, cx + 6, 61, dark, DiagPart.Legs);
                    // 膝关节圆盘
                    FillCircle(cx, 40, 7, main, DiagPart.Legs);
                    FillCircle(cx, 40, 3, dark, DiagPart.Legs);
                    // 小腿
                    FillBevelRect(cx - 11, 19, cx + 11, 36, 2, main, DiagPart.Legs);
                    FillRect(cx - 6, 23, cx + 6, 32, dark, DiagPart.Legs);
                    // 三趾重爪
                    FillRect(cx - 12, 13, cx + 12, 19, main, DiagPart.Legs);
                    FillRect(cx - 13, 8, cx - 6, 14, main, DiagPart.Legs);
                    FillRect(cx - 3, 7, cx + 3, 14, main, DiagPart.Legs);
                    FillRect(cx + 6, 8, cx + 13, 14, main, DiagPart.Legs);
                }
            }
        }

        private static void DrawDashedEmptySlot(int x0, int y0, int x1, int y1, DiagPart part, bool hovered)
        {
            Color32 border = hovered ? ColHoverOutline : ColEmptyBorder;
            FillRect(x0 + 1, y0 + 1, x1 - 1, y1 - 1, ColEmptyFill, part);

            for (int x = x0; x <= x1; x++)
            {
                if (((x - x0) % 4) < 2)
                {
                    SetPixel(x, y0, border, part);
                    SetPixel(x, y1, border, part);
                }
            }
            for (int y = y0; y <= y1; y++)
            {
                if (((y - y0) % 4) < 2)
                {
                    SetPixel(x0, y, border, part);
                    SetPixel(x1, y, border, part);
                }
            }

            int mx = (x0 + x1) / 2;
            int my = (y0 + y1) / 2;
            FillRect(mx - 4, my, mx + 4, my + 1, border, part);
            FillRect(mx, my - 4, mx + 1, my + 4, border, part);
        }

        private static void ApplyOutlineForPart(byte partByte, Color32 outlineCol)
        {
            if (_partMask == null || _pixels == null || _strokeSrcMask == null) return;
            Buffer.BlockCopy(_partMask, 0, _strokeSrcMask, 0, _partMask.Length);

            for (int y = 0; y < CanvasH; y++)
            {
                int row = y * CanvasW;
                for (int x = 0; x < CanvasW; x++)
                {
                    int idx = row + x;
                    if (_strokeSrcMask[idx] == partByte) continue;

                    bool adj = false;
                    if (x > 0 && _strokeSrcMask[idx - 1] == partByte) adj = true;
                    else if (x + 1 < CanvasW && _strokeSrcMask[idx + 1] == partByte) adj = true;
                    else if (y > 0 && _strokeSrcMask[idx - CanvasW] == partByte) adj = true;
                    else if (y + 1 < CanvasH && _strokeSrcMask[idx + CanvasW] == partByte) adj = true;

                    if (adj)
                    {
                        _pixels[idx] = outlineCol;
                    }
                }
            }
        }

        private static void RecordPartBounds(DiagPart part, int x, int y)
        {
            if (part == DiagPart.None) return;
            ref PartPixelBounds b = ref _partBounds[(int)part];
            if (!b.Valid)
            {
                b.Valid = true;
                b.MinX = x; b.MaxX = x;
                b.MinY = y; b.MaxY = y;
            }
            else
            {
                if (x < b.MinX) b.MinX = x;
                if (x > b.MaxX) b.MaxX = x;
                if (y < b.MinY) b.MinY = y;
                if (y > b.MaxY) b.MaxY = y;
            }
        }

        private static void SetPixel(int x, int y, Color32 col, DiagPart part)
        {
            if (x < 0 || x >= CanvasW || y < 0 || y >= CanvasH) return;
            int idx = y * CanvasW + x;
            _pixels[idx] = col;
            if (part != DiagPart.None)
            {
                _partMask[idx] = (byte)part;
                RecordPartBounds(part, x, y);
            }
        }

        private static void FillRect(int x0, int y0, int x1, int y1, Color32 col, DiagPart part)
        {
            if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
            if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
            int cx0 = Math.Max(0, x0), cx1 = Math.Min(CanvasW - 1, x1);
            int cy0 = Math.Max(0, y0), cy1 = Math.Min(CanvasH - 1, y1);
            if (cx0 > cx1 || cy0 > cy1) return;

            for (int y = cy0; y <= cy1; y++)
            {
                for (int x = cx0; x <= cx1; x++)
                {
                    int idx = y * CanvasW + x;
                    _pixels[idx] = col;
                    if (part != DiagPart.None) _partMask[idx] = (byte)part;
                }
            }
            if (part != DiagPart.None)
            {
                RecordPartBounds(part, cx0, cy0);
                RecordPartBounds(part, cx1, cy1);
            }
        }

        private static void FillBevelRect(int x0, int y0, int x1, int y1, int bevel, Color32 col, DiagPart part)
        {
            if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
            if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int dx = Math.Min(x - x0, x1 - x);
                    int dy = Math.Min(y - y0, y1 - y);
                    if (dx + dy < bevel) continue;
                    SetPixel(x, y, col, part);
                }
            }
        }

        private static void FillTrapezoid(int topX0, int topX1, int topY, int botX0, int botX1, int botY, Color32 col, DiagPart part)
        {
            if (botY > topY) { int ty = topY; topY = botY; botY = ty; }
            int span = Math.Max(1, topY - botY);
            for (int y = botY; y <= topY; y++)
            {
                float t = (float)(y - botY) / span;
                int x0 = Mathf.RoundToInt(Mathf.Lerp(botX0, topX0, t));
                int x1 = Mathf.RoundToInt(Mathf.Lerp(botX1, topX1, t));
                FillRect(x0, y, x1, y, col, part);
            }
        }

        private static void FillCircle(int cx, int cy, int r, Color32 col, DiagPart part)
        {
            int r2 = r * r;
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy <= r2)
                        SetPixel(cx + dx, cy + dy, col, part);
                }
            }
        }

        private static void DrawThickLine(int x0, int y0, int x1, int y1, int halfThick, Color32 col, DiagPart part)
        {
            int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
            if (steps <= 0)
            {
                FillCircle(x0, y0, halfThick, col, part);
                return;
            }
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                FillCircle(px, py, Math.Max(1, halfThick / 2), col, part);
            }
        }
    }
}
