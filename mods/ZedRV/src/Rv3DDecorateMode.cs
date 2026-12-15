using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedRV
{
    internal static class Rv3DDecorateMode
    {
        private enum Mode { Place = 0, Move = 1, Dismantle = 2 }

        private static RvVehicleAttachment _targetRv;
        private static bool _active;
        private static Mode _mode = Mode.Place;
        private static int _selectedIdx;
        private static int _yawStep;
        private static int _catFilter; // 0=全套, 1=起居厨电, 2=储物工坊, 3=水电防御

        private static RvFurn3DInstance _ghostInst;
        private static int _ghostAttrId = -1;
        private static string _movingUid = "";
        private static RvCabin3DFurnitureItem _movingBackup;

        private static int _hoverZone;
        private static Vector2 _hoverBp;
        private static bool _hoverValid;
        private static string _hoverHint = "";
        private static string _hoverTargetUid = "";

        private static readonly List<LineRenderer> _gridLines = new List<LineRenderer>(48);
        private static GameObject _gridRoot;
        private static Material _lineMat;

        private static bool _stylesReady;
        private static Font _uiFont;
        private static Texture2D _bgTex;
        private static Texture2D _cardTex;
        private static Texture2D _btnTex;
        private static Texture2D _btnHiTex;
        private static Texture2D _rowTex;
        private static Texture2D _rowHoverTex;
        private static Texture2D _rowSelTex;
        private static Texture2D _tipBorderTex;
        private static Texture2D _tipBgTex;
        private static Texture2D _iconBgTex;
        private static Texture2D _dividerTex;
        private static GUIStyle _panelStyle;
        private static GUIStyle _cardStyle;
        private static GUIStyle _btnStyle;
        private static GUIStyle _btnHiStyle;
        private static GUIStyle _rowBtnStyle;
        private static GUIStyle _rowHoverBtnStyle;
        private static GUIStyle _rowSelBtnStyle;
        private static GUIStyle _titleStyle;
        private static GUIStyle _yawLabelStyle;
        private static GUIStyle _selTextStyle;
        private static GUIStyle _textStyle;
        private static GUIStyle _lackTextStyle;
        private static GUIStyle _mutedStyle;
        private static GUIStyle _pageLabelStyle;
        private static GUIStyle _tipBorderStyle;
        private static GUIStyle _tipBgStyle;
        private static GUIStyle _iconBgStyle;
        private static GUIStyle _dividerStyle;
        private static GUIStyle _tipTitleStyle;
        private static GUIStyle _tipBadgeStyle;
        private static GUIStyle _tipDescStyle;
        private static GUIStyle _tipSecHeaderStyle;
        private static GUIStyle _matOkStyle;
        private static GUIStyle _matOkRightStyle;
        private static GUIStyle _matLackStyle;
        private static GUIStyle _matLackRightStyle;
        private static readonly Dictionary<int, GUIStyle> _furnIconStyles = new Dictionary<int, GUIStyle>(20);
        private static Rect _sidebarRect = new Rect(900f, 90f, 356f, 560f);
        private static Rect _tooltipRect;
        private static Rect _sidebarPhysicalRect;
        private static Rect _tooltipPhysicalRect;

        private static bool _freeBuildFieldChecked;
        private static System.Reflection.FieldInfo _freeBuildField;

        internal static bool IsActive => _active && _targetRv != null;
        internal static bool IsRoofModeActive => IsActive && _targetRv.CabinCtrl != null && _targetRv.CabinCtrl.IsLocalOnRoofDeck;
        internal static bool IsActiveFor(Rv3DCabinController ctrl) => IsActive && _targetRv?.CabinCtrl == ctrl;
        internal static RvFurn3DInstance GetLiveGhostInstance() => _ghostInst;

        internal static bool IsScreenPointOverUI(Vector2 guiPos)
        {
            if (!IsActive) return false;
            return (_sidebarPhysicalRect.width > 0f && _sidebarPhysicalRect.Contains(guiPos)) ||
                   (_tooltipPhysicalRect.width > 0f && _tooltipPhysicalRect.Contains(guiPos));
        }

        private static int _openedFrame = -1;
        private static int _closedFrame = -1;
        private static float _lastToggleTime = -10f;
        internal static bool WasToggledThisFrame => Time.frameCount == _openedFrame || Time.frameCount == _closedFrame;
        internal static bool WasToggledRecently => WasToggledThisFrame || (Time.unscaledTime - _lastToggleTime) < 0.22f;

        private static bool IsDevFreeBuildEnabled()
        {
            if (!_freeBuildFieldChecked)
            {
                _freeBuildFieldChecked = true;
                try
                {
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var t = asms[i].GetType("ZedDevToolkit.DevCheatState", false);
                        if (t != null)
                        {
                            _freeBuildField = t.GetField("FreeBuild", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                            break;
                        }
                    }
                }
                catch { }
            }
            if (_freeBuildField == null) return false;
            try { return (bool)_freeBuildField.GetValue(null); } catch { return false; }
        }

        internal static void Open(RvVehicleAttachment rv)
        {
            if (rv == null || rv.CabinCtrl == null) return;
            try
            {
                var cons = ConstructionPanel._instance;
                if (cons != null && cons.built && cons.gameObject != null && cons.gameObject.activeInHierarchy)
                {
                    try { cons.ClosePanel(); } catch { }
                }
                var bp = BuildPanel._instance;
                if (bp != null && bp.gameObject != null && bp.gameObject.activeInHierarchy)
                {
                    try { bp.ClosePanel(); } catch { }
                }
            }
            catch { }
            _targetRv = rv;
            rv.FurnitureMgr?.FlushPendingSpawnsImmediately();
            _active = true;
            _openedFrame = Time.frameCount;
            _lastToggleTime = Time.unscaledTime;
            _mode = Mode.Place;
            _yawStep = 0;
            _movingUid = "";
            _movingBackup = null;
            if (rv.CabinCtrl.IsLocalOnRoofDeck)
            {
                _catFilter = 0;
                _page = 0;
                var specs = Rv3DMeshBuilder.GetAllFurn3DSpecs();
                if (specs != null)
                {
                    for (int i = 0; i < specs.Count; i++)
                    {
                        if (specs[i].AllowRoof)
                        {
                            _selectedIdx = i;
                            break;
                        }
                    }
                }
            }
            EnsureGhostForSelection();
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }
            RvManager.ShowToast(RvL10n.L(
                "进入房车 3D 装修模式！左键摆放 · [R] 旋转90° · [Esc/B] 退出",
                "進入房車 3D 裝修模式！左鍵擺放 · [R] 旋轉90° · [Esc/B] 退出",
                "Entered 3D Decorate Mode! Click to Place · [R] Rotate 90° · [Esc/B] Exit"), false);
        }

        internal static void Close()
        {
            if (!_active) return;
            _active = false;
            _closedFrame = Time.frameCount;
            _lastToggleTime = Time.unscaledTime;
            _movingUid = "";
            _movingBackup = null;
            _tooltipRect = default;
            _sidebarPhysicalRect = default;
            _tooltipPhysicalRect = default;
            DestroyGhost();
            HideGridLines();
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        private static void DestroyGhost()
        {
            if (_ghostInst != null)
            {
                _ghostInst.Dispose();
                _ghostInst = null;
            }
            _ghostAttrId = -1;
        }

        private static void HideGridLines()
        {
            if (_gridRoot != null && _gridRoot.activeSelf)
                _gridRoot.SetActive(false);
        }

        private static void EnsureGhostForSelection()
        {
            var specs = Rv3DMeshBuilder.GetAllFurn3DSpecs();
            if (specs == null || specs.Count == 0) return;
            _selectedIdx = Mathf.Clamp(_selectedIdx, 0, specs.Count - 1);
            int targetId = _mode == Mode.Move && _movingBackup != null
                ? _movingBackup.AttrId
                : (_mode == Mode.Place ? specs[_selectedIdx].Id : -1);

            if (targetId < 0)
            {
                DestroyGhost();
                return;
            }
            if (_ghostInst != null && _ghostAttrId == targetId) return;

            DestroyGhost();
            var rig = _targetRv?.Rig;
            if (rig == null) return;
            Transform parent = IsRoofModeActive ? rig.RoofDeckFurnitureRootTf : rig.FurnitureRootTf;
            int layer = rig.OrientTf != null ? rig.OrientTf.gameObject.layer : 19;
            Vector3? scaleOverride = (!IsRoofModeActive && Rv3DFurnitureManager.IsWallMountedAttrId(targetId))
                ? Rv3DFurnitureManager.GetWallMountBaseScale(targetId)
                : (Vector3?)null;
            _ghostInst = Rv3DMeshBuilder.SpawnFurniture3DInstance(targetId, parent, layer, isGhost: true, ghostValid: true, baseScaleOverride: scaleOverride);
            _ghostAttrId = targetId;
        }

        internal static void Tick()
        {
            if (!IsActive) return;
            if (_targetRv == null || _targetRv.CabinCtrl == null || !_targetRv.CabinCtrl.IsLocalInsideOrRoof)
            {
                Close();
                return;
            }

            if (Time.frameCount > _openedFrame &&
                (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab)))
            {
                Close();
                return;
            }

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.E))
                RotateSelection(+1);
            else if (Input.GetKeyDown(KeyCode.Q))
                RotateSelection(-1);

            UpdateGridOverlay();
            UpdateHoverRaycastAndGhost();
        }

        private static int _lastRotateFrame = -1;

        private static void RotateSelection(int deltaStep)
        {
            if (Time.frameCount == _lastRotateFrame) return;
            _lastRotateFrame = Time.frameCount;
            if (Rv3DFurnitureManager.IsWallMountedAttrId(_ghostAttrId))
            {
                RvManager.ShowToast(RvL10n.L("壁挂设备会自动旋转吸附到鼠标所指的车厢实心内壁上！", "壁掛設備會自動旋轉吸附到滑鼠所指的車廂實心內壁上！", "Wall-mounted fixtures auto-rotate to snap onto cabin walls!"), false);
                return;
            }
            _yawStep = ((_yawStep + deltaStep) % 4 + 4) % 4;
            _ghostInst?.SetYawStep(_yawStep);
            _targetRv?.Vehicle?.MarkVehicleVisualDirty(2);
        }

        private static void UpdateHoverRaycastAndGhost()
        {
            var ctrl = _targetRv.CabinCtrl;
            var meta = ctrl.GetMeta();
            var cam = Camera.main;
            if (cam == null) return;

            Vector3 mScreen = Input.mousePosition;
            Vector2 guiPos = new Vector2(mScreen.x, Screen.height - mScreen.y);
            bool overUi = _sidebarRect.Contains(guiPos);

            Vector3 mw = cam.ScreenToWorldPoint(new Vector3(mScreen.x, mScreen.y, Mathf.Abs(cam.transform.position.z)));
            float probeZ = ctrl.IsLocalOnRoofDeck
                ? (_targetRv.Kind == RvKind.HeavyExpandable ? 1.95f : meta.RoofDeckBounds.FloorZ)
                : meta.MainBounds.FloorZ;

            _hoverValid = false;
            _hoverTargetUid = "";
            _hoverHint = "";

            if (_mode == Mode.Dismantle || (_mode == Mode.Move && string.IsNullOrEmpty(_movingUid)))
            {
                _hoverZone = ctrl.IsLocalOnRoofDeck ? 3 : 0;
                FindHoveredFurnitureForEdit(new Vector2(mw.x, mw.y), ctrl.IsLocalOnRoofDeck, out var hitEntry);
                if (hitEntry != null)
                {
                    _hoverTargetUid = hitEntry.Data.Uid;
                    _hoverValid = true;
                    RvFurnitureSystem.TryGetAnyRvFurnitureMeta(hitEntry.Data.AttrId, out string nm, out _, out _, out _);
                    _hoverHint = _mode == Mode.Dismantle
                        ? RvL10n.L($"左键点击拆除回收：{nm}", $"左鍵點擊拆除回收：{nm}", $"Click to Dismantle: {nm}")
                        : RvL10n.L($"左键点击拿起搬移：{nm}", $"左鍵點擊拿起搬移：{nm}", $"Click to Move: {nm}");
                }
                else
                {
                    _hoverHint = RvL10n.L("把鼠标移到已安装的 3D 家具上", "把滑鼠移到已安裝的 3D 家具上", "Hover over an existing 3D furniture");
                }
            }
            else
            {
                EnsureGhostForSelection();
                int placeId = _ghostAttrId;
                bool isWallMount = Rv3DFurnitureManager.IsWallMountedAttrId(placeId);
                float hitProbeZ = (!ctrl.IsLocalOnRoofDeck && isWallMount)
                    ? probeZ + Rv3DFurnitureManager.GetWallMountZOffset(_targetRv.Kind, placeId) + 0.22f
                    : probeZ;

                if (ctrl.TryWorld2DToCabinBp(new Vector2(mw.x, mw.y), hitProbeZ, 0, out Vector3 bpHit))
                {
                    if (ctrl.IsLocalOnRoofDeck && _targetRv.Kind == RvKind.HeavyExpandable)
                    {
                        float exactRoofZ = ctrl.GetRoofFloorZAtBpY(bpHit.y);
                        if (Mathf.Abs(exactRoofZ - probeZ) > 0.01f &&
                            ctrl.TryWorld2DToCabinBp(new Vector2(mw.x, mw.y), exactRoofZ, 0, out Vector3 refinedHit))
                        {
                            bpHit = refinedHit;
                        }
                    }

                    // 判断落在哪个可行区域（先用原始命中坐标判定，确保鼠标拖入展开后的拓展舱不被网格吸附弹回主舱）
                    _hoverZone = ctrl.IsLocalOnRoofDeck ? 3 : 0;
                    if (!ctrl.IsLocalOnRoofDeck && meta.HasSlideOut && ctrl.IsSlideOutPhysicallyOpen)
                    {
                        if (meta.SlideOutLeftBounds != null &&
                            bpHit.x > meta.MainBounds.XMax - 0.04f &&
                            bpHit.y >= meta.SlideOutLeftBounds.YMin - 0.22f &&
                            bpHit.y <= meta.SlideOutLeftBounds.YMax + 0.22f)
                        {
                            _hoverZone = 1;
                        }
                        else if (meta.SlideOutRightBounds != null &&
                                 bpHit.x < meta.MainBounds.XMin + 0.04f &&
                                 bpHit.y >= meta.SlideOutRightBounds.YMin - 0.22f &&
                                 bpHit.y <= meta.SlideOutRightBounds.YMax + 0.22f)
                        {
                            _hoverZone = 2;
                        }
                    }

                    float floorZ = ctrl.IsLocalOnRoofDeck ? ctrl.GetRoofFloorZAtBpY(bpHit.y) : meta.MainBounds.FloorZ;

                    if (isWallMount && !ctrl.IsLocalOnRoofDeck)
                    {
                        bool isWideWallUnit = placeId != RvCatalogAndAssets.FURN_AMBER_SCONCE_ID;
                        if (Rv3DFurnitureManager.TrySnapToWallMount(
                                _targetRv.Kind,
                                ctrl.IsSlideOutPhysicallyOpen,
                                new Vector2(bpHit.x, bpHit.y),
                                0.78f,
                                out Vector2 snapBp,
                                out int snapYaw,
                                out int snapZone,
                                placeId))
                        {
                            _hoverBp = snapBp;
                            _hoverZone = snapZone;
                            _yawStep = snapYaw;
                            if (_targetRv.FurnitureMgr.CheckFurnitureOverlap(placeId, _hoverBp.x, _hoverBp.y, _yawStep, _hoverZone, _movingUid))
                            {
                                _hoverValid = false;
                                _hoverHint = isWideWallUnit
                                    ? RvL10n.L("此处高墙已有壁挂设备或空间不足！", "此處高牆已有壁掛設備或空間不足！", "Wall already occupied or too close to another wall unit!")
                                    : RvL10n.L("此处墙壁已有设备或距离过近！", "此處牆壁已有設備或距離過近！", "Too close to another wall fixture!");
                            }
                            else
                            {
                                _hoverValid = true;
                                _hoverHint = isWideWallUnit
                                    ? RvL10n.L("已高墙壁挂贴合实心内壁（左键挂墙 · 零地板占用）", "已高牆壁掛貼合實心內壁（左鍵掛牆 · 零地板佔用）", "Snapped to upper wall (Click to mount · Zero floor space)")
                                    : RvL10n.L("已贴合实心内壁（左键挂墙安装 · 不占地面）", "已貼合實心內壁（左鍵掛牆安裝 · 不佔地面）", "Snapped to cabin wall (Click to mount · No floor space used)");
                            }
                        }
                        else
                        {
                            _hoverBp = new Vector2(bpHit.x, bpHit.y);
                            _hoverValid = false;
                            _hoverHint = isWideWallUnit
                                ? RvL10n.L("请把鼠标移到足够宽的车厢实心高墙段上安装壁挂设备（自动避开门窗）", "請把滑鼠移到足夠寬的車廂實心高牆段上安裝壁掛設備（自動避開門窗）", "Aim at a wide solid cabin wall segment to mount this fixture (avoids doors/windows)")
                                : RvL10n.L("请把鼠标移到车厢实心内壁上安装壁挂设备（自动避开门窗）", "請把滑鼠移到車廂實心內壁上安裝壁掛設備（自動避開門窗）", "Aim at a solid interior cabin wall to mount the fixture");
                        }
                    }
                    else
                    {
                        float gridStep = (_hoverZone == 1 || _hoverZone == 2) ? 0.05f : 0.125f;
                        float snapX = Mathf.Round(bpHit.x / gridStep) * gridStep;
                        float snapY = Mathf.Round(bpHit.y / gridStep) * gridStep;
                        _hoverBp = new Vector2(snapX, snapY);
                        floorZ = ctrl.IsLocalOnRoofDeck ? ctrl.GetRoofFloorZAtBpY(_hoverBp.y) : meta.MainBounds.FloorZ;

                        if ((_hoverZone == 1 || _hoverZone == 2) &&
                            Rv3DMeshBuilder.TryGetFurn3DSpec(placeId, out var placeSpec))
                        {
                            RvBpRect zoneRect = _hoverZone == 1 ? meta.SlideOutLeftBounds : meta.SlideOutRightBounds;
                            if (zoneRect != null && zoneRect.ContainsPoint(bpHit.x, bpHit.y, -0.22f))
                            {
                                Vector2 pHe = placeSpec.GetHalfExtents(_yawStep);
                                if (pHe.x * 2f <= zoneRect.Width + 0.03f && pHe.y * 2f <= zoneRect.Length + 0.03f)
                                {
                                    float minCx = zoneRect.XMin + pHe.x;
                                    float maxCx = zoneRect.XMax - pHe.x;
                                    float minCy = zoneRect.YMin + pHe.y;
                                    float maxCy = zoneRect.YMax - pHe.y;
                                    _hoverBp = new Vector2(
                                        minCx <= maxCx ? Mathf.Clamp(_hoverBp.x, minCx, maxCx) : 0.5f * (zoneRect.XMin + zoneRect.XMax),
                                        minCy <= maxCy ? Mathf.Clamp(_hoverBp.y, minCy, maxCy) : 0.5f * (zoneRect.YMin + zoneRect.YMax));
                                }
                            }
                        }
                        _hoverValid = ValidatePlacement(placeId, _hoverBp, _yawStep, _hoverZone, _movingUid, out _hoverHint);
                    }

                    if (_ghostInst != null)
                    {
                        Transform targetParent = _targetRv.Rig.FurnitureRootTf;
                        float localX = _hoverBp.x;
                        float gZ = floorZ;
                        if (_hoverZone == 1 && _targetRv.Rig.SlideOutLeftTf != null)
                        {
                            targetParent = _targetRv.Rig.SlideOutLeftTf;
                            localX = _hoverBp.x - meta.SlideOutTravelX;
                            gZ = meta.SlideOutLeftBounds.FloorZ;
                        }
                        else if (_hoverZone == 2 && _targetRv.Rig.SlideOutRightTf != null)
                        {
                            targetParent = _targetRv.Rig.SlideOutRightTf;
                            localX = _hoverBp.x + meta.SlideOutTravelX;
                            gZ = meta.SlideOutRightBounds.FloorZ;
                        }
                        else if (_hoverZone == 3 && _targetRv.Rig.RoofDeckFurnitureRootTf != null)
                        {
                            targetParent = _targetRv.Rig.RoofDeckFurnitureRootTf;
                            gZ = ctrl.GetRoofFloorZAtBpY(_hoverBp.y);
                        }
                        if (isWallMount && _hoverZone != 3)
                            gZ += Rv3DFurnitureManager.GetWallMountZOffset(_targetRv.Kind, placeId);

                        if (_ghostInst.RootTf.parent != targetParent)
                            _ghostInst.RootTf.SetParent(targetParent, false);

                        _ghostInst.RootTf.localPosition = Rv3DMeshBuilder.MapPointBpToUnity(new Vector3(localX, _hoverBp.y, gZ));
                        _ghostInst.SetYawStep(_yawStep);
                        Rv3DMeshBuilder.UpdateGhostInstanceValidity(_ghostInst, _hoverValid);
                    }
                }
            }

            if (!overUi && Input.GetMouseButtonDown(1))
            {
                RotateSelection(+1);
            }

            if (!overUi && Input.GetMouseButtonDown(0))
            {
                HandleWorldClickAction();
            }
        }

        private static void FindHoveredFurnitureForEdit(Vector2 mouseWorld2D, bool roofActive, out Rv3DFurnitureManager.LiveFurnEntry found)
        {
            found = null;
            var mgr = _targetRv?.FurnitureMgr;
            var ctrl = _targetRv?.CabinCtrl;
            if (mgr == null || ctrl == null) return;

            var meta = ctrl.GetMeta();
            float curSlide = ctrl.SlideOutProgress;
            bool slideOpen = ctrl.IsSlideOutPhysicallyOpen;

            int bestPrio = int.MaxValue;
            float bestBoxDistSq = float.MaxValue;
            Rv3DFurnitureManager.LiveFurnEntry fallbackFound = null;
            float fallbackDistSq = 0.58f * 0.58f;

            for (int i = 0; i < mgr.Entries.Count; i++)
            {
                var e = mgr.Entries[i];
                if (e == null || e.Spec == null) continue;
                if (roofActive != (e.Data.Zone == 3)) continue;
                if ((e.Data.Zone == 1 || e.Data.Zone == 2) && !slideOpen) continue;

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

                Rv3DFurnitureManager.ComputeFurnitureWorld2DBounds(ctrl, _targetRv.Kind, e, drawBpX, floorZ, out Vector2 minW, out Vector2 maxW, out Vector2 centerW);
                float dSq = (mouseWorld2D - centerW).sqrMagnitude;
                bool inBox = mouseWorld2D.x >= minW.x - 0.08f && mouseWorld2D.x <= maxW.x + 0.08f &&
                             mouseWorld2D.y >= minW.y - 0.08f && mouseWorld2D.y <= maxW.y + 0.08f;

                int prio = e.Spec.Crossable ? 1 : 0;
                if (inBox)
                {
                    if (prio < bestPrio || (prio == bestPrio && dSq < bestBoxDistSq))
                    {
                        bestPrio = prio;
                        bestBoxDistSq = dSq;
                        found = e;
                    }
                }
                else if (dSq < fallbackDistSq)
                {
                    fallbackDistSq = dSq;
                    fallbackFound = e;
                }
            }

            if (found == null) found = fallbackFound;
        }

        private static bool TryGetSolarNoBuildRect(out float sxMin, out float sxMax, out float syMin, out float syMax)
        {
            sxMin = sxMax = syMin = syMax = 0f;
            if (_targetRv?.Record == null || !_targetRv.Record.HasSolarArray) return false;
            if (_targetRv.Kind == RvKind.HeavyExpandable)
            {
                sxMin = -1.05f;
                sxMax = +1.05f;
                syMin = -0.73f;
                syMax = +1.22f;
            }
            else
            {
                sxMin = -0.89f;
                sxMax = +0.89f;
                syMin = -0.02f;
                syMax = +1.59f;
            }
            return true;
        }

        private static bool ValidatePlacement(int attrId, Vector2 bp, int yawStep, int zone, string ignoreUid, out string reason)
        {
            reason = "";
            if (!Rv3DMeshBuilder.TryGetFurn3DSpec(attrId, out var spec)) return false;
            var ctrl = _targetRv.CabinCtrl;
            var meta = ctrl.GetMeta();
            Vector2 he = spec.GetHalfExtents(yawStep);

            if (ctrl.IsLocalOnRoofDeck && !spec.AllowRoof)
            {
                reason = RvL10n.L("此家具不能放在车顶露台，请回主车厢内摆放。", "此家具不能放在車頂露台，請回主車廂內擺放。", "Cannot place indoor furniture on Roof Deck.");
                return false;
            }
            if (!ctrl.IsLocalOnRoofDeck && spec.AllowRoof && !meta.MainBounds.ContainsPoint(bp.x, bp.y, 0.05f))
            {
                // 沙袋/探照灯也能摆在主舱外？其实允许放在车内或露台任意有效范围
            }

            RvBpRect rect = zone == 3 ? meta.RoofDeckBounds :
                (zone == 1 ? meta.SlideOutLeftBounds :
                (zone == 2 ? meta.SlideOutRightBounds : meta.MainBounds));
            if (rect == null)
            {
                reason = RvL10n.L("该拓展区尚未展开。", "該拓展區尚未展開。", "Slide-out zone is retracted.");
                return false;
            }

            if (bp.x - he.x < rect.XMin - 0.02f || bp.x + he.x > rect.XMax + 0.02f ||
                bp.y - he.y < rect.YMin - 0.02f || bp.y + he.y > rect.YMax + 0.02f)
            {
                if (zone == 1 || zone == 2)
                {
                    Vector2 altHe = spec.GetHalfExtents((yawStep + 1) % 4);
                    bool fitsRotated = (altHe.x * 2f <= rect.Width + 0.04f) && (altHe.y * 2f <= rect.Length + 0.04f);
                    bool currentTooWide = (he.x * 2f > rect.Width + 0.03f) || (he.y * 2f > rect.Length + 0.03f);
                    reason = (currentTooWide && fitsRotated)
                        ? RvL10n.L(
                            "此朝向略宽于拓展舱，请按 [R] 旋转 90° 贴窗摆放（收回时自动折叠不卡主舱）！",
                            "此朝向略寬於拓展艙，請按 [R] 旋轉 90° 貼窗擺放（收回時自動折疊不卡主艙）！",
                            "Too wide in this angle — press [R] to rotate 90° along the slide-out wall!")
                        : RvL10n.L(
                            "请向拓展舱地板内移动，勿压到液压伸缩接缝线！",
                            "請向拓展艙地板內移動，勿壓到液壓伸縮接縫線！",
                            "Stay clear of the hydraulic slide-out seam!");
                    return false;
                }
                reason = RvL10n.L("超出地板边界！", "超出地板邊界！", "Out of cabin floor bounds!");
                return false;
            }

            if (zone == 3 && TryGetSolarNoBuildRect(out float sxMin, out float sxMax, out float syMin, out float syMax))
            {
                if (bp.x + he.x > sxMin + 0.02f && bp.x - he.x < sxMax - 0.02f &&
                    bp.y + he.y > syMin + 0.02f && bp.y - he.y < syMax - 0.02f)
                {
                    reason = RvL10n.L("太阳能板区域可以行走，但不能摆放家具！", "太陽能板區域可以行走，但不能擺放家具！", "Walkable solar panel area — cannot place furniture here!");
                    return false;
                }
            }

            if (zone == 3 && _targetRv.Record != null && _targetRv.Record.HasRoofTurret && _targetRv.Rig != null)
            {
                Vector3 turBp = _targetRv.Rig.TurretMountBp;
                float closeX = Mathf.Clamp(turBp.x, bp.x - he.x, bp.x + he.x);
                float closeY = Mathf.Clamp(turBp.y, bp.y - he.y, bp.y + he.y);
                float dx = turBp.x - closeX;
                float dy = turBp.y - closeY;
                float minDist = RvRoofTurretSystem.GetRoofTurretCollisionRadiusBp(_targetRv.Kind) + 0.06f;
                if (dx * dx + dy * dy < minDist * minDist)
                {
                    reason = RvL10n.L("该位置与车顶机枪塔底座重叠！", "該位置與車頂機槍塔底座重疊！", "Overlaps roof turret base!");
                    return false;
                }
            }

            if (zone == 0 && !spec.Crossable)
            {
                if (Vector2.Distance(bp, new Vector2(meta.DoorInsideBp.x, meta.DoorInsideBp.y)) < Mathf.Max(he.x, he.y) + 0.24f)
                {
                    reason = RvL10n.L("请勿堵住入户车门通道！", "請勿堵住入戶車門通道！", "Do not block cabin entrance door!");
                    return false;
                }
                if (Vector2.Distance(bp, new Vector2(meta.CabPassageBp.x, meta.CabPassageBp.y)) < Mathf.Max(he.x, he.y) + 0.22f)
                {
                    reason = RvL10n.L("请勿堵住前往驾驶座的过道！", "請勿堵住前往駕駛座的過道！", "Do not block driver seat passage!");
                    return false;
                }
            }

            if (_targetRv.FurnitureMgr.CheckFurnitureOverlap(attrId, bp.x, bp.y, yawStep, zone, ignoreUid))
            {
                reason = RvL10n.L("与另一件 3D 家具重叠！", "與另一件 3D 家具重疊！", "Overlaps another 3D furniture piece!");
                return false;
            }

            reason = RvL10n.L("位置合法（左键放置 / R·Q·E·右键 旋转 90°）", "位置合法（左鍵放置 / R·Q·E·右鍵 旋轉 90°）", "Valid (Click to place / R,Q,E,RMB Rotate 90°)");
            return true;
        }

        private static void HandleWorldClickAction()
        {
            var player = GameController.instance?.playerCharacter;
            var mgr = _targetRv?.FurnitureMgr;
            if (player == null || mgr == null) return;

            if (_mode == Mode.Place)
            {
                if (!_hoverValid)
                {
                    RvManager.ShowToast(_hoverHint, true);
                    return;
                }
                if (!RvFurnitureSystem.TryGetAnyRvFurnitureMeta(_ghostAttrId, out string nm, out _, out var specs, out _))
                    return;

                bool freeBuild = IsDevFreeBuildEnabled();
                if (!freeBuild)
                {
                    var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                    if (!RvCatalogAndAssets.ConsumeIngredients(player.characterData, _targetRv.Vehicle?.vehicleData, ings))
                    {
                        RvManager.ShowToast(RvL10n.L($"材料不足，无法制造【{nm}】！", $"材料不足，無法製造【{nm}】！", $"Not enough materials for [{nm}]!"), true);
                        return;
                    }
                }

                var newItem = new RvCabin3DFurnitureItem
                {
                    Uid = Guid.NewGuid().ToString("N"),
                    AttrId = _ghostAttrId,
                    Zone = _hoverZone,
                    BpX = _hoverBp.x,
                    BpY = _hoverBp.y,
                    YawStep = _yawStep,
                    SwitchOn = true,
                    WaterLiters = 30f,
                };
                mgr.AddOrMoveFurniture(newItem, isNew: true);
                RvManager.ShowToast(RvL10n.L($"已摆放 3D 家具【{nm}】！", $"已擺放 3D 家具【{nm}】！", $"Placed 3D furniture [{nm}]!"), true);
            }
            else if (_mode == Mode.Move)
            {
                if (string.IsNullOrEmpty(_movingUid))
                {
                    if (!_hoverValid || string.IsNullOrEmpty(_hoverTargetUid)) return;
                    var ex = mgr.FindEntry(_hoverTargetUid);
                    if (ex == null) return;
                    _movingUid = ex.Data.Uid;
                    _movingBackup = ex.Data;
                    _yawStep = ex.Data.YawStep;
                    EnsureGhostForSelection();
                }
                else
                {
                    if (!_hoverValid)
                    {
                        RvManager.ShowToast(_hoverHint, true);
                        return;
                    }
                    _movingBackup.Zone = _hoverZone;
                    _movingBackup.BpX = _hoverBp.x;
                    _movingBackup.BpY = _hoverBp.y;
                    _movingBackup.YawStep = _yawStep;
                    mgr.AddOrMoveFurniture(_movingBackup, isNew: false);
                    _movingUid = "";
                    _movingBackup = null;
                    DestroyGhost();
                    RvManager.ShowToast(RvL10n.L("已成功搬移家具！", "已成功搬移家具！", "Furniture moved!"), true);
                }
            }
            else if (_mode == Mode.Dismantle)
            {
                if (!_hoverValid || string.IsNullOrEmpty(_hoverTargetUid)) return;
                var ex = mgr.FindEntry(_hoverTargetUid);
                if (ex == null) return;
                int aid = ex.Data.AttrId;
                bool wasUpgradedStation = Rv3DFurnitureManager.IsStationUpgraded(ex.Data);
                if (ZedRvDirectNet.IsClientOnly())
                {
                    bool sent = mgr.RequestClientDismantleFromHost(_hoverTargetUid, out string msg);
                    RvManager.ShowToast(msg, !sent);
                    return;
                }
                if (!mgr.RemoveFurniture(_hoverTargetUid, out string deny))
                {
                    RvManager.ShowToast(deny, true);
                    return;
                }
                RefundDismantledFurnitureMaterials(player, aid, wasUpgradedStation);
            }
        }

        internal static void OnHostApprovedClientDismantle(int attrId, bool wasUpgradedStation)
        {
            var player = GameController.instance?.playerCharacter;
            RefundDismantledFurnitureMaterials(player, attrId, wasUpgradedStation);
        }

        private static void RefundDismantledFurnitureMaterials(HumanCharacterController player, int aid, bool wasUpgradedStation)
        {
            if (RvFurnitureSystem.TryGetAnyRvFurnitureMeta(aid, out string nm, out _, out var specs, out _))
            {
                if (player != null && player.characterData != null)
                {
                    var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                    RvCatalogAndAssets.RefundHalfIngredients(player.characterData, player.transform.position, ings);
                    if (wasUpgradedStation)
                    {
                        var upgSpecs = aid == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                            ? RvFurnitureSystem.SpecsUpgradeWorkbench
                            : RvFurnitureSystem.SpecsUpgradeKitchen;
                        RvCatalogAndAssets.RefundHalfIngredients(player.characterData, player.transform.position, RvCatalogAndAssets.ResolveIngredients(upgSpecs));
                    }
                }
                RvManager.ShowToast(RvL10n.L($"已拆除【{nm}】并返还部分材料。", $"已拆除【{nm}】並返還部分材料。", $"Dismantled [{nm}] and refunded materials."), true);
            }
        }

        // ---------------------------------------------------------------------
        // Floor Grid Overlay using LineRenderer (Zero GUI.DrawTexture!)
        // ---------------------------------------------------------------------

        private static void UpdateGridOverlay()
        {
            if (_gridRoot == null)
            {
                _gridRoot = new GameObject("ZedRV_3DDecorGridRoot");
                _gridRoot.hideFlags = HideFlags.HideAndDontSave;
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _lineMat = sh != null ? new Material(sh) { hideFlags = HideFlags.HideAndDontSave } : null;
            }
            if (!_gridRoot.activeSelf) _gridRoot.SetActive(true);

            var ctrl = _targetRv.CabinCtrl;
            var meta = ctrl.GetMeta();
            var player = GameController.instance?.playerCharacter;
            int playerSortLayerId = player?.foot1SR != null ? player.foot1SR.sortingLayerID : 0;
            var rects = new List<RvBpRect>(4);
            if (ctrl.IsLocalOnRoofDeck)
            {
                if (_targetRv.Kind == RvKind.HeavyExpandable)
                {
                    rects.Add(new RvBpRect { XMin = meta.RoofDeckBounds.XMin, XMax = meta.RoofDeckBounds.XMax, YMin = meta.RoofDeckBounds.YMin, YMax = 1.84f, FloorZ = 1.99f });
                    rects.Add(new RvBpRect { XMin = meta.RoofDeckBounds.XMin, XMax = meta.RoofDeckBounds.XMax, YMin = 1.84f, YMax = meta.RoofDeckBounds.YMax, FloorZ = meta.RoofDeckBounds.FloorZ });
                }
                else
                {
                    rects.Add(meta.RoofDeckBounds);
                }
            }
            else
            {
                rects.Add(meta.MainBounds);
                if (meta.HasSlideOut && ctrl.IsSlideOutPhysicallyOpen)
                {
                    if (meta.SlideOutLeftBounds != null) rects.Add(meta.SlideOutLeftBounds);
                    if (meta.SlideOutRightBounds != null) rects.Add(meta.SlideOutRightBounds);
                }
            }

            int used = 0;
            void DrawLine(Vector3 aBp, Vector3 bBp, Color col)
            {
                LineRenderer lr;
                if (used < _gridLines.Count)
                {
                    lr = _gridLines[used];
                }
                else
                {
                    var lGo = new GameObject($"GridL_{used}");
                    lGo.hideFlags = HideFlags.HideAndDontSave;
                    lGo.transform.SetParent(_gridRoot.transform, false);
                    lr = lGo.AddComponent<LineRenderer>();
                    lr.useWorldSpace = true;
                    lr.positionCount = 2;
                    lr.startWidth = 0.022f;
                    lr.endWidth = 0.022f;
                    if (_lineMat != null) lr.sharedMaterial = _lineMat;
                    _gridLines.Add(lr);
                }
                lr.sortingLayerID = playerSortLayerId;
                lr.sortingOrder = -10;
                if (!lr.gameObject.activeSelf) lr.gameObject.SetActive(true);
                Vector2 wa = ctrl.CabinBpToWorld2D(aBp, 0);
                Vector2 wb = ctrl.CabinBpToWorld2D(bBp, 0);
                lr.SetPosition(0, new Vector3(wa.x, wa.y, 0f));
                lr.SetPosition(1, new Vector3(wb.x, wb.y, 0f));
                lr.startColor = col;
                lr.endColor = col;
                used++;
            }

            Color lineCol = new Color(0.88f, 0.56f, 0.18f, 0.42f);
            Color edgeCol = new Color(0.28f, 0.90f, 0.56f, 0.72f);

            for (int r = 0; r < rects.Count; r++)
            {
                var rc = rects[r];
                float z = rc.FloorZ + 0.01f;
                // 边界 4 条亮边
                DrawLine(new Vector3(rc.XMin, rc.YMin, z), new Vector3(rc.XMax, rc.YMin, z), edgeCol);
                DrawLine(new Vector3(rc.XMax, rc.YMin, z), new Vector3(rc.XMax, rc.YMax, z), edgeCol);
                DrawLine(new Vector3(rc.XMax, rc.YMax, z), new Vector3(rc.XMin, rc.YMax, z), edgeCol);
                DrawLine(new Vector3(rc.XMin, rc.YMax, z), new Vector3(rc.XMin, rc.YMin, z), edgeCol);

                for (float gx = Mathf.Ceil(rc.XMin / 0.5f) * 0.5f; gx < rc.XMax - 0.1f; gx += 0.5f)
                    DrawLine(new Vector3(gx, rc.YMin, z), new Vector3(gx, rc.YMax, z), lineCol);
                for (float gy = Mathf.Ceil(rc.YMin / 0.5f) * 0.5f; gy < rc.YMax - 0.1f; gy += 0.5f)
                    DrawLine(new Vector3(rc.XMin, gy, z), new Vector3(rc.XMax, gy, z), lineCol);
            }

            if (ctrl.IsLocalOnRoofDeck && TryGetSolarNoBuildRect(out float sxMin, out float sxMax, out float syMin, out float syMax))
            {
                Color solarWarnCol = new Color(0.95f, 0.25f, 0.22f, 0.85f);
                float sz = ctrl.GetRoofFloorZAtBpY(0.5f * (syMin + syMax)) + 0.014f;
                DrawLine(new Vector3(sxMin, syMin, sz), new Vector3(sxMax, syMin, sz), solarWarnCol);
                DrawLine(new Vector3(sxMax, syMin, sz), new Vector3(sxMax, syMax, sz), solarWarnCol);
                DrawLine(new Vector3(sxMax, syMax, sz), new Vector3(sxMin, syMax, sz), solarWarnCol);
                DrawLine(new Vector3(sxMin, syMax, sz), new Vector3(sxMin, syMin, sz), solarWarnCol);
                DrawLine(new Vector3(sxMin, syMin, sz), new Vector3(sxMax, syMax, sz), solarWarnCol);
                DrawLine(new Vector3(sxMax, syMin, sz), new Vector3(sxMin, syMax, sz), solarWarnCol);
            }

            if ((_mode == Mode.Dismantle || (_mode == Mode.Move && string.IsNullOrEmpty(_movingUid))) &&
                _hoverValid && !string.IsNullOrEmpty(_hoverTargetUid))
            {
                var hitEntry = _targetRv?.FurnitureMgr?.FindEntry(_hoverTargetUid);
                if (hitEntry != null && hitEntry.Spec != null)
                {
                    bool onWall = Rv3DFurnitureManager.IsEntryMountedOnWall(_targetRv.Kind, hitEntry.Data);
                    Vector3 wallSc = onWall ? Rv3DFurnitureManager.GetWallMountBaseScale(hitEntry.Data.AttrId) : Vector3.one;
                    Vector2 rawHe = hitEntry.Spec.GetHalfExtents(hitEntry.Data.YawStep);
                    bool swapped = (((hitEntry.Data.YawStep % 4) + 4) % 4) % 2 == 1;
                    Vector2 he = onWall
                        ? new Vector2(rawHe.x * (swapped ? wallSc.y : wallSc.x), rawHe.y * (swapped ? wallSc.x : wallSc.y))
                        : rawHe;
                    float hx = Mathf.Max(0.18f, he.x + 0.04f);
                    float hy = Mathf.Max(0.18f, he.y + 0.04f);
                    float fx0 = hitEntry.Data.BpX - hx;
                    float fx1 = hitEntry.Data.BpX + hx;
                    float fy0 = hitEntry.Data.BpY - hy;
                    float fy1 = hitEntry.Data.BpY + hy;
                    float baseFz = hitEntry.Data.Zone == 3
                        ? ctrl.GetRoofFloorZAtBpY(hitEntry.Data.BpY)
                        : (hitEntry.Data.Zone == 1 && meta.SlideOutLeftBounds != null
                            ? meta.SlideOutLeftBounds.FloorZ
                            : (hitEntry.Data.Zone == 2 && meta.SlideOutRightBounds != null
                                ? meta.SlideOutRightBounds.FloorZ
                                : meta.MainBounds.FloorZ));
                    float fz = onWall
                        ? baseFz + Rv3DFurnitureManager.GetWallMountZOffset(_targetRv.Kind, hitEntry.Data.AttrId) + 0.22f
                        : baseFz + 0.020f;
                    Color hiCol = _mode == Mode.Dismantle
                        ? new Color(1.0f, 0.22f, 0.20f, 0.95f)
                        : new Color(1.0f, 0.68f, 0.14f, 0.95f);
                    DrawLine(new Vector3(fx0, fy0, fz), new Vector3(fx1, fy0, fz), hiCol);
                    DrawLine(new Vector3(fx1, fy0, fz), new Vector3(fx1, fy1, fz), hiCol);
                    DrawLine(new Vector3(fx1, fy1, fz), new Vector3(fx0, fy1, fz), hiCol);
                    DrawLine(new Vector3(fx0, fy1, fz), new Vector3(fx0, fy0, fz), hiCol);
                    DrawLine(new Vector3(fx0, fy0, fz), new Vector3(fx1, fy1, fz), hiCol);
                    DrawLine(new Vector3(fx1, fy0, fz), new Vector3(fx0, fy1, fz), hiCol);
                }
            }

            for (int i = used; i < _gridLines.Count; i++)
            {
                if (_gridLines[i].gameObject.activeSelf) _gridLines[i].gameObject.SetActive(false);
            }
        }

        // ---------------------------------------------------------------------
        // IMGUI Wasteland Amber Sidebar (Strict Zero GUI.DrawTexture / RectOffset)
        // ---------------------------------------------------------------------

        private static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static void EnsureStyles()
        {
            if (_uiFont == null)
            {
                try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
            }
            Font useFont = _uiFont != null ? _uiFont : GUI.skin.font;

            if (_stylesReady)
            {
                if (_uiFont != null && _textStyle != null && _textStyle.font != _uiFont)
                {
                    _btnStyle.font = _uiFont;
                    _btnHiStyle.font = _uiFont;
                    _titleStyle.font = _uiFont;
                    if (_yawLabelStyle != null) _yawLabelStyle.font = _uiFont;
                    if (_selTextStyle != null) _selTextStyle.font = _uiFont;
                    _textStyle.font = _uiFont;
                    if (_lackTextStyle != null) _lackTextStyle.font = _uiFont;
                    _mutedStyle.font = _uiFont;
                    if (_pageLabelStyle != null) _pageLabelStyle.font = _uiFont;
                    if (_tipTitleStyle != null) _tipTitleStyle.font = _uiFont;
                    if (_tipBadgeStyle != null) _tipBadgeStyle.font = _uiFont;
                    if (_tipDescStyle != null) _tipDescStyle.font = _uiFont;
                    if (_tipSecHeaderStyle != null) _tipSecHeaderStyle.font = _uiFont;
                    if (_matOkStyle != null) _matOkStyle.font = _uiFont;
                    if (_matOkRightStyle != null) _matOkRightStyle.font = _uiFont;
                    if (_matLackStyle != null) _matLackStyle.font = _uiFont;
                    if (_matLackRightStyle != null) _matLackRightStyle.font = _uiFont;
                }
                return;
            }

            _stylesReady = true;
            _bgTex = MakeSolidTex(new Color(0.09f, 0.095f, 0.105f, 0.94f));
            _cardTex = MakeSolidTex(new Color(0.14f, 0.15f, 0.17f, 0.95f));
            _btnTex = MakeSolidTex(new Color(0.18f, 0.19f, 0.22f, 0.96f));
            _btnHiTex = MakeSolidTex(new Color(0.85f, 0.50f, 0.16f, 0.96f));
            _rowTex = MakeSolidTex(new Color(0.14f, 0.15f, 0.17f, 0.95f));
            _rowHoverTex = MakeSolidTex(new Color(0.24f, 0.21f, 0.17f, 0.98f));
            _rowSelTex = MakeSolidTex(new Color(0.32f, 0.22f, 0.11f, 0.98f));
            _tipBorderTex = MakeSolidTex(new Color(0.86f, 0.56f, 0.20f, 0.96f));
            _tipBgTex = MakeSolidTex(new Color(0.08f, 0.085f, 0.10f, 0.97f));
            _iconBgTex = MakeSolidTex(new Color(0.15f, 0.16f, 0.19f, 0.98f));
            _dividerTex = MakeSolidTex(new Color(0.85f, 0.55f, 0.20f, 0.35f));

            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _bgTex;
            _cardStyle = new GUIStyle(GUI.skin.box);
            _cardStyle.normal.background = _cardTex;

            _btnStyle = new GUIStyle(GUI.skin.button) { font = useFont, fontSize = 13, alignment = TextAnchor.MiddleCenter };
            _btnStyle.normal.background = _btnTex;
            _btnStyle.normal.textColor = new Color(0.92f, 0.93f, 0.95f);

            _btnHiStyle = new GUIStyle(_btnStyle) { font = useFont };
            _btnHiStyle.normal.background = _btnHiTex;
            _btnHiStyle.normal.textColor = Color.black;

            _rowBtnStyle = new GUIStyle();
            _rowBtnStyle.normal.background = _rowTex;
            _rowBtnStyle.hover.background = _rowHoverTex;

            _rowHoverBtnStyle = new GUIStyle();
            _rowHoverBtnStyle.normal.background = _rowHoverTex;
            _rowHoverBtnStyle.hover.background = _rowHoverTex;

            _rowSelBtnStyle = new GUIStyle();
            _rowSelBtnStyle.normal.background = _rowSelTex;
            _rowSelBtnStyle.hover.background = _rowSelTex;

            _titleStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 15, alignment = TextAnchor.MiddleLeft };
            _titleStyle.normal.textColor = new Color(0.92f, 0.60f, 0.24f);
            _yawLabelStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 13, alignment = TextAnchor.MiddleCenter };
            _yawLabelStyle.normal.textColor = new Color(0.95f, 0.66f, 0.28f);
            _selTextStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _selTextStyle.normal.textColor = new Color(1.0f, 0.78f, 0.28f);
            _textStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _textStyle.normal.textColor = new Color(0.94f, 0.95f, 0.96f);
            _lackTextStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _lackTextStyle.normal.textColor = new Color(0.66f, 0.69f, 0.74f);
            _mutedStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.UpperLeft, wordWrap = true };
            _mutedStyle.normal.textColor = new Color(0.72f, 0.75f, 0.80f);
            _pageLabelStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _pageLabelStyle.normal.textColor = new Color(0.80f, 0.82f, 0.86f);

            _tipBorderStyle = new GUIStyle();
            _tipBorderStyle.normal.background = _tipBorderTex;
            _tipBgStyle = new GUIStyle();
            _tipBgStyle.normal.background = _tipBgTex;
            _iconBgStyle = new GUIStyle();
            _iconBgStyle.normal.background = _iconBgTex;
            _dividerStyle = new GUIStyle();
            _dividerStyle.normal.background = _dividerTex;

            _tipTitleStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 15, alignment = TextAnchor.UpperLeft, wordWrap = true };
            _tipTitleStyle.normal.textColor = new Color(1.0f, 0.76f, 0.28f);
            _tipBadgeStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.UpperLeft, wordWrap = true };
            _tipBadgeStyle.normal.textColor = new Color(0.84f, 0.78f, 0.66f);
            _tipDescStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.UpperLeft, wordWrap = true };
            _tipDescStyle.normal.textColor = new Color(0.90f, 0.92f, 0.95f);
            _tipSecHeaderStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _tipSecHeaderStyle.normal.textColor = new Color(0.95f, 0.66f, 0.28f);

            _matOkStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _matOkStyle.normal.textColor = new Color(0.42f, 0.92f, 0.56f);
            _matOkRightStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleRight, wordWrap = false };
            _matOkRightStyle.normal.textColor = new Color(0.42f, 0.92f, 0.56f);

            _matLackStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            _matLackStyle.normal.textColor = new Color(0.98f, 0.45f, 0.38f);
            _matLackRightStyle = new GUIStyle(GUI.skin.label) { font = useFont, fontSize = 12, alignment = TextAnchor.MiddleRight, wordWrap = false };
            _matLackRightStyle.normal.textColor = new Color(0.98f, 0.45f, 0.38f);
        }

        private static GUIStyle GetFurnitureIconStyle(int attrId)
        {
            if (_furnIconStyles.TryGetValue(attrId, out var cached))
                return cached;

            RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
            Texture2D tex = null;
            if (attrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
            {
                if (RvCatalogAndAssets.BunkBedIconSprite != null)
                    tex = RvCatalogAndAssets.BunkBedIconSprite.texture;
                else if (RvCatalogAndAssets.BunkBedDirSprites[0] != null)
                    tex = RvCatalogAndAssets.BunkBedDirSprites[0].texture;
            }
            else
            {
                if (RvCatalogAndAssets.FurnitureIconSprites.TryGetValue(attrId, out var iconSp) && iconSp != null)
                    tex = iconSp.texture;
                else if (RvCatalogAndAssets.FurnitureDirSprites.TryGetValue(attrId, out var dirArr) && dirArr != null && dirArr.Length > 0 && dirArr[0] != null)
                    tex = dirArr[0].texture;
            }

            if (tex == null) return null;
            var st = new GUIStyle();
            st.normal.background = tex;
            _furnIconStyles[attrId] = st;
            return st;
        }

        private static int _page;

        internal static void DrawOnGUI()
        {
            if (!IsActive) return;
            if (RvManager.IsVanillaBlockingUIOpen())
            {
                _tooltipRect = default;
                _sidebarPhysicalRect = default;
                _tooltipPhysicalRect = default;
                return;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            EnsureStyles();

            if (Event.current != null && Event.current.type == EventType.KeyDown)
            {
                if (Event.current.keyCode == KeyCode.R || Event.current.keyCode == KeyCode.E)
                {
                    RotateSelection(+1);
                    Event.current.Use();
                }
                else if (Event.current.keyCode == KeyCode.Q)
                {
                    RotateSelection(-1);
                    Event.current.Use();
                }
            }

            float s = RvHudAndUpgradeUI.GetEffectiveUiScale(720f, 540f);
            float logW = Screen.width / s;
            float logH = Screen.height / s;
            Matrix4x4 prevMat = GUI.matrix;
            try
            {
                if (Mathf.Abs(s - 1f) > 0.005f)
                    GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));

                float panelW = 356f;
                float panelH = Mathf.Clamp(logH - 140f, 520f, 700f);
                float panelX = Mathf.Max(16f, logW - panelW - 38f);
                float panelY = Mathf.Clamp((logH - panelH) * 0.44f, 60f, 110f);
                _sidebarRect = new Rect(panelX, panelY, panelW, panelH);
                GUI.Box(_sidebarRect, "", _panelStyle);

                float x = _sidebarRect.x + 12f;
                float y = _sidebarRect.y + 10f;
                float w = _sidebarRect.width - 24f;

                GUI.Label(new Rect(x, y, w - 122f, 30f),
                    RvL10n.L("房车 3D 自由装修工坊", "房車 3D 自由裝修工坊", "RV 3D Decorate"), _titleStyle);
                if (GUI.Button(new Rect(x + w - 118f, y + 1f, 56f, 28f), RvHudAndUpgradeUI.GetScaleBadgeButtonText(compact: true), _btnStyle))
                {
                    RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                    RvHudAndUpgradeUI.CycleUiScaleMode();
                }
                if (GUI.Button(new Rect(x + w - 58f, y + 1f, 58f, 28f), "X [B]", _btnStyle))
                {
                    Close();
                    return;
                }
                y += 35f;

                // 顶部 3 模式按钮
                float bw = (w - 8f) / 3f;
                if (GUI.Button(new Rect(x, y, bw, 30f), RvL10n.L("新建摆放", "新建擺放", "Place"), _mode == Mode.Place ? _btnHiStyle : _btnStyle))
                {
                    _mode = Mode.Place;
                    _movingUid = "";
                    _movingBackup = null;
                    EnsureGhostForSelection();
                }
                if (GUI.Button(new Rect(x + bw + 4f, y, bw, 30f), RvL10n.L("免费搬移", "免費搬移", "Move"), _mode == Mode.Move ? _btnHiStyle : _btnStyle))
                {
                    _mode = Mode.Move;
                    _movingUid = "";
                    _movingBackup = null;
                    DestroyGhost();
                }
                if (GUI.Button(new Rect(x + (bw + 4f) * 2f, y, bw, 30f), RvL10n.L("拆除回收", "拆除回收", "Remove"), _mode == Mode.Dismantle ? _btnHiStyle : _btnStyle))
                {
                    _mode = Mode.Dismantle;
                    _movingUid = "";
                    _movingBackup = null;
                    DestroyGhost();
                }
                y += 35f;

                // 旋转操作条（Q/R/E/右键/面板按钮全通道）
                float rbw = (w - 102f) * 0.5f;
                if (GUI.Button(new Rect(x, y, rbw, 30f), RvL10n.L("[Q] 逆转 90°", "[Q] 逆轉 90°", "[Q] -90°"), _btnStyle))
                    RotateSelection(-1);
                GUI.Label(new Rect(x + rbw + 4f, y, 94f, 30f),
                    RvL10n.L($"朝向:{_yawStep * 90}°", $"朝向:{_yawStep * 90}°", $"Yaw:{_yawStep * 90}°"), _yawLabelStyle);
                if (GUI.Button(new Rect(x + rbw + 102f, y, rbw, 30f), RvL10n.L("[R/右键] 顺转", "[R/右鍵] 順轉", "[R/RMB] +90°"), _btnStyle))
                    RotateSelection(+1);
                y += 35f;

                // 分类筛选栏
                float cw = (w - 12f) / 4f;
                string[] cats =
                {
                    RvL10n.L("全部", "全部", "All"),
                    RvL10n.L("起居", "起居", "Live"),
                    RvL10n.L("储物", "儲物", "Loot"),
                    RvL10n.L("水电", "水電", "Tech"),
                };
                for (int i = 0; i < 4; i++)
                {
                    if (GUI.Button(new Rect(x + i * (cw + 4f), y, cw, 28f), cats[i], _catFilter == i ? _btnHiStyle : _btnStyle))
                    {
                        _catFilter = i;
                        _page = 0;
                    }
                }
                y += 34f;

                // 当前交互状态提示条（根据真实换行文本自动撑开高度，零截断）
                string tip = string.IsNullOrEmpty(_hoverHint)
                    ? (_mode == Mode.Dismantle
                        ? RvL10n.L("悬停家具点击左键拆除收回（所有车内家具统一在此收回）", "懸停家具點擊左鍵拆除收回（所有車內家具統一在此收回）", "Hover furniture & click to dismantle and refund materials")
                        : RvL10n.L("移动鼠标至地板或内壁落位 | [R/Q/E/右键] 旋转 | 悬停列表查看详情", "移動滑鼠至地板或內壁落位 | [R/Q/E/右鍵] 旋轉 | 懸停列表查看詳情", "Aim floor/wall to place | [R/Q/E/RMB] Rotate | Hover list for details"))
                    : _hoverHint;
                float tipTextH = _mutedStyle.CalcHeight(new GUIContent(tip), w - 16f);
                float tipBoxH = Mathf.Clamp(tipTextH + 14f, 42f, 76f);
                GUI.Box(new Rect(x, y, w, tipBoxH), "", _cardStyle);
                GUI.Label(new Rect(x + 8f, y + 6f, w - 16f, tipBoxH - 10f), tip, _mutedStyle);
                y += tipBoxH + 6f;

                // 家具分页列表（仅干净显示家具名称，悬停显示完整图标与详情悬浮窗）
                var specs = Rv3DMeshBuilder.GetAllFurn3DSpecs();
                var player = GameController.instance?.playerCharacter;
                var counts = RvCatalogAndAssets.CountPlayerMaterials(player?.characterData, _targetRv?.Vehicle?.vehicleData);

                float listH = _sidebarRect.yMax - y - 42f;
                var filtered = new List<int>(16);
                for (int i = 0; i < specs.Count; i++)
                {
                    int id = specs[i].Id;
                    int cId = (id <= 889913 || id == 889917 || RvFurnitureSystem.IsComfortRug(id)) ? 1 :
                        ((id == 889914 || id == 889918 || id == 889919 || id == 889920) ? 2 : 3);
                    if (_catFilter == 0 || _catFilter == cId) filtered.Add(i);
                }

                const float rowH = 38f;
                const float rowStep = 42f;
                int perPage = Mathf.Max(5, Mathf.FloorToInt(listH / rowStep));
                int maxPage = Mathf.Max(0, (filtered.Count - 1) / perPage);
                _page = Mathf.Clamp(_page, 0, maxPage);
                int startIdx = _page * perPage;
                int endIdx = Mathf.Min(filtered.Count, startIdx + perPage);

                Vector2 mouseGui = Event.current != null
                    ? Event.current.mousePosition
                    : new Vector2(Input.mousePosition.x / s, (Screen.height - Input.mousePosition.y) / s);

                int hoveredIdx = -1;
                Rect hoveredRowRect = default;
                float cy = y;
                bool freeBuild = IsDevFreeBuildEnabled();
                for (int k = startIdx; k < endIdx; k++)
                {
                    int idx = filtered[k];
                    var sp = specs[idx];
                    bool sel = _mode == Mode.Place && _selectedIdx == idx;
                    Rect rowRect = new Rect(x, cy, w, rowH);
                    bool isHover = rowRect.Contains(mouseGui);
                    if (isHover)
                    {
                        hoveredIdx = idx;
                        hoveredRowRect = rowRect;
                    }

                    GUIStyle rowBg = sel ? _rowSelBtnStyle : (isHover ? _rowHoverBtnStyle : _rowBtnStyle);
                    if (GUI.Button(rowRect, "", rowBg))
                    {
                        _mode = Mode.Place;
                        _selectedIdx = idx;
                        _movingUid = "";
                        _movingBackup = null;
                        EnsureGhostForSelection();
                    }

                    RvFurnitureSystem.TryGetAnyRvFurnitureMeta(sp.Id, out string nm, out _, out var rSpecs, out _);
                    var ings = RvCatalogAndAssets.ResolveIngredients(rSpecs);
                    bool canCraft = freeBuild || RvCatalogAndAssets.HasAllIngredients(ings, counts);

                    string displayName = sel ? ("▶ " + nm) : nm;
                    GUIStyle nameStyle = sel ? _selTextStyle : (canCraft ? _textStyle : _lackTextStyle);
                    GUI.Label(new Rect(rowRect.x + 12f, rowRect.y, rowRect.width - 24f, rowRect.height), displayName, nameStyle);

                    cy += rowStep;
                }

                float py = _sidebarRect.yMax - 36f;
                float pbw = 88f;
                if (GUI.Button(new Rect(x, py, pbw, 28f), RvL10n.L("< 上一页", "< 上一頁", "< Prev"), _btnStyle) && _page > 0)
                    _page--;
                GUI.Label(new Rect(x + pbw + 4f, py, w - pbw * 2f - 8f, 28f),
                    RvL10n.L($"第 {_page + 1} / {maxPage + 1} 页 ({filtered.Count})", $"第 {_page + 1} / {maxPage + 1} 頁 ({filtered.Count})", $"{_page + 1} / {maxPage + 1} ({filtered.Count})"),
                    _pageLabelStyle);
                if (GUI.Button(new Rect(x + w - pbw, py, pbw, 28f), RvL10n.L("下一页 >", "下一頁 >", "Next >"), _btnStyle) && _page < maxPage)
                    _page++;

                if (hoveredIdx >= 0 && hoveredIdx < specs.Count)
                {
                    DrawFurnitureTooltip(specs[hoveredIdx], hoveredRowRect, counts, freeBuild, logW, logH);
                }
                else
                {
                    _tooltipRect = default;
                }
            }
            finally
            {
                GUI.matrix = prevMat;
            }

            if (IsActive)
            {
                _sidebarPhysicalRect = RvHudAndUpgradeUI.ScaleRectToPhysical(_sidebarRect, s);
                _tooltipPhysicalRect = _tooltipRect.width > 0f
                    ? RvHudAndUpgradeUI.ScaleRectToPhysical(_tooltipRect, s)
                    : default;
            }
            else
            {
                _sidebarPhysicalRect = default;
                _tooltipPhysicalRect = default;
            }
        }

        private static string BuildFurnitureBadgeText(RvFurn3DSpec sp, RvFurnDef def)
        {
            var parts = new List<string>(6);
            if (Rv3DFurnitureManager.IsWallMountedAttrId(sp.Id))
            {
                parts.Add(RvL10n.L("高墙壁挂 · 零地面占位", "高牆壁掛 · 零地面佔位", "Upper Wall Mount · 0 Floor Space"));
            }
            else
            {
                parts.Add(RvL10n.L(
                    $"占地 {sp.HalfX * 2f:0.##}m × {sp.HalfY * 2f:0.##}m",
                    $"佔地 {sp.HalfX * 2f:0.##}m × {sp.HalfY * 2f:0.##}m",
                    $"Size {sp.HalfX * 2f:0.##}m x {sp.HalfY * 2f:0.##}m"));
            }
            parts.Add(sp.AllowRoof
                ? RvL10n.L("可摆：车内 / 车顶露台", "可擺：車內 / 車頂露台", "Zone: Cabin / Roof Deck")
                : RvL10n.L("可摆：3D 车厢内部", "可擺：3D 車廂內部", "Zone: 3D Cabin"));

            float hp = def != null ? def.Hp : (sp.Id == RvCatalogAndAssets.BUNK_BED_ATTR_ID ? 340f : 0f);
            if (hp > 0f)
                parts.Add(RvL10n.L($"耐久 {hp:0} HP", $"耐久 {hp:0} HP", $"HP {hp:0}"));

            if (def != null && def.IsContainer)
                parts.Add(RvL10n.L($"储物 {def.ContainerSize.x}×{def.ContainerSize.y} 格", $"儲物 {def.ContainerSize.x}×{def.ContainerSize.y} 格", $"Slots {def.ContainerSize.x}x{def.ContainerSize.y}"));

            if (def != null && def.IsFridge)
                parts.Add(RvL10n.L("车载保鲜供电", "車載保鮮供電", "Powered Fridge"));

            if (def != null && def.Wattage > 0.1f)
                parts.Add(RvL10n.L($"功耗 {def.Wattage:0}W", $"功耗 {def.Wattage:0}W", $"Power {def.Wattage:0}W"));

            if (sp.Id == RvCatalogAndAssets.FURN_INVERTER_CABINET_ID)
                parts.Add(RvL10n.L("+180Wh 车载电池容量", "+180Wh 車載電池容量", "+180Wh RV Battery"));

            if (sp.Crossable)
                parts.Add(RvL10n.L("可踩穿不挡路", "可踩穿不擋路", "Walkable"));

            return string.Join(" · ", parts);
        }

        private static void DrawFurnitureTooltip(
            RvFurn3DSpec sp,
            Rect anchorRowRect,
            Dictionary<int, int> counts,
            bool freeBuild,
            float logW,
            float logH)
        {
            if (sp == null)
            {
                _tooltipRect = default;
                return;
            }

            RvFurnitureSystem.TryGetAnyRvFurnitureMeta(sp.Id, out string nm, out string desc, out var rSpecs, out _);
            RvFurnitureSystem.TryGetDef(sp.Id, out var def);
            var ings = RvCatalogAndAssets.ResolveIngredients(rSpecs);
            bool canCraft = freeBuild || RvCatalogAndAssets.HasAllIngredients(ings, counts);

            string badgeText = BuildFurnitureBadgeText(sp, def);

            const float tipW = 352f;
            const float pad = 12f;
            const float innerW = tipW - pad * 2f;
            const float iconBoxSize = 72f;
            const float headRightW = innerW - iconBoxSize - 10f;

            float titleH = Mathf.Max(26f, _tipTitleStyle.CalcHeight(new GUIContent(nm), headRightW) + 2f);
            float badgeH = Mathf.Max(24f, _tipBadgeStyle.CalcHeight(new GUIContent(badgeText), headRightW) + 4f);
            float headH = Mathf.Max(iconBoxSize, titleH + 4f + badgeH);

            bool hasDesc = !string.IsNullOrEmpty(desc);
            float descH = hasDesc ? Mathf.Max(24f, _tipDescStyle.CalcHeight(new GUIContent(desc), innerW) + 6f) : 0f;

            int ingRows = freeBuild ? 1 : (ings != null && ings.Count > 0 ? ings.Count : 1);
            float matBlockH = 24f + ingRows * 23f + 6f;
            float footH = 24f;

            float tipH = pad + headH + 8f + (hasDesc ? (1f + 8f + descH + 8f) : 0f) + 1f + 6f + matBlockH + footH + pad;

            float tipX = _sidebarRect.x - tipW - 10f;
            if (tipX < 12f)
                tipX = Mathf.Min(logW - tipW - 12f, _sidebarRect.xMax + 10f);
            float maxTipY = Mathf.Max(16f, logH - tipH - 16f);
            float tipY = Mathf.Clamp(anchorRowRect.y - 10f, 16f, maxTipY);

            _tooltipRect = new Rect(tipX, tipY, tipW, tipH);

            // 外层琥珀边框 + 内层深炭背景
            GUI.Box(_tooltipRect, "", _tipBorderStyle);
            GUI.Box(new Rect(tipX + 1.5f, tipY + 1.5f, tipW - 3f, tipH - 3f), "", _tipBgStyle);

            float cx = tipX + pad;
            float cy = tipY + pad;

            // 头部左：72x72 图标底盒 + 64x64 像素家具图标
            Rect iconFrame = new Rect(cx, cy, iconBoxSize, iconBoxSize);
            GUI.Box(iconFrame, "", _iconBgStyle);
            var iconStyle = GetFurnitureIconStyle(sp.Id);
            if (iconStyle != null)
            {
                GUI.Box(new Rect(iconFrame.x + 4f, iconFrame.y + 4f, 64f, 64f), "", iconStyle);
            }

            // 头部右：家具标题 + 属性参数标签
            float rx = cx + iconBoxSize + 10f;
            GUI.Label(new Rect(rx, cy, headRightW, titleH), nm, _tipTitleStyle);
            GUI.Label(new Rect(rx, cy + titleH + 4f, headRightW, badgeH), badgeText, _tipBadgeStyle);

            cy += headH + 8f;

            // 详情介绍区
            if (hasDesc)
            {
                GUI.Box(new Rect(cx, cy, innerW, 1f), "", _dividerStyle);
                cy += 9f;
                GUI.Label(new Rect(cx, cy, innerW, descH), desc, _tipDescStyle);
                cy += descH + 8f;
            }

            // 材料清单区
            GUI.Box(new Rect(cx, cy, innerW, 1f), "", _dividerStyle);
            cy += 7f;
            GUI.Label(new Rect(cx, cy, innerW, 24f),
                RvL10n.L("建造所需材料", "建造所需材料", "Required Materials"), _tipSecHeaderStyle);
            cy += 24f;

            if (freeBuild)
            {
                GUI.Label(new Rect(cx + 4f, cy, innerW - 8f, 23f),
                    RvL10n.L("[测试免费建造已开启] 无需消耗材料", "[測試免費建造已開啟] 無需消耗材料", "[Dev Free Build] No cost"),
                    _matOkStyle);
                cy += 23f;
            }
            else if (ings == null || ings.Count == 0)
            {
                GUI.Label(new Rect(cx + 4f, cy, innerW - 8f, 23f),
                    RvL10n.L("无需消耗材料", "無需消耗材料", "No materials required"),
                    _matOkStyle);
                cy += 23f;
            }
            else
            {
                for (int i = 0; i < ings.Count; i++)
                {
                    var ing = ings[i];
                    int have = 0;
                    if (counts != null) counts.TryGetValue(ing.ItemId, out have);
                    bool ok = have >= ing.RequiredCount;
                    GUI.Label(new Rect(cx + 4f, cy, innerW - 96f, 23f), ing.Name, ok ? _matOkStyle : _matLackStyle);
                    GUI.Label(new Rect(cx + innerW - 92f, cy, 88f, 23f), $"{have} / {ing.RequiredCount}", ok ? _matOkRightStyle : _matLackRightStyle);
                    cy += 23f;
                }
            }

            cy += 6f;
            string statusLine = canCraft
                ? RvL10n.L("✓ 材料齐备，点击列表选中即可在地板摆放", "✓ 材料齊備，點擊列表選中即可在地板擺放", "Ready — click row to pick & place on floor")
                : RvL10n.L("× 背包/车载材料不足（需补齐上述缺料）", "× 背包/車載材料不足（需補齊上述缺料）", "Missing required materials");
            GUI.Label(new Rect(cx, cy, innerW, footH), statusLine, canCraft ? _matOkStyle : _matLackStyle);
        }
    }
}
