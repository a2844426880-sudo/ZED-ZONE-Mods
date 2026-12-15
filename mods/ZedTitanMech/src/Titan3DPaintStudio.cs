using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ZedTitanMech
{
    /// <summary>
    /// 《重装泰坦》专属 3D 实时旋转自由涂装与痛机工坊：
    /// 彻底绕开原版俯视 2D VehicleSprayPanel 限制，支持 5 大模块无缝 3D 表面画笔/喷枪/橡皮/吸管、
    /// 10 套主题底色切换、单部位一键填色、多源痛机贴纸与电脑本地图片导入，并持久化跨存档保存。
    /// 全程使用零裁剪 UGUI（无 ScrollRect/Slider/EventTrigger）+ 禁用相机 + CommandBuffer 离屏渲染，严守 IL2CPP 安全准则。
    /// </summary>
    internal static class Titan3DPaintStudio
    {
        private enum PaintTool
        {
            Brush = 0,
            Airbrush = 1,
            Decal = 2,
            Eraser = 3,
            Eyedropper = 4,
            OrbitOnly = 5,
        }

        private enum DecalSourceTab
        {
            BuiltinStickers = 0,
            CustomAndLibrary = 1,
        }

        private struct BakedTri
        {
            public float P0x, P0y, P0z;
            public float P1x, P1y, P1z;
            public float P2x, P2y, P2z;
            public float E1x, E1y, E1z;
            public float E2x, E2y, E2z;
            public float N0x, N0y, N0z;
            public float N1x, N1y, N1z;
            public float N2x, N2y, N2z;
            public float BMinX, BMinY, BMinZ;
            public float BMaxX, BMaxY, BMaxZ;
            public float U0, V0, U1, V1, U2, V2;
            public float UvInvDen;
            public float Tol;
            public int Px0, Px1, Py0, Py1;
        }

        private struct TriCluster
        {
            public int Start;
            public int Count;
            public float BMinX, BMinY, BMinZ;
            public float BMaxX, BMaxY, BMaxZ;
        }

        private sealed class PartPaintCanvas
        {
            public string PartId;
            public TitanSlotType Slot;
            public TitanPartNodeGeometry RefGeom;
            public int Width;
            public int Height;
            public Color32[] BaseOliveOff;
            public Color32[] BaseOliveOn;
            public Color32[] BaseObsOff;
            public Color32[] BaseObsOn;
            public Color32[] ThemeOff;
            public Color32[] ThemeOn;
            public Color32[] WorkingPixels;
            public Color32[] CompositePixels;
            public Il2CppStructArray<Color32> IlCompositeBuf;
            public byte[] ProtectedMask;
            public ushort[] StrokeStampIds;
            public byte[] StrokeCovBytes;
            public Texture2D PreviewTex;
            public Material PreviewMat;
            public bool ThemeOffDirty = true;
            public bool ThemeOnDirty = true;
            public bool FullAtlasDirty = true;
            public bool HasDirtyRect;
            public int DirtyMinX, DirtyMinY, DirtyMaxX, DirtyMaxY;

            public void MarkFullDirty()
            {
                FullAtlasDirty = true;
                HasDirtyRect = false;
            }

            public void ExpandDirtyRect(int x0, int y0, int x1, int y1)
            {
                if (FullAtlasDirty || x0 > x1 || y0 > y1) return;
                if (x0 < 0) x0 = 0;
                if (y0 < 0) y0 = 0;
                if (x1 >= Width) x1 = Width - 1;
                if (y1 >= Height) y1 = Height - 1;
                if (x0 > x1 || y0 > y1) return;

                if (!HasDirtyRect)
                {
                    HasDirtyRect = true;
                    DirtyMinX = x0;
                    DirtyMinY = y0;
                    DirtyMaxX = x1;
                    DirtyMaxY = y1;
                }
                else
                {
                    if (x0 < DirtyMinX) DirtyMinX = x0;
                    if (y0 < DirtyMinY) DirtyMinY = y0;
                    if (x1 > DirtyMaxX) DirtyMaxX = x1;
                    if (y1 > DirtyMaxY) DirtyMaxY = y1;
                }
            }
        }

        private sealed class StudioNodeItem
        {
            public string NodeName;
            public PartPaintCanvas Canvas;
            public TitanPartNodeGeometry Geom;
            public Matrix4x4 Matrix;
            public Matrix4x4 InvMatrix;
            public Vector3 WorldBMin;
            public Vector3 WorldBMax;
            public BakedTri[] BakedTris;
            public TriCluster[] Clusters;
        }

        private sealed class UndoStep
        {
            public string ThemeId;
            public bool RealisticShade;
            public readonly Dictionary<string, Color32[]> Layers = new Dictionary<string, Color32[]>(StringComparer.Ordinal);
        }

        private sealed class DecalEntry
        {
            public string Id;
            public string Title;
            public int Width;
            public int Height;
            public Color32[] Pixels;
            public Texture2D PreviewTex;
        }

        // 18 色废土机甲与二次元痛机精选调色盘
        private static readonly Color32[] SwatchPalette =
        {
            new Color32(238, 234, 226, 255), // 0 象牙霜白
            new Color32(34,  38,  44,  255), // 1 哑光炭黑
            new Color32(82,  94,  64,  255), // 2 战术军绿
            new Color32(194, 156, 98,  255), // 3 沙漠卡其
            new Color32(228, 134, 38,  255), // 4 重工琥珀
            new Color32(212, 48,  52,  255), // 5 竞速绯红
            new Color32(242, 198, 56,  255), // 6 警示亮黄
            new Color32(58,  138, 224, 255), // 7 晴空海蓝
            new Color32(42,  188, 178, 255), // 8 冰川青碧
            new Color32(242, 136, 176, 255), // 9 樱花蜜粉
            new Color32(156, 92,  218, 255), // 10 幻梦紫罗
            new Color32(142, 74,  44,  255), // 11 锈铁棕红
            new Color32(128, 140, 152, 255), // 12 钛钢银灰
            new Color32(42,  76,  128, 255), // 13 午夜深蓝
            new Color32(118, 212, 72,  255), // 14 荧光青柠
            new Color32(255, 108, 66,  255), // 15 落日珊瑚
            new Color32(98,  26,  38,  255), // 16 酒红丝绒
            new Color32(208, 172, 92,  255), // 17 鎏金哑铜
        };

        private const int MaxUndoSteps = 24;
        private const int DecalGridSlots = 9;

        private static bool _isOpen;
        private static TitanMechAttachment _targetMech;
        private static float _groundShiftY;

        private static readonly Dictionary<string, PartPaintCanvas> _partCanvases = new Dictionary<string, PartPaintCanvas>(StringComparer.Ordinal);
        private static readonly List<PartPaintCanvas> _orderedCanvases = new List<PartPaintCanvas>(6);
        private static readonly List<StudioNodeItem> _activeNodes = new List<StudioNodeItem>(16);
        private static readonly Dictionary<TitanSlotType, string> _slotPartIds = new Dictionary<TitanSlotType, string>();

        private static string _workingThemeId = "default";
        private static bool _realisticShading = true;
        private static bool _protectDetails = true;
        private static bool _mirrorSymmetry;
        private static bool _headlightsPreview;
        private static bool _hasUnsavedChanges;
        private static int _targetSlotFilter = -1; // -1 = 全机跨部位涂装，0..4 = 对应单一槽位

        private static readonly List<UndoStep> _undoStack = new List<UndoStep>(MaxUndoSteps);
        private static readonly List<UndoStep> _redoStack = new List<UndoStep>(MaxUndoSteps);
        private static UndoStep _pendingStrokeUndo;
        private static ushort _currentStrokeId = 1;

        // 工具与笔刷状态
        private static PaintTool _tool = PaintTool.Brush;
        private static Color32 _activeColor = new Color32(242, 136, 176, 255);
        private static float _brushRadiusNorm = 0.24f;
        private static float _opacity = 1.0f;
        private static float _decalAngleDeg = 0f;
        private static bool _decalFlipX;
        private static bool _decalCamProj;
        private static bool _decalRemoveWhiteBg;

        // 3D 轨道相机状态
        private static float _camYawDeg = 28f;
        private static float _camPitchDeg = 16f;
        private static float _camDist = 8.4f;
        private static Vector3 _camFocusOffset = Vector3.zero;
        private static Vector3 _basePivotCenter = new Vector3(0f, 2.2f, 0f);
        private static GameObject _stageCamGo;
        private static Camera _stageCam;
        private static RenderTexture _stageRt;
        private static CommandBuffer _stageCmd;
        private static bool _renderDirty = true;

        // 转台底盘与游标网格
        private static Mesh _turntableDiskMesh;
        private static Material _turntableDiskMat;
        private static Mesh _turntableFrontArrowMesh;
        private static Material _turntableArrowMat;
        private static Mesh _cursorRingMesh;
        private static Mesh _cursorBoxMesh;
        private static Material _cursorMat;

        // 悬停与绘制状态
        private static bool _hasHoverHit;
        private static Vector3 _hoverHitPos;
        private static Vector3 _hoverHitNorm;
        private static Vector3 _hoverHitRight;
        private static Vector3 _hoverHitUp;
        private static PartPaintCanvas _hoverHitCanvas;
        private static int _hoverHitPxIdx = -1;
        private static bool _isPaintingStroke;
        private static Vector3 _prevStrokePos;
        private static Vector3 _prevStrokeNorm;
        private static bool _isOrbitDragging;
        private static bool _isPanDragging;
        private static Vector2 _prevDragMousePos;
        private static string _activeSliderKey = "";

        // 贴纸库状态
        private static DecalSourceTab _decalTab = DecalSourceTab.BuiltinStickers;
        private static readonly List<DecalEntry> _builtinDecals = new List<DecalEntry>(64);
        private static readonly List<DecalEntry> _customDecals = new List<DecalEntry>(64);
        private static bool _decalCatalogLoaded;
        private static int _decalPage;
        private static DecalEntry _selectedDecal;

        // 原生 Windows 文件选择线程状态
        private static volatile bool _fileDialogBusy;
        private static volatile string _pendingImportFilePath;
        private static volatile bool _pendingImportDone;

        // UGUI 根节点与控件引用
        private static GameObject _canvasGo;
        private static RectTransform _panelRt;
        private static RectTransform _viewportRt;
        private static RawImage _viewportRaw;
        private static Font _uiFont;
        private static readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>(64);
        private static readonly List<UnityEngine.Events.UnityAction> _ownedActions = new List<UnityEngine.Events.UnityAction>(128);

        private static Text _titleTxt;
        private static Text _statusBarTxt;
        private static Text _hoverInfoTxt;
        private static Text _undoTxt;
        private static Text _redoTxt;
        private static Text _headlightBtnTxt;
        private static Text _langBtnTxt;
        private static Text _saveBtnTxt;
        private static Text _closeBtnTxt;
        private static readonly Text[] _viewBtnTxts = new Text[6];
        private static Text _lHdr1, _lHdrSlot, _lHdr2, _lHdr3;
        private static Text _rHdr1, _rHdr2, _rHdr3;
        private static Text _importLocalBtnTxt, _tabBuiltinTxt, _tabCustomTxt, _decPrevTxt, _decNextTxt;

        private static readonly Image[] _toolBtnBgs = new Image[6];
        private static readonly Text[] _toolBtnTxts = new Text[6];
        private static readonly Button[] _slotFilterBtns = new Button[6];
        private static readonly Image[] _slotFilterBgs = new Image[6];
        private static readonly Text[] _slotFilterTxts = new Text[6];
        private static readonly Image[] _swatchBorders = new Image[18];
        private static Image _activeColorPreview;

        private static RectTransform _sizeTrackRt, _opacityTrackRt, _angleTrackRt;
        private static RectTransform _sizeFillRt, _opacityFillRt, _angleFillRt;
        private static Text _sizeValTxt, _opacityValTxt, _angleValTxt;
        private static RectTransform _rTrackRt, _gTrackRt, _bTrackRt;
        private static RectTransform _rFillRt, _gFillRt, _bFillRt;
        private static Text _rValTxt, _gValTxt, _bValTxt;
        private static Text _fillSlotBtnTxt;
        private static Text _clearSlotBtnTxt;

        private static Image _protectBtnBg, _mirrorBtnBg, _shadeBtnBg;
        private static Text _protectBtnTxt, _mirrorBtnTxt, _shadeBtnTxt;
        private static Image _projBtnBg, _flipBtnBg, _cutoutBtnBg;
        private static Text _projBtnTxt, _flipBtnTxt, _cutoutBtnTxt;

        private static readonly Image[] _themeBtnBgs = new Image[10];
        private static readonly Text[] _themeBtnTxts = new Text[10];
        private static Image _tabBuiltinBg, _tabCustomBg;
        private static Text _decalPageTxt, _selectedDecalTxt;
        private static readonly Button[] _decalSlotBtns = new Button[DecalGridSlots];
        private static readonly Image[] _decalSlotBgs = new Image[DecalGridSlots];
        private static readonly RawImage[] _decalSlotImgs = new RawImage[DecalGridSlots];
        private static readonly Text[] _decalSlotTxts = new Text[DecalGridSlots];

        private static int _lastScreenW;
        private static int _lastScreenH;
        private static float _toastUntil;
        private static string _toastMsg = "";

        internal static bool IsOpen => _isOpen;

        // ---------------------------------------------------------------------
        // 生命周期与对外接口
        // ---------------------------------------------------------------------

        internal static void Open(TitanMechAttachment mech)
        {
            if (mech == null || mech.Vehicle == null)
            {
                TitanMechManager.ShowToast(TitanL10n.L2("未找到目标重装泰坦机甲，无法打开 3D 涂装工坊！", "Target Titan Mech not found; cannot open 3D Paint Studio!"), false);
                return;
            }
            if (mech.Vehicle.driverCharacterController != null)
            {
                TitanMechManager.ShowToast(TitanL10n.L2("请先离开机甲驾驶舱，再打开 3D 自由涂装工坊！", "Exit the mech cockpit before opening 3D Paint Studio!"), false);
                return;
            }
            if (!TitanBlueprintLoader.IsLoaded || !TitanBlueprintLoader.IsModularBlueprintLoaded)
            {
                TitanMechManager.ShowToast(TitanL10n.L2("机甲 3D 模块化资产尚未就绪，请稍后再试。", "Titan 3D modular assets are not ready yet. Please try again later."), false);
                return;
            }

            if (_isOpen) Close(applyChanges: false);
            if (TitanFactoryUI.IsOpen) TitanFactoryUI.Close();
            TitanFactoryUI.ClearWorldInputShield();

            _targetMech = mech;
            _workingThemeId = TitanPaintThemes.NormalizeId(mech.GetEffectivePaintThemeId());
            _realisticShading = mech.Loadout == null || mech.Loadout.PaintRealisticShade;
            _headlightsPreview = mech.IsHeadlightsOn();
            _hasUnsavedChanges = false;
            _targetSlotFilter = -1;
            _undoStack.Clear();
            _redoStack.Clear();
            _pendingStrokeUndo = null;

            _isPaintingStroke = false;
            _isOrbitDragging = false;
            _isPanDragging = false;
            _activeSliderKey = "";
            _pendingImportDone = false;
            _pendingImportFilePath = null;
            _toastUntil = 0f;
            _toastMsg = "";

            if (!BuildCanvasesAndNodesForMech(mech))
            {
                _targetMech = null;
                DisposeWorkingCanvases();
                TitanMechManager.ShowToast(TitanL10n.L2("当前机甲缺少高清可涂装部件网格。", "This mech lacks paintable HD part meshes."), false);
                return;
            }

            TitanNetSync.CapturePaintSnapshotBeforeEdit(mech);

            _camYawDeg = 28f;
            _camPitchDeg = 16f;
            _camFocusOffset = Vector3.zero;

            EnsureTurntableAndCursorMeshes();
            EnsureDecalCatalogLoaded();
            BuildOrRefreshCanvas();

            MarkAllCanvasesDirty(themeDirty: true, atlasDirty: true);
            _renderDirty = true;
            _isOpen = true;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }

            RefreshUiTextsAndVisuals();
        }

        internal static void Close(bool applyChanges)
        {
            if (!_isOpen) return;

            if (_isPaintingStroke)
                CommitPendingStrokeUndo();

            if (applyChanges && _targetMech != null)
            {
                var exported = new Dictionary<string, Color32[]>(_orderedCanvases.Count, StringComparer.Ordinal);
                for (int i = 0; i < _orderedCanvases.Count; i++)
                {
                    var c = _orderedCanvases[i];
                    if (c != null && c.WorkingPixels != null)
                        exported[c.PartId] = c.WorkingPixels;
                }
                _targetMech.ApplyAndPersistCustom3DPaint(_workingThemeId, _realisticShading, exported);
                TitanNetSync.BroadcastMutation(_targetMech);
                TitanNetSync.BroadcastPaintAfterLocalEdit(_targetMech);
                PlaySpraySound();
                string savedTitle = TitanModularCatalog.BuildMechDisplayTitle(_targetMech.Loadout);
                TitanMechManager.ShowToast(
                    TitanL10n.L(
                        $"已将「{savedTitle}」的 3D 自由涂装永久保存并同步到大世界！",
                        $"已將「{savedTitle}」的 3D 自由塗裝永久保存並同步到大世界！",
                        $"3D paint saved & synced for [{savedTitle}]!"),
                    true);
            }

            _isOpen = false;
            _targetMech = null;
            _isPaintingStroke = false;
            _isOrbitDragging = false;
            _isPanDragging = false;
            _activeSliderKey = "";
            _pendingStrokeUndo = null;
            _undoStack.Clear();
            _redoStack.Clear();

            DisposeWorkingCanvases();

            if (_canvasGo != null) _canvasGo.SetActive(false);
            TitanFactoryUI.ArmWorldInputShield(0.30f);
        }

        internal static bool TryHandleEscape()
        {
            if (!_isOpen) return false;
            Close(applyChanges: false);
            return true;
        }

        internal static void Dispose()
        {
            _isOpen = false;
            _targetMech = null;
            _pendingStrokeUndo = null;
            _undoStack.Clear();
            _redoStack.Clear();
            DisposeWorkingCanvases();

            for (int i = 0; i < _builtinDecals.Count; i++)
            {
                if (_builtinDecals[i]?.PreviewTex != null) UnityEngine.Object.Destroy(_builtinDecals[i].PreviewTex);
            }
            for (int i = 0; i < _customDecals.Count; i++)
            {
                if (_customDecals[i]?.PreviewTex != null) UnityEngine.Object.Destroy(_customDecals[i].PreviewTex);
            }
            _builtinDecals.Clear();
            _customDecals.Clear();
            _decalCatalogLoaded = false;
            _selectedDecal = null;

            if (_turntableDiskMesh != null) { UnityEngine.Object.Destroy(_turntableDiskMesh); _turntableDiskMesh = null; }
            if (_turntableDiskMat != null) { UnityEngine.Object.Destroy(_turntableDiskMat); _turntableDiskMat = null; }
            if (_turntableFrontArrowMesh != null) { UnityEngine.Object.Destroy(_turntableFrontArrowMesh); _turntableFrontArrowMesh = null; }
            if (_turntableArrowMat != null) { UnityEngine.Object.Destroy(_turntableArrowMat); _turntableArrowMat = null; }
            if (_cursorRingMesh != null) { UnityEngine.Object.Destroy(_cursorRingMesh); _cursorRingMesh = null; }
            if (_cursorBoxMesh != null) { UnityEngine.Object.Destroy(_cursorBoxMesh); _cursorBoxMesh = null; }
            if (_cursorMat != null) { UnityEngine.Object.Destroy(_cursorMat); _cursorMat = null; }
            if (_stageRt != null) { UnityEngine.Object.Destroy(_stageRt); _stageRt = null; }
            if (_stageCamGo != null) { UnityEngine.Object.Destroy(_stageCamGo); _stageCamGo = null; _stageCam = null; }
            if (_stageCmd != null) { _stageCmd.Release(); _stageCmd = null; }

            for (int i = 0; i < _ownedAssets.Count; i++)
            {
                if (_ownedAssets[i] != null) UnityEngine.Object.Destroy(_ownedAssets[i]);
            }
            _ownedAssets.Clear();
            _ownedActions.Clear();

            if (_canvasGo != null) { UnityEngine.Object.Destroy(_canvasGo); _canvasGo = null; }
        }

        private static void DisposeWorkingCanvases()
        {
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c == null) continue;
                if (c.PreviewMat != null) UnityEngine.Object.Destroy(c.PreviewMat);
                if (c.PreviewTex != null) UnityEngine.Object.Destroy(c.PreviewTex);
                c.PreviewMat = null;
                c.PreviewTex = null;
                c.WorkingPixels = null;
                c.CompositePixels = null;
                c.ThemeOff = null;
                c.ThemeOn = null;
                c.IlCompositeBuf = null;
                c.ProtectedMask = null;
                c.StrokeStampIds = null;
                c.StrokeCovBytes = null;
            }
            _orderedCanvases.Clear();
            _partCanvases.Clear();
            _activeNodes.Clear();
            _slotPartIds.Clear();
        }

        // ---------------------------------------------------------------------
        // 多部位画布与 3D 骨骼组装
        // ---------------------------------------------------------------------

        private static bool BuildCanvasesAndNodesForMech(TitanMechAttachment mech)
        {
            DisposeWorkingCanvases();
            var loadout = mech.Loadout ?? new TitanLoadoutState();

            void RegSlot(TitanSlotType slot, string pid)
            {
                if (!string.IsNullOrEmpty(pid))
                    _slotPartIds[slot] = pid;
            }
            RegSlot(TitanSlotType.Torso, loadout.TorsoId);
            RegSlot(TitanSlotType.RightArm, loadout.RightArmId);
            RegSlot(TitanSlotType.LeftShoulder, loadout.LeftShoulderId);
            RegSlot(TitanSlotType.Legs, loadout.LegsId);
            RegSlot(TitanSlotType.Core, loadout.CoreId);

            TitanSlotType ResolveSlotForPartId(string partId)
            {
                if (string.Equals(partId, loadout.TorsoId, StringComparison.Ordinal)) return TitanSlotType.Torso;
                if (string.Equals(partId, loadout.RightArmId, StringComparison.Ordinal)) return TitanSlotType.RightArm;
                if (string.Equals(partId, loadout.LeftShoulderId, StringComparison.Ordinal)) return TitanSlotType.LeftShoulder;
                if (string.Equals(partId, loadout.LegsId, StringComparison.Ordinal)) return TitanSlotType.Legs;
                if (string.Equals(partId, loadout.CoreId, StringComparison.Ordinal)) return TitanSlotType.Core;
                return TitanSlotType.Torso;
            }

            var nodeMap = new Dictionary<string, TitanPartNodeGeometry>(16, StringComparer.Ordinal);
            TitanBlueprintLoader.CollectSubmeshesForLoadout(loadout, nodeMap);
            if (nodeMap.Count == 0) return false;

            Vector3 ResolveNodeLocalOffset(string nodeName)
            {
                switch (nodeName)
                {
                    case "pelvis_base": return Vector3.zero;
                    case "leg_L_thigh": return TitanBlueprintLoader.HipLeftLocal;
                    case "leg_L_shin": return TitanBlueprintLoader.HipLeftLocal + TitanBlueprintLoader.ThighToKneeLocal;
                    case "leg_L_foot": return TitanBlueprintLoader.HipLeftLocal + TitanBlueprintLoader.ThighToKneeLocal + TitanBlueprintLoader.ShinToAnkleLocal;
                    case "leg_R_thigh": return TitanBlueprintLoader.HipRightLocal;
                    case "leg_R_shin": return TitanBlueprintLoader.HipRightLocal + TitanBlueprintLoader.ThighToKneeLocal;
                    case "leg_R_foot": return TitanBlueprintLoader.HipRightLocal + TitanBlueprintLoader.ThighToKneeLocal + TitanBlueprintLoader.ShinToAnkleLocal;
                    case "right_mg_barrels": return TitanBlueprintLoader.WaistPivotLocal + TitanBlueprintLoader.MgBarrelPivotLocal;
                    default: return TitanBlueprintLoader.WaistPivotLocal;
                }
            }

            Vector3 rawMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 rawMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            foreach (var kv in nodeMap)
            {
                string nodeName = kv.Key;
                TitanPartNodeGeometry geom = kv.Value;
                if (geom == null || geom.Mesh == null || !geom.IsHdMesh) continue;
                if (geom.CpuVerts == null || geom.CpuTris == null || geom.CpuUvs == null || geom.CpuNormals == null) continue;

                string partId = geom.PartId ?? nodeName;
                if (!_partCanvases.TryGetValue(partId, out var canvas))
                {
                    Color32[] olOff = TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOff ?? geom.HdTexObsidianOff, out int tw, out int th);
                    if (olOff == null || tw <= 0 || th <= 0) continue;

                    Color32[] olOn = geom.HdTexOliveOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOn, out _, out _) : olOff;
                    Color32[] obOff = geom.HdTexObsidianOff != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOff, out _, out _) : olOff;
                    Color32[] obOn = geom.HdTexObsidianOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOn, out _, out _) : obOff;

                    int total = tw * th;
                    var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                    {
                        name = "ZedTitan_Studio_" + partId,
                        filterMode = geom.HdFilterMode,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.HideAndDontSave,
                    };

                    Material mat = mech.CreateUnlitMechMatForStudio(tex);
                    Color32[] initWork = mech.ClonePartCustomLayerOrEmpty(partId, tw, th) ?? new Color32[total];
                    var protMask = new byte[total];
                    if (olOff != null && olOn != null && olOff.Length == total && olOn.Length == total)
                    {
                        for (int k = 0; k < total; k++)
                        {
                            if (TitanPaintThemes.IsProtectedBrushPixel(olOff[k], olOn[k]))
                                protMask[k] = 1;
                        }
                    }

                    canvas = new PartPaintCanvas
                    {
                        PartId = partId,
                        Slot = ResolveSlotForPartId(partId),
                        RefGeom = geom,
                        Width = tw,
                        Height = th,
                        BaseOliveOff = olOff,
                        BaseOliveOn = olOn ?? olOff,
                        BaseObsOff = obOff ?? olOff,
                        BaseObsOn = obOn ?? obOff ?? olOff,
                        ThemeOff = new Color32[total],
                        ThemeOn = new Color32[total],
                        WorkingPixels = initWork,
                        CompositePixels = new Color32[total],
                        IlCompositeBuf = new Il2CppStructArray<Color32>(total),
                        ProtectedMask = protMask,
                        StrokeStampIds = new ushort[total],
                        StrokeCovBytes = new byte[total],
                        PreviewTex = tex,
                        PreviewMat = mat,
                        ThemeOffDirty = true,
                        ThemeOnDirty = true,
                        FullAtlasDirty = true,
                        HasDirtyRect = false,
                    };
                    _partCanvases[partId] = canvas;
                    _orderedCanvases.Add(canvas);
                }

                Vector3 offset = ResolveNodeLocalOffset(nodeName);
                Bounds b = geom.Mesh.bounds;
                Vector3 nMin = offset + b.min;
                Vector3 nMax = offset + b.max;
                rawMin = Vector3.Min(rawMin, nMin);
                rawMax = Vector3.Max(rawMax, nMax);

                _activeNodes.Add(new StudioNodeItem
                {
                    NodeName = nodeName,
                    Canvas = canvas,
                    Geom = geom,
                    Matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one),
                });
            }

            if (_activeNodes.Count == 0 || _orderedCanvases.Count == 0)
                return false;

            // 将双脚底部对齐到转台平面 Y = 0，使站立居于转台中央
            _groundShiftY = -rawMin.y;
            float totalHeight = Mathf.Max(2.0f, rawMax.y - rawMin.y);
            _basePivotCenter = new Vector3(0f, totalHeight * 0.50f, 0f);
            float radius = Mathf.Max(2.2f, Vector3.Distance(rawMin, rawMax) * 0.5f);
            _camDist = Mathf.Clamp(radius * 2.85f, 5.5f, 11.5f);

            for (int i = 0; i < _activeNodes.Count; i++)
            {
                var node = _activeNodes[i];
                Vector3 shiftedOffset = ResolveNodeLocalOffset(node.NodeName) + new Vector3(0f, _groundShiftY, 0f);
                Matrix4x4 mat = Matrix4x4.TRS(shiftedOffset, Quaternion.identity, Vector3.one);
                node.Matrix = mat;
                node.InvMatrix = mat.inverse;

                Bounds b = node.Geom.Mesh.bounds;
                node.WorldBMin = shiftedOffset + b.min;
                node.WorldBMax = shiftedOffset + b.max;
                BakeNodeTrianglesAndClusters(node);
            }

            _currentStrokeId = 1;
            return true;
        }

        private static void BakeNodeTrianglesAndClusters(StudioNodeItem node)
        {
            var g = node?.Geom;
            var canvas = node?.Canvas;
            if (g == null || canvas == null || g.CpuVerts == null || g.CpuTris == null) return;

            var verts = g.CpuVerts;
            var norms = g.CpuNormals;
            var uvs = g.CpuUvs;
            var tris = g.CpuTris;
            int triCount = tris.Length / 3;
            if (triCount <= 0)
            {
                node.BakedTris = Array.Empty<BakedTri>();
                node.Clusters = Array.Empty<TriCluster>();
                return;
            }

            int tw = canvas.Width;
            int th = canvas.Height;
            float uvPad = 1.0f / Mathf.Max(256f, tw);
            Matrix4x4 mat = node.Matrix;

            Vector3 bMin = node.WorldBMin;
            Vector3 bSpan = node.WorldBMax - bMin;
            float invX = bSpan.x > 1e-4f ? 7.99f / bSpan.x : 0f;
            float invY = bSpan.y > 1e-4f ? 7.99f / bSpan.y : 0f;
            float invZ = bSpan.z > 1e-4f ? 7.99f / bSpan.z : 0f;

            var baked = new BakedTri[triCount];
            var sortKeys = new int[triCount];

            for (int ti = 0; ti < triCount; ti++)
            {
                int baseT = ti * 3;
                int i0 = tris[baseT];
                int i1 = tris[baseT + 1];
                int i2 = tris[baseT + 2];

                Vector3 p0 = mat.MultiplyPoint3x4(verts[i0]);
                Vector3 p1 = mat.MultiplyPoint3x4(verts[i1]);
                Vector3 p2 = mat.MultiplyPoint3x4(verts[i2]);
                Vector3 n0 = mat.MultiplyVector(norms[i0]).normalized;
                Vector3 n1 = mat.MultiplyVector(norms[i1]).normalized;
                Vector3 n2 = mat.MultiplyVector(norms[i2]).normalized;
                Vector2 uv0 = uvs[i0];
                Vector2 uv1 = uvs[i1];
                Vector2 uv2 = uvs[i2];

                float den = (uv1.y - uv2.y) * (uv0.x - uv2.x) + (uv2.x - uv1.x) * (uv0.y - uv2.y);
                float invDen = Mathf.Abs(den) >= 1e-9f ? 1f / den : 0f;

                float minU = Mathf.Min(uv0.x, Mathf.Min(uv1.x, uv2.x));
                float maxU = Mathf.Max(uv0.x, Mathf.Max(uv1.x, uv2.x));
                float minV = Mathf.Min(uv0.y, Mathf.Min(uv1.y, uv2.y));
                float maxV = Mathf.Max(uv0.y, Mathf.Max(uv1.y, uv2.y));

                float du = Mathf.Abs(uv1.x - uv0.x) + Mathf.Abs(uv2.x - uv0.x);
                float dv = Mathf.Abs(uv1.y - uv0.y) + Mathf.Abs(uv2.y - uv0.y);
                float tol = invDen != 0f
                    ? Mathf.Clamp(uvPad * Mathf.Max(du, dv) * Mathf.Abs(invDen) * 2.0f, 0.008f, 0.14f)
                    : 0f;

                float tMinX = Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x));
                float tMinY = Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y));
                float tMinZ = Mathf.Min(p0.z, Mathf.Min(p1.z, p2.z));
                float tMaxX = Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x));
                float tMaxY = Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y));
                float tMaxZ = Mathf.Max(p0.z, Mathf.Max(p1.z, p2.z));

                baked[ti] = new BakedTri
                {
                    P0x = p0.x, P0y = p0.y, P0z = p0.z,
                    P1x = p1.x, P1y = p1.y, P1z = p1.z,
                    P2x = p2.x, P2y = p2.y, P2z = p2.z,
                    E1x = p1.x - p0.x, E1y = p1.y - p0.y, E1z = p1.z - p0.z,
                    E2x = p2.x - p0.x, E2y = p2.y - p0.y, E2z = p2.z - p0.z,
                    N0x = n0.x, N0y = n0.y, N0z = n0.z,
                    N1x = n1.x, N1y = n1.y, N1z = n1.z,
                    N2x = n2.x, N2y = n2.y, N2z = n2.z,
                    BMinX = tMinX, BMinY = tMinY, BMinZ = tMinZ,
                    BMaxX = tMaxX, BMaxY = tMaxY, BMaxZ = tMaxZ,
                    U0 = uv0.x, V0 = uv0.y,
                    U1 = uv1.x, V1 = uv1.y,
                    U2 = uv2.x, V2 = uv2.y,
                    UvInvDen = invDen,
                    Tol = tol,
                    Px0 = Mathf.Clamp(Mathf.FloorToInt(minU * tw) - 1, 0, tw - 1),
                    Px1 = Mathf.Clamp(Mathf.CeilToInt(maxU * tw) + 1, 0, tw - 1),
                    Py0 = Mathf.Clamp(Mathf.FloorToInt(minV * th) - 1, 0, th - 1),
                    Py1 = Mathf.Clamp(Mathf.CeilToInt(maxV * th) + 1, 0, th - 1),
                };

                float cx = (tMinX + tMaxX) * 0.5f;
                float cy = (tMinY + tMaxY) * 0.5f;
                float cz = (tMinZ + tMaxZ) * 0.5f;
                int bx = Mathf.Clamp((int)((cx - bMin.x) * invX), 0, 7);
                int by = Mathf.Clamp((int)((cy - bMin.y) * invY), 0, 7);
                int bz = Mathf.Clamp((int)((cz - bMin.z) * invZ), 0, 7);
                sortKeys[ti] = (bx << 6) | (by << 3) | bz;
            }

            Array.Sort(sortKeys, baked);

            const int ClusterSize = 32;
            int clusterCount = (triCount + ClusterSize - 1) / ClusterSize;
            var clusters = new TriCluster[clusterCount];
            for (int c = 0; c < clusterCount; c++)
            {
                int start = c * ClusterSize;
                int count = Mathf.Min(ClusterSize, triCount - start);
                float cMinX = float.MaxValue, cMinY = float.MaxValue, cMinZ = float.MaxValue;
                float cMaxX = float.MinValue, cMaxY = float.MinValue, cMaxZ = float.MinValue;
                for (int k = 0; k < count; k++)
                {
                    ref readonly BakedTri bt = ref baked[start + k];
                    if (bt.BMinX < cMinX) cMinX = bt.BMinX;
                    if (bt.BMinY < cMinY) cMinY = bt.BMinY;
                    if (bt.BMinZ < cMinZ) cMinZ = bt.BMinZ;
                    if (bt.BMaxX > cMaxX) cMaxX = bt.BMaxX;
                    if (bt.BMaxY > cMaxY) cMaxY = bt.BMaxY;
                    if (bt.BMaxZ > cMaxZ) cMaxZ = bt.BMaxZ;
                }
                clusters[c] = new TriCluster
                {
                    Start = start,
                    Count = count,
                    BMinX = cMinX, BMinY = cMinY, BMinZ = cMinZ,
                    BMaxX = cMaxX, BMaxY = cMaxY, BMaxZ = cMaxZ,
                };
            }

            node.BakedTris = baked;
            node.Clusters = clusters;
        }

        private static void MarkAllCanvasesDirty(bool themeDirty, bool atlasDirty)
        {
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (themeDirty)
                {
                    c.ThemeOffDirty = true;
                    c.ThemeOnDirty = true;
                }
                if (atlasDirty) c.MarkFullDirty();
            }
        }

        private static bool IsCanvasAllowedByFilter(PartPaintCanvas canvas)
        {
            if (canvas == null) return false;
            if (_targetSlotFilter < 0) return true;
            return (int)canvas.Slot == _targetSlotFilter;
        }

        // ---------------------------------------------------------------------
        // 每帧刷新与交互核心
        // ---------------------------------------------------------------------

        internal static void TickUpdate()
        {
            if (!_isOpen) return;

            if (_targetMech == null || _targetMech.Vehicle == null || _targetMech.Vehicle.driverCharacterController != null)
            {
                Close(applyChanges: false);
                return;
            }

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            if (Screen.width != _lastScreenW || Screen.height != _lastScreenH)
            {
                BuildOrRefreshCanvas();
                RefreshUiTextsAndVisuals();
                _renderDirty = true;
            }

            if (_pendingImportDone)
            {
                _pendingImportDone = false;
                string p = _pendingImportFilePath;
                _pendingImportFilePath = null;
                if (!string.IsNullOrEmpty(p))
                    HandleImportedImagePath(p);
                RefreshUiTextsAndVisuals();
            }

            if (_fileDialogBusy)
            {
                SyncPreviewTexturesIfDirty();
                if (_renderDirty)
                {
                    Render3DPreviewToRt();
                    _renderDirty = false;
                }
                return;
            }

            HandleKeyboardShortcuts();
            if (!_isOpen) return;

            HandleSlidersDrag();
            HandleViewportPointer();

            SyncPreviewTexturesIfDirty();
            if (_renderDirty)
            {
                Render3DPreviewToRt();
                _renderDirty = false;
            }

            if (_toastUntil > 0f && Time.unscaledTime > _toastUntil)
            {
                _toastUntil = 0f;
                _toastMsg = "";
                UpdateStatusBarText();
            }
        }

        private static void HandleKeyboardShortcuts()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close(applyChanges: false);
                return;
            }

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.Z))
            {
                PerformUndo();
                return;
            }
            if (ctrl && Input.GetKeyDown(KeyCode.Y))
            {
                PerformRedo();
                return;
            }
            if (ctrl && Input.GetKeyDown(KeyCode.S))
            {
                Close(applyChanges: true);
                return;
            }

            if (_tool == PaintTool.Decal)
            {
                float rotDelta = 0f;
                if (Input.GetKey(KeyCode.LeftBracket) || Input.GetKey(KeyCode.Comma)) rotDelta -= 75f * Time.unscaledDeltaTime;
                if (Input.GetKey(KeyCode.RightBracket) || Input.GetKey(KeyCode.Period)) rotDelta += 75f * Time.unscaledDeltaTime;
                if (Mathf.Abs(rotDelta) > 0.01f)
                {
                    _decalAngleDeg = Mathf.Repeat(_decalAngleDeg + rotDelta + 180f, 360f) - 180f;
                    RefreshSliderVisuals();
                    _renderDirty = true;
                }
                if (Input.GetKeyDown(KeyCode.F))
                {
                    _decalFlipX = !_decalFlipX;
                    RefreshToggleVisuals();
                }
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.LeftBracket))
                {
                    _brushRadiusNorm = Mathf.Clamp01(_brushRadiusNorm - 0.06f);
                    RefreshSliderVisuals();
                    _renderDirty = true;
                }
                else if (Input.GetKeyDown(KeyCode.RightBracket))
                {
                    _brushRadiusNorm = Mathf.Clamp01(_brushRadiusNorm + 0.06f);
                    RefreshSliderVisuals();
                    _renderDirty = true;
                }
            }
        }

        private static void HandleSlidersDrag()
        {
            if (!Input.GetMouseButton(0))
            {
                _activeSliderKey = "";
                return;
            }

            Vector2 mp = Input.mousePosition;
            if (Input.GetMouseButtonDown(0))
            {
                if (TryHitSliderTrack(_sizeTrackRt, mp, out float u1)) { _activeSliderKey = "size"; ApplySliderValue("size", u1); return; }
                if (TryHitSliderTrack(_opacityTrackRt, mp, out float u2)) { _activeSliderKey = "opacity"; ApplySliderValue("opacity", u2); return; }
                if (TryHitSliderTrack(_angleTrackRt, mp, out float u3)) { _activeSliderKey = "angle"; ApplySliderValue("angle", u3); return; }
                if (TryHitSliderTrack(_rTrackRt, mp, out float ur)) { _activeSliderKey = "r"; ApplySliderValue("r", ur); return; }
                if (TryHitSliderTrack(_gTrackRt, mp, out float ug)) { _activeSliderKey = "g"; ApplySliderValue("g", ug); return; }
                if (TryHitSliderTrack(_bTrackRt, mp, out float ub)) { _activeSliderKey = "b"; ApplySliderValue("b", ub); return; }
            }
            else if (!string.IsNullOrEmpty(_activeSliderKey))
            {
                RectTransform rt = _activeSliderKey switch
                {
                    "size" => _sizeTrackRt,
                    "opacity" => _opacityTrackRt,
                    "angle" => _angleTrackRt,
                    "r" => _rTrackRt,
                    "g" => _gTrackRt,
                    "b" => _bTrackRt,
                    _ => null,
                };
                if (rt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, mp, null, out Vector2 lp))
                {
                    float u = Mathf.Clamp01((lp.x - rt.rect.xMin) / Mathf.Max(1f, rt.rect.width));
                    ApplySliderValue(_activeSliderKey, u);
                }
            }
        }

        private static bool TryHitSliderTrack(RectTransform rt, Vector2 screenPos, out float u01)
        {
            u01 = 0f;
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, null, out Vector2 lp)) return false;
            Rect r = rt.rect;
            if (lp.x < r.xMin - 4f || lp.x > r.xMax + 4f || lp.y < r.yMin - 6f || lp.y > r.yMax + 6f) return false;
            u01 = Mathf.Clamp01((lp.x - r.xMin) / Mathf.Max(1f, r.width));
            return true;
        }

        private static void ApplySliderValue(string key, float u01)
        {
            switch (key)
            {
                case "size":
                    _brushRadiusNorm = u01;
                    _renderDirty = true;
                    break;
                case "opacity":
                    _opacity = Mathf.Lerp(0.10f, 1.0f, u01);
                    break;
                case "angle":
                    _decalAngleDeg = Mathf.Lerp(-180f, 180f, u01);
                    _renderDirty = true;
                    break;
                case "r":
                    _activeColor = new Color32((byte)Mathf.RoundToInt(u01 * 255f), _activeColor.g, _activeColor.b, 255);
                    break;
                case "g":
                    _activeColor = new Color32(_activeColor.r, (byte)Mathf.RoundToInt(u01 * 255f), _activeColor.b, 255);
                    break;
                case "b":
                    _activeColor = new Color32(_activeColor.r, _activeColor.g, (byte)Mathf.RoundToInt(u01 * 255f), 255);
                    break;
            }
            RefreshSliderVisuals();
            RefreshSwatchVisuals();
        }

        private static void HandleViewportPointer()
        {
            if (_viewportRt == null || !string.IsNullOrEmpty(_activeSliderKey)) return;

            Vector2 mp = Input.mousePosition;
            bool insideViewport = RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewportRt, mp, null, out Vector2 localPt) &&
                                  _viewportRt.rect.Contains(localPt);

            if (insideViewport)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f)
                {
                    if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    {
                        _brushRadiusNorm = Mathf.Clamp01(_brushRadiusNorm + wheel * 0.045f);
                        RefreshSliderVisuals();
                        _renderDirty = true;
                    }
                    else
                    {
                        _camDist = Mathf.Clamp(_camDist - wheel * 0.65f, 3.0f, 15.0f);
                        _renderDirty = true;
                    }
                }
            }

            bool startOrbit = (insideViewport && Input.GetMouseButtonDown(1)) ||
                              (insideViewport && _tool == PaintTool.OrbitOnly && Input.GetMouseButtonDown(0));
            if (startOrbit)
            {
                _isOrbitDragging = true;
                _prevDragMousePos = mp;
            }
            if (_isOrbitDragging)
            {
                if (!Input.GetMouseButton(1) && !(_tool == PaintTool.OrbitOnly && Input.GetMouseButton(0)))
                {
                    _isOrbitDragging = false;
                }
                else
                {
                    Vector2 delta = mp - _prevDragMousePos;
                    _prevDragMousePos = mp;
                    if (delta.sqrMagnitude > 0.01f)
                    {
                        _camYawDeg = Mathf.Repeat(_camYawDeg + delta.x * 0.42f + 180f, 360f) - 180f;
                        _camPitchDeg = Mathf.Clamp(_camPitchDeg - delta.y * 0.36f, -22f, 88f);
                        _renderDirty = true;
                    }
                }
            }

            if (insideViewport && Input.GetMouseButtonDown(2))
            {
                _isPanDragging = true;
                _prevDragMousePos = mp;
            }
            if (_isPanDragging)
            {
                if (!Input.GetMouseButton(2))
                {
                    _isPanDragging = false;
                }
                else
                {
                    Vector2 delta = mp - _prevDragMousePos;
                    _prevDragMousePos = mp;
                    if (delta.sqrMagnitude > 0.01f && _stageCam != null)
                    {
                        UpdateStageCameraTransform();
                        float panScale = _camDist * 0.0014f;
                        _camFocusOffset -= _stageCam.transform.right * (delta.x * panScale);
                        _camFocusOffset -= _stageCam.transform.up * (delta.y * panScale);
                        _camFocusOffset.x = Mathf.Clamp(_camFocusOffset.x, -3.0f, 3.0f);
                        _camFocusOffset.y = Mathf.Clamp(_camFocusOffset.y, -2.5f, 2.5f);
                        _camFocusOffset.z = Mathf.Clamp(_camFocusOffset.z, -3.0f, 3.0f);
                        _renderDirty = true;
                    }
                }
            }

            if (insideViewport && !_isOrbitDragging && !_isPanDragging && _tool != PaintTool.OrbitOnly)
            {
                Rect r = _viewportRt.rect;
                float uScr = Mathf.Clamp01((localPt.x - r.xMin) / Mathf.Max(1f, r.width));
                float vScr = Mathf.Clamp01((localPt.y - r.yMin) / Mathf.Max(1f, r.height));

                UpdateStageCameraTransform();
                float tanHalf = Mathf.Tan(_stageCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float asp = _stageRt != null && _stageRt.height > 0 ? (float)_stageRt.width / _stageRt.height : 1.333f;
                Vector3 camOrig = _stageCamGo.transform.position;
                Vector3 camFwd = _stageCamGo.transform.forward;
                Vector3 camRgt = _stageCamGo.transform.right;
                Vector3 camUp = _stageCamGo.transform.up;
                Vector3 rDir = (camFwd + camRgt * ((uScr * 2f - 1f) * tanHalf * asp) + camUp * ((vScr * 2f - 1f) * tanHalf)).normalized;
                Ray ray = new Ray(camOrig, rDir);

                bool hitFound = RaycastMech3D(ray, out Vector3 hitPos, out Vector3 hitNorm, out PartPaintCanvas hitCanvas, out int hitTexPxIdx, out string hitNodeName);
                bool prevHover = _hasHoverHit;
                Vector3 prevHPos = _hoverHitPos;
                Vector3 prevHNorm = _hoverHitNorm;

                _hasHoverHit = hitFound;
                _hoverHitCanvas = hitCanvas;
                _hoverHitPxIdx = hitTexPxIdx;
                if (hitFound)
                {
                    _hoverHitPos = hitPos;
                    _hoverHitNorm = hitNorm;
                    ComputeTangentFrame(hitNorm, _stageCam.transform.right, _stageCam.transform.up, _decalAngleDeg, out _hoverHitRight, out _hoverHitUp);
                    if (!prevHover || (hitPos - prevHPos).sqrMagnitude > 1e-6f || Vector3.Dot(hitNorm, prevHNorm) < 0.999f)
                        _renderDirty = true;
                }
                else if (prevHover)
                {
                    _renderDirty = true;
                }

                if (Input.GetMouseButtonDown(0) && hitFound)
                {
                    if (_tool == PaintTool.Eyedropper)
                    {
                        SampleColorFromCanvas(hitCanvas, hitTexPxIdx);
                    }
                    else if (_tool == PaintTool.Decal)
                    {
                        if (_selectedDecal != null)
                        {
                            BeginNextStrokeId();
                            var stampStep = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
                            StampDecal3D(hitPos, hitNorm, _hoverHitRight, _hoverHitUp, stampStep);
                            if (stampStep.Layers.Count > 0)
                            {
                                PushCompletedUndoStep(stampStep);
                                _renderDirty = true;
                                _hasUnsavedChanges = true;
                                PlaySpraySound();
                            }
                            else if (_targetSlotFilter >= 0)
                            {
                                string sn = TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter);
                                SetLocalToast(TitanL10n.L2($"当前仅锁定涂装【{sn}】，请切回「全机」或瞄准目标部位！", $"Locked to [{sn}] only. Switch back to [All] or aim at that part!"));
                            }
                        }
                        else
                        {
                            SetLocalToast(TitanL10n.L2("请先在右侧贴纸库选择一张贴纸，或点击【从电脑导入本地图片】！", "Select a decal on the right or click [Import Image] first!"));
                        }
                    }
                    else
                    {
                        BeginNextStrokeId();
                        _pendingStrokeUndo = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
                        _isPaintingStroke = true;
                        _prevStrokePos = hitPos;
                        _prevStrokeNorm = hitNorm;
                        BakeBrushSegment3D(hitPos, hitPos, hitNorm, _pendingStrokeUndo);
                        _renderDirty = true;
                    }
                }
                else if (_isPaintingStroke && Input.GetMouseButton(0) && hitFound)
                {
                    float minStep = Mathf.Max(0.008f, GetActiveBrushWorldRadius() * 0.16f);
                    if ((hitPos - _prevStrokePos).sqrMagnitude >= minStep * minStep)
                    {
                        Vector3 avgNorm = _prevStrokeNorm + hitNorm;
                        avgNorm = avgNorm.sqrMagnitude > 1e-5f ? avgNorm.normalized : hitNorm;
                        BakeBrushSegment3D(_prevStrokePos, hitPos, avgNorm, _pendingStrokeUndo);
                        _prevStrokePos = hitPos;
                        _prevStrokeNorm = hitNorm;
                        _renderDirty = true;
                    }
                }

                if (_hoverInfoTxt != null)
                {
                    if (hitFound)
                    {
                        string partLabel = FormatPartFriendlyName(hitNodeName, hitCanvas);
                        string lockHint = (_targetSlotFilter >= 0 && hitCanvas != null && (int)hitCanvas.Slot != _targetSlotFilter)
                            ? $"（当前锁定【{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}】）"
                            : "";
                        _hoverInfoTxt.text = _tool == PaintTool.Decal
                            ? TitanL10n.L(
                                $"瞄准：{partLabel}{lockHint} · 左键印上贴纸 ([ / ] 旋转 · Ctrl+滚轮缩放 · F 翻转)",
                                $"瞄準：{partLabel}{lockHint} · 左鍵印上貼紙 ([ / ] 旋轉 · Ctrl+滾輪縮放 · F 翻轉)",
                                $"Target: {partLabel}{lockHint} · LMB Stamp ([ / ] Rot · Ctrl+Wheel Scale · F Flip)")
                            : TitanL10n.L(
                                $"瞄准：{partLabel}{lockHint} · 按住左键涂装 · 右键 360° 转机 · 滚轮缩放",
                                $"瞄準：{partLabel}{lockHint} · 按住左鍵塗裝 · 右鍵 360° 轉機 · 滾輪縮放",
                                $"Target: {partLabel}{lockHint} · Hold LMB Paint · RMB Orbit 360° · Wheel Zoom");
                    }
                    else
                    {
                        _hoverInfoTxt.text = TitanL10n.L(
                            "右键拖拽 360° 转机 · 中键平移 · 滚轮缩放 · 左键直接在 3D 机甲装甲上涂装与贴纸",
                            "右鍵拖曳 360° 轉機 · 中鍵平移 · 滾輪縮放 · 左鍵直接在 3D 機甲裝甲上塗裝與貼紙",
                            "RMB Drag Orbit 360° · MMB Pan · Wheel Zoom · LMB Paint & Stamp Directly on 3D Mech");
                    }
                }
            }
            else
            {
                if (_hasHoverHit)
                {
                    _hasHoverHit = false;
                    _hoverHitCanvas = null;
                    _hoverHitPxIdx = -1;
                    _renderDirty = true;
                }
            }

            if (_isPaintingStroke && !Input.GetMouseButton(0))
            {
                _isPaintingStroke = false;
                CommitPendingStrokeUndo();
            }
        }

        private static string FormatPartFriendlyName(string nodeName, PartPaintCanvas canvas)
        {
            if (canvas != null && TitanModularCatalog.PartsById.TryGetValue(canvas.PartId, out var pdef))
                return $"{TitanModularCatalog.GetSlotNameCn(canvas.Slot)}·{TitanModularCatalog.GetPartDisplayName(pdef)}";
            return nodeName ?? TitanL10n.L2("机甲装甲", "Mech Armor");
        }

        // ---------------------------------------------------------------------
        // 纯托管 3D 射线求交
        // ---------------------------------------------------------------------

        private static bool IntersectRayBox(
            float ox, float oy, float oz,
            float dx, float dy, float dz,
            float mnX, float mnY, float mnZ,
            float mxX, float mxY, float mxZ,
            float maxDist)
        {
            float tmin = 0f;
            float tmax = maxDist;

            if (Mathf.Abs(dx) < 1e-7f) { if (ox < mnX || ox > mxX) return false; }
            else
            {
                float inv = 1f / dx;
                float t1 = (mnX - ox) * inv;
                float t2 = (mxX - ox) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return false;
            }

            if (Mathf.Abs(dy) < 1e-7f) { if (oy < mnY || oy > mxY) return false; }
            else
            {
                float inv = 1f / dy;
                float t1 = (mnY - oy) * inv;
                float t2 = (mxY - oy) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return false;
            }

            if (Mathf.Abs(dz) < 1e-7f) { if (oz < mnZ || oz > mxZ) return false; }
            else
            {
                float inv = 1f / dz;
                float t1 = (mnZ - oz) * inv;
                float t2 = (mxZ - oz) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return false;
            }

            return true;
        }

        private static bool RaycastMech3D(
            Ray worldRay,
            out Vector3 bestPos,
            out Vector3 bestNorm,
            out PartPaintCanvas bestCanvas,
            out int bestTexIdx,
            out string bestNodeName)
        {
            bestPos = Vector3.zero;
            bestNorm = Vector3.up;
            bestCanvas = null;
            bestTexIdx = -1;
            bestNodeName = "";
            float bestDist = 100f;
            bool hitAny = false;

            float ox = worldRay.origin.x, oy = worldRay.origin.y, oz = worldRay.origin.z;
            Vector3 wDir = worldRay.direction;
            float dx = wDir.x, dy = wDir.y, dz = wDir.z;

            for (int n = 0; n < _activeNodes.Count; n++)
            {
                var node = _activeNodes[n];
                var canvas = node.Canvas;
                var baked = node.BakedTris;
                var clusters = node.Clusters;
                if (canvas == null || baked == null || clusters == null || clusters.Length == 0) continue;

                if (!IntersectRayBox(ox, oy, oz, dx, dy, dz,
                    node.WorldBMin.x, node.WorldBMin.y, node.WorldBMin.z,
                    node.WorldBMax.x, node.WorldBMax.y, node.WorldBMax.z, bestDist))
                    continue;

                for (int c = 0; c < clusters.Length; c++)
                {
                    ref readonly TriCluster cl = ref clusters[c];
                    if (!IntersectRayBox(ox, oy, oz, dx, dy, dz,
                        cl.BMinX, cl.BMinY, cl.BMinZ,
                        cl.BMaxX, cl.BMaxY, cl.BMaxZ, bestDist))
                        continue;

                    int end = cl.Start + cl.Count;
                    for (int t = cl.Start; t < end; t++)
                    {
                        ref readonly BakedTri bt = ref baked[t];
                        // pvec = Cross(wDir, E2)
                        float px = dy * bt.E2z - dz * bt.E2y;
                        float py = dz * bt.E2x - dx * bt.E2z;
                        float pz = dx * bt.E2y - dy * bt.E2x;
                        float det = bt.E1x * px + bt.E1y * py + bt.E1z * pz;
                        if (det > -1e-7f && det < 1e-7f) continue;

                        float invDet = 1f / det;
                        float tx = ox - bt.P0x;
                        float ty = oy - bt.P0y;
                        float tz = oz - bt.P0z;
                        float u = (tx * px + ty * py + tz * pz) * invDet;
                        if (u < 0f || u > 1f) continue;

                        // qvec = Cross(tvec, E1)
                        float qx = ty * bt.E1z - tz * bt.E1y;
                        float qy = tz * bt.E1x - tx * bt.E1z;
                        float qz = tx * bt.E1y - ty * bt.E1x;
                        float v = (dx * qx + dy * qy + dz * qz) * invDet;
                        if (v < 0f || u + v > 1f) continue;

                        float tWorld = (bt.E2x * qx + bt.E2y * qy + bt.E2z * qz) * invDet;
                        if (tWorld <= 0.001f || tWorld >= bestDist) continue;

                        float w0 = 1f - u - v;
                        float wnx = bt.N0x * w0 + bt.N1x * u + bt.N2x * v;
                        float wny = bt.N0y * w0 + bt.N1y * u + bt.N2y * v;
                        float wnz = bt.N0z * w0 + bt.N1z * u + bt.N2z * v;
                        float wnLenSq = wnx * wnx + wny * wny + wnz * wnz;
                        if (wnLenSq < 1e-8f) continue;
                        float invWnLen = 1f / Mathf.Sqrt(wnLenSq);
                        wnx *= invWnLen; wny *= invWnLen; wnz *= invWnLen;

                        if (wnx * dx + wny * dy + wnz * dz > 0.04f) continue;

                        bestDist = tWorld;
                        bestPos = new Vector3(ox + dx * tWorld, oy + dy * tWorld, oz + dz * tWorld);
                        bestNorm = new Vector3(wnx, wny, wnz);
                        bestCanvas = canvas;
                        bestNodeName = node.NodeName;
                        hitAny = true;

                        float hitU = bt.U0 * w0 + bt.U1 * u + bt.U2 * v;
                        float hitV = bt.V0 * w0 + bt.V1 * u + bt.V2 * v;
                        int pxIdx = Mathf.Clamp(Mathf.FloorToInt(hitU * canvas.Width), 0, canvas.Width - 1);
                        int pyIdx = Mathf.Clamp(Mathf.FloorToInt(hitV * canvas.Height), 0, canvas.Height - 1);
                        bestTexIdx = pyIdx * canvas.Width + pxIdx;
                    }
                }
            }

            return hitAny;
        }

        // ---------------------------------------------------------------------
        // 3D 跨模块跨 UV 岛涂装核心（画笔 / 喷枪 / 橡皮 / 3D 贴纸 / 对称镜像 / 油漆桶）
        // ---------------------------------------------------------------------

        private static float GetActiveBrushWorldRadius()
        {
            if (_tool == PaintTool.Decal)
                return Mathf.Lerp(0.14f, 1.25f, _brushRadiusNorm);
            return Mathf.Lerp(0.025f, 0.34f, _brushRadiusNorm);
        }

        private static void ComputeTangentFrame(Vector3 normal, Vector3 camRight, Vector3 camUp, float angleDeg, out Vector3 outRight, out Vector3 outUp)
        {
            Vector3 n = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
            Vector3 r = camRight - n * Vector3.Dot(camRight, n);
            if (r.sqrMagnitude < 1e-4f)
            {
                Vector3 alt = Mathf.Abs(n.y) > 0.85f ? Vector3.right : Vector3.up;
                r = Vector3.Cross(alt, n);
            }
            r.Normalize();

            Vector3 u = Vector3.Cross(r, n);
            if (u.sqrMagnitude < 1e-4f) u = camUp;
            u.Normalize();
            if (Vector3.Dot(u, camUp) < 0f && Mathf.Abs(Vector3.Dot(u, camUp)) > 0.25f)
            {
                u = -u;
                r = -r;
            }

            if (Mathf.Abs(angleDeg) > 0.01f)
            {
                float rad = angleDeg * Mathf.Deg2Rad;
                float c = Mathf.Cos(rad);
                float s = Mathf.Sin(rad);
                outRight = (r * c + u * s).normalized;
                outUp = (-r * s + u * c).normalized;
            }
            else
            {
                outRight = r;
                outUp = u;
            }
        }

        private static void SampleColorFromCanvas(PartPaintCanvas canvas, int hitTexPxIdx)
        {
            if (canvas == null || canvas.CompositePixels == null || hitTexPxIdx < 0 || hitTexPxIdx >= canvas.CompositePixels.Length)
                return;
            Color32 c = canvas.CompositePixels[hitTexPxIdx];
            _activeColor = new Color32(c.r, c.g, c.b, 255);
            _tool = PaintTool.Brush;
            RefreshToolButtons();
            RefreshSwatchVisuals();
            RefreshSliderVisuals();
            SetLocalToast(TitanL10n.L2($"已吸取颜色 RGB({c.r},{c.g},{c.b}) 并切换回画笔", $"Picked RGB({c.r},{c.g},{c.b}) and switched back to Brush"));
        }

        private static float DistanceSqPointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-8f) return (p - a).sqrMagnitude;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            Vector3 closest = a + ab * t;
            return (p - closest).sqrMagnitude;
        }

        private static void BeginNextStrokeId()
        {
            unchecked { _currentStrokeId++; }
            if (_currentStrokeId == 0)
            {
                _currentStrokeId = 1;
                for (int i = 0; i < _orderedCanvases.Count; i++)
                {
                    var c = _orderedCanvases[i];
                    if (c?.StrokeStampIds != null)
                        Array.Clear(c.StrokeStampIds, 0, c.StrokeStampIds.Length);
                }
            }
        }

        private static void EnsureCanvasBackedUpInStep(UndoStep step, PartPaintCanvas canvas)
        {
            if (step == null || canvas == null || canvas.WorkingPixels == null) return;
            if (step.Layers.ContainsKey(canvas.PartId)) return;
            var copy = new Color32[canvas.WorkingPixels.Length];
            Array.Copy(canvas.WorkingPixels, copy, copy.Length);
            step.Layers[canvas.PartId] = copy;
        }

        private static void BakeBrushSegment3D(Vector3 segStart, Vector3 segEnd, Vector3 avgNorm, UndoStep undoStep)
        {
            float rad = GetActiveBrushWorldRadius();
            bool isErase = _tool == PaintTool.Eraser;
            bool isSoft = _tool == PaintTool.Airbrush;

            BakeBrushSingleSide(segStart, segEnd, avgNorm, rad, isSoft, isErase, undoStep);
            if (_mirrorSymmetry)
            {
                Vector3 mStart = new Vector3(-segStart.x, segStart.y, segStart.z);
                Vector3 mEnd = new Vector3(-segEnd.x, segEnd.y, segEnd.z);
                Vector3 mNorm = new Vector3(-avgNorm.x, avgNorm.y, avgNorm.z);
                BakeBrushSingleSide(mStart, mEnd, mNorm, rad, isSoft, isErase, undoStep);
            }
        }

        private static void BakeBrushSingleSide(
            Vector3 segA,
            Vector3 segB,
            Vector3 projNorm,
            float radius,
            bool softAirbrush,
            bool isEraser,
            UndoStep undoStep)
        {
            float pad = radius * 1.15f;
            float bMinX = (segA.x < segB.x ? segA.x : segB.x) - pad;
            float bMinY = (segA.y < segB.y ? segA.y : segB.y) - pad;
            float bMinZ = (segA.z < segB.z ? segA.z : segB.z) - pad;
            float bMaxX = (segA.x > segB.x ? segA.x : segB.x) + pad;
            float bMaxY = (segA.y > segB.y ? segA.y : segB.y) + pad;
            float bMaxZ = (segA.z > segB.z ? segA.z : segB.z) + pad;

            float radSq = radius * radius;
            float invRadius = 1f / Mathf.Max(1e-5f, radius);
            float depthLimit = Mathf.Max(0.24f, radius * 1.65f);
            float pnX = projNorm.x, pnY = projNorm.y, pnZ = projNorm.z;

            float ax = segA.x, ay = segA.y, az = segA.z;
            float bx = segB.x, by = segB.y, bz = segB.z;
            float abx = bx - ax, aby = by - ay, abz = bz - az;
            float abLenSq = abx * abx + aby * aby + abz * abz;
            bool hasSeg = abLenSq >= 1e-8f;
            float invAbLenSq = hasSeg ? (1f / abLenSq) : 0f;
            ushort strokeId = _currentStrokeId;

            for (int n = 0; n < _activeNodes.Count; n++)
            {
                var node = _activeNodes[n];
                var canvas = node.Canvas;
                var baked = node.BakedTris;
                var clusters = node.Clusters;
                if (canvas == null || baked == null || clusters == null || clusters.Length == 0) continue;
                if (!IsCanvasAllowedByFilter(canvas)) continue;
                if (node.WorldBMax.x < bMinX || node.WorldBMin.x > bMaxX ||
                    node.WorldBMax.y < bMinY || node.WorldBMin.y > bMaxY ||
                    node.WorldBMax.z < bMinZ || node.WorldBMin.z > bMaxZ)
                    continue;

                int tw = canvas.Width;
                int th = canvas.Height;
                float invTw = 1f / tw;
                float invTh = 1f / th;
                byte[] protMask = canvas.ProtectedMask;
                bool checkProtect = _protectDetails && protMask != null && protMask.Length == tw * th;
                ushort[] stampIds = canvas.StrokeStampIds;
                byte[] covBytes = canvas.StrokeCovBytes;
                Color32[] workPx = canvas.WorkingPixels;

                int dMinX = int.MaxValue, dMinY = int.MaxValue;
                int dMaxX = int.MinValue, dMaxY = int.MinValue;

                for (int c = 0; c < clusters.Length; c++)
                {
                    ref readonly TriCluster cl = ref clusters[c];
                    if (cl.BMaxX < bMinX || cl.BMinX > bMaxX ||
                        cl.BMaxY < bMinY || cl.BMinY > bMaxY ||
                        cl.BMaxZ < bMinZ || cl.BMinZ > bMaxZ)
                        continue;

                    int end = cl.Start + cl.Count;
                    for (int t = cl.Start; t < end; t++)
                    {
                        ref readonly BakedTri bt = ref baked[t];
                        if (bt.UvInvDen == 0f) continue;
                        if (bt.BMaxX < bMinX || bt.BMinX > bMaxX ||
                            bt.BMaxY < bMinY || bt.BMinY > bMaxY ||
                            bt.BMaxZ < bMinZ || bt.BMinZ > bMaxZ)
                            continue;

                        if ((bt.N0x * pnX + bt.N0y * pnY + bt.N0z * pnZ) < 0.05f &&
                            (bt.N1x * pnX + bt.N1y * pnY + bt.N1z * pnZ) < 0.05f &&
                            (bt.N2x * pnX + bt.N2y * pnY + bt.N2z * pnZ) < 0.05f)
                            continue;

                        float du12 = bt.U2 - bt.U1;
                        float dv12 = bt.V1 - bt.V2;
                        float dv20 = bt.V2 - bt.V0;
                        float du02 = bt.U0 - bt.U2;
                        float u2 = bt.U2;
                        float v2 = bt.V2;
                        float invDen = bt.UvInvDen;
                        float tol = bt.Tol;

                        for (int py = bt.Py0; py <= bt.Py1; py++)
                        {
                            float pv = (py + 0.5f) * invTh;
                            float dPv = pv - v2;
                            int rowOff = py * tw;
                            for (int px = bt.Px0; px <= bt.Px1; px++)
                            {
                                float dPu = (px + 0.5f) * invTw - u2;
                                float w0 = (dv12 * dPu + du12 * dPv) * invDen;
                                if (w0 < -tol) continue;
                                float w1 = (dv20 * dPu + du02 * dPv) * invDen;
                                if (w1 < -tol) continue;
                                float w2 = 1f - w0 - w1;
                                if (w2 < -tol) continue;

                                int idx = rowOff + px;
                                if (checkProtect && protMask[idx] != 0) continue;

                                float cw0 = w0 < 0f ? 0f : (w0 > 1f ? 1f : w0);
                                float cw1 = w1 < 0f ? 0f : (w1 > 1f ? 1f : w1);
                                float cw2 = w2 < 0f ? 0f : (w2 > 1f ? 1f : w2);
                                float cwSum = cw0 + cw1 + cw2;
                                if (cwSum < 1e-5f) continue;
                                float invCw = 1f / cwSum;
                                cw0 *= invCw; cw1 *= invCw; cw2 *= invCw;

                                float n3x = bt.N0x * cw0 + bt.N1x * cw1 + bt.N2x * cw2;
                                float n3y = bt.N0y * cw0 + bt.N1y * cw1 + bt.N2y * cw2;
                                float n3z = bt.N0z * cw0 + bt.N1z * cw1 + bt.N2z * cw2;
                                float nDot = n3x * pnX + n3y * pnY + n3z * pnZ;
                                if (nDot <= 0f || nDot * nDot < 0.0064f * (n3x * n3x + n3y * n3y + n3z * n3z))
                                    continue;

                                float p3x = bt.P0x * cw0 + bt.P1x * cw1 + bt.P2x * cw2;
                                float p3y = bt.P0y * cw0 + bt.P1y * cw1 + bt.P2y * cw2;
                                float p3z = bt.P0z * cw0 + bt.P1z * cw1 + bt.P2z * cw2;

                                float depth = (p3x - bx) * pnX + (p3y - by) * pnY + (p3z - bz) * pnZ;
                                if (depth < -depthLimit || depth > depthLimit) continue;

                                float distSq;
                                if (hasSeg)
                                {
                                    float projT = ((p3x - ax) * abx + (p3y - ay) * aby + (p3z - az) * abz) * invAbLenSq;
                                    if (projT < 0f) projT = 0f;
                                    else if (projT > 1f) projT = 1f;
                                    float rx = p3x - (ax + abx * projT);
                                    float ry = p3y - (ay + aby * projT);
                                    float rz = p3z - (az + abz * projT);
                                    distSq = rx * rx + ry * ry + rz * rz;
                                }
                                else
                                {
                                    float rx = p3x - ax, ry = p3y - ay, rz = p3z - az;
                                    distSq = rx * rx + ry * ry + rz * rz;
                                }
                                if (distSq >= radSq) continue;

                                float normD = Mathf.Sqrt(distSq) * invRadius;
                                float falloff = softAirbrush
                                    ? Mathf.Pow(1f - normD, 1.85f)
                                    : Mathf.Clamp01((1f - normD) * 6.5f);
                                float cov = Mathf.Clamp01(falloff * _opacity);
                                if (cov <= 0.004f) continue;

                                float prevCov = (stampIds[idx] == strokeId) ? (covBytes[idx] * (1f / 255f)) : 0f;
                                if (cov <= prevCov + 0.004f) continue;

                                EnsureCanvasBackedUpInStep(undoStep, canvas);

                                float deltaCov = (cov - prevCov) / Mathf.Max(0.01f, 1f - prevCov);
                                int newCovB = Mathf.Clamp((int)(cov * 255f + 0.5f), 1, 255);
                                stampIds[idx] = strokeId;
                                covBytes[idx] = (byte)newCovB;

                                if (isEraser)
                                {
                                    Color32 oldPx = workPx[idx];
                                    int newA = Mathf.Clamp((int)(oldPx.a * (1f - cov) + 0.5f), 0, 255);
                                    workPx[idx] = new Color32(oldPx.r, oldPx.g, oldPx.b, (byte)newA);
                                }
                                else
                                {
                                    BlendColorIntoLayer(workPx, idx, _activeColor, deltaCov);
                                }

                                if (px < dMinX) dMinX = px;
                                if (px > dMaxX) dMaxX = px;
                                if (py < dMinY) dMinY = py;
                                if (py > dMaxY) dMaxY = py;
                            }
                        }
                    }
                }

                if (dMinX <= dMaxX && dMinY <= dMaxY)
                    canvas.ExpandDirtyRect(dMinX, dMinY, dMaxX, dMaxY);
            }
        }

        private static void StampDecal3D(Vector3 hitPos, Vector3 hitNorm, Vector3 hitRight, Vector3 hitUp, UndoStep undoStep)
        {
            if (_selectedDecal == null || _selectedDecal.Pixels == null) return;
            float halfW = GetActiveBrushWorldRadius();
            float aspect = _selectedDecal.Height > 0 ? (float)_selectedDecal.Height / _selectedDecal.Width : 1f;
            float halfH = halfW * aspect;
            Vector3 projNorm = _decalCamProj && _stageCam != null ? (-_stageCam.transform.forward).normalized : hitNorm.normalized;

            Vector3 rUse = hitRight;
            Vector3 uUse = hitUp;
            if (_decalCamProj && _stageCam != null)
                ComputeTangentFrame(projNorm, _stageCam.transform.right, _stageCam.transform.up, _decalAngleDeg, out rUse, out uUse);

            StampDecalSingleSide(hitPos, projNorm, rUse, uUse, halfW, halfH, undoStep);
            if (_mirrorSymmetry)
            {
                Vector3 mPos = new Vector3(-hitPos.x, hitPos.y, hitPos.z);
                Vector3 mNorm = new Vector3(-projNorm.x, projNorm.y, projNorm.z);
                Vector3 mRight = new Vector3(-rUse.x, rUse.y, rUse.z);
                Vector3 mUp = new Vector3(-uUse.x, uUse.y, uUse.z);
                StampDecalSingleSide(mPos, mNorm, mRight, mUp, halfW, halfH, undoStep);
            }
        }

        private static void StampDecalSingleSide(Vector3 center, Vector3 projNorm, Vector3 rightAxis, Vector3 upAxis, float halfW, float halfH, UndoStep undoStep)
        {
            float boundR = Mathf.Sqrt(halfW * halfW + halfH * halfH) + 0.15f;
            float depthMax = Mathf.Max(0.45f, Mathf.Max(halfW, halfH) * 0.90f);
            float bMinX = center.x - boundR, bMinY = center.y - boundR, bMinZ = center.z - boundR;
            float bMaxX = center.x + boundR, bMaxY = center.y + boundR, bMaxZ = center.z + boundR;

            float cx = center.x, cy = center.y, cz = center.z;
            float pnX = projNorm.x, pnY = projNorm.y, pnZ = projNorm.z;
            float invFullW = 1f / Mathf.Max(1e-5f, halfW * 2f);
            float invFullH = 1f / Mathf.Max(1e-5f, halfH * 2f);
            float rx = rightAxis.x * invFullW, ry = rightAxis.y * invFullW, rz = rightAxis.z * invFullW;
            float ux = upAxis.x * invFullH, uy = upAxis.y * invFullH, uz = upAxis.z * invFullH;

            Color32[] decPx = _selectedDecal.Pixels;
            int dw = _selectedDecal.Width;
            int dh = _selectedDecal.Height;
            ushort strokeId = _currentStrokeId;
            bool flipX = _decalFlipX;
            bool cutWhite = _decalRemoveWhiteBg;

            for (int n = 0; n < _activeNodes.Count; n++)
            {
                var node = _activeNodes[n];
                var canvas = node.Canvas;
                var baked = node.BakedTris;
                var clusters = node.Clusters;
                if (canvas == null || baked == null || clusters == null || clusters.Length == 0) continue;
                if (!IsCanvasAllowedByFilter(canvas)) continue;
                if (node.WorldBMax.x < bMinX || node.WorldBMin.x > bMaxX ||
                    node.WorldBMax.y < bMinY || node.WorldBMin.y > bMaxY ||
                    node.WorldBMax.z < bMinZ || node.WorldBMin.z > bMaxZ)
                    continue;

                int tw = canvas.Width;
                int th = canvas.Height;
                float invTw = 1f / tw;
                float invTh = 1f / th;
                byte[] protMask = canvas.ProtectedMask;
                bool checkProtect = _protectDetails && protMask != null && protMask.Length == tw * th;
                ushort[] stampIds = canvas.StrokeStampIds;
                Color32[] workPx = canvas.WorkingPixels;

                int dMinX = int.MaxValue, dMinY = int.MaxValue;
                int dMaxX = int.MinValue, dMaxY = int.MinValue;

                for (int c = 0; c < clusters.Length; c++)
                {
                    ref readonly TriCluster cl = ref clusters[c];
                    if (cl.BMaxX < bMinX || cl.BMinX > bMaxX ||
                        cl.BMaxY < bMinY || cl.BMinY > bMaxY ||
                        cl.BMaxZ < bMinZ || cl.BMinZ > bMaxZ)
                        continue;

                    int end = cl.Start + cl.Count;
                    for (int t = cl.Start; t < end; t++)
                    {
                        ref readonly BakedTri bt = ref baked[t];
                        if (bt.UvInvDen == 0f) continue;
                        if (bt.BMaxX < bMinX || bt.BMinX > bMaxX ||
                            bt.BMaxY < bMinY || bt.BMinY > bMaxY ||
                            bt.BMaxZ < bMinZ || bt.BMinZ > bMaxZ)
                            continue;

                        if ((bt.N0x * pnX + bt.N0y * pnY + bt.N0z * pnZ) < 0.12f &&
                            (bt.N1x * pnX + bt.N1y * pnY + bt.N1z * pnZ) < 0.12f &&
                            (bt.N2x * pnX + bt.N2y * pnY + bt.N2z * pnZ) < 0.12f)
                            continue;

                        float du12 = bt.U2 - bt.U1;
                        float dv12 = bt.V1 - bt.V2;
                        float dv20 = bt.V2 - bt.V0;
                        float du02 = bt.U0 - bt.U2;
                        float u2 = bt.U2;
                        float v2 = bt.V2;
                        float invDen = bt.UvInvDen;
                        float tol = bt.Tol;

                        for (int py = bt.Py0; py <= bt.Py1; py++)
                        {
                            float pv = (py + 0.5f) * invTh;
                            float dPv = pv - v2;
                            int rowOff = py * tw;
                            for (int px = bt.Px0; px <= bt.Px1; px++)
                            {
                                float dPu = (px + 0.5f) * invTw - u2;
                                float w0 = (dv12 * dPu + du12 * dPv) * invDen;
                                if (w0 < -tol) continue;
                                float w1 = (dv20 * dPu + du02 * dPv) * invDen;
                                if (w1 < -tol) continue;
                                float w2 = 1f - w0 - w1;
                                if (w2 < -tol) continue;

                                int idx = rowOff + px;
                                if (stampIds[idx] == strokeId) continue;
                                if (checkProtect && protMask[idx] != 0) continue;

                                float cw0 = w0 < 0f ? 0f : (w0 > 1f ? 1f : w0);
                                float cw1 = w1 < 0f ? 0f : (w1 > 1f ? 1f : w1);
                                float cw2 = w2 < 0f ? 0f : (w2 > 1f ? 1f : w2);
                                float cwSum = cw0 + cw1 + cw2;
                                if (cwSum < 1e-5f) continue;
                                float invCw = 1f / cwSum;
                                cw0 *= invCw; cw1 *= invCw; cw2 *= invCw;

                                float n3x = bt.N0x * cw0 + bt.N1x * cw1 + bt.N2x * cw2;
                                float n3y = bt.N0y * cw0 + bt.N1y * cw1 + bt.N2y * cw2;
                                float n3z = bt.N0z * cw0 + bt.N1z * cw1 + bt.N2z * cw2;
                                float nDot = n3x * pnX + n3y * pnY + n3z * pnZ;
                                if (nDot <= 0f || nDot * nDot < 0.0484f * (n3x * n3x + n3y * n3y + n3z * n3z))
                                    continue;

                                float dx = (bt.P0x * cw0 + bt.P1x * cw1 + bt.P2x * cw2) - cx;
                                float dy = (bt.P0y * cw0 + bt.P1y * cw1 + bt.P2y * cw2) - cy;
                                float dz = (bt.P0z * cw0 + bt.P1z * cw1 + bt.P2z * cw2) - cz;
                                float depth = dx * pnX + dy * pnY + dz * pnZ;
                                if (depth < -depthMax || depth > depthMax) continue;

                                float su = dx * rx + dy * ry + dz * rz + 0.5f;
                                if (su < 0f || su > 1f) continue;
                                float sv = dx * ux + dy * uy + dz * uz + 0.5f;
                                if (sv < 0f || sv > 1f) continue;
                                if (flipX) su = 1f - su;

                                Color32 sampled = SampleDecalBilinear(decPx, dw, dh, su, sv);
                                if (cutWhite && sampled.a > 10)
                                {
                                    int maxCh = sampled.r > sampled.g ? (sampled.r > sampled.b ? sampled.r : sampled.b) : (sampled.g > sampled.b ? sampled.g : sampled.b);
                                    int minCh = sampled.r < sampled.g ? (sampled.r < sampled.b ? sampled.r : sampled.b) : (sampled.g < sampled.b ? sampled.g : sampled.b);
                                    if (minCh > 236 && maxCh > 242) continue;
                                    if (minCh > 222 && maxCh > 234)
                                    {
                                        float fade = (240f - minCh) * (1f / 18f);
                                        if (fade < 0f) fade = 0f;
                                        else if (fade > 1f) fade = 1f;
                                        sampled.a = (byte)Mathf.Clamp((int)(sampled.a * fade + 0.5f), 0, 255);
                                    }
                                }
                                if (sampled.a == 0) continue;

                                float cov = (sampled.a * (1f / 255f)) * _opacity;
                                if (cov <= 0.004f) continue;
                                stampIds[idx] = strokeId;

                                EnsureCanvasBackedUpInStep(undoStep, canvas);
                                BlendColorIntoLayer(workPx, idx, sampled, cov);

                                if (px < dMinX) dMinX = px;
                                if (px > dMaxX) dMaxX = px;
                                if (py < dMinY) dMinY = py;
                                if (py > dMaxY) dMaxY = py;
                            }
                        }
                    }
                }

                if (dMinX <= dMaxX && dMinY <= dMaxY)
                    canvas.ExpandDirtyRect(dMinX, dMinY, dMaxX, dMaxY);
            }
        }

        private static Color32 SampleDecalBilinear(Color32[] px, int w, int h, float u, float v)
        {
            float fx = Mathf.Clamp(u * w - 0.5f, 0f, w - 1f);
            float fy = Mathf.Clamp(v * h - 0.5f, 0f, h - 1f);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, h - 1);
            int x1 = Mathf.Min(x0 + 1, w - 1);
            int y1 = Mathf.Min(y0 + 1, h - 1);
            float tx = fx - x0;
            float ty = fy - y0;

            Color32 c00 = px[y0 * w + x0];
            Color32 c10 = px[y0 * w + x1];
            Color32 c01 = px[y1 * w + x0];
            Color32 c11 = px[y1 * w + x1];

            float a0 = Mathf.Lerp(c00.a, c10.a, tx);
            float a1 = Mathf.Lerp(c01.a, c11.a, tx);
            float a = Mathf.Lerp(a0, a1, ty);
            if (a <= 0.5f) return new Color32(0, 0, 0, 0);

            float w00 = (1f - tx) * (1f - ty) * (c00.a / 255f);
            float w10 = tx * (1f - ty) * (c10.a / 255f);
            float w01 = (1f - tx) * ty * (c01.a / 255f);
            float w11 = tx * ty * (c11.a / 255f);
            float wSum = w00 + w10 + w01 + w11;
            if (wSum <= 1e-5f) return new Color32(0, 0, 0, 0);

            float rr = (c00.r * w00 + c10.r * w10 + c01.r * w01 + c11.r * w11) / wSum;
            float gg = (c00.g * w00 + c10.g * w10 + c01.g * w01 + c11.g * w11) / wSum;
            float bb = (c00.b * w00 + c10.b * w10 + c01.b * w01 + c11.b * w11) / wSum;
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(rr), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(gg), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(bb), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(a), 0, 255));
        }

        private static void BlendColorIntoLayer(Color32[] workingPixels, int pxIdx, Color32 src, float alpha)
        {
            Color32 dst = workingPixels[pxIdx];
            float sa = Mathf.Clamp01(alpha);
            float da = dst.a / 255f;
            float outA = sa + da * (1f - sa);
            if (outA <= 1e-5f)
            {
                workingPixels[pxIdx] = new Color32(0, 0, 0, 0);
                return;
            }
            float outR = (src.r * sa + dst.r * da * (1f - sa)) / outA;
            float outG = (src.g * sa + dst.g * da * (1f - sa)) / outA;
            float outB = (src.b * sa + dst.b * da * (1f - sa)) / outA;
            workingPixels[pxIdx] = new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(outR), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(outG), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(outB), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(outA * 255f), 0, 255));
        }

        private static void FloodFillTargetCanvases()
        {
            var step = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
            int filledCount = 0;

            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (!IsCanvasAllowedByFilter(c) || c.WorkingPixels == null) continue;

                EnsureCanvasBackedUpInStep(step, c);
                int total = c.WorkingPixels.Length;
                byte[] protMask = c.ProtectedMask;
                bool checkProtect = _protectDetails && protMask != null && protMask.Length == total;

                for (int px = 0; px < total; px++)
                {
                    if (checkProtect && protMask[px] != 0)
                        continue;
                    BlendColorIntoLayer(c.WorkingPixels, px, _activeColor, _opacity);
                }
                c.MarkFullDirty();
                filledCount++;
            }

            if (filledCount > 0)
            {
                PushCompletedUndoStep(step);
                _renderDirty = true;
                _hasUnsavedChanges = true;
                PlaySpraySound();
                string scope = _targetSlotFilter < 0 ? TitanL10n.L2("全机装甲", "All Mech Armor") : TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter);
                SetLocalToast(TitanL10n.L2($"已用当前色彩一键涂满【{scope}】（保留原有金属光影，可 Ctrl+Z 撤销）", $"Flood-filled [{scope}] (shading preserved, Ctrl+Z to undo)"));
            }
        }

        private static void ClearTargetCanvases()
        {
            var step = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (!IsCanvasAllowedByFilter(c) || c.WorkingPixels == null) continue;
                if (!TitanPaintThemes.HasAnyVisiblePixels(c.WorkingPixels)) continue;

                EnsureCanvasBackedUpInStep(step, c);
                Array.Clear(c.WorkingPixels, 0, c.WorkingPixels.Length);
                c.MarkFullDirty();
            }

            if (step.Layers.Count > 0)
            {
                PushCompletedUndoStep(step);
                _renderDirty = true;
                _hasUnsavedChanges = true;
                string scope = _targetSlotFilter < 0 ? TitanL10n.L2("整机全部部位", "All Parts") : TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter);
                SetLocalToast(TitanL10n.L2($"已清空【{scope}】手绘与贴纸图层（底层主题保留，可 Ctrl+Z 撤销）", $"Cleared paint & decal layers on [{scope}] (theme preserved, Ctrl+Z to undo)"));
            }
            else
            {
                SetLocalToast(TitanL10n.L2("当前目标部位还没有可清空的手绘涂装。", "No custom paint layers to clear on the selected target."));
            }
        }

        // ---------------------------------------------------------------------
        // 稀疏 Copy-on-Write Undo / Redo 与实时贴图合成
        // ---------------------------------------------------------------------

        private static void CommitPendingStrokeUndo()
        {
            var step = _pendingStrokeUndo;
            _pendingStrokeUndo = null;
            if (step == null || step.Layers.Count == 0) return;

            PushCompletedUndoStep(step);
            _hasUnsavedChanges = true;
            UpdateUndoRedoButtons();
        }

        private static void PushCompletedUndoStep(UndoStep step)
        {
            if (step == null) return;
            if (_undoStack.Count >= MaxUndoSteps)
                _undoStack.RemoveAt(0);
            _undoStack.Add(step);
            _redoStack.Clear();
            UpdateUndoRedoButtons();
        }

        private static UndoStep ApplySnapshotAndBuildInverse(UndoStep src)
        {
            var inv = new UndoStep
            {
                ThemeId = _workingThemeId,
                RealisticShade = _realisticShading,
            };

            bool themeChanged = !string.Equals(_workingThemeId, src.ThemeId, StringComparison.Ordinal);
            bool shadeChanged = _realisticShading != src.RealisticShade;

            if (themeChanged)
            {
                _workingThemeId = src.ThemeId;
                MarkAllCanvasesDirty(themeDirty: true, atlasDirty: true);
            }
            if (shadeChanged)
            {
                _realisticShading = src.RealisticShade;
                MarkAllCanvasesDirty(themeDirty: false, atlasDirty: true);
            }

            foreach (var kv in src.Layers)
            {
                if (_partCanvases.TryGetValue(kv.Key, out var canvas) && canvas.WorkingPixels != null && kv.Value != null)
                {
                    var curCopy = new Color32[canvas.WorkingPixels.Length];
                    Array.Copy(canvas.WorkingPixels, curCopy, curCopy.Length);
                    inv.Layers[kv.Key] = curCopy;

                    int len = Math.Min(canvas.WorkingPixels.Length, kv.Value.Length);
                    Array.Copy(kv.Value, canvas.WorkingPixels, len);
                    canvas.MarkFullDirty();
                }
            }

            _renderDirty = true;
            _hasUnsavedChanges = true;
            RefreshThemeButtons();
            RefreshToggleVisuals();
            UpdateUndoRedoButtons();
            return inv;
        }

        private static void PerformUndo()
        {
            if (_isPaintingStroke) CommitPendingStrokeUndo();
            if (_undoStack.Count == 0) return;

            var prev = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            var inv = ApplySnapshotAndBuildInverse(prev);
            if (_redoStack.Count >= MaxUndoSteps) _redoStack.RemoveAt(0);
            _redoStack.Add(inv);
            UpdateUndoRedoButtons();
        }

        private static void PerformRedo()
        {
            if (_isPaintingStroke) CommitPendingStrokeUndo();
            if (_redoStack.Count == 0) return;

            var next = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            var inv = ApplySnapshotAndBuildInverse(next);
            if (_undoStack.Count >= MaxUndoSteps) _undoStack.RemoveAt(0);
            _undoStack.Add(inv);
            UpdateUndoRedoButtons();
        }

        private static void SyncPreviewTexturesIfDirty()
        {
            bool lampOn = _headlightsPreview;
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c == null || c.PreviewTex == null) continue;

                if (lampOn)
                {
                    if (c.ThemeOnDirty)
                    {
                        c.ThemeOnDirty = false;
                        if (ReferenceEquals(c.BaseOliveOn, c.BaseOliveOff) && ReferenceEquals(c.BaseObsOn, c.BaseObsOff))
                        {
                            if (c.ThemeOffDirty)
                            {
                                c.ThemeOffDirty = false;
                                TitanPaintThemes.ComputeThemeBasePixels(c.BaseOliveOff, c.BaseOliveOn, c.BaseObsOff, c.BaseObsOn, _workingThemeId, false, c.ThemeOff);
                            }
                            Array.Copy(c.ThemeOff, c.ThemeOn, c.ThemeOff.Length);
                        }
                        else
                        {
                            TitanPaintThemes.ComputeThemeBasePixels(c.BaseOliveOff, c.BaseOliveOn, c.BaseObsOff, c.BaseObsOn, _workingThemeId, true, c.ThemeOn);
                        }
                        c.MarkFullDirty();
                    }
                }
                else
                {
                    if (c.ThemeOffDirty)
                    {
                        c.ThemeOffDirty = false;
                        TitanPaintThemes.ComputeThemeBasePixels(c.BaseOliveOff, c.BaseOliveOn, c.BaseObsOff, c.BaseObsOn, _workingThemeId, false, c.ThemeOff);
                        c.MarkFullDirty();
                    }
                }

                if (c.FullAtlasDirty)
                {
                    c.FullAtlasDirty = false;
                    c.HasDirtyRect = false;
                    Color32[] themeBase = lampOn ? c.ThemeOn : c.ThemeOff;
                    TitanPaintThemes.CompositePartPixels(themeBase, c.WorkingPixels, _realisticShading, c.CompositePixels);
                    c.CompositePixels.AsSpan().CopyTo(c.IlCompositeBuf.AsSpan());
                    c.PreviewTex.SetPixels32(c.IlCompositeBuf);
                    c.PreviewTex.Apply(false, false);
                }
                else if (c.HasDirtyRect)
                {
                    c.HasDirtyRect = false;
                    int tw = c.Width;
                    int th = c.Height;
                    int x0 = c.DirtyMinX;
                    int y0 = c.DirtyMinY;
                    int x1 = c.DirtyMaxX;
                    int y1 = c.DirtyMaxY;
                    Color32[] themeBase = lampOn ? c.ThemeOn : c.ThemeOff;
                    TitanPaintThemes.CompositePartPixelsRegion(themeBase, c.WorkingPixels, _realisticShading, c.CompositePixels, tw, th, x0, y0, x1, y1);

                    Span<Color32> ilSpan = c.IlCompositeBuf.AsSpan();
                    int bw = x1 - x0 + 1;
                    for (int py = y0; py <= y1; py++)
                    {
                        int off = py * tw + x0;
                        c.CompositePixels.AsSpan(off, bw).CopyTo(ilSpan.Slice(off, bw));
                    }
                    c.PreviewTex.SetPixels32(c.IlCompositeBuf);
                    c.PreviewTex.Apply(false, false);
                }
            }
        }

        // ---------------------------------------------------------------------
        // CommandBuffer 离屏 3D 转台渲染（禁 Camera.Render()）
        // ---------------------------------------------------------------------

        private static Material CreateStageUnlitSolidMat(Color32 col)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)new[] { col, col, col, col });
            tex.Apply(false, false);
            _ownedAssets.Add(tex);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            return mat;
        }

        private static void EnsureTurntableAndCursorMeshes()
        {
            if (_turntableDiskMesh != null) return;

            _turntableDiskMat = CreateStageUnlitSolidMat(new Color32(48, 56, 68, 255));
            _turntableArrowMat = CreateStageUnlitSolidMat(new Color32(238, 154, 48, 255));
            _cursorMat = CreateStageUnlitSolidMat(new Color32(82, 242, 212, 255));

            // 1. 转台圆盘外圈
            {
                const int seg = 64;
                float rIn = 2.65f, rOut = 2.78f;
                var verts = new Vector3[seg * 2];
                var norms = new Vector3[seg * 2];
                var uvs = new Vector2[seg * 2];
                var tris = new int[seg * 6];
                for (int i = 0; i < seg; i++)
                {
                    float a = (i / (float)seg) * Mathf.PI * 2f;
                    float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    verts[i * 2] = new Vector3(cs * rIn, 0.01f, sn * rIn);
                    verts[i * 2 + 1] = new Vector3(cs * rOut, 0.01f, sn * rOut);
                    norms[i * 2] = Vector3.up;
                    norms[i * 2 + 1] = Vector3.up;
                    uvs[i * 2] = Vector2.zero;
                    uvs[i * 2 + 1] = Vector2.one;
                    int next = (i + 1) % seg;
                    int b0 = i * 2, b1 = i * 2 + 1, n0 = next * 2, n1 = next * 2 + 1;
                    int t = i * 6;
                    tris[t] = b0; tris[t + 1] = n0; tris[t + 2] = n1;
                    tris[t + 3] = b0; tris[t + 4] = n1; tris[t + 5] = b1;
                }
                _turntableDiskMesh = new Mesh { name = "ZedTitan_StudioRing", hideFlags = HideFlags.HideAndDontSave };
                _turntableDiskMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _turntableDiskMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _turntableDiskMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _turntableDiskMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 2. 正面方向琥珀三角箭头 (+Z 方向为机甲朝前正面)
            {
                var verts = new[]
                {
                    new Vector3(0f, 0.015f, 3.45f),
                    new Vector3(0.38f, 0.015f, 2.90f),
                    new Vector3(-0.38f, 0.015f, 2.90f),
                };
                var norms = new[] { Vector3.up, Vector3.up, Vector3.up };
                var uvs = new[] { Vector2.zero, Vector2.right, Vector2.up };
                var tris = new[] { 0, 1, 2 };
                _turntableFrontArrowMesh = new Mesh { name = "ZedTitan_StudioFrontArrow", hideFlags = HideFlags.HideAndDontSave };
                _turntableFrontArrowMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _turntableFrontArrowMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _turntableFrontArrowMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _turntableFrontArrowMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 3. 画笔单位半径 3D 圆环游标
            {
                const int seg = 32;
                float rIn = 0.88f, rOut = 1.0f;
                var verts = new Vector3[seg * 2];
                var norms = new Vector3[seg * 2];
                var uvs = new Vector2[seg * 2];
                var tris = new int[seg * 6];
                for (int i = 0; i < seg; i++)
                {
                    float a = (i / (float)seg) * Mathf.PI * 2f;
                    float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    verts[i * 2] = new Vector3(cs * rIn, sn * rIn, 0f);
                    verts[i * 2 + 1] = new Vector3(cs * rOut, sn * rOut, 0f);
                    norms[i * 2] = Vector3.forward;
                    norms[i * 2 + 1] = Vector3.forward;
                    uvs[i * 2] = Vector2.zero;
                    uvs[i * 2 + 1] = Vector2.one;
                    int next = (i + 1) % seg;
                    int b0 = i * 2, b1 = i * 2 + 1, n0 = next * 2, n1 = next * 2 + 1;
                    int t = i * 6;
                    tris[t] = b0; tris[t + 1] = n1; tris[t + 2] = n0;
                    tris[t + 3] = b0; tris[t + 4] = b1; tris[t + 5] = n1;
                }
                _cursorRingMesh = new Mesh { name = "ZedTitan_StudioBrushRing", hideFlags = HideFlags.HideAndDontSave };
                _cursorRingMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _cursorRingMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _cursorRingMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _cursorRingMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 4. 贴纸单位投影方框
            {
                var vList = new List<Vector3>(32);
                var tList = new List<int>(48);
                void AddQuad(float x0, float y0, float x1, float y1)
                {
                    int b = vList.Count;
                    vList.Add(new Vector3(x0, y0, 0f));
                    vList.Add(new Vector3(x1, y0, 0f));
                    vList.Add(new Vector3(x1, y1, 0f));
                    vList.Add(new Vector3(x0, y1, 0f));
                    tList.Add(b); tList.Add(b + 2); tList.Add(b + 1);
                    tList.Add(b); tList.Add(b + 3); tList.Add(b + 2);
                }
                float th = 0.045f;
                AddQuad(-1f, 1f - th, 1f, 1f);
                AddQuad(-1f, -1f, 1f, -1f + th);
                AddQuad(-1f, -1f, -1f + th, 1f);
                AddQuad(1f - th, -1f, 1f, 1f);
                AddQuad(-0.14f, 1f, 0.14f, 1.24f);
                var norms = new Vector3[vList.Count];
                var uvs = new Vector2[vList.Count];
                for (int i = 0; i < norms.Length; i++) { norms[i] = Vector3.forward; uvs[i] = Vector2.zero; }
                _cursorBoxMesh = new Mesh { name = "ZedTitan_StudioStampBox", hideFlags = HideFlags.HideAndDontSave };
                _cursorBoxMesh.SetVertices((Il2CppStructArray<Vector3>)vList.ToArray());
                _cursorBoxMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _cursorBoxMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _cursorBoxMesh.SetTriangles((Il2CppStructArray<int>)tList.ToArray(), 0);
            }
        }

        private static void EnsureStageCameraAndRt(int reqW, int reqH)
        {
            if (_stageCam == null || _stageCamGo == null)
            {
                _stageCamGo = new GameObject("ZedTitan_3DPaintStudioCamHelper");
                _stageCamGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_stageCamGo);
                _stageCamGo.SetActive(false);

                _stageCam = _stageCamGo.AddComponent<Camera>();
                _stageCam.enabled = false;
                _stageCam.cullingMask = 0;
                _stageCam.orthographic = false;
                _stageCam.fieldOfView = 34f;
                _stageCam.nearClipPlane = 0.20f;
                _stageCam.farClipPlane = 60f;
            }

            int rtW = Mathf.Clamp(reqW, 420, 1280);
            int rtH = Mathf.Clamp(reqH, 320, 960);
            if (_stageRt == null || _stageRt.width != rtW || _stageRt.height != rtH)
            {
                if (_stageRt != null) UnityEngine.Object.Destroy(_stageRt);
                _stageRt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
                _stageRt.name = "ZedTitan_3DPaintStudioRT";
                _stageRt.filterMode = FilterMode.Bilinear;
                _stageRt.antiAliasing = 2;
                _stageRt.hideFlags = HideFlags.HideAndDontSave;
                _stageRt.Create();
            }

            if (_viewportRaw != null) _viewportRaw.texture = _stageRt;
            _stageCam.aspect = (float)rtW / rtH;
        }

        private static void UpdateStageCameraTransform()
        {
            if (_stageCam == null || _stageCamGo == null) return;
            Vector3 focus = _basePivotCenter + _camFocusOffset;
            float yawR = _camYawDeg * Mathf.Deg2Rad;
            float pitchR = _camPitchDeg * Mathf.Deg2Rad;
            float cosP = Mathf.Cos(pitchR);
            Vector3 dirFromCenter = new Vector3(
                Mathf.Sin(yawR) * cosP,
                Mathf.Sin(pitchR),
                Mathf.Cos(yawR) * cosP);
            Vector3 camPos = focus + dirFromCenter * _camDist;
            _stageCamGo.transform.position = camPos;
            _stageCamGo.transform.rotation = Quaternion.LookRotation((focus - camPos).normalized, Vector3.up);
        }

        private static void Render3DPreviewToRt()
        {
            if (_stageRt == null || _stageCam == null) return;
            if (!_stageRt.IsCreated()) _stageRt.Create();

            UpdateStageCameraTransform();
            Matrix4x4 viewMat = _stageCam.worldToCameraMatrix;
            Matrix4x4 projMat = _stageCam.projectionMatrix;

            _stageCmd ??= new CommandBuffer { name = "ZedTitan_3DPaintStudioCmd" };

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                _stageCmd.Clear();
                _stageCmd.SetRenderTarget(new RenderTargetIdentifier(_stageRt));
                _stageCmd.SetViewport(new Rect(0f, 0f, _stageRt.width, _stageRt.height));
                _stageCmd.ClearRenderTarget(true, true, new Color(0.082f, 0.094f, 0.116f, 1f));
                _stageCmd.SetViewProjectionMatrices(viewMat, projMat);

                // 1. 地面转台环与机甲正面方向指示三角
                if (_turntableDiskMesh != null && _turntableDiskMat != null)
                    _stageCmd.DrawMesh(_turntableDiskMesh, Matrix4x4.identity, _turntableDiskMat, 0, 0);
                if (_turntableFrontArrowMesh != null && _turntableArrowMat != null)
                    _stageCmd.DrawMesh(_turntableFrontArrowMesh, Matrix4x4.identity, _turntableArrowMat, 0, 0);

                // 2. 绘制全机甲模块化网格（各部件使用各自独立的合成贴图材质）
                for (int i = 0; i < _activeNodes.Count; i++)
                {
                    var node = _activeNodes[i];
                    if (node.Geom?.Mesh != null && node.Canvas?.PreviewMat != null)
                        _stageCmd.DrawMesh(node.Geom.Mesh, node.Matrix, node.Canvas.PreviewMat, 0, 0);
                }

                // 3. 亮灯预览时同步绘制左右胸灯发光圆盘
                if (_headlightsPreview && _targetMech != null)
                {
                    Mesh lampMesh = _targetMech.GetChestLampDiscMeshForStudio();
                    Material lampMat = _targetMech.GetChestLampOnMatForStudio();
                    if (lampMesh != null && lampMat != null)
                    {
                        _targetMech.GetChestLampLocalSpecForStudio(out Vector3 posL, out Vector3 posR, out Quaternion rotL, out Quaternion rotR, out Vector3 sc);
                        Matrix4x4 torsoMat = Matrix4x4.TRS(TitanBlueprintLoader.WaistPivotLocal + new Vector3(0f, _groundShiftY, 0f), Quaternion.identity, Vector3.one);
                        _stageCmd.DrawMesh(lampMesh, torsoMat * Matrix4x4.TRS(posL, rotL, sc), lampMat, 0, 0);
                        _stageCmd.DrawMesh(lampMesh, torsoMat * Matrix4x4.TRS(posR, rotR, sc), lampMat, 0, 0);
                    }
                }

                // 4. 3D 实时游标指示（准星环 / 贴纸框）
                if (_hasHoverHit && _cursorMat != null && _tool != PaintTool.OrbitOnly)
                {
                    void DrawCursorAt(Vector3 p, Vector3 n, Vector3 rAxis, Vector3 uAxis)
                    {
                        Vector3 zAxis = -n.normalized;
                        if (_tool == PaintTool.Decal)
                        {
                            float hw = GetActiveBrushWorldRadius();
                            float asp = (_selectedDecal != null && _selectedDecal.Width > 0)
                                ? (float)_selectedDecal.Height / _selectedDecal.Width
                                : 1f;
                            Quaternion q = Quaternion.LookRotation(zAxis, uAxis);
                            Matrix4x4 cm = Matrix4x4.TRS(p + n * 0.024f, q, new Vector3(hw, hw * asp, 1f));
                            if (_cursorBoxMesh != null)
                                _stageCmd.DrawMesh(_cursorBoxMesh, cm, _cursorMat, 0, 0);
                        }
                        else
                        {
                            float r = GetActiveBrushWorldRadius();
                            Quaternion q = Quaternion.LookRotation(zAxis, uAxis);
                            Matrix4x4 cm = Matrix4x4.TRS(p + n * 0.024f, q, new Vector3(r, r, 1f));
                            if (_cursorRingMesh != null)
                                _stageCmd.DrawMesh(_cursorRingMesh, cm, _cursorMat, 0, 0);
                        }
                    }

                    Vector3 showN = _tool == PaintTool.Decal && _decalCamProj && _stageCam != null
                        ? (-_stageCam.transform.forward).normalized
                        : _hoverHitNorm;
                    Vector3 showR = _hoverHitRight;
                    Vector3 showU = _hoverHitUp;
                    if (_tool == PaintTool.Decal && _decalCamProj && _stageCam != null)
                        ComputeTangentFrame(showN, _stageCam.transform.right, _stageCam.transform.up, _decalAngleDeg, out showR, out showU);

                    DrawCursorAt(_hoverHitPos, showN, showR, showU);
                    if (_mirrorSymmetry && _tool != PaintTool.Eyedropper)
                    {
                        Vector3 mp = new Vector3(-_hoverHitPos.x, _hoverHitPos.y, _hoverHitPos.z);
                        Vector3 mn = new Vector3(-showN.x, showN.y, showN.z);
                        Vector3 mr = new Vector3(-showR.x, showR.y, showR.z);
                        Vector3 mu = new Vector3(-showU.x, showU.y, showU.z);
                        DrawCursorAt(mp, mn, mr, mu);
                    }
                }

                Graphics.ExecuteCommandBuffer(_stageCmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        // ---------------------------------------------------------------------
        // 贴纸库与电脑本地图片导入（Win32 OpenFileDialog + 跨端共享持久化）
        // ---------------------------------------------------------------------

        private static void EnsureDecalCatalogLoaded()
        {
            if (_decalCatalogLoaded) return;
            _decalCatalogLoaded = true;

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. 游戏内置 StreamingAssets/PaintDecals/*.png
            try
            {
                var dirCands = new List<string>(2);
                try
                {
                    if (!string.IsNullOrEmpty(Application.streamingAssetsPath))
                        dirCands.Add(Path.Combine(Application.streamingAssetsPath, "PaintDecals"));
                }
                catch { }
                try
                {
                    if (!string.IsNullOrEmpty(BepInEx.Paths.GameRootPath))
                        dirCands.Add(Path.Combine(BepInEx.Paths.GameRootPath, "ZEDZONE_Data", "StreamingAssets", "PaintDecals"));
                }
                catch { }

                for (int d = 0; d < dirCands.Count; d++)
                {
                    string pDir = dirCands[d];
                    if (string.IsNullOrEmpty(pDir) || !Directory.Exists(pDir)) continue;
                    var pngs = Directory.GetFiles(pDir, "*.png");
                    Array.Sort(pngs, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < pngs.Length; i++)
                    {
                        try
                        {
                            string fname = Path.GetFileName(pngs[i]);
                            string stem = Path.GetFileNameWithoutExtension(pngs[i]);
                            if (!seenKeys.Add(stem) && !seenKeys.Add(fname)) continue;
                            byte[] raw = File.ReadAllBytes(pngs[i]);
                            string friendly = MapBuiltinDecalFriendlyName(stem);
                            if (TryDecodeImageBytesToDecal("builtin:" + fname, friendly, (Il2CppStructArray<byte>)raw, out var entry))
                            {
                                _builtinDecals.Add(entry);
                                seenKeys.Add(fname);
                                seenKeys.Add(stem);
                            }
                        }
                        catch { }
                    }
                    if (_builtinDecals.Count > 0) break;
                }
            }
            catch { }

            // 1b. 补充原版 ItemPaintCompositor 内置贴纸名
            try
            {
                var names = ItemPaintCompositor.GetBuiltinDecalNames();
                if (names != null)
                {
                    for (int i = 0; i < names.Count; i++)
                    {
                        string id = names[i];
                        if (string.IsNullOrEmpty(id)) continue;
                        string stem = Path.GetFileNameWithoutExtension(id);
                        if (seenKeys.Contains(id) || seenKeys.Contains(stem)) continue;

                        try
                        {
                            var dp = ItemPaintCompositor.LoadDecalPixels("builtin:" + id);
                            if (dp == null || dp.pixels == null || dp.width <= 0 || dp.height <= 0)
                                dp = ItemPaintCompositor.LoadDecalPixels(id);
                            if (dp == null || dp.pixels == null || dp.width <= 0 || dp.height <= 0) continue;

                            var managed = new Color32[dp.pixels.Length];
                            for (int k = 0; k < managed.Length; k++)
                            {
                                Color c = dp.pixels[k];
                                managed[k] = new Color32(
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255));
                            }
                            string friendly = MapBuiltinDecalFriendlyName(stem);
                            _builtinDecals.Add(CreateDecalEntry("builtin:" + id, friendly, dp.width, dp.height, managed));
                            seenKeys.Add(id);
                            seenKeys.Add(stem);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // 2. 游戏玩家涂装库
            try
            {
                var mgr = PaintTextureDataManager.instance;
                if (mgr != null)
                {
                    void AppendCategory(int cat)
                    {
                        var list = mgr.GetAllPaintTextureDatas(cat);
                        if (list == null) return;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var ptd = list[i];
                            if (ptd == null || ptd.textureBytes == null || ptd.textureBytes.Length < 16) continue;
                            if (TryDecodeImageBytesToDecal("lib:" + ptd.textureID, ptd.textureName ?? ptd.textureID, ptd.textureBytes, out var entry))
                                _customDecals.Add(entry);
                        }
                    }
                    AppendCategory(PaintTextureData.CATEGORY_STICKER);
                    AppendCategory(PaintTextureData.CATEGORY_PAINT);
                }
            }
            catch { }

            // 3. 机甲专属目录 + 房车共享自导贴纸目录 (ZedTitanMech/decals + ZedRV/decals)
            try
            {
                var files = TitanPaintPersistence.CollectAllCustomDecalPaths();
                for (int i = files.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        byte[] raw = File.ReadAllBytes(files[i]);
                        string title = Path.GetFileNameWithoutExtension(files[i]);
                        if (TryDecodeImageBytesToDecal("disk:" + title, title, (Il2CppStructArray<byte>)raw, out var entry))
                            _customDecals.Insert(0, entry);
                    }
                    catch { }
                }
            }
            catch { }

            if (_selectedDecal == null)
            {
                if (_customDecals.Count > 0) _selectedDecal = _customDecals[0];
                else if (_builtinDecals.Count > 0) _selectedDecal = _builtinDecals[0];
            }

            ZedTitanMechPlugin.LogInfo($"机甲 3D 涂装贴纸库就绪: 内置={_builtinDecals.Count}, 涂装/自导={_customDecals.Count}");
        }

        private static string MapBuiltinDecalFriendlyName(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return "贴纸";
            switch (stem.ToLowerInvariant())
            {
                case "emoji_skull": return "骷髅";
                case "emoji_smile": return "笑脸";
                case "icon_medical": return "医疗";
                case "mark_arrow": return "箭头";
                case "mark_circle": return "圆环";
                case "mark_cross": return "叉号";
                case "mark_food": return "补给";
                case "mark_star": return "星星";
                default: return stem;
            }
        }

        private static DecalEntry CreateDecalEntry(string id, string title, int w, int h, Color32[] pixels)
        {
            var previewTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            previewTex.hideFlags = HideFlags.HideAndDontSave;
            previewTex.filterMode = FilterMode.Bilinear;
            previewTex.wrapMode = TextureWrapMode.Clamp;
            previewTex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            previewTex.Apply(false, false);
            return new DecalEntry
            {
                Id = id,
                Title = string.IsNullOrEmpty(title) ? "贴纸" : title,
                Width = w,
                Height = h,
                Pixels = pixels,
                PreviewTex = previewTex,
            };
        }

        private static bool TryDecodeImageBytesToDecal(string id, string title, Il2CppStructArray<byte> bytes, out DecalEntry entry)
        {
            entry = null;
            if (bytes == null || bytes.Length < 16) return false;
            Texture2D tmp = null;
            try
            {
                tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tmp.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tmp, bytes, false)) return false;

                int srcW = tmp.width;
                int srcH = tmp.height;
                if (srcW <= 0 || srcH <= 0) return false;

                var ilSrc = tmp.GetPixels32();
                if (ilSrc == null || ilSrc.Length != srcW * srcH) return false;

                const int maxSide = 384;
                int dstW = srcW;
                int dstH = srcH;
                if (srcW > maxSide || srcH > maxSide)
                {
                    if (srcW >= srcH)
                    {
                        dstW = maxSide;
                        dstH = Mathf.Max(8, Mathf.RoundToInt(srcH * (maxSide / (float)srcW)));
                    }
                    else
                    {
                        dstH = maxSide;
                        dstW = Mathf.Max(8, Mathf.RoundToInt(srcW * (maxSide / (float)srcH)));
                    }
                }

                var dstPx = new Color32[dstW * dstH];
                if (dstW == srcW && dstH == srcH)
                {
                    for (int i = 0; i < dstPx.Length; i++) dstPx[i] = ilSrc[i];
                }
                else
                {
                    for (int y = 0; y < dstH; y++)
                    {
                        float fy = (y + 0.5f) / dstH * srcH - 0.5f;
                        int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, srcH - 1);
                        int y1 = Mathf.Min(y0 + 1, srcH - 1);
                        float ty = Mathf.Clamp01(fy - y0);
                        for (int x = 0; x < dstW; x++)
                        {
                            float fx = (x + 0.5f) / dstW * srcW - 0.5f;
                            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, srcW - 1);
                            int x1 = Mathf.Min(x0 + 1, srcW - 1);
                            float tx = Mathf.Clamp01(fx - x0);
                            Color32 c00 = ilSrc[y0 * srcW + x0];
                            Color32 c10 = ilSrc[y0 * srcW + x1];
                            Color32 c01 = ilSrc[y1 * srcW + x0];
                            Color32 c11 = ilSrc[y1 * srcW + x1];
                            dstPx[y * dstW + x] = new Color32(
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, tx), Mathf.Lerp(c01.r, c11.r, tx), ty)),
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, tx), Mathf.Lerp(c01.g, c11.g, tx), ty)),
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, tx), Mathf.Lerp(c01.b, c11.b, tx), ty)),
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, tx), Mathf.Lerp(c01.a, c11.a, tx), ty)));
                        }
                    }
                }

                entry = CreateDecalEntry(id, title, dstW, dstH, dstPx);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tmp != null) UnityEngine.Object.Destroy(tmp);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NativeOpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public IntPtr lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public IntPtr lpstrInitialDir;
            public IntPtr lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public IntPtr lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public IntPtr lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileNameW(ref NativeOpenFileName ofn);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private static string ShowNativeOpenImageDialog(string title, string filter, IntPtr owner, string defExt)
        {
            const int MaxFileChars = 2048;
            IntPtr fileBuf = IntPtr.Zero;
            IntPtr filterBuf = IntPtr.Zero;
            IntPtr titlePtr = IntPtr.Zero;
            IntPtr defExtPtr = IntPtr.Zero;

            try
            {
                fileBuf = Marshal.AllocHGlobal(MaxFileChars * 2);
                for (int i = 0; i < MaxFileChars * 2; i++)
                    Marshal.WriteByte(fileBuf, i, 0);

                if (!string.IsNullOrEmpty(filter))
                {
                    byte[] fBytes = Encoding.Unicode.GetBytes(filter);
                    filterBuf = Marshal.AllocHGlobal(fBytes.Length + 4);
                    Marshal.Copy(fBytes, 0, filterBuf, fBytes.Length);
                    for (int i = 0; i < 4; i++)
                        Marshal.WriteByte(filterBuf, fBytes.Length + i, 0);
                }

                if (!string.IsNullOrEmpty(title))
                    titlePtr = Marshal.StringToHGlobalUni(title);
                if (!string.IsNullOrEmpty(defExt))
                    defExtPtr = Marshal.StringToHGlobalUni(defExt);

                var ofn = new NativeOpenFileName
                {
                    lStructSize = Marshal.SizeOf<NativeOpenFileName>(),
                    hwndOwner = owner,
                    lpstrFilter = filterBuf,
                    nFilterIndex = 1,
                    lpstrFile = fileBuf,
                    nMaxFile = MaxFileChars,
                    lpstrTitle = titlePtr,
                    Flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008,
                    lpstrDefExt = defExtPtr,
                };

                if (GetOpenFileNameW(ref ofn))
                    return Marshal.PtrToStringUni(fileBuf);
                return null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (fileBuf != IntPtr.Zero) Marshal.FreeHGlobal(fileBuf);
                if (filterBuf != IntPtr.Zero) Marshal.FreeHGlobal(filterBuf);
                if (titlePtr != IntPtr.Zero) Marshal.FreeHGlobal(titlePtr);
                if (defExtPtr != IntPtr.Zero) Marshal.FreeHGlobal(defExtPtr);
            }
        }

        private static void OpenImportLocalImageDialog()
        {
            if (_fileDialogBusy) return;
            _fileDialogBusy = true;
            _pendingImportDone = false;
            _pendingImportFilePath = null;
            SetLocalToast(TitanL10n.L2("正在唤起文件选择器，请挑选本地痛机图片 (.png/.jpg/.bmp)...", "Opening file picker... select an image (.png/.jpg/.bmp)..."));

            IntPtr owner = IntPtr.Zero;
            try { owner = GetForegroundWindow(); } catch { }
            string title = TitanL10n.L2("选择痛机贴纸或图案图片", "Select Decal / Pattern Image");
            const string filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)\0*.png;*.jpg;*.jpeg;*.bmp\0All Files (*.*)\0*.*\0\0";

            try
            {
                var thread = new Thread(() =>
                {
                    string chosen = null;
                    try { chosen = ShowNativeOpenImageDialog(title, filter, owner, "png"); }
                    catch { chosen = null; }
                    _pendingImportFilePath = chosen;
                    _fileDialogBusy = false;
                    _pendingImportDone = true;
                });
                thread.IsBackground = true;
                try { thread.SetApartmentState(ApartmentState.STA); } catch { }
                thread.Start();
            }
            catch
            {
                _fileDialogBusy = false;
                _pendingImportDone = false;
                SetLocalToast(TitanL10n.L2("无法启动系统文件选择框！", "Failed to launch system file dialog!"));
            }
        }

        private static void HandleImportedImagePath(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    SetLocalToast(TitanL10n.L2("图片文件不存在或无法访问", "Image file not found or inaccessible"));
                    return;
                }
                byte[] raw = File.ReadAllBytes(path);
                string baseName = Path.GetFileNameWithoutExtension(path);
                if (!TryDecodeImageBytesToDecal("custom:" + DateTime.Now.Ticks, baseName, (Il2CppStructArray<byte>)raw, out var entry))
                {
                    SetLocalToast(TitanL10n.L2("图片解码失败，请确认是标准 PNG/JPG/BMP 格式！", "Failed to decode image. Ensure standard PNG/JPG/BMP format!"));
                    return;
                }

                try
                {
                    string safeName = SanitizeFileName(baseName) + "_" + DateTime.Now.ToString("MMdd_HHmmss") + ".png";
                    string dstPath = Path.Combine(TitanPaintPersistence.GetDecalsDirectory(), safeName);
                    var ilPng = ImageConversion.EncodeToPNG(entry.PreviewTex);
                    if (ilPng != null && ilPng.Length > 0)
                    {
                        var managedPng = new byte[ilPng.Length];
                        for (int i = 0; i < managedPng.Length; i++) managedPng[i] = ilPng[i];
                        File.WriteAllBytes(dstPath, managedPng);
                    }
                }
                catch { }

                _customDecals.Insert(0, entry);
                _decalTab = DecalSourceTab.CustomAndLibrary;
                _decalPage = 0;
                _selectedDecal = entry;
                _tool = PaintTool.Decal;
                RefreshToolButtons();
                RefreshDecalGrid();
                RefreshToggleVisuals();
                _renderDirty = true;
                SetLocalToast(TitanL10n.L2($"已导入【{entry.Title}】并切到 3D 贴纸工具：点击机甲任意部位即可印涂！", $"Imported [{entry.Title}] & switched to Decal: click anywhere on mech to stamp!"));
            }
            catch (Exception ex)
            {
                SetLocalToast(TitanL10n.L2("导入图片异常: ", "Image import error: ") + ex.Message);
            }
        }

        private static string SanitizeFileName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "decal";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            string res = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(res) ? "decal" : (res.Length > 24 ? res.Substring(0, 24) : res);
        }

        // ---------------------------------------------------------------------
        // UGUI 零裁剪全屏工坊界面构建与状态刷新
        // ---------------------------------------------------------------------

        private static Font ResolveUguiFont()
        {
            if (_uiFont != null) return _uiFont;
            try
            {
                var lp = PauseMenuPanel._instance;
                if (lp != null)
                {
                    var anyTxt = lp.GetComponentInChildren<Text>(true);
                    if (anyTxt != null && anyTxt.font != null)
                    {
                        _uiFont = anyTxt.font;
                        return _uiFont;
                    }
                }
            }
            catch { }

            try
            {
                var names = new Il2CppStringArray(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Segoe UI", "Arial" });
                var df = Font.CreateDynamicFontFromOSFont(names, 14);
                if (df != null)
                {
                    df.hideFlags = HideFlags.HideAndDontSave;
                    _ownedAssets.Add(df);
                    _uiFont = df;
                    return _uiFont;
                }
            }
            catch { }

            try
            {
                var allTxts = UnityEngine.Object.FindObjectsOfType<Text>(true);
                if (allTxts != null)
                {
                    for (int i = 0; i < allTxts.Length; i++)
                    {
                        if (allTxts[i] != null && allTxts[i].font != null)
                        {
                            _uiFont = allTxts[i].font;
                            return _uiFont;
                        }
                    }
                }
            }
            catch { }
            return _uiFont;
        }

        private static void BuildOrRefreshCanvas()
        {
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;

            if (_canvasGo != null)
            {
                UnityEngine.Object.Destroy(_canvasGo);
                _canvasGo = null;
                _ownedActions.Clear();
            }

            ResolveUguiFont();

            _canvasGo = new GameObject("ZedTitan_3DPaintStudioCanvas");
            _canvasGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 560;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            _canvasGo.AddComponent<GraphicRaycaster>();

            var rootRt = _canvasGo.GetComponent<RectTransform>();
            var blocker = CreateSolidImg(rootRt, "BgShield", new Color(0.03f, 0.04f, 0.055f, 0.86f), raycast: true);
            SetStretch(blocker.rectTransform);

            float winW = Mathf.Clamp(Screen.width * 0.92f, 1020f, 1440f);
            float winH = Mathf.Clamp(Screen.height * 0.90f, 660f, 890f);
            var winBg = CreateSolidImg(rootRt, "StudioWindow", new Color(0.075f, 0.085f, 0.105f, 0.99f), raycast: true);
            _panelRt = winBg.rectTransform;
            _panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            _panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            _panelRt.pivot = new Vector2(0.5f, 0.5f);
            _panelRt.sizeDelta = new Vector2(winW, winH);
            _panelRt.anchoredPosition = Vector2.zero;
            AddPixelBorder(_panelRt, new Color(0.92f, 0.56f, 0.18f, 0.65f));

            // 1. 顶部操作条 (50px)
            float headerH = 50f;
            var header = CreateSolidImg(_panelRt, "Header", new Color(0.11f, 0.125f, 0.155f, 1f), raycast: false);
            SetTopBar(header.rectTransform, 0f, headerH, winW);
            AddBottomLine(header.rectTransform, new Color(0.92f, 0.56f, 0.18f, 0.45f));

            _titleTxt = CreateText(header.rectTransform, "Title", 14, TextAnchor.MiddleLeft, new Color(0.96f, 0.72f, 0.34f, 1f), FontStyle.Bold);
            SetTopLeft(_titleTxt.rectTransform, 10f, 8f, 212f, 34f);

            float vx = 224f;
            float vw = 40f;
            AddBtn(header.rectTransform, "V_L", vx, 10f, vw, 30f, "左侧", 11, false, () => SetCameraPreset(90f, 14f), out _, out _viewBtnTxts[0]); vx += vw + 3f;
            AddBtn(header.rectTransform, "V_R", vx, 10f, vw, 30f, "右侧", 11, false, () => SetCameraPreset(-90f, 14f), out _, out _viewBtnTxts[1]); vx += vw + 3f;
            AddBtn(header.rectTransform, "V_F", vx, 10f, vw, 30f, "正面", 11, false, () => SetCameraPreset(0f, 12f), out _, out _viewBtnTxts[2]); vx += vw + 3f;
            AddBtn(header.rectTransform, "V_B", vx, 10f, vw, 30f, "背面", 11, false, () => SetCameraPreset(180f, 14f), out _, out _viewBtnTxts[3]); vx += vw + 3f;
            AddBtn(header.rectTransform, "V_T", vx, 10f, vw, 30f, "俯视", 11, false, () => SetCameraPreset(2f, 82f), out _, out _viewBtnTxts[4]); vx += vw + 3f;
            AddBtn(header.rectTransform, "V_Iso", vx, 10f, 40f, 30f, "45°", 11, false, () => SetCameraPreset(28f, 16f), out _, out _viewBtnTxts[5]);

            float rx = winW - 8f;
            rx -= 70f; AddBtn(header.rectTransform, "CloseBtn", rx, 9f, 70f, 32f, "放弃退出", 11, false, () => Close(applyChanges: false), out _, out _closeBtnTxt);
            rx -= 118f + 4f; AddBtn(header.rectTransform, "SaveBtn", rx, 9f, 118f, 32f, "保存并应用", 12, true, () => Close(applyChanges: true), out _, out _saveBtnTxt);
            rx -= 60f + 4f; AddBtn(header.rectTransform, "RedoBtn", rx, 9f, 60f, 32f, "重做", 11, false, PerformRedo, out _, out _redoTxt);
            rx -= 60f + 3f; AddBtn(header.rectTransform, "UndoBtn", rx, 9f, 60f, 32f, "撤销", 11, false, PerformUndo, out _, out _undoTxt);

            rx -= 64f + 4f;
            AddBtn(header.rectTransform, "LightBtn", rx, 9f, 64f, 32f, "", 11, false, () =>
            {
                _headlightsPreview = !_headlightsPreview;
                MarkAllCanvasesDirty(themeDirty: false, atlasDirty: true);
                _renderDirty = true;
                RefreshToggleVisuals();
            }, out _, out _headlightBtnTxt);

            rx -= 92f + 4f;
            AddBtn(header.rectTransform, "LangBtn", rx, 9f, 92f, 32f, TitanL10n.GetBadgeButtonText(), 10, false, () =>
            {
                TitanL10n.CycleLanguageMode();
                RefreshLocalizedTexts();
            }, out _, out _langBtnTxt);

            // 2. 底部状态提示条 (30px)
            float footerH = 30f;
            var footer = CreateSolidImg(_panelRt, "Footer", new Color(0.095f, 0.105f, 0.130f, 1f), raycast: false);
            SetBottomBar(footer.rectTransform, 0f, footerH, winW);
            _statusBarTxt = CreateText(footer.rectTransform, "StatusTxt", 12, TextAnchor.MiddleLeft, new Color(0.84f, 0.86f, 0.90f, 1f));
            SetStretch(_statusBarTxt.rectTransform, 14f, 14f, 0f, 0f);

            float bodyTop = headerH + 6f;
            float bodyH = winH - headerH - footerH - 12f;
            float leftW = 270f;
            float rightW = 284f;
            float centerX = leftW + 14f;
            float centerW = winW - leftW - rightW - 28f;

            BuildLeftPanel(8f, bodyTop, leftW, bodyH);
            BuildCenterViewport(centerX, bodyTop, centerW, bodyH);
            BuildRightPanel(centerX + centerW + 6f, bodyTop, rightW, bodyH);

            EnsureStageCameraAndRt(Mathf.RoundToInt(centerW), Mathf.RoundToInt(bodyH - 28f));
        }

        private static void BuildLeftPanel(float x, float y, float w, float h)
        {
            var box = CreateSolidImg(_panelRt, "LeftPanel", new Color(0.095f, 0.108f, 0.132f, 1f), raycast: true);
            SetTopLeft(box.rectTransform, x, y, w, h);
            AddPixelBorder(box.rectTransform, new Color(0.24f, 0.28f, 0.34f, 0.9f));

            float iy = 7f;
            _lHdr1 = CreateText(box.rectTransform, "LHdr1", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_lHdr1.rectTransform, 10f, iy, w - 20f, 19f);
            _lHdr1.text = "涂装工具";
            iy += 21f;

            string[] toolNames = { "实心画笔", "柔边喷枪", "3D 痛机贴纸", "橡皮擦除", "吸管取色", "自由转机观察" };
            float bw = (w - 26f) * 0.5f;
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                int col = i % 2;
                int row = i / 2;
                AddBtn(box.rectTransform, "Tool_" + i, 10f + col * (bw + 6f), iy + row * 30f, bw, 26f, toolNames[i], 11, false, () =>
                {
                    _tool = (PaintTool)idx;
                    RefreshToolButtons();
                    RefreshSliderVisuals();
                    _renderDirty = true;
                }, out _toolBtnBgs[i], out _toolBtnTxts[i]);
            }
            iy += 94f;

            // 作用部位锁定（全机 / 5大模块）
            _lHdrSlot = CreateText(box.rectTransform, "LHdrSlot", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_lHdrSlot.rectTransform, 10f, iy, w - 20f, 19f);
            _lHdrSlot.text = "作用部位（防串色 / 独立分色）";
            iy += 21f;

            string[] slotLabels = { "全机部位", "仅躯干", "仅右臂", "仅左肩", "仅下肢", "仅炉心" };
            int[] slotFilters = { -1, 0, 1, 2, 3, 4 };
            float sw3 = (w - 28f) / 3f;
            for (int i = 0; i < 6; i++)
            {
                int fVal = slotFilters[i];
                int col = i % 3;
                int row = i / 3;
                bool hasSlot = fVal < 0 || _slotPartIds.ContainsKey((TitanSlotType)fVal);
                _slotFilterBtns[i] = AddBtn(box.rectTransform, "SlotFilter_" + i, 10f + col * (sw3 + 4f), iy + row * 25f, sw3, 22f, slotLabels[i], 10, false, () =>
                {
                    if (fVal >= 0 && !_slotPartIds.ContainsKey((TitanSlotType)fVal)) return;
                    _targetSlotFilter = fVal;
                    RefreshSlotFilterButtons();
                }, out _slotFilterBgs[i], out _slotFilterTxts[i]);
                _slotFilterBtns[i].interactable = hasSlot;
            }
            iy += 54f;

            // 笔刷参数滑条
            _lHdr2 = CreateText(box.rectTransform, "LHdr2", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_lHdr2.rectTransform, 10f, iy, w - 20f, 19f);
            _lHdr2.text = "画笔与贴纸参数";
            iy += 21f;

            CreateSliderRow(box.rectTransform, "Size", 10f, ref iy, w - 20f, out _sizeValTxt, out _sizeTrackRt, out _sizeFillRt, new Color(0.92f, 0.56f, 0.18f, 1f), compact: true);
            CreateSliderRow(box.rectTransform, "Opacity", 10f, ref iy, w - 20f, out _opacityValTxt, out _opacityTrackRt, out _opacityFillRt, new Color(0.32f, 0.72f, 0.94f, 1f), compact: true);
            CreateSliderRow(box.rectTransform, "Angle", 10f, ref iy, w - 20f, out _angleValTxt, out _angleTrackRt, out _angleFillRt, new Color(0.56f, 0.84f, 0.42f, 1f), compact: true);

            iy += 4f;
            _lHdr3 = CreateText(box.rectTransform, "LHdr3", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_lHdr3.rectTransform, 10f, iy, 175f, 20f);
            _lHdr3.text = "精选调色盘 & RGB 调色";

            _activeColorPreview = CreateSolidImg(box.rectTransform, "ColorPrev", Color.white, raycast: false);
            SetTopLeft(_activeColorPreview.rectTransform, w - 58f, iy, 48f, 20f);
            AddPixelBorder(_activeColorPreview.rectTransform, Color.white);
            iy += 24f;

            float swSize = (w - 20f - 5 * 5f) / 6f;
            float swH = swSize * 0.66f;
            for (int i = 0; i < SwatchPalette.Length; i++)
            {
                int idx = i;
                int col = i % 6;
                int row = i / 6;
                float sx = 10f + col * (swSize + 5f);
                float sy = iy + row * (swH + 4f);
                var border = CreateSolidImg(box.rectTransform, "SwBorder_" + i, new Color(0.30f, 0.34f, 0.40f, 1f), raycast: false);
                SetTopLeft(border.rectTransform, sx, sy, swSize, swH);
                _swatchBorders[i] = border;

                AddBtn(border.rectTransform, "SwBtn_" + i, 2f, 2f, swSize - 4f, swH - 4f, "", 10, false, () =>
                {
                    _activeColor = SwatchPalette[idx];
                    if (_tool == PaintTool.Eraser || _tool == PaintTool.Eyedropper || _tool == PaintTool.OrbitOnly)
                        _tool = PaintTool.Brush;
                    RefreshToolButtons();
                    RefreshSwatchVisuals();
                    RefreshSliderVisuals();
                }, out var btnBg, out _);
                btnBg.color = SwatchPalette[i];
            }
            iy += 3 * (swH + 4f) + 5f;

            CreateSliderRow(box.rectTransform, "R", 10f, ref iy, w - 20f, out _rValTxt, out _rTrackRt, out _rFillRt, new Color(0.90f, 0.28f, 0.28f, 1f), compact: true, rgbCompact: true);
            CreateSliderRow(box.rectTransform, "G", 10f, ref iy, w - 20f, out _gValTxt, out _gTrackRt, out _gFillRt, new Color(0.30f, 0.85f, 0.36f, 1f), compact: true, rgbCompact: true);
            CreateSliderRow(box.rectTransform, "B", 10f, ref iy, w - 20f, out _bValTxt, out _bTrackRt, out _bFillRt, new Color(0.28f, 0.62f, 0.96f, 1f), compact: true, rgbCompact: true);

            // 底部：一键填色 + 清空图层
            AddBtn(box.rectTransform, "FillSlotBtn", 10f, h - 36f, bw, 28f, "填满当前部位", 11, true, FloodFillTargetCanvases, out _, out _fillSlotBtnTxt);
            AddBtn(box.rectTransform, "ClearCanvasBtn", 16f + bw, h - 36f, bw, 28f, "清空部位涂装", 11, false, ClearTargetCanvases, out _, out _clearSlotBtnTxt);
        }

        private static void BuildCenterViewport(float x, float y, float w, float h)
        {
            var vpBox = CreateSolidImg(_panelRt, "CenterBox", new Color(0.06f, 0.07f, 0.085f, 1f), raycast: false);
            SetTopLeft(vpBox.rectTransform, x, y, w, h);
            AddPixelBorder(vpBox.rectTransform, new Color(0.32f, 0.38f, 0.46f, 0.9f));

            var tipBar = CreateSolidImg(vpBox.rectTransform, "TipBar", new Color(0.11f, 0.13f, 0.16f, 1f), raycast: false);
            SetTopBar(tipBar.rectTransform, 0f, 28f, w);
            _hoverInfoTxt = CreateText(tipBar.rectTransform, "HoverInfo", 12, TextAnchor.MiddleCenter, new Color(0.86f, 0.90f, 0.94f, 1f));
            SetStretch(_hoverInfoTxt.rectTransform, 8f, 8f, 0f, 0f);

            var rawGo = new GameObject("Viewport3DRaw");
            rawGo.hideFlags = HideFlags.HideAndDontSave;
            rawGo.transform.SetParent(vpBox.rectTransform, false);
            _viewportRaw = rawGo.AddComponent<RawImage>();
            _viewportRaw.color = Color.white;
            _viewportRaw.raycastTarget = true;
            _viewportRt = _viewportRaw.rectTransform;
            _viewportRt.anchorMin = new Vector2(0f, 0f);
            _viewportRt.anchorMax = new Vector2(1f, 1f);
            _viewportRt.offsetMin = new Vector2(2f, 2f);
            _viewportRt.offsetMax = new Vector2(-2f, -30f);
        }

        private static void BuildRightPanel(float x, float y, float w, float h)
        {
            var box = CreateSolidImg(_panelRt, "RightPanel", new Color(0.095f, 0.108f, 0.132f, 1f), raycast: true);
            SetTopLeft(box.rectTransform, x, y, w, h);
            AddPixelBorder(box.rectTransform, new Color(0.24f, 0.28f, 0.34f, 0.9f));

            float iy = 7f;
            _rHdr1 = CreateText(box.rectTransform, "RHdr1", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_rHdr1.rectTransform, 10f, iy, w - 20f, 19f);
            _rHdr1.text = "涂装质感与细节保护";
            iy += 21f;

            AddBtn(box.rectTransform, "ProtectBtn", 10f, iy, w - 20f, 25f, "", 10, false, () =>
            {
                _protectDetails = !_protectDetails;
                RefreshToggleVisuals();
            }, out _protectBtnBg, out _protectBtnTxt);
            iy += 28f;

            float hw = (w - 26f) * 0.5f;
            AddBtn(box.rectTransform, "MirrorBtn", 10f, iy, hw, 25f, "", 10, false, () =>
            {
                _mirrorSymmetry = !_mirrorSymmetry;
                RefreshToggleVisuals();
                _renderDirty = true;
            }, out _mirrorBtnBg, out _mirrorBtnTxt);

            AddBtn(box.rectTransform, "ShadeBtn", 16f + hw, iy, hw, 25f, "", 10, false, () =>
            {
                var step = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
                PushCompletedUndoStep(step);
                _realisticShading = !_realisticShading;
                MarkAllCanvasesDirty(themeDirty: false, atlasDirty: true);
                _renderDirty = true;
                _hasUnsavedChanges = true;
                RefreshToggleVisuals();
            }, out _shadeBtnBg, out _shadeBtnTxt);
            iy += 31f;

            // 10 套机甲底色主题
            _rHdr2 = CreateText(box.rectTransform, "RHdr2", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_rHdr2.rectTransform, 10f, iy, w - 20f, 19f);
            _rHdr2.text = "10 套机甲主题底色（保留手绘与贴纸）";
            iy += 21f;

            var themes = TitanPaintThemes.All;
            int count = Mathf.Min(10, themes.Length);
            for (int i = 0; i < count; i++)
            {
                var theme = themes[i];
                int col = i % 2;
                int row = i / 2;
                float bx = 10f + col * (hw + 6f);
                float by = iy + row * 23f;
                var btn = AddBtn(box.rectTransform, "Theme_" + i, bx, by, hw, 21f, "  " + TitanPaintThemes.GetDisplayName(theme.Id), 10, false, () =>
                {
                    if (string.Equals(_workingThemeId, theme.Id, StringComparison.Ordinal)) return;
                    var step = new UndoStep { ThemeId = _workingThemeId, RealisticShade = _realisticShading };
                    PushCompletedUndoStep(step);
                    _workingThemeId = theme.Id;
                    MarkAllCanvasesDirty(themeDirty: true, atlasDirty: true);
                    _renderDirty = true;
                    _hasUnsavedChanges = true;
                    RefreshThemeButtons();
                }, out _themeBtnBgs[i], out _themeBtnTxts[i]);

                var swatchDot = CreateSolidImg(btn.transform, "SwatchDot", theme.SwatchColor, raycast: false);
                SetTopLeft(swatchDot.rectTransform, 4f, 4f, 12f, 13f);
                AddPixelBorder(swatchDot.rectTransform, new Color(0.95f, 0.95f, 0.95f, 0.6f));
            }
            iy += 5 * 23f + 5f;

            // 痛机贴纸库与本地图片导入
            _rHdr3 = CreateText(box.rectTransform, "RHdr3", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(_rHdr3.rectTransform, 10f, iy, w - 20f, 19f);
            _rHdr3.text = "痛机图片导入 & 贴纸图库";
            iy += 21f;

            AddBtn(box.rectTransform, "ImportLocalBtn", 10f, iy, w - 20f, 28f,
                "从电脑导入本地图片 (PNG / JPG / BMP)", 11, true, OpenImportLocalImageDialog, out _, out _importLocalBtnTxt);
            iy += 32f;

            float sw3 = (w - 32f) / 3f;
            AddBtn(box.rectTransform, "DecProj", 10f, iy, sw3, 23f, "", 10, false, () =>
            {
                _decalCamProj = !_decalCamProj;
                RefreshToggleVisuals();
                _renderDirty = true;
            }, out _projBtnBg, out _projBtnTxt);
            AddBtn(box.rectTransform, "DecFlip", 16f + sw3, iy, sw3, 23f, "", 10, false, () =>
            {
                _decalFlipX = !_decalFlipX;
                RefreshToggleVisuals();
            }, out _flipBtnBg, out _flipBtnTxt);
            AddBtn(box.rectTransform, "DecCut", 22f + sw3 * 2f, iy, sw3, 23f, "", 10, false, () =>
            {
                _decalRemoveWhiteBg = !_decalRemoveWhiteBg;
                RefreshToggleVisuals();
            }, out _cutoutBtnBg, out _cutoutBtnTxt);
            iy += 27f;

            AddBtn(box.rectTransform, "TabBuiltin", 10f, iy, hw, 23f, "官方内置贴纸", 10, false, () =>
            {
                _decalTab = DecalSourceTab.BuiltinStickers;
                _decalPage = 0;
                RefreshDecalGrid();
            }, out _tabBuiltinBg, out _tabBuiltinTxt);
            AddBtn(box.rectTransform, "TabCustom", 16f + hw, iy, hw, 23f, "导入痛机/涂装库", 10, false, () =>
            {
                _decalTab = DecalSourceTab.CustomAndLibrary;
                _decalPage = 0;
                RefreshDecalGrid();
            }, out _tabCustomBg, out _tabCustomTxt);
            iy += 27f;

            float availH = h - iy - 52f;
            float cellW = (w - 32f) / 3f;
            float cellH = Mathf.Clamp((availH - 10f) / 3f, 36f, 82f);
            for (int i = 0; i < DecalGridSlots; i++)
            {
                int slotIdx = i;
                int col = i % 3;
                int row = i / 3;
                float cx = 10f + col * (cellW + 6f);
                float cy = iy + row * (cellH + 4f);

                _decalSlotBtns[i] = AddBtn(box.rectTransform, "DecSlot_" + i, cx, cy, cellW, cellH, "", 10, false, () =>
                {
                    SelectDecalAtVisibleSlot(slotIdx);
                }, out _decalSlotBgs[i], out _decalSlotTxts[i]);

                var thumbBg = CreateSolidImg(_decalSlotBtns[i].transform, "ThumbBg", new Color(0.30f, 0.34f, 0.40f, 0.90f), raycast: false);
                var bgRt = thumbBg.rectTransform;
                bgRt.anchorMin = new Vector2(0f, 0f);
                bgRt.anchorMax = new Vector2(1f, 1f);
                bgRt.offsetMin = new Vector2(4f, 14f);
                bgRt.offsetMax = new Vector2(-4f, -4f);

                var rawGo = new GameObject("Thumb");
                rawGo.hideFlags = HideFlags.HideAndDontSave;
                rawGo.transform.SetParent(_decalSlotBtns[i].transform, false);
                _decalSlotImgs[i] = rawGo.AddComponent<RawImage>();
                _decalSlotImgs[i].raycastTarget = false;
                var rawRt = _decalSlotImgs[i].rectTransform;
                rawRt.anchorMin = new Vector2(0f, 0f);
                rawRt.anchorMax = new Vector2(1f, 1f);
                rawRt.offsetMin = new Vector2(4f, 14f);
                rawRt.offsetMax = new Vector2(-4f, -4f);

                var lblRt = _decalSlotTxts[i].rectTransform;
                lblRt.anchorMin = new Vector2(0f, 0f);
                lblRt.anchorMax = new Vector2(1f, 0f);
                lblRt.pivot = new Vector2(0.5f, 0f);
                lblRt.anchoredPosition = new Vector2(0f, 2f);
                lblRt.sizeDelta = new Vector2(-4f, 13f);
                _decalSlotTxts[i].alignment = TextAnchor.LowerCenter;
                _decalSlotTxts[i].fontSize = 9;
            }

            _selectedDecalTxt = CreateText(box.rectTransform, "SelDecTxt", 11, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            SetTopLeft(_selectedDecalTxt.rectTransform, 10f, h - 50f, w - 20f, 17f);

            AddBtn(box.rectTransform, "DecPrev", 10f, h - 30f, 66f, 23f, "< 上页", 10, false, () =>
            {
                if (_decalPage > 0) { _decalPage--; RefreshDecalGrid(); }
            }, out _, out _decPrevTxt);
            _decalPageTxt = CreateText(box.rectTransform, "DecPage", 11, TextAnchor.MiddleCenter, Color.white);
            SetTopLeft(_decalPageTxt.rectTransform, 80f, h - 30f, w - 160f, 23f);
            AddBtn(box.rectTransform, "DecNext", w - 76f, h - 30f, 66f, 23f, "下页 >", 10, false, () =>
            {
                _decalPage++; RefreshDecalGrid();
            }, out _, out _decNextTxt);
        }

        private static void SelectDecalAtVisibleSlot(int slotIdx)
        {
            var list = _decalTab == DecalSourceTab.BuiltinStickers ? _builtinDecals : _customDecals;
            int idx = _decalPage * DecalGridSlots + slotIdx;
            if (idx < 0 || idx >= list.Count) return;
            _selectedDecal = list[idx];
            _tool = PaintTool.Decal;
            RefreshToolButtons();
            RefreshDecalGrid();
            RefreshSliderVisuals();
            _renderDirty = true;
            SetLocalToast(TitanL10n.L2($"已选中贴纸【{_selectedDecal.Title}】，点击 3D 机甲任意位置即可印涂！", $"Selected decal [{_selectedDecal.Title}], click anywhere on mech to stamp!"));
        }

        private static void CreateSliderRow(
            Transform parent,
            string tag,
            float x,
            ref float y,
            float w,
            out Text valTxt,
            out RectTransform trackRt,
            out RectTransform fillRt,
            Color fillCol,
            bool compact = false,
            bool rgbCompact = false)
        {
            float rowH = rgbCompact ? 20f : (compact ? 23f : 26f);
            float labelW = rgbCompact ? 42f : 86f;
            valTxt = CreateText(parent, "Lbl_" + tag, compact ? 11 : 12, TextAnchor.MiddleLeft, new Color(0.88f, 0.88f, 0.90f, 1f));
            SetTopLeft(valTxt.rectTransform, x, y, labelW, rowH);

            float trX = x + labelW + 4f;
            float trW = w - labelW - 4f;
            float trH = compact ? 10f : 12f;
            var trackImg = CreateSolidImg(parent, "Tr_" + tag, new Color(0.18f, 0.21f, 0.26f, 1f), raycast: true);
            trackRt = trackImg.rectTransform;
            SetTopLeft(trackRt, trX, y + (rowH - trH) * 0.5f, trW, trH);

            var fillImg = CreateSolidImg(trackRt, "Fill_" + tag, fillCol, raycast: false);
            fillRt = fillImg.rectTransform;
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(0.5f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            y += rowH + (rgbCompact ? 2f : 3f);
        }

        internal static void RefreshLocalizedTexts()
        {
            if (_canvasGo == null) return;
            RefreshUiTextsAndVisuals();
        }

        private static void RefreshUiTextsAndVisuals()
        {
            if (_langBtnTxt != null) _langBtnTxt.text = TitanL10n.GetBadgeButtonText();
            if (_saveBtnTxt != null) _saveBtnTxt.text = TitanL10n.L("保存并应用", "保存並應用", "Save & Apply");
            if (_closeBtnTxt != null) _closeBtnTxt.text = TitanL10n.L("放弃退出", "放棄退出", "Discard");
            string[] vLbls =
            {
                TitanL10n.L("左侧", "左側", "L"),
                TitanL10n.L("右侧", "右側", "R"),
                TitanL10n.L("正面", "正面", "F"),
                TitanL10n.L("背面", "背面", "B"),
                TitanL10n.L("俯视", "俯視", "Top"),
                "45°"
            };
            for (int i = 0; i < 6; i++)
            {
                if (_viewBtnTxts[i] != null) _viewBtnTxts[i].text = vLbls[i];
            }
            if (_lHdr1 != null) _lHdr1.text = TitanL10n.L("涂装工具", "塗裝工具", "Paint Tools");
            if (_lHdrSlot != null) _lHdrSlot.text = TitanL10n.L("作用部位（防串色 / 独立分色）", "作用部位（防串色 / 獨立分色）", "Target Part (Mask)");
            if (_lHdr2 != null) _lHdr2.text = TitanL10n.L("画笔与贴纸参数", "畫筆與貼紙參數", "Brush & Decal");
            if (_lHdr3 != null) _lHdr3.text = TitanL10n.L("精选调色盘 & RGB 调色", "精選調色盤 & RGB 調色", "Palette & RGB");
            if (_rHdr1 != null) _rHdr1.text = TitanL10n.L("涂装质感与细节保护", "塗裝質感與細節保護", "Shading & Detail Guard");
            if (_rHdr2 != null) _rHdr2.text = TitanL10n.L("10 套机甲主题底色（保留手绘与贴纸）", "10 套機甲主題底色（保留手繪與貼紙）", "10 Base Themes (Keep Paint)");
            if (_rHdr3 != null) _rHdr3.text = TitanL10n.L("痛机图片导入 & 贴纸图库", "痛機圖片導入 & 貼紙圖庫", "Custom Image & Stickers");
            if (_importLocalBtnTxt != null) _importLocalBtnTxt.text = TitanL10n.L("从电脑导入本地图片 (PNG / JPG / BMP)", "從電腦導入本地圖片 (PNG / JPG / BMP)", "Import Local Image (PNG/JPG/BMP)");
            if (_tabBuiltinTxt != null) _tabBuiltinTxt.text = TitanL10n.L("官方内置贴纸", "官方內置貼紙", "Built-in Decals");
            if (_tabCustomTxt != null) _tabCustomTxt.text = TitanL10n.L("导入痛机/涂装库", "導入痛機/塗裝庫", "Custom / Library");
            if (_decPrevTxt != null) _decPrevTxt.text = TitanL10n.L("< 上页", "< 上頁", "< Prev");
            if (_decNextTxt != null) _decNextTxt.text = TitanL10n.L("下页 >", "下頁 >", "Next >");

            string[] toolNames =
            {
                TitanL10n.L("实心画笔", "實心畫筆", "Solid Brush"),
                TitanL10n.L("柔边喷枪", "柔邊噴槍", "Airbrush"),
                TitanL10n.L("3D 痛机贴纸", "3D 痛機貼紙", "3D Decal"),
                TitanL10n.L("橡皮擦除", "橡皮擦除", "Eraser"),
                TitanL10n.L("吸管取色", "吸管取色", "Eyedropper"),
                TitanL10n.L("自由转机观察", "自由轉機觀察", "Orbit View")
            };
            for (int i = 0; i < 6; i++)
            {
                if (_toolBtnTxts[i] != null) _toolBtnTxts[i].text = toolNames[i];
            }
            string[] slotLabels =
            {
                TitanL10n.L("全机部位", "全機部位", "All Parts"),
                TitanL10n.L("仅躯干", "僅軀幹", "Torso"),
                TitanL10n.L("仅右臂", "僅右臂", "R-Arm"),
                TitanL10n.L("仅左肩", "僅左肩", "L-Pod"),
                TitanL10n.L("仅下肢", "僅下肢", "Legs"),
                TitanL10n.L("仅炉心", "僅爐心", "Core")
            };
            for (int i = 0; i < 6; i++)
            {
                if (_slotFilterTxts[i] != null) _slotFilterTxts[i].text = slotLabels[i];
            }
            var themes = TitanPaintThemes.All;
            for (int i = 0; i < themes.Length && i < _themeBtnTxts.Length; i++)
            {
                if (_themeBtnTxts[i] != null) _themeBtnTxts[i].text = "  " + TitanPaintThemes.GetDisplayName(themes[i].Id);
            }

            if (!_isOpen) return;
            if (_titleTxt != null && _targetMech != null)
            {
                string nm = TitanModularCatalog.BuildMechDisplayTitle(_targetMech.Loadout);
                if (nm.Length > 15) nm = nm.Substring(0, 14) + "…";
                string dirty = _hasUnsavedChanges ? " *" : "";
                _titleTxt.text = TitanL10n.L($"3D 机甲涂装工坊 · {nm}{dirty}", $"3D 機甲塗裝工坊 · {nm}{dirty}", $"3D Paint Studio · {nm}{dirty}");
            }
            RefreshToolButtons();
            RefreshSlotFilterButtons();
            RefreshSliderVisuals();
            RefreshSwatchVisuals();
            RefreshToggleVisuals();
            RefreshThemeButtons();
            RefreshDecalGrid();
            UpdateUndoRedoButtons();
            UpdateStatusBarText();
        }

        private static void RefreshToolButtons()
        {
            for (int i = 0; i < _toolBtnBgs.Length; i++)
            {
                if (_toolBtnBgs[i] == null) continue;
                bool active = (int)_tool == i;
                _toolBtnBgs[i].color = active ? new Color(0.82f, 0.45f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
                if (_toolBtnTxts[i] != null)
                    _toolBtnTxts[i].color = active ? Color.white : new Color(0.82f, 0.85f, 0.88f, 1f);
            }
        }

        private static void RefreshSlotFilterButtons()
        {
            int[] slotFilters = { -1, 0, 1, 2, 3, 4 };
            for (int i = 0; i < _slotFilterBgs.Length; i++)
            {
                if (_slotFilterBgs[i] == null) continue;
                int fv = slotFilters[i];
                bool enabled = _slotFilterBtns[i] == null || _slotFilterBtns[i].interactable;
                bool active = _targetSlotFilter == fv;
                _slotFilterBgs[i].color = !enabled
                    ? new Color(0.10f, 0.11f, 0.14f, 0.7f)
                    : (active ? new Color(0.20f, 0.48f, 0.62f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f));
                if (_slotFilterTxts[i] != null)
                    _slotFilterTxts[i].color = !enabled ? new Color(0.45f, 0.48f, 0.52f, 1f) : (active ? Color.white : new Color(0.84f, 0.86f, 0.90f, 1f));
            }

            if (_fillSlotBtnTxt != null)
                _fillSlotBtnTxt.text = _targetSlotFilter < 0
                    ? TitanL10n.L("整机纯色填涂", "整機純色填塗", "Fill All Parts")
                    : TitanL10n.L($"填满【{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}】", $"填滿【{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}】", $"Fill [{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}]");
            if (_clearSlotBtnTxt != null)
                _clearSlotBtnTxt.text = _targetSlotFilter < 0
                    ? TitanL10n.L("清空全机手绘", "清空全機手繪", "Clear All Paint")
                    : TitanL10n.L($"清空【{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}】", $"清空【{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}】", $"Clear [{TitanModularCatalog.GetSlotNameCn((TitanSlotType)_targetSlotFilter)}]");
        }

        private static void RefreshSliderVisuals()
        {
            void SetFill(RectTransform fill, float u01)
            {
                if (fill == null) return;
                fill.anchorMax = new Vector2(Mathf.Clamp01(u01), 1f);
            }

            if (_sizeValTxt != null)
            {
                int disp = Mathf.RoundToInt(Mathf.Lerp(5f, 100f, _brushRadiusNorm));
                _sizeValTxt.text = _tool == PaintTool.Decal
                    ? TitanL10n.L($"尺幅 {disp}%", $"尺幅 {disp}%", $"Size {disp}%")
                    : TitanL10n.L($"笔径 {disp}%", $"筆徑 {disp}%", $"Brush {disp}%");
            }
            SetFill(_sizeFillRt, _brushRadiusNorm);

            if (_opacityValTxt != null)
                _opacityValTxt.text = TitanL10n.L($"浓度 {Mathf.RoundToInt(_opacity * 100f)}%", $"濃度 {Mathf.RoundToInt(_opacity * 100f)}%", $"Alpha {Mathf.RoundToInt(_opacity * 100f)}%");
            SetFill(_opacityFillRt, (_opacity - 0.10f) / 0.90f);

            if (_angleValTxt != null)
                _angleValTxt.text = TitanL10n.L($"旋转 {Mathf.RoundToInt(_decalAngleDeg)}°", $"旋轉 {Mathf.RoundToInt(_decalAngleDeg)}°", $"Angle {Mathf.RoundToInt(_decalAngleDeg)}°");
            SetFill(_angleFillRt, (_decalAngleDeg + 180f) / 360f);

            if (_rValTxt != null) _rValTxt.text = $"R:{_activeColor.r}";
            if (_gValTxt != null) _gValTxt.text = $"G:{_activeColor.g}";
            if (_bValTxt != null) _bValTxt.text = $"B:{_activeColor.b}";
            SetFill(_rFillRt, _activeColor.r / 255f);
            SetFill(_gFillRt, _activeColor.g / 255f);
            SetFill(_bFillRt, _activeColor.b / 255f);
        }

        private static void RefreshSwatchVisuals()
        {
            if (_activeColorPreview != null)
                _activeColorPreview.color = new Color(_activeColor.r / 255f, _activeColor.g / 255f, _activeColor.b / 255f, 1f);

            for (int i = 0; i < SwatchPalette.Length; i++)
            {
                if (_swatchBorders[i] == null) continue;
                Color32 c = SwatchPalette[i];
                bool match = c.r == _activeColor.r && c.g == _activeColor.g && c.b == _activeColor.b;
                _swatchBorders[i].color = match ? new Color(1f, 0.78f, 0.28f, 1f) : new Color(0.24f, 0.28f, 0.34f, 1f);
            }
        }

        private static void RefreshToggleVisuals()
        {
            void SetToggle(Image bg, Text txt, bool on, string text)
            {
                if (bg != null) bg.color = on ? new Color(0.20f, 0.44f, 0.32f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
                if (txt != null) txt.text = text;
            }

            SetToggle(_protectBtnBg, _protectBtnTxt, _protectDetails,
                _protectDetails
                    ? TitanL10n.L("[√] 保护胸灯玻璃 / 能量蓝条 / 深黑关节", "[√] 保護胸燈玻璃 / 能量藍條 / 深黑關節", "[√] Protect Lights / Energy / Joints")
                    : TitanL10n.L("[ ] 允许自由涂满全机一切部位（含灯罩）", "[ ] 允許自由塗滿全機一切部位（含燈罩）", "[ ] Free Paint All Surfaces (Incl. Lights)"));

            SetToggle(_mirrorBtnBg, _mirrorBtnTxt, _mirrorSymmetry,
                _mirrorSymmetry
                    ? TitanL10n.L("[√] 左右对称镜像", "[√] 左右對稱鏡像", "[√] L/R Mirror ON")
                    : TitanL10n.L("[ ] 单侧独立绘制", "[ ] 單側獨立繪製", "[ ] Single-Side"));

            SetToggle(_shadeBtnBg, _shadeBtnTxt, _realisticShading,
                _realisticShading
                    ? TitanL10n.L("质感：烤漆光影", "質感：烤漆光影", "Finish: Metallic")
                    : TitanL10n.L("质感：高饱和痛机", "質感：高飽和痛機", "Finish: Itasha"));

            SetToggle(_projBtnBg, _projBtnTxt, _decalCamProj,
                _decalCamProj ? TitanL10n.L("投影:视角", "投影:視角", "Proj:View") : TitanL10n.L("投影:曲面", "投影:曲面", "Proj:Surf"));

            SetToggle(_flipBtnBg, _flipBtnTxt, _decalFlipX,
                _decalFlipX ? TitanL10n.L("翻转:左右", "翻轉:左右", "Flip:X") : TitanL10n.L("翻转:正", "翻轉:正", "Flip:Nrm"));

            SetToggle(_cutoutBtnBg, _cutoutBtnTxt, _decalRemoveWhiteBg,
                _decalRemoveWhiteBg ? TitanL10n.L("抠白底:开", "摳白底:開", "CutBG:ON") : TitanL10n.L("抠白底:关", "摳白底:關", "CutBG:OFF"));

            if (_headlightBtnTxt != null)
                _headlightBtnTxt.text = _headlightsPreview
                    ? TitanL10n.L("胸灯:亮", "胸燈:亮", "Lamp:ON")
                    : TitanL10n.L("胸灯:关", "胸燈:關", "Lamp:OFF");
        }

        private static void RefreshThemeButtons()
        {
            var themes = TitanPaintThemes.All;
            string norm = TitanPaintThemes.NormalizeId(_workingThemeId);
            for (int i = 0; i < themes.Length && i < _themeBtnBgs.Length; i++)
            {
                if (_themeBtnBgs[i] == null) continue;
                bool active = string.Equals(themes[i].Id, norm, StringComparison.Ordinal);
                _themeBtnBgs[i].color = active ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
                if (_themeBtnTxts[i] != null)
                    _themeBtnTxts[i].color = active ? Color.white : new Color(0.84f, 0.86f, 0.90f, 1f);
            }
        }

        private static void RefreshDecalGrid()
        {
            var list = _decalTab == DecalSourceTab.BuiltinStickers ? _builtinDecals : _customDecals;
            int totalPages = Mathf.Max(1, (list.Count + DecalGridSlots - 1) / DecalGridSlots);
            _decalPage = Mathf.Clamp(_decalPage, 0, totalPages - 1);

            if (_tabBuiltinBg != null)
                _tabBuiltinBg.color = _decalTab == DecalSourceTab.BuiltinStickers ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_tabCustomBg != null)
                _tabCustomBg.color = _decalTab == DecalSourceTab.CustomAndLibrary ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);

            int start = _decalPage * DecalGridSlots;
            for (int i = 0; i < DecalGridSlots; i++)
            {
                int idx = start + i;
                bool valid = idx < list.Count;
                if (_decalSlotBtns[i] == null) continue;
                _decalSlotBtns[i].interactable = valid;
                if (valid)
                {
                    var d = list[idx];
                    bool isSel = _selectedDecal == d;
                    _decalSlotBgs[i].color = isSel ? new Color(0.86f, 0.48f, 0.14f, 1f) : new Color(0.15f, 0.17f, 0.21f, 1f);
                    if (_decalSlotImgs[i] != null)
                    {
                        _decalSlotImgs[i].enabled = d.PreviewTex != null;
                        _decalSlotImgs[i].texture = d.PreviewTex;
                    }
                    if (_decalSlotTxts[i] != null)
                        _decalSlotTxts[i].text = d.Title.Length > 8 ? d.Title.Substring(0, 7) + "…" : d.Title;
                }
                else
                {
                    _decalSlotBgs[i].color = new Color(0.11f, 0.12f, 0.15f, 0.65f);
                    if (_decalSlotImgs[i] != null) { _decalSlotImgs[i].enabled = false; _decalSlotImgs[i].texture = null; }
                    if (_decalSlotTxts[i] != null) _decalSlotTxts[i].text = "";
                }
            }

            if (_decalPageTxt != null)
                _decalPageTxt.text = $"{_decalPage + 1} / {totalPages}";
            if (_selectedDecalTxt != null)
            {
                _selectedDecalTxt.text = _selectedDecal != null
                    ? TitanL10n.L(
                        $"已选贴纸：{_selectedDecal.Title} ({_selectedDecal.Width}x{_selectedDecal.Height})",
                        $"已選貼紙：{_selectedDecal.Title} ({_selectedDecal.Width}x{_selectedDecal.Height})",
                        $"Decal: {_selectedDecal.Title} ({_selectedDecal.Width}x{_selectedDecal.Height})")
                    : TitanL10n.L(
                        "当前未选中贴纸（上方可导入本地图片）",
                        "當前未選中貼紙（上方可導入本地圖片）",
                        "No decal selected (import image above)");
            }
        }

        private static void UpdateUndoRedoButtons()
        {
            if (_undoTxt != null) _undoTxt.text = TitanL10n.L($"撤销({_undoStack.Count})", $"撤銷({_undoStack.Count})", $"Undo({_undoStack.Count})");
            if (_redoTxt != null) _redoTxt.text = TitanL10n.L($"重做({_redoStack.Count})", $"重做({_redoStack.Count})", $"Redo({_redoStack.Count})");
        }

        private static void UpdateStatusBarText()
        {
            if (_statusBarTxt == null) return;
            if (!string.IsNullOrEmpty(_toastMsg) && Time.unscaledTime < _toastUntil)
            {
                _statusBarTxt.text = _toastMsg;
                _statusBarTxt.color = new Color(0.45f, 0.96f, 0.62f, 1f);
                return;
            }
            _statusBarTxt.color = new Color(0.80f, 0.84f, 0.88f, 1f);
            _statusBarTxt.text = TitanL10n.L(
                "快捷键：Ctrl+Z 撤销 · Ctrl+Y 重做 · [ / ] 调整笔径或贴纸角度 · F 翻转 · Ctrl+S 保存应用 · Esc 放弃关闭（涂装按部件独立保存，换模块不丢失）",
                "快捷鍵：Ctrl+Z 撤銷 · Ctrl+Y 重做 · [ / ] 調整筆徑或貼紙角度 · F 翻轉 · Ctrl+S 保存應用 · Esc 放棄關閉（塗裝按部件獨立保存，換模組不丟失）",
                "Shortcuts: Ctrl+Z Undo · Ctrl+Y Redo · [ / ] Size/Angle · F Flip · Ctrl+S Save · Esc Discard (Per-part layers persist!)");
        }

        private static void SetLocalToast(string msg)
        {
            _toastMsg = TitanL10n.Tr(msg);
            _toastUntil = Time.unscaledTime + 4.5f;
            UpdateStatusBarText();
        }

        private static void SetCameraPreset(float yaw, float pitch)
        {
            _camYawDeg = yaw;
            _camPitchDeg = pitch;
            _camFocusOffset = Vector3.zero;
            _renderDirty = true;
        }

        private static void PlaySpraySound()
        {
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.sprayPaintAudioClips != null && ac.sprayPaintAudioClips.Length > 0)
                    ac.Play(ac.sprayPaintAudioClips[UnityEngine.Random.Range(0, ac.sprayPaintAudioClips.Length)]);
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // UGUI 极简零裁剪构建原语（不用 ScrollRect / Slider / EventTrigger）
        // ---------------------------------------------------------------------

        private static Image CreateSolidImg(Transform parent, string name, Color color, bool raycast)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private static Text CreateText(Transform parent, string name, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            if (_uiFont != null) txt.font = _uiFont;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = color;
            txt.fontStyle = style;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private static Button AddBtn(Transform parent, string name, float x, float y, float w, float h, string label, int fontSize, bool primary, Action onClick)
        {
            return AddBtn(parent, name, x, y, w, h, label, fontSize, primary, onClick, out _, out _);
        }

        private static Button AddBtn(Transform parent, string name, float x, float y, float w, float h, string label, int fontSize, bool primary, Action onClick, out Image bgImg, out Text labelTxt)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);

            bgImg = go.AddComponent<Image>();
            SetTopLeft(bgImg.rectTransform, x, y, w, h);
            bgImg.color = primary ? new Color(0.84f, 0.46f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            bgImg.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.transition = Selectable.Transition.ColorTint;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.22f, 1.18f, 1.12f, 1f);
            cb.pressedColor = new Color(0.78f, 0.72f, 0.66f, 1f);
            cb.disabledColor = new Color(0.50f, 0.50f, 0.50f, 0.6f);
            cb.fadeDuration = 0.04f;
            btn.colors = cb;

            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;

            var uAct = DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(onClick);
            _ownedActions.Add(uAct);
            btn.onClick.AddListener(uAct);

            labelTxt = CreateText(go.transform, "Lbl", fontSize, TextAnchor.MiddleCenter, primary ? Color.white : new Color(0.90f, 0.90f, 0.92f, 1f), primary ? FontStyle.Bold : FontStyle.Normal);
            SetStretch(labelTxt.rectTransform, 3f, 3f, 1f, 1f);
            labelTxt.text = label;
            return btn;
        }

        private static void SetStretch(RectTransform rt, float l = 0f, float r = 0f, float t = 0f, float b = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        private static void SetTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void SetTopBar(RectTransform rt, float x, float h, float w)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void SetBottomBar(RectTransform rt, float x, float h, float w)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void AddPixelBorder(RectTransform rt, Color col)
        {
            void MakeEdge(string nm, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
            {
                var e = CreateSolidImg(rt, nm, col, raycast: false).rectTransform;
                e.anchorMin = aMin; e.anchorMax = aMax; e.offsetMin = oMin; e.offsetMax = oMax;
            }
            MakeEdge("BTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero);
            MakeEdge("BBot", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f));
            MakeEdge("BLft", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f));
            MakeEdge("BRgt", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero);
        }

        private static void AddBottomLine(RectTransform rt, Color col)
        {
            var e = CreateSolidImg(rt, "BLine", col, raycast: false).rectTransform;
            e.anchorMin = new Vector2(0f, 0f); e.anchorMax = new Vector2(1f, 0f);
            e.offsetMin = Vector2.zero; e.offsetMax = new Vector2(0f, 1f);
        }
    }
}
