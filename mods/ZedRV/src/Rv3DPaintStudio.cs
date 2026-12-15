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

namespace ZedRV
{
    /// <summary>
    /// 《房车与移动小家》专属 3D 实时旋转喷漆与痛车工坊（v2.1.2 全面升级）：
    /// 支持车身、车厢内壁/木地板、外挂改件（防撞杠/尖刺/装甲/百叶窗/遮阳棚/护栏）以及 3D 车顶机枪塔同屏涂装与贴纸；
    /// 移植机甲工坊 TriCluster 空间分簇加速 + Copy-on-Write 稀疏撤销栈 + AsSpan 局部脏矩形极速上传架构，彻底消除涂装卡顿；
    /// 并集成车内墙纸与地板纸自定义导图换装。
    /// 全程使用零裁剪 UGUI（无 ScrollRect / Slider / EventTrigger）+ 禁用相机 + CommandBuffer 离屏渲染，严守 IL2CPP 安全准则。
    /// </summary>
    internal static class Rv3DPaintStudio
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

        private enum StudioRightMode
        {
            ExteriorPaint = 0,
            InteriorSurfaces = 1,
        }

        private enum ImportImageTarget
        {
            Decal = 0,
            InteriorWall = 1,
            InteriorFloor = 2,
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

        private sealed class RvPaintCanvas
        {
            public string Id;
            public bool IsTurret;
            public int Width;
            public int Height;
            public Color32[] ThemeOff;
            public Color32[] ThemeOn;
            public Color32[] WorkingPixels;
            public Color32[] CompositePixels;
            public Il2CppStructArray<Color32> IlCompositeBuf;
            public ushort[] StrokeStampIds;
            public byte[] StrokeCovBytes;
            public Texture2D PreviewTex;
            public Material PreviewMat;
            public Texture2D PreviewOverlayTex;
            public Material PreviewOverlayMat;
            public Il2CppStructArray<Color32> IlOverlayBuf;
            public bool OverlayFullDirty = true;
            public bool ThemeOffDirty = true;
            public bool ThemeOnDirty = true;
            public bool FullAtlasDirty = true;
            public bool HasDirtyRect;
            public int DirtyMinX, DirtyMinY, DirtyMaxX, DirtyMaxY;

            public void MarkFullDirty()
            {
                FullAtlasDirty = true;
                OverlayFullDirty = true;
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
            public RvPaintCanvas Canvas;
            public Mesh Mesh;
            public RvHdMeshCpuData CpuData;
            public Matrix4x4 Matrix;
            public Matrix4x4 InvMatrix;
            public Vector3 WorldBMin;
            public Vector3 WorldBMax;
            public BakedTri[] BakedTris;
            public TriCluster[] Clusters;
            public bool IsAlwaysProtectedNode;
            public bool CheckGlassLampMask;
            public bool CanHaveFloorCover;
            public bool CanHaveWallCover;
        }

        private sealed class UndoStep
        {
            public string BasePaintId;
            public bool RealisticShade;
            public readonly Dictionary<string, Color32[]> Layers = new Dictionary<string, Color32[]>(2, StringComparer.Ordinal);
        }

        private sealed class DecalEntry
        {
            public string Id;
            public string Title;
            public int Width;
            public int Height;
            public Color32[] Pixels;
            public Texture2D PreviewTex;
            public bool IsImportedCustom;
        }

        // 18 色废土与痛车精选调色盘
        private static readonly Color32[] SwatchPalette =
        {
            new Color32(236, 232, 224, 255), // 0 象牙霜白
            new Color32(34,  38,  44,  255), // 1 哑光炭黑
            new Color32(84,  96,  64,  255), // 2 战术军绿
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
            new Color32(202, 166, 92,  255), // 17 鎏金哑铜
        };

        private const int MaxUndoSteps = 24;
        private const int DecalGridSlots = 9;

        private static bool _isOpen;
        private static RvVehicleAttachment _targetRv;
        private static Rv3DMeshBuilder.RvHdModelBundle _bundle;
        private static Rv3DMeshBuilder.RvHdTurretBundle _turretBundle;
        private static bool _isHeavy;

        private static RvPaintCanvas _bodyCanvas;
        private static RvPaintCanvas _turretCanvas;
        private static readonly List<RvPaintCanvas> _orderedCanvases = new List<RvPaintCanvas>(2);
        private static byte[] _bodyGlassLampMask;

        private static string _workingBasePaintId = "default";
        private static bool _realisticShading = true;
        private static bool _protectGlassAndTires = true;
        private static bool _mirrorSymmetry;
        private static bool _headlightsPreview;
        private static bool _doorOpenPreview;
        private static bool _slideOutPreview;
        private static bool _roofOpenPreview;
        private static bool _hasUnsavedChanges;

        private static StudioRightMode _rightMode = StudioRightMode.ExteriorPaint;
        private static ImportImageTarget _importTarget = ImportImageTarget.Decal;
        private static bool _interiorEditFloor;
        private static string _workingWallKey = "";
        private static string _workingFloorKey = "";
        private static float _workingWallTile = RvInteriorSurfaces.DEFAULT_WALL_TILE;
        private static float _workingFloorTile = RvInteriorSurfaces.DEFAULT_FLOOR_TILE;
        private static int _interiorPage;
        private static Material _previewInteriorWallMat;
        private static Material _previewInteriorFloorMat;

        private static readonly List<UndoStep> _undoStack = new List<UndoStep>(MaxUndoSteps);
        private static readonly List<UndoStep> _redoStack = new List<UndoStep>(MaxUndoSteps);
        private static UndoStep _pendingStrokeUndo;
        private static ushort _currentStrokeId = 1;

        // 工具与笔刷状态
        private static PaintTool _tool = PaintTool.Brush;
        private static Color32 _activeColor = new Color32(228, 134, 38, 255);
        private static float _brushRadiusNorm = 0.24f;
        private static float _opacity = 1.0f;
        private static float _decalAngleDeg = 0f;
        private static bool _decalFlipX;
        private static bool _decalCamProj;
        private static bool _decalRemoveWhiteBg;

        // 3D 轨道相机状态
        private static float _camYawDeg = 42f;
        private static float _camPitchDeg = 22f;
        private static float _camDist = 7.4f;
        private static Vector3 _camFocusOffset = Vector3.zero;
        private static Vector3 _basePivotCenter;
        private static GameObject _stageCamGo;
        private static Camera _stageCam;
        private static RenderTexture _stageRt;
        private static CommandBuffer _stageCmd;
        private static bool _renderDirty = true;

        // 3D 转台底盘与游标网格
        private static Mesh _turntableDiskMesh;
        private static Material _turntableDiskMat;
        private static Mesh _turntableFrontArrowMesh;
        private static Material _turntableArrowMat;
        private static Mesh _cursorRingMesh;
        private static Mesh _cursorBoxMesh;
        private static Material _cursorMat;

        private static readonly List<StudioNodeItem> _activeNodes = new List<StudioNodeItem>(48);
        private static bool _geometryDirty = true;

        // 悬停与绘制状态（含防抖缓存）
        private static bool _hoverRayValid;
        private static Vector2 _lastHoverRayMousePos;
        private static bool _hasHoverHit;
        private static Vector3 _hoverHitPos;
        private static Vector3 _hoverHitNorm;
        private static Vector3 _hoverHitRight;
        private static Vector3 _hoverHitUp;
        private static RvPaintCanvas _hoverHitCanvas;
        private static int _hoverHitPxIdx = -1;
        private static string _hoverHitNodeName = "";
        private static bool _hoverHitCoveredByInterior;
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

        // 原生 Windows 导入图片后台线程轮询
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
        private static readonly List<UnityEngine.Events.UnityAction> _ownedActions = new List<UnityEngine.Events.UnityAction>(96);

        private static Text _titleTxt;
        private static Text _statusBarTxt;
        private static Text _hoverInfoTxt;
        private static Text _undoTxt;
        private static Text _redoTxt;
        private static Text _saveTxt;
        private static Text _headlightBtnTxt;
        private static Text _doorBtnTxt;
        private static Text _slideBtnTxt;
        private static Image _slideBtnBg;
        private static Button _slideBtn;
        private static Image _roofBtnBg;
        private static Text _roofBtnTxt;

        // 右侧双主模式（痛车外观 vs 内饰墙纸地板）
        private static Image _modeExtBg;
        private static Text _modeExtTxt;
        private static Image _modeIntBg;
        private static Text _modeIntTxt;
        private static GameObject _exteriorContainerGo;
        private static GameObject _interiorContainerGo;

        // 内饰墙纸/地板 UI 控件
        private static Image _intWallTabBg;
        private static Text _intWallTabTxt;
        private static Image _intFloorTabBg;
        private static Text _intFloorTabTxt;
        private static Text _intImportBtnTxt;
        private static readonly float[] _intTileValues = { 1.0f, 2.0f, 3.0f, 4.0f };
        private static readonly Image[] _intTileBtnBgs = new Image[4];
        private static readonly Text[] _intTileBtnTxts = new Text[4];
        private static Text _intSelectedTxt;
        private static Text _intPageTxt;
        private static readonly Button[] _intSlotBtns = new Button[DecalGridSlots];
        private static readonly Image[] _intSlotBgs = new Image[DecalGridSlots];
        private static readonly RawImage[] _intSlotImgs = new RawImage[DecalGridSlots];
        private static readonly Text[] _intSlotTxts = new Text[DecalGridSlots];

        private static readonly Image[] _toolBtnBgs = new Image[6];
        private static readonly Text[] _toolBtnTxts = new Text[6];
        private static readonly Image[] _swatchBorders = new Image[18];
        private static Image _activeColorPreview;

        // 自绘滑条轨道与填充条
        private static RectTransform _sizeTrackRt;
        private static RectTransform _sizeFillRt;
        private static Text _sizeValTxt;
        private static RectTransform _opacityTrackRt;
        private static RectTransform _opacityFillRt;
        private static Text _opacityValTxt;
        private static RectTransform _angleTrackRt;
        private static RectTransform _angleFillRt;
        private static Text _angleValTxt;
        private static RectTransform _rTrackRt, _gTrackRt, _bTrackRt;
        private static RectTransform _rFillRt, _gFillRt, _bFillRt;
        private static Text _rValTxt, _gValTxt, _bValTxt;

        // 右侧开关与底色/贴纸
        private static Image _protectBtnBg;
        private static Text _protectBtnTxt;
        private static Image _mirrorBtnBg;
        private static Text _mirrorBtnTxt;
        private static Image _shadeBtnBg;
        private static Text _shadeBtnTxt;
        private static Image _projBtnBg;
        private static Text _projBtnTxt;
        private static Image _flipBtnBg;
        private static Text _flipBtnTxt;
        private static Image _cutoutBtnBg;
        private static Text _cutoutBtnTxt;

        private static readonly Image[] _themeBtnBgs = new Image[10];
        private static readonly Text[] _themeBtnTxts = new Text[10];
        private static Image _tabBuiltinBg;
        private static Image _tabCustomBg;
        private static Text _decalPageTxt;
        private static Text _selectedDecalTxt;
        private static Button _importBtn;
        private static Text _importBtnTxt;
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
        // 生命周期与双画布管理
        // ---------------------------------------------------------------------

        internal static void Open(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Vehicle == null)
            {
                RvManager.ShowToast(RvL10n.L("未找到目标房车，无法打开 3D 喷漆工坊！", "未找到目標房車，無法開啟 3D 噴漆工坊！", "Target RV not found!"), true);
                return;
            }

            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }

            var bundle = Rv3DMeshBuilder.GetHdModelBundle(rv.Kind);
            if (bundle == null || bundle.Nodes.Count == 0 || bundle.NodeCpuData.Count == 0 || bundle.TexWidth <= 0 || bundle.TexHeight <= 0)
            {
                RvManager.ShowToast(RvL10n.L("房车 3D 网格资产尚未就绪，请稍后再试。", "房車 3D 網格資產尚未就緒，請稍後再試。", "RV 3D mesh assets not ready yet."), true);
                return;
            }

            if (_isOpen) Close(saveChanges: false);

            if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
            if (RvHudAndUpgradeUI.IsAnyModalOpen) RvHudAndUpgradeUI.CloseAllModals();
            if (RvHudAndUpgradeUI.RemotePanelOpen) RvHudAndUpgradeUI.CloseRemotePanel();
            RvHudAndUpgradeUI.ArmClickBlock(0.35f);

            _targetRv = rv;
            _bundle = bundle;
            _turretBundle = Rv3DMeshBuilder.GetHdTurretBundle(rv.Kind);
            _isHeavy = rv.Kind == RvKind.HeavyExpandable;
            RvPaintNetSync.CaptureSnapshotBeforeEdit(rv);

            _workingBasePaintId = RvPaintThemes.NormalizeId(rv.GetCurrentPaintId());
            _realisticShading = rv.Record == null || rv.Record.Custom3DPaintRealisticShade;
            _headlightsPreview = rv.Vehicle.vehicleData != null && rv.Vehicle.vehicleData.isHeadLightOn;
            _doorOpenPreview = rv.Record != null && rv.Record.DoorOpen;
            _slideOutPreview = _isHeavy && rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
            _roofOpenPreview = false;
            _rightMode = StudioRightMode.ExteriorPaint;
            _importTarget = ImportImageTarget.Decal;
            _interiorEditFloor = false;
            _interiorPage = 0;
            _workingWallKey = RvInteriorSurfaces.NormalizeKey(rv.Record?.InteriorWallTex);
            _workingFloorKey = RvInteriorSurfaces.NormalizeKey(rv.Record?.InteriorFloorTex);
            _workingWallTile = RvInteriorSurfaces.ClampTile(rv.Record != null ? rv.Record.InteriorWallTile : RvInteriorSurfaces.DEFAULT_WALL_TILE, false);
            _workingFloorTile = RvInteriorSurfaces.ClampTile(rv.Record != null ? rv.Record.InteriorFloorTile : RvInteriorSurfaces.DEFAULT_FLOOR_TILE, true);
            _hasUnsavedChanges = false;
            _undoStack.Clear();
            _redoStack.Clear();
            _pendingStrokeUndo = null;
            _currentStrokeId = 1;

            _basePivotCenter = _isHeavy ? new Vector3(0f, 1.38f, -0.20f) : new Vector3(0f, 1.12f, -0.10f);
            _camFocusOffset = Vector3.zero;
            _camYawDeg = 42f;
            _camPitchDeg = 22f;
            _camDist = _isHeavy ? 8.8f : 7.0f;

            _isPaintingStroke = false;
            _isOrbitDragging = false;
            _isPanDragging = false;
            _activeSliderKey = "";
            _pendingImportDone = false;
            _pendingImportFilePath = null;
            _toastUntil = 0f;
            _toastMsg = "";
            _hoverRayValid = false;
            _hasHoverHit = false;
            _hoverHitCanvas = null;
            _hoverHitPxIdx = -1;

            InitStudioCanvases(rv);
            if (_turntableDiskMesh == null) BuildTurntableAndCursorMeshes();
            SyncPreviewInteriorMaterials();
            EnsureDecalCatalogLoaded();
            RvInteriorSurfaces.EnsureLoaded();
            BuildOrRefreshCanvas();
            RebuildNodeTransformsAndBounds();

            _geometryDirty = false;
            _renderDirty = true;
            _isOpen = true;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }

            RefreshUiTextsAndVisuals();
        }

        private static void DisposeStudioCanvases()
        {
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c == null) continue;
                if (c.PreviewTex != null) UnityEngine.Object.Destroy(c.PreviewTex);
                if (c.PreviewMat != null) UnityEngine.Object.Destroy(c.PreviewMat);
                if (c.PreviewOverlayTex != null) UnityEngine.Object.Destroy(c.PreviewOverlayTex);
                if (c.PreviewOverlayMat != null) UnityEngine.Object.Destroy(c.PreviewOverlayMat);
                c.PreviewTex = null;
                c.PreviewMat = null;
                c.PreviewOverlayTex = null;
                c.PreviewOverlayMat = null;
            }
            _orderedCanvases.Clear();
            _bodyCanvas = null;
            _turretCanvas = null;
            _bodyGlassLampMask = null;
        }

        private static void InitStudioCanvases(RvVehicleAttachment rv)
        {
            DisposeStudioCanvases();

            // 1. 车身、内饰与外挂部件总图集画布
            int bw = _bundle.TexWidth;
            int bh = _bundle.TexHeight;
            int bTotal = bw * bh;

            var bodyWork = rv.CloneOrCreateDiy3DLayerPixels(out int cw, out int ch);
            if (bodyWork == null || cw != bw || ch != bh)
                bodyWork = new Color32[bTotal];

            var bodyTex = new Texture2D(bw, bh, TextureFormat.RGBA32, false)
            {
                name = "ZedRV_3DPaintStudioBodyTex",
                filterMode = _bundle.FilterMode,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var bodyMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(bodyTex, null);
            bodyMat.name = "ZedRV_3DPaintStudioBodyMat";

            var bodyOverlayTex = new Texture2D(bw, bh, TextureFormat.RGBA32, false)
            {
                name = "ZedRV_3DPaintStudioBodyOverlayTex",
                filterMode = _bundle.FilterMode,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var bodyOverlayMat = Rv3DMeshBuilder.CreateInteriorPaintOverlayMaterial(bodyOverlayTex);
            bodyOverlayMat.name = "ZedRV_3DPaintStudioBodyOverlayMat";

            _bodyCanvas = new RvPaintCanvas
            {
                Id = "body",
                IsTurret = false,
                Width = bw,
                Height = bh,
                ThemeOff = new Color32[bTotal],
                ThemeOn = new Color32[bTotal],
                WorkingPixels = bodyWork,
                CompositePixels = new Color32[bTotal],
                IlCompositeBuf = new Il2CppStructArray<Color32>(bTotal),
                StrokeStampIds = new ushort[bTotal],
                StrokeCovBytes = new byte[bTotal],
                PreviewTex = bodyTex,
                PreviewMat = bodyMat,
                PreviewOverlayTex = bodyOverlayTex,
                PreviewOverlayMat = bodyOverlayMat,
                IlOverlayBuf = new Il2CppStructArray<Color32>(bTotal),
                OverlayFullDirty = true,
                ThemeOffDirty = true,
                ThemeOnDirty = true,
                FullAtlasDirty = true,
                HasDirtyRect = false,
            };
            _orderedCanvases.Add(_bodyCanvas);

            // 预计算精确「仅车窗玻璃 + 车灯」保护掩码：100% 放行内壁、木地板、防撞杠、尖刺、装甲、百叶窗、护栏
            _bodyGlassLampMask = new byte[bTotal];
            Color32[] defOff = _bundle.DefaultOffPixels;
            Color32[] defOn = _bundle.DefaultOnPixels;
            Color32[] maskPx = _bundle.PaintMaskPixels;
            bool hasOff = defOff != null && defOff.Length == bTotal;
            bool hasOn = defOn != null && defOn.Length == bTotal;
            bool hasMask = maskPx != null && maskPx.Length == bTotal;

            if (hasOff)
            {
                for (int i = 0; i < bTotal; i++)
                {
                    Color32 off = defOff[i];
                    int code = hasMask ? ((maskPx[i].r + 20) / 40) : 0;
                    bool isLamp = false;
                    if (hasOn)
                    {
                        Color32 on = defOn[i];
                        int diff = Math.Abs(on.r - off.r) + Math.Abs(on.g - off.g) + Math.Abs(on.b - off.b);
                        if (diff >= 24) isLamp = true;
                    }
                    bool isGlass = (code == 0) && (off.b > 20) && ((off.b - off.r) * 100 >= off.b * 24) && (off.g > off.r);
                    if (isLamp || isGlass)
                        _bodyGlassLampMask[i] = 1;
                }
            }

            // 2. 3D 车顶机枪塔画布
            if (_turretBundle != null && _turretBundle.DefaultPixels != null && _turretBundle.TexWidth > 0 && _turretBundle.TexHeight > 0)
            {
                int tw = _turretBundle.TexWidth;
                int th = _turretBundle.TexHeight;
                int tTotal = tw * th;
                var turWork = rv.CloneOrCreateDiyTurretLayerPixels(out int tcw, out int tch);
                if (turWork == null || tcw != tw || tch != th)
                    turWork = new Color32[tTotal];

                var turTex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                {
                    name = "ZedRV_3DPaintStudioTurretTex",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var turMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(turTex, null);
                turMat.name = "ZedRV_3DPaintStudioTurretMat";

                _turretCanvas = new RvPaintCanvas
                {
                    Id = "turret",
                    IsTurret = true,
                    Width = tw,
                    Height = th,
                    ThemeOff = new Color32[tTotal],
                    ThemeOn = new Color32[tTotal],
                    WorkingPixels = turWork,
                    CompositePixels = new Color32[tTotal],
                    IlCompositeBuf = new Il2CppStructArray<Color32>(tTotal),
                    StrokeStampIds = new ushort[tTotal],
                    StrokeCovBytes = new byte[tTotal],
                    PreviewTex = turTex,
                    PreviewMat = turMat,
                    ThemeOffDirty = true,
                    ThemeOnDirty = true,
                    FullAtlasDirty = true,
                    HasDirtyRect = false,
                };
                _orderedCanvases.Add(_turretCanvas);
            }
        }

        internal static void Close(bool saveChanges)
        {
            if (!_isOpen) return;

            if (saveChanges && _targetRv != null && _bodyCanvas?.WorkingPixels != null)
            {
                string prevPaint = _targetRv.GetCurrentPaintId();
                if (!string.Equals(prevPaint, _workingBasePaintId, StringComparison.Ordinal))
                {
                    if (_targetRv.Record != null)
                        _targetRv.Record.PaintId = _workingBasePaintId;
                }
                _targetRv.ApplyAndPersistDiy3DLayer(_bodyCanvas.WorkingPixels, _bodyCanvas.Width, _bodyCanvas.Height, _realisticShading);
                if (_turretCanvas?.WorkingPixels != null)
                    _targetRv.ApplyAndPersistDiyTurretLayer(_turretCanvas.WorkingPixels, _turretCanvas.Width, _turretCanvas.Height, _realisticShading);
                _targetRv.ApplyAndPersistInteriorSurfaces(_workingWallKey, _workingWallTile, _workingFloorKey, _workingFloorTile);
                RvPaintNetSync.BroadcastFullAppearanceAfterLocalEdit(_targetRv);
                PlaySpraySound();
                RvManager.ShowToast(RvL10n.L(
                    $"已将「{_targetRv.GetDisplayTitle()}」的 3D 定制涂装（含内饰/外挂/炮塔）与装潢永久保存并同步！",
                    $"已將「{_targetRv.GetDisplayTitle()}」的 3D 訂製塗裝（含內裝/外掛/砲塔）與裝潢永久儲存並同步！",
                    $"Saved & synced 3D livery (body, interior, add-ons & turret) for [{_targetRv.GetDisplayTitle()}]!"), true);
            }

            _isOpen = false;
            _isPaintingStroke = false;
            _isOrbitDragging = false;
            _isPanDragging = false;
            _activeSliderKey = "";
            _pendingStrokeUndo = null;
            _hoverRayValid = false;
            _hasHoverHit = false;
            _hoverHitCanvas = null;
            _hoverHitPxIdx = -1;

            _undoStack.Clear();
            _redoStack.Clear();
            _activeNodes.Clear();
            DisposeStudioCanvases();

            if (_canvasGo != null) _canvasGo.SetActive(false);
            RvHudAndUpgradeUI.ArmClickBlock(0.30f);
            RvHudAndUpgradeUI.SuppressPlayerPanelBrief(0.35f);
        }

        internal static void Dispose()
        {
            _isOpen = false;
            _targetRv = null;
            _pendingStrokeUndo = null;
            _undoStack.Clear();
            _redoStack.Clear();
            _activeNodes.Clear();
            DisposeStudioCanvases();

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

            if (_previewInteriorWallMat != null) { UnityEngine.Object.Destroy(_previewInteriorWallMat); _previewInteriorWallMat = null; }
            if (_previewInteriorFloorMat != null) { UnityEngine.Object.Destroy(_previewInteriorFloorMat); _previewInteriorFloorMat = null; }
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

        // ---------------------------------------------------------------------
        // 每帧刷新与交互核心
        // ---------------------------------------------------------------------

        internal static void TickUpdate()
        {
            if (!_isOpen) return;

            if (_targetRv == null || _targetRv.Vehicle == null || _bundle == null)
            {
                Close(saveChanges: false);
                return;
            }

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            if (Screen.width != _lastScreenW || Screen.height != _lastScreenH)
            {
                BuildOrRefreshCanvas();
                RefreshUiTextsAndVisuals();
                _hoverRayValid = false;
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

            if (_geometryDirty)
            {
                RebuildNodeTransformsAndBounds();
                _geometryDirty = false;
                _hoverRayValid = false;
                _renderDirty = true;
            }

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
                Close(saveChanges: false);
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
                Close(saveChanges: true);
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
                    _renderDirty = true;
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

        private static bool IsHitCoveredByInteriorOverlay(StudioNodeItem node, Vector3 wNorm)
        {
            if (node == null) return false;
            if (node.CanHaveFloorCover && !string.IsNullOrEmpty(_workingFloorKey) && wNorm.y > 0.65f)
                return true;
            if (node.CanHaveWallCover && !string.IsNullOrEmpty(_workingWallKey))
            {
                string nn = node.NodeName;
                if (nn == "wall_front" || nn.EndsWith("_wall_front", StringComparison.Ordinal))
                    return wNorm.z < -0.65f;
                if (nn == "wall_back" || nn.EndsWith("_wall_back", StringComparison.Ordinal))
                    return wNorm.z > +0.65f;
                if (nn.StartsWith("wall_left", StringComparison.Ordinal) || nn == "slideout_left_wall_outer")
                    return wNorm.x > +0.65f;
                if (nn.StartsWith("wall_right", StringComparison.Ordinal) || nn == "slideout_right_wall_outer")
                    return wNorm.x < -0.65f;
            }
            return false;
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
                        float minD = _isHeavy ? 2.8f : 2.3f;
                        float maxD = _isHeavy ? 15.5f : 12.5f;
                        _camDist = Mathf.Clamp(_camDist - wheel * 0.65f, minD, maxD);
                        _hoverRayValid = false;
                        _renderDirty = true;
                    }
                }
            }

            bool orbitOnlyHere = _tool == PaintTool.OrbitOnly;
            bool startOrbit = (insideViewport && Input.GetMouseButtonDown(1)) ||
                              (insideViewport && orbitOnlyHere && Input.GetMouseButtonDown(0));
            if (startOrbit)
            {
                _isOrbitDragging = true;
                _prevDragMousePos = mp;
            }
            if (_isOrbitDragging)
            {
                if (!Input.GetMouseButton(1) && !(orbitOnlyHere && Input.GetMouseButton(0)))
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
                        _camPitchDeg = Mathf.Clamp(_camPitchDeg - delta.y * 0.36f, -24f, 88f);
                        _hoverRayValid = false;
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
                        _camFocusOffset.x = Mathf.Clamp(_camFocusOffset.x, -3.5f, 3.5f);
                        _camFocusOffset.y = Mathf.Clamp(_camFocusOffset.y, -1.8f, 2.2f);
                        _camFocusOffset.z = Mathf.Clamp(_camFocusOffset.z, -4.5f, 4.5f);
                        _hoverRayValid = false;
                        _renderDirty = true;
                    }
                }
            }

            if (insideViewport && !_isOrbitDragging && !_isPanDragging && !orbitOnlyHere)
            {
                bool hitFound;
                Vector3 hitPos;
                Vector3 hitNorm;
                RvPaintCanvas hitCanvas;
                int hitTexPxIdx;
                string hitNodeName;
                bool hitCovered;

                if (_hoverRayValid && !_isPaintingStroke && !Input.GetMouseButtonDown(0) &&
                    (mp - _lastHoverRayMousePos).sqrMagnitude < 0.25f)
                {
                    hitFound = _hasHoverHit;
                    hitPos = _hoverHitPos;
                    hitNorm = _hoverHitNorm;
                    hitCanvas = _hoverHitCanvas;
                    hitTexPxIdx = _hoverHitPxIdx;
                    hitNodeName = _hoverHitNodeName;
                    hitCovered = _hoverHitCoveredByInterior;
                }
                else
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

                    hitFound = RaycastVehicle3D(ray, out hitPos, out hitNorm, out hitCanvas, out hitTexPxIdx, out hitNodeName, out StudioNodeItem hitNode);
                    hitCovered = hitFound && IsHitCoveredByInteriorOverlay(hitNode, hitNorm);

                    _lastHoverRayMousePos = mp;
                    _hoverRayValid = true;
                    bool prevHover = _hasHoverHit;
                    Vector3 prevHPos = _hoverHitPos;
                    Vector3 prevHNorm = _hoverHitNorm;

                    _hasHoverHit = hitFound;
                    _hoverHitCanvas = hitCanvas;
                    _hoverHitPxIdx = hitTexPxIdx;
                    _hoverHitNodeName = hitNodeName;
                    _hoverHitCoveredByInterior = hitCovered;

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
                            var stampStep = new UndoStep
                            {
                                BasePaintId = _workingBasePaintId,
                                RealisticShade = _realisticShading,
                            };
                            StampDecal3D(hitPos, hitNorm, _hoverHitRight, _hoverHitUp, stampStep);
                            if (stampStep.Layers.Count > 0)
                            {
                                PushCompletedUndoStep(stampStep);
                                _renderDirty = true;
                                _hasUnsavedChanges = true;
                                PlaySpraySound();
                            }
                        }
                        else
                        {
                            SetLocalToast(RvL10n.L("请先在右侧图库选择一张贴纸，或点击【导入本地图片】！", "請先在右側圖庫選擇一張貼紙，或點擊【匯入本地圖片】！", "Pick a sticker on the right or click [Import Image] first!"));
                        }
                    }
                    else
                    {
                        BeginNextStrokeId();
                        _pendingStrokeUndo = new UndoStep
                        {
                            BasePaintId = _workingBasePaintId,
                            RealisticShade = _realisticShading,
                        };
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
                        string partLabel = FormatPartFriendlyName(hitNodeName);
                        string covHint = hitCovered
                            ? RvL10n.L(" (墙纸之上·可直接彩绘/贴纸)", " (壁紙之上·可直接彩繪/貼紙)", " (Over Wallpaper · Paintable)")
                            : "";
                        _hoverInfoTxt.text = _tool == PaintTool.Decal
                            ? RvL10n.L($"瞄准部位：{partLabel}{covHint} · 左键印上贴纸 ([/] 旋转 · Ctrl+滚轮缩放)", $"瞄準部位：{partLabel}{covHint} · 左鍵印上貼紙 ([/] 旋轉 · Ctrl+滾輪縮放)", $"Target: {partLabel}{covHint} · LMB stamp ([/] rotate · Ctrl+Wheel scale)")
                            : RvL10n.L($"瞄准部位：{partLabel}{covHint} · 按住左键喷绘 · 右键 360° 旋转 · 滚轮缩放", $"瞄準部位：{partLabel}{covHint} · 按住左鍵噴繪 · 右鍵 360° 旋轉 · 滾輪縮放", $"Target: {partLabel}{covHint} · LMB paint · RMB orbit · Wheel zoom");
                    }
                    else
                    {
                        _hoverInfoTxt.text = RvL10n.L(
                            "鼠标右键拖动画布旋转 360° · 中键平移 · 滚轮放大细节 · 左键涂装车身/内饰/外挂/炮塔",
                            "滑鼠右鍵拖曳畫布旋轉 360° · 中鍵平移 · 滾輪放大細節 · 左鍵塗裝車身/內裝/外掛/砲塔",
                            "RMB orbit 360° · MMB pan · Wheel zoom · LMB paint Body, Interior, Add-ons & Turret");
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
                    _hoverHitCoveredByInterior = false;
                    _hoverRayValid = false;
                    _renderDirty = true;
                }
                if (_hoverInfoTxt != null && orbitOnlyHere)
                {
                    _hoverInfoTxt.text = RvL10n.L(
                        "自由旋转观察模式：左/右键拖拽旋转 360° · 中键平移 · 滚轮缩放",
                        "自由旋轉觀察模式：左/右鍵拖曳旋轉 360° · 中鍵平移 · 滾輪縮放",
                        "Orbit View Only: LMB/RMB drag 360° · MMB pan · Wheel zoom");
                }
            }

            if (_isPaintingStroke && !Input.GetMouseButton(0))
            {
                _isPaintingStroke = false;
                CommitPendingStrokeUndo();
            }
        }

        private static string FormatPartFriendlyName(string node)
        {
            if (string.IsNullOrEmpty(node)) return RvL10n.L("车体", "車體", "Body");
            if (node == "cab") return RvL10n.L("驾驶室/车头", "駕駛室/車頭", "Cab / Front");
            if (node == "roof" || node == "slideout_left_roof" || node == "slideout_right_roof") return RvL10n.L("车顶", "車頂", "Roof");
            if (node == "cabin_floor" || node == "slideout_left_floor" || node == "slideout_right_floor") return RvL10n.L("车厢地板", "車廂地板", "Cabin Floor");
            if (node.Contains("door")) return RvL10n.L("车门", "車門", "Cabin Door");
            if (node.StartsWith("turret_", StringComparison.Ordinal)) return RvL10n.L("车顶机枪塔", "車頂機槍塔", "Roof Turret");
            if (node.Contains("slideout_left") || node == "shutters_sl") return RvL10n.L("左侧液压拓展舱", "左側液壓拓展艙", "Left Slide-Out");
            if (node.Contains("slideout_right") || node == "shutters_sr") return RvL10n.L("右侧液压拓展舱", "右側液壓拓展艙", "Right Slide-Out");
            if (node.StartsWith("wheel_", StringComparison.Ordinal)) return RvL10n.L("车轮", "車輪", "Wheel");
            if (node == "bullbar") return RvL10n.L("重型防撞杠", "重型防撞槓", "Bullbar");
            if (node == "spikes") return RvL10n.L("破障尖刺", "破障尖刺", "Front Spikes");
            if (node == "armor") return RvL10n.L("复合装甲板", "複合裝甲板", "Reactive Armor");
            if (node.StartsWith("shutters", StringComparison.Ordinal)) return RvL10n.L("防弹装甲百叶窗", "防彈裝甲百葉窗", "Window Shutters");
            if (node == "awning") return RvL10n.L("侧置遮阳棚", "側置遮陽棚", "Awning");
            if (node == "railings") return RvL10n.L("车顶战术护栏", "車頂戰術護欄", "Roof Railings");
            if (node == "solar") return RvL10n.L("太阳能板", "太陽能板", "Solar Array");
            if (node == "rear_deck") return RvL10n.L("车尾爬梯平台", "車尾爬梯平台", "Rear Deck");
            return RvL10n.L("房车箱体壁面", "房車箱體壁面", "Cabin Hull");
        }

        // ---------------------------------------------------------------------
        // 3D 节点变换重构与 TriCluster 加速网格构建
        // ---------------------------------------------------------------------

        private static bool IsNodeEnabledForVehicle(string nodeName)
        {
            var rec = _targetRv?.Record;
            if (nodeName == "bullbar") return rec != null && rec.HasBullbar;
            if (nodeName == "spikes") return rec != null && rec.HasFrontSpikes;
            if (nodeName == "armor") return rec != null && rec.HasCompositeArmor;
            if (nodeName == "shutters" || nodeName == "shutters_door" || nodeName == "shutters_sl" || nodeName == "shutters_sr")
                return rec != null && rec.HasWindowShutters;
            if (nodeName == "solar") return rec != null && rec.HasSolarArray;
            if (nodeName == "awning") return rec != null && rec.HasAwningKit;
            if (nodeName == "railings") return rec != null && rec.HasRoofRailings;
            return true;
        }

        private static StudioNodeItem CreateStudioNodeItem(
            string nodeName,
            RvPaintCanvas canvas,
            Mesh mesh,
            RvHdMeshCpuData cpuData,
            Matrix4x4 mat)
        {
            Bounds b = mesh.bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;
            Vector3 wMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 wMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 wp = mat.MultiplyPoint3x4(new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz));
                        wMin = Vector3.Min(wMin, wp);
                        wMax = Vector3.Max(wMax, wp);
                    }
                }
            }

            bool isAlwaysProt = nodeName.StartsWith("wheel_", StringComparison.Ordinal) || nodeName == "solar";
            bool checkGlassLamp = !canvas.IsTurret && (
                nodeName == "cab" ||
                nodeName == "roof" ||
                nodeName == "door_right" ||
                nodeName.StartsWith("wall_", StringComparison.Ordinal) ||
                (nodeName.StartsWith("slideout_", StringComparison.Ordinal) && !nodeName.EndsWith("_floor", StringComparison.Ordinal)));

            bool canFloorCov = !canvas.IsTurret && _bundle != null && _bundle.InteriorFloorMeshes.ContainsKey(nodeName);
            bool canWallCov = !canvas.IsTurret && _bundle != null && _bundle.InteriorWallMeshes.ContainsKey(nodeName);

            var item = new StudioNodeItem
            {
                NodeName = nodeName,
                Canvas = canvas,
                Mesh = mesh,
                CpuData = cpuData,
                Matrix = mat,
                InvMatrix = mat.inverse,
                WorldBMin = wMin,
                WorldBMax = wMax,
                IsAlwaysProtectedNode = isAlwaysProt,
                CheckGlassLampMask = checkGlassLamp,
                CanHaveFloorCover = canFloorCov,
                CanHaveWallCover = canWallCov,
            };
            BakeNodeTrianglesAndClusters(item);
            return item;
        }

        private static void BakeNodeTrianglesAndClusters(StudioNodeItem node)
        {
            var g = node?.CpuData;
            var canvas = node?.Canvas;
            if (g == null || canvas == null || g.Vertices == null || g.Triangles == null) return;

            var verts = g.Vertices;
            var norms = g.Normals;
            var uvs = g.Uvs;
            var tris = g.Triangles;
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

        private static void RebuildNodeTransformsAndBounds()
        {
            _activeNodes.Clear();
            if (_bundle == null || _bodyCanvas == null) return;

            float slideT = _isHeavy && _slideOutPreview ? 1f : 0f;
            float slideDx = (_bundle.CabinMeta != null && _bundle.CabinMeta.HasSlideOut)
                ? _bundle.CabinMeta.SlideOutTravelX * slideT
                : 0f;
            float jacksY = (_bundle.CabinMeta != null && _bundle.CabinMeta.HasSlideOut)
                ? _bundle.CabinMeta.JacksDropZ * slideT
                : 0f;
            float doorDeg = _doorOpenPreview ? 92f : 0f;

            Vector3 doorPivotU = _bundle.NodePivotsUnity.TryGetValue("door_right", out var dpv) ? dpv : Vector3.zero;
            Matrix4x4 doorMat = Matrix4x4.TRS(doorPivotU, Quaternion.AngleAxis(doorDeg, Vector3.up), Vector3.one);

            foreach (var kv in _bundle.Nodes)
            {
                string nodeName = kv.Key;
                Mesh mesh = kv.Value;
                if (mesh == null) continue;
                if (!IsNodeEnabledForVehicle(nodeName)) continue;
                if (_roofOpenPreview &&
                    (nodeName == "roof" || nodeName == "slideout_left_roof" || nodeName == "slideout_right_roof" ||
                     nodeName == "solar" || nodeName == "railings"))
                    continue;

                bool isSlideFold = _isHeavy && (
                    nodeName == "slideout_left_wall_front" || nodeName == "slideout_left_wall_back" ||
                    nodeName == "slideout_left_floor" || nodeName == "slideout_left_roof" ||
                    nodeName == "slideout_right_wall_front" || nodeName == "slideout_right_wall_back" ||
                    nodeName == "slideout_right_floor" || nodeName == "slideout_right_roof");
                if (isSlideFold && slideT <= 0.02f) continue;

                Matrix4x4 mat;
                if (nodeName == "door_right" || nodeName == "shutters_door")
                {
                    mat = doorMat;
                }
                else
                {
                    Vector3 basePivot = _bundle.NodePivotsUnity.TryGetValue(nodeName, out var pv) ? pv : Vector3.zero;
                    Vector3 parentOffset = Vector3.zero;
                    Vector3 localPos = basePivot;
                    Vector3 localScale = Vector3.one;

                    if (_isHeavy)
                    {
                        if (nodeName.StartsWith("slideout_left", StringComparison.Ordinal) || nodeName == "shutters_sl")
                            parentOffset = new Vector3(-slideDx, 0f, 0f);
                        else if (nodeName.StartsWith("slideout_right", StringComparison.Ordinal) || nodeName == "shutters_sr" || nodeName == "awning")
                            parentOffset = new Vector3(+slideDx, 0f, 0f);
                        else if (nodeName == "jacks_ext")
                            parentOffset = new Vector3(0f, jacksY, 0f);

                        if (isSlideFold)
                        {
                            bool isLeft = nodeName.StartsWith("slideout_left", StringComparison.Ordinal);
                            float outerPivotX = isLeft ? -1.28f : +1.28f;
                            float sx = Mathf.Clamp(slideT, 0.02f, 1f);
                            localScale = new Vector3(sx, 1f, 1f);
                            localPos = new Vector3(
                                basePivot.x + (outerPivotX - basePivot.x) * (1f - sx),
                                basePivot.y,
                                basePivot.z);
                        }
                    }

                    mat = Matrix4x4.TRS(parentOffset + localPos, Quaternion.identity, localScale);
                }

                _bundle.NodeCpuData.TryGetValue(nodeName, out var cpuData);
                _activeNodes.Add(CreateStudioNodeItem(nodeName, _bodyCanvas, mesh, cpuData, mat));
            }

            if (!_roofOpenPreview && _targetRv?.Record != null && _targetRv.Record.HasRoofTurret && _turretCanvas != null &&
                Rv3DMeshBuilder.TryGetHdTurretStudioParts(_targetRv.Kind, out _, out var tParts) && tParts != null)
            {
                for (int i = 0; i < tParts.Count; i++)
                {
                    var p = tParts[i];
                    if (p.mesh == null || p.cpu == null) continue;
                    Matrix4x4 tMat = Matrix4x4.TRS(p.localOffsetInRig, Quaternion.identity, Vector3.one);
                    _activeNodes.Add(CreateStudioNodeItem(p.nodeName, _turretCanvas, p.mesh, p.cpu, tMat));
                }
            }
        }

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

        private static bool RaycastVehicle3D(
            Ray worldRay,
            out Vector3 bestPos,
            out Vector3 bestNorm,
            out RvPaintCanvas bestCanvas,
            out int bestTexIdx,
            out string bestNodeName,
            out StudioNodeItem bestNode)
        {
            bestPos = Vector3.zero;
            bestNorm = Vector3.up;
            bestCanvas = null;
            bestTexIdx = -1;
            bestNodeName = "";
            bestNode = null;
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
                        bestNode = node;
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
        // 3D 跨 UV 岛与多画布无接缝涂装核心算法（TriCluster 加速 + 局部脏矩形）
        // ---------------------------------------------------------------------

        private static float GetActiveBrushWorldRadius()
        {
            if (_tool == PaintTool.Decal)
                return Mathf.Lerp(0.18f, 1.35f, _brushRadiusNorm);
            return Mathf.Lerp(0.028f, 0.36f, _brushRadiusNorm);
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

        private static void SampleColorFromCanvas(RvPaintCanvas canvas, int hitTexPxIdx)
        {
            if (canvas?.CompositePixels == null || hitTexPxIdx < 0 || hitTexPxIdx >= canvas.CompositePixels.Length)
                return;
            Color32 c = canvas.CompositePixels[hitTexPxIdx];
            _activeColor = new Color32(c.r, c.g, c.b, 255);
            _tool = PaintTool.Brush;
            RefreshToolButtons();
            RefreshSwatchVisuals();
            RefreshSliderVisuals();
            SetLocalToast(RvL10n.L($"已吸取颜色 RGB({c.r},{c.g},{c.b}) 并切换回画笔", $"已吸取顏色 RGB({c.r},{c.g},{c.b}) 並切換回畫筆", $"Picked RGB({c.r},{c.g},{c.b}), switched to Brush"));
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

        private static void EnsureCanvasBackedUpInStep(UndoStep step, RvPaintCanvas canvas)
        {
            if (step == null || canvas == null || canvas.WorkingPixels == null) return;
            if (step.Layers.ContainsKey(canvas.Id)) return;
            var copy = new Color32[canvas.WorkingPixels.Length];
            Array.Copy(canvas.WorkingPixels, copy, copy.Length);
            step.Layers[canvas.Id] = copy;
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
                if (_protectGlassAndTires && node.IsAlwaysProtectedNode) continue;

                var canvas = node.Canvas;
                var baked = node.BakedTris;
                var clusters = node.Clusters;
                if (canvas == null || baked == null || clusters == null || clusters.Length == 0) continue;
                if (node.WorldBMax.x < bMinX || node.WorldBMin.x > bMaxX ||
                    node.WorldBMax.y < bMinY || node.WorldBMin.y > bMaxY ||
                    node.WorldBMax.z < bMinZ || node.WorldBMin.z > bMaxZ)
                    continue;

                int tw = canvas.Width;
                int th = canvas.Height;
                float invTw = 1f / tw;
                float invTh = 1f / th;
                byte[] protMask = (_protectGlassAndTires && node.CheckGlassLampMask) ? _bodyGlassLampMask : null;
                bool checkProtect = protMask != null && protMask.Length == tw * th;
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
            if (_selectedDecal?.Pixels == null) return;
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
                if (_protectGlassAndTires && node.IsAlwaysProtectedNode) continue;

                var canvas = node.Canvas;
                var baked = node.BakedTris;
                var clusters = node.Clusters;
                if (canvas == null || baked == null || clusters == null || clusters.Length == 0) continue;
                if (node.WorldBMax.x < bMinX || node.WorldBMin.x > bMaxX ||
                    node.WorldBMax.y < bMinY || node.WorldBMin.y > bMaxY ||
                    node.WorldBMax.z < bMinZ || node.WorldBMin.z > bMaxZ)
                    continue;

                int tw = canvas.Width;
                int th = canvas.Height;
                float invTw = 1f / tw;
                float invTh = 1f / th;
                byte[] protMask = (_protectGlassAndTires && node.CheckGlassLampMask) ? _bodyGlassLampMask : null;
                bool checkProtect = protMask != null && protMask.Length == tw * th;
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

                                float p3x = bt.P0x * cw0 + bt.P1x * cw1 + bt.P2x * cw2;
                                float p3y = bt.P0y * cw0 + bt.P1y * cw1 + bt.P2y * cw2;
                                float p3z = bt.P0z * cw0 + bt.P1z * cw1 + bt.P2z * cw2;

                                float ddx = p3x - cx;
                                float ddy = p3y - cy;
                                float ddz = p3z - cz;
                                float depth = ddx * pnX + ddy * pnY + ddz * pnZ;
                                if (depth < -depthMax || depth > depthMax) continue;

                                float su = ddx * rx + ddy * ry + ddz * rz + 0.5f;
                                if (su < 0f || su > 1f) continue;
                                float sv = ddx * ux + ddy * uy + ddz * uz + 0.5f;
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
                                        float fade = Mathf.Clamp01((240f - minCh) * (1f / 18f));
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
                (byte)Mathf.Clamp((int)(outR + 0.5f), 0, 255),
                (byte)Mathf.Clamp((int)(outG + 0.5f), 0, 255),
                (byte)Mathf.Clamp((int)(outB + 0.5f), 0, 255),
                (byte)Mathf.Clamp((int)(outA * 255f + 0.5f), 0, 255));
        }

        // ---------------------------------------------------------------------
        // 稀疏 Copy-on-Write Undo / Redo 与 AsSpan 局部脏矩形合成上传
        // ---------------------------------------------------------------------

        private static RvPaintCanvas FindCanvasById(string id)
        {
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                if (string.Equals(_orderedCanvases[i]?.Id, id, StringComparison.Ordinal))
                    return _orderedCanvases[i];
            }
            return null;
        }

        private static void MarkAllCanvasesDirty(bool themeDirty, bool atlasDirty)
        {
            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c == null) continue;
                if (themeDirty)
                {
                    c.ThemeOffDirty = true;
                    c.ThemeOnDirty = true;
                }
                if (atlasDirty) c.MarkFullDirty();
            }
        }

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
                BasePaintId = _workingBasePaintId,
                RealisticShade = _realisticShading,
            };

            bool themeChanged = !string.Equals(_workingBasePaintId, src.BasePaintId, StringComparison.Ordinal);
            bool shadeChanged = _realisticShading != src.RealisticShade;
            if (themeChanged)
            {
                _workingBasePaintId = src.BasePaintId;
                MarkAllCanvasesDirty(themeDirty: true, atlasDirty: true);
            }
            if (shadeChanged)
            {
                _realisticShading = src.RealisticShade;
                MarkAllCanvasesDirty(themeDirty: false, atlasDirty: true);
            }

            foreach (var kv in src.Layers)
            {
                var canvas = FindCanvasById(kv.Key);
                if (canvas?.WorkingPixels != null && kv.Value != null)
                {
                    var curCopy = new Color32[canvas.WorkingPixels.Length];
                    Array.Copy(canvas.WorkingPixels, curCopy, curCopy.Length);
                    inv.Layers[canvas.Id] = curCopy;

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

        private static void ClearAllDiyCanvas()
        {
            var step = new UndoStep
            {
                BasePaintId = _workingBasePaintId,
                RealisticShade = _realisticShading,
            };

            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c?.WorkingPixels == null) continue;
                bool any = false;
                for (int k = 0; k < c.WorkingPixels.Length; k++)
                {
                    if (c.WorkingPixels[k].a > 0) { any = true; break; }
                }
                if (!any) continue;
                EnsureCanvasBackedUpInStep(step, c);
                Array.Clear(c.WorkingPixels, 0, c.WorkingPixels.Length);
                c.MarkFullDirty();
            }

            if (step.Layers.Count > 0)
            {
                PushCompletedUndoStep(step);
                _renderDirty = true;
                _hasUnsavedChanges = true;
                SetLocalToast(RvL10n.L("已清空画布涂层（底色保留，Ctrl+Z 可撤销）", "已清空畫布塗層（底色保留，Ctrl+Z 可復原）", "Cleared custom paint layer (base coat kept · Ctrl+Z to undo)"));
            }
        }

        private static void SyncPreviewTexturesIfDirty()
        {
            if (_bundle == null) return;
            bool lampOn = _headlightsPreview;

            for (int i = 0; i < _orderedCanvases.Count; i++)
            {
                var c = _orderedCanvases[i];
                if (c?.PreviewTex == null) continue;

                if (lampOn)
                {
                    if (c.ThemeOnDirty)
                    {
                        c.ThemeOnDirty = false;
                        if (c.IsTurret && _turretBundle != null)
                        {
                            if (c.ThemeOffDirty)
                            {
                                c.ThemeOffDirty = false;
                                Rv3DMeshBuilder.ComputeTurretThemeBasePixels(_turretBundle, _isHeavy, _workingBasePaintId, c.ThemeOff);
                            }
                            Array.Copy(c.ThemeOff, c.ThemeOn, c.ThemeOff.Length);
                        }
                        else
                        {
                            Rv3DMeshBuilder.ComputeThemeBasePixels(_bundle, _isHeavy, _workingBasePaintId, true, c.ThemeOn);
                        }
                        c.MarkFullDirty();
                    }
                }
                else
                {
                    if (c.ThemeOffDirty)
                    {
                        c.ThemeOffDirty = false;
                        if (c.IsTurret && _turretBundle != null)
                            Rv3DMeshBuilder.ComputeTurretThemeBasePixels(_turretBundle, _isHeavy, _workingBasePaintId, c.ThemeOff);
                        else
                            Rv3DMeshBuilder.ComputeThemeBasePixels(_bundle, _isHeavy, _workingBasePaintId, false, c.ThemeOff);
                        c.MarkFullDirty();
                    }
                }

                bool wasFull = c.FullAtlasDirty;
                bool wasDirtyRect = c.HasDirtyRect;
                Color32[] themeBase = lampOn ? c.ThemeOn : c.ThemeOff;
                if (c.FullAtlasDirty)
                {
                    c.FullAtlasDirty = false;
                    c.HasDirtyRect = false;
                    if (c.IsTurret)
                    {
                        Rv3DMeshBuilder.CompositeTurretDiyRegion(
                            themeBase, c.WorkingPixels, _realisticShading, c.CompositePixels, c.Width, c.Height, 0, 0, c.Width - 1, c.Height - 1);
                    }
                    else
                    {
                        Rv3DMeshBuilder.CompositeBodyDiyRegion(
                            themeBase, _bundle.PaintMaskPixels, c.WorkingPixels, _realisticShading, c.CompositePixels, c.Width, c.Height, 0, 0, c.Width - 1, c.Height - 1);
                    }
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

                    if (c.IsTurret)
                    {
                        Rv3DMeshBuilder.CompositeTurretDiyRegion(
                            themeBase, c.WorkingPixels, _realisticShading, c.CompositePixels, tw, th, x0, y0, x1, y1);
                    }
                    else
                    {
                        Rv3DMeshBuilder.CompositeBodyDiyRegion(
                            themeBase, _bundle.PaintMaskPixels, c.WorkingPixels, _realisticShading, c.CompositePixels, tw, th, x0, y0, x1, y1);
                    }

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

                if (!c.IsTurret && c.PreviewOverlayTex != null && c.IlOverlayBuf != null)
                {
                    bool needIntOverlay = !string.IsNullOrEmpty(_workingWallKey) || !string.IsNullOrEmpty(_workingFloorKey);
                    if (!needIntOverlay)
                    {
                        if (wasFull || wasDirtyRect) c.OverlayFullDirty = true;
                    }
                    else if (wasFull || c.OverlayFullDirty)
                    {
                        c.OverlayFullDirty = false;
                        c.WorkingPixels.AsSpan().CopyTo(c.IlOverlayBuf.AsSpan());
                        c.PreviewOverlayTex.SetPixels32(c.IlOverlayBuf);
                        c.PreviewOverlayTex.Apply(false, false);
                    }
                    else if (wasDirtyRect)
                    {
                        int tw = c.Width;
                        int x0 = Mathf.Clamp(c.DirtyMinX, 0, c.Width - 1);
                        int x1 = Mathf.Clamp(c.DirtyMaxX, 0, c.Width - 1);
                        int y0 = Mathf.Clamp(c.DirtyMinY, 0, c.Height - 1);
                        int y1 = Mathf.Clamp(c.DirtyMaxY, 0, c.Height - 1);
                        if (x0 <= x1 && y0 <= y1)
                        {
                            Span<Color32> ilOvSpan = c.IlOverlayBuf.AsSpan();
                            int bw = x1 - x0 + 1;
                            for (int py = y0; py <= y1; py++)
                            {
                                int off = py * tw + x0;
                                c.WorkingPixels.AsSpan(off, bw).CopyTo(ilOvSpan.Slice(off, bw));
                            }
                            c.PreviewOverlayTex.SetPixels32(c.IlOverlayBuf);
                            c.PreviewOverlayTex.Apply(false, false);
                        }
                    }
                }
            }
        }

        // ---------------------------------------------------------------------
        // CommandBuffer 离屏 3D 转台渲染（禁 Camera.Render()）
        // ---------------------------------------------------------------------

        private static Texture2D MakeStageSolidTex(Color32 col)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)new[] { col, col, col, col });
            tex.Apply(false, false);
            _ownedAssets.Add(tex);
            return tex;
        }

        private static void BuildTurntableAndCursorMeshes()
        {
            _turntableDiskMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(MakeStageSolidTex(new Color32(42, 48, 58, 255)), null);
            _turntableArrowMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(MakeStageSolidTex(new Color32(236, 152, 48, 255)), null);
            _cursorMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(MakeStageSolidTex(new Color32(80, 240, 210, 255)), null);
            if (_turntableDiskMat != null && _turntableDiskMat.HasProperty("_Cull")) _turntableDiskMat.SetInt("_Cull", 0);
            if (_turntableArrowMat != null && _turntableArrowMat.HasProperty("_Cull")) _turntableArrowMat.SetInt("_Cull", 0);
            if (_cursorMat != null && _cursorMat.HasProperty("_Cull")) _cursorMat.SetInt("_Cull", 0);

            // 1. 圆盘外圈环形线网格
            {
                const int seg = 64;
                float rIn = 4.2f;
                float rOut = 4.34f;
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
                _turntableDiskMesh = new Mesh { name = "ZedRV_StudioRing", hideFlags = HideFlags.HideAndDontSave };
                _turntableDiskMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _turntableDiskMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _turntableDiskMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _turntableDiskMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 2. 车头方向琥珀指示三角
            {
                var verts = new[]
                {
                    new Vector3(0f, 0.015f, 5.15f),
                    new Vector3(0.45f, 0.015f, 4.45f),
                    new Vector3(-0.45f, 0.015f, 4.45f),
                };
                var norms = new[] { Vector3.up, Vector3.up, Vector3.up };
                var uvs = new[] { Vector2.zero, Vector2.right, Vector2.up };
                var tris = new[] { 0, 1, 2 };
                _turntableFrontArrowMesh = new Mesh { name = "ZedRV_StudioFrontArrow", hideFlags = HideFlags.HideAndDontSave };
                _turntableFrontArrowMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _turntableFrontArrowMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _turntableFrontArrowMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _turntableFrontArrowMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 3. 画笔单位半径 3D 圆环游标
            {
                const int seg = 32;
                float rIn = 0.90f, rOut = 1.0f;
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
                _cursorRingMesh = new Mesh { name = "ZedRV_StudioBrushRing", hideFlags = HideFlags.HideAndDontSave };
                _cursorRingMesh.SetVertices((Il2CppStructArray<Vector3>)verts);
                _cursorRingMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _cursorRingMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _cursorRingMesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            }

            // 4. 贴纸单位方框 + 顶部方向标
            {
                var vList = new List<Vector3>(32);
                var tList = new List<int>(48);
                AddStageCursorQuad(vList, tList, -1f, 0.955f, 1f, 1f);
                AddStageCursorQuad(vList, tList, -1f, -1f, 1f, -0.955f);
                AddStageCursorQuad(vList, tList, -1f, -1f, -0.955f, 1f);
                AddStageCursorQuad(vList, tList, 0.955f, -1f, 1f, 1f);
                AddStageCursorQuad(vList, tList, -0.14f, 1f, 0.14f, 1.24f);
                var norms = new Vector3[vList.Count];
                var uvs = new Vector2[vList.Count];
                for (int i = 0; i < norms.Length; i++) { norms[i] = Vector3.forward; uvs[i] = Vector2.zero; }
                _cursorBoxMesh = new Mesh { name = "ZedRV_StudioStampBox", hideFlags = HideFlags.HideAndDontSave };
                _cursorBoxMesh.SetVertices((Il2CppStructArray<Vector3>)vList.ToArray());
                _cursorBoxMesh.SetNormals((Il2CppStructArray<Vector3>)norms);
                _cursorBoxMesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
                _cursorBoxMesh.SetTriangles((Il2CppStructArray<int>)tList.ToArray(), 0);
            }
        }

        private static void AddStageCursorQuad(List<Vector3> vList, List<int> tList, float x0, float y0, float x1, float y1)
        {
            int b = vList.Count;
            vList.Add(new Vector3(x0, y0, 0f));
            vList.Add(new Vector3(x1, y0, 0f));
            vList.Add(new Vector3(x1, y1, 0f));
            vList.Add(new Vector3(x0, y1, 0f));
            tList.Add(b); tList.Add(b + 2); tList.Add(b + 1);
            tList.Add(b); tList.Add(b + 3); tList.Add(b + 2);
        }

        private static void EnsureStageCameraAndRt(int reqW, int reqH)
        {
            if (_stageCam == null || _stageCamGo == null)
            {
                _stageCamGo = new GameObject("ZedRV_3DPaintStudioCamHelper");
                _stageCamGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_stageCamGo);
                _stageCamGo.SetActive(false);

                _stageCam = _stageCamGo.AddComponent<Camera>();
                _stageCam.enabled = false;
                _stageCam.cullingMask = 0;
                _stageCam.orthographic = false;
                _stageCam.fieldOfView = 34f;
                _stageCam.nearClipPlane = 0.25f;
                _stageCam.farClipPlane = 60f;
            }

            int rtW = Mathf.Clamp(reqW, 420, 1280);
            int rtH = Mathf.Clamp(reqH, 320, 960);
            if (_stageRt == null || _stageRt.width != rtW || _stageRt.height != rtH)
            {
                if (_stageRt != null) UnityEngine.Object.Destroy(_stageRt);
                _stageRt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32);
                _stageRt.name = "ZedRV_3DPaintStudioRT";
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

        private static void DrawStageCursorAt(Vector3 p, Vector3 n, Vector3 uAxis)
        {
            Vector3 zAxis = -n.normalized;
            if (_tool == PaintTool.Decal)
            {
                float hw = GetActiveBrushWorldRadius();
                float asp = (_selectedDecal != null && _selectedDecal.Width > 0)
                    ? (float)_selectedDecal.Height / _selectedDecal.Width
                    : 1f;
                Quaternion q = Quaternion.LookRotation(zAxis, uAxis);
                Matrix4x4 cm = Matrix4x4.TRS(p + n * 0.025f, q, new Vector3(hw, hw * asp, 1f));
                if (_cursorBoxMesh != null)
                    _stageCmd.DrawMesh(_cursorBoxMesh, cm, _cursorMat, 0, 0);
            }
            else
            {
                float r = GetActiveBrushWorldRadius();
                Quaternion q = Quaternion.LookRotation(zAxis, uAxis);
                Matrix4x4 cm = Matrix4x4.TRS(p + n * 0.025f, q, new Vector3(r, r, 1f));
                if (_cursorRingMesh != null)
                    _stageCmd.DrawMesh(_cursorRingMesh, cm, _cursorMat, 0, 0);
            }
        }

        private static void Render3DPreviewToRt()
        {
            if (_stageRt == null || _stageCam == null || _bodyCanvas?.PreviewMat == null) return;
            if (!_stageRt.IsCreated()) _stageRt.Create();

            UpdateStageCameraTransform();
            Matrix4x4 viewMat = _stageCam.worldToCameraMatrix;
            Matrix4x4 projMat = _stageCam.projectionMatrix;

            _stageCmd ??= new CommandBuffer { name = "ZedRV_3DPaintStudioCmd" };

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                _stageCmd.Clear();
                _stageCmd.SetRenderTarget(new RenderTargetIdentifier(_stageRt));
                _stageCmd.SetViewport(new Rect(0f, 0f, _stageRt.width, _stageRt.height));
                _stageCmd.ClearRenderTarget(true, true, new Color(0.088f, 0.100f, 0.122f, 1f));
                _stageCmd.SetViewProjectionMatrices(viewMat, projMat);

                // 1. 地面转台环与车头方向标
                if (_turntableDiskMesh != null && _turntableDiskMat != null)
                    _stageCmd.DrawMesh(_turntableDiskMesh, Matrix4x4.identity, _turntableDiskMat, 0, 0);
                if (_turntableFrontArrowMesh != null && _turntableArrowMat != null)
                    _stageCmd.DrawMesh(_turntableFrontArrowMesh, Matrix4x4.identity, _turntableArrowMat, 0, 0);

                // 2. 房车全节点（含机身、外挂配件及 3D 车顶机枪塔）统一材质预览
                for (int i = 0; i < _activeNodes.Count; i++)
                {
                    var node = _activeNodes[i];
                    if (node.Mesh != null && node.Canvas?.PreviewMat != null)
                        _stageCmd.DrawMesh(node.Mesh, node.Matrix, node.Canvas.PreviewMat, 0, 0);
                }

                // 2b. 车厢内表面墙纸 & 地板纸实时覆层
                if (_bundle != null)
                {
                    bool drawWall = !string.IsNullOrEmpty(_workingWallKey) && _previewInteriorWallMat != null;
                    bool drawFloor = !string.IsNullOrEmpty(_workingFloorKey) && _previewInteriorFloorMat != null;
                    if (drawWall || drawFloor)
                    {
                        for (int i = 0; i < _activeNodes.Count; i++)
                        {
                            var node = _activeNodes[i];
                            if (node.Canvas == null || node.Canvas.IsTurret) continue;
                            if (drawFloor && _bundle.InteriorFloorMeshes.TryGetValue(node.NodeName, out var flOv) && flOv != null)
                                _stageCmd.DrawMesh(flOv, node.Matrix, _previewInteriorFloorMat, 0, 0);
                            if (drawWall && _bundle.InteriorWallMeshes.TryGetValue(node.NodeName, out var wlOv) && wlOv != null)
                                _stageCmd.DrawMesh(wlOv, node.Matrix, _previewInteriorWallMat, 0, 0);
                        }
                        // 2c. 透明 3D 涂装与痛车贴纸叠加在墙纸 & 地板纸正上方（先铺壁纸再彩绘贴纸，更有创造力）
                        if (_bodyCanvas?.PreviewOverlayMat != null)
                        {
                            for (int i = 0; i < _activeNodes.Count; i++)
                            {
                                var node = _activeNodes[i];
                                if (node.Canvas == null || node.Canvas.IsTurret) continue;
                                if (drawFloor && _bundle.InteriorFloorPaintMeshes.TryGetValue(node.NodeName, out var flPaintOv) && flPaintOv != null)
                                    _stageCmd.DrawMesh(flPaintOv, node.Matrix, _bodyCanvas.PreviewOverlayMat, 0, 0);
                                if (drawWall && _bundle.InteriorWallPaintMeshes.TryGetValue(node.NodeName, out var wlPaintOv) && wlPaintOv != null)
                                    _stageCmd.DrawMesh(wlPaintOv, node.Matrix, _bodyCanvas.PreviewOverlayMat, 0, 0);
                            }
                        }
                    }
                }

                // 3. 3D 实时游标指示
                if (_hasHoverHit && _cursorMat != null && _tool != PaintTool.OrbitOnly)
                {
                    Vector3 showN = _tool == PaintTool.Decal && _decalCamProj && _stageCam != null
                        ? (-_stageCam.transform.forward).normalized
                        : _hoverHitNorm;
                    Vector3 showU = _hoverHitUp;
                    if (_tool == PaintTool.Decal && _decalCamProj && _stageCam != null)
                        ComputeTangentFrame(showN, _stageCam.transform.right, _stageCam.transform.up, _decalAngleDeg, out _, out showU);

                    DrawStageCursorAt(_hoverHitPos, showN, showU);
                    if (_mirrorSymmetry && _tool != PaintTool.Eyedropper)
                    {
                        Vector3 mp = new Vector3(-_hoverHitPos.x, _hoverHitPos.y, _hoverHitPos.z);
                        Vector3 mn = new Vector3(-showN.x, showN.y, showN.z);
                        Vector3 mu = new Vector3(-showU.x, showU.y, showU.z);
                        DrawStageCursorAt(mp, mn, mu);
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
        // 贴纸库与电脑本地痛车图片导入（WindowsOpenFileDialog + 持久化缓存）
        // ---------------------------------------------------------------------

        private static string GetCustomDecalCacheDir()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedRV", "decals");
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private static void AppendPaintLibCategory(PaintTextureDataManager mgr, int cat)
        {
            var list = mgr.GetAllPaintTextureDatas(cat);
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var ptd = list[i];
                if (ptd == null || ptd.textureBytes == null || ptd.textureBytes.Length < 16) continue;
                if (TryDecodeImageBytesToDecal("lib:" + ptd.textureID, ptd.textureName ?? ptd.textureID, ptd.textureBytes, false, out var entry))
                    _customDecals.Add(entry);
            }
        }

        private static void EnsureDecalCatalogLoaded()
        {
            if (_decalCatalogLoaded) return;
            _decalCatalogLoaded = true;

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. 直扫官方 PaintDecals 目录
            try
            {
                var dirCands = new List<string>(3);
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
                            if (TryDecodeImageBytesToDecal("builtin:" + fname, friendly, (Il2CppStructArray<byte>)raw, false, out var entry))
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

            // 1b. 兼容补充内置贴纸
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
                            _builtinDecals.Add(CreateDecalEntry("builtin:" + id, friendly, dp.width, dp.height, managed, false));
                            seenKeys.Add(id);
                            seenKeys.Add(stem);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // 2. 游戏个人涂装库
            try
            {
                var mgr = PaintTextureDataManager.instance;
                if (mgr != null)
                {
                    AppendPaintLibCategory(mgr, PaintTextureData.CATEGORY_STICKER);
                    AppendPaintLibCategory(mgr, PaintTextureData.CATEGORY_PAINT);
                }
            }
            catch { }

            // 3. 本地电脑曾导入并永久记忆在 ZedRV/decals/ 的痛车图片
            try
            {
                string dir = GetCustomDecalCacheDir();
                if (Directory.Exists(dir))
                {
                    var files = Directory.GetFiles(dir, "*.png");
                    Array.Sort(files);
                    for (int i = files.Length - 1; i >= 0; i--)
                    {
                        try
                        {
                            byte[] raw = File.ReadAllBytes(files[i]);
                            string title = Path.GetFileNameWithoutExtension(files[i]);
                            if (TryDecodeImageBytesToDecal("disk:" + title, title, (Il2CppStructArray<byte>)raw, true, out var entry))
                                _customDecals.Insert(0, entry);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (_selectedDecal == null)
            {
                if (_customDecals.Count > 0) _selectedDecal = _customDecals[0];
                else if (_builtinDecals.Count > 0) _selectedDecal = _builtinDecals[0];
            }

            ZedRVPlugin.LogInfo($"3D 喷漆工坊贴纸库加载完成: 官方内置={_builtinDecals.Count}, 涂装/自导={_customDecals.Count}");
        }

        private static string MapBuiltinDecalFriendlyName(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return "Sticker";
            switch (stem.ToLowerInvariant())
            {
                case "emoji_skull": return RvL10n.L("骷髅", "骷髏", "Skull");
                case "emoji_smile": return RvL10n.L("笑脸", "笑臉", "Smile");
                case "icon_medical": return RvL10n.L("医疗", "醫療", "Medical");
                case "mark_arrow": return RvL10n.L("箭头", "箭頭", "Arrow");
                case "mark_circle": return RvL10n.L("圆环", "圓環", "Circle");
                case "mark_cross": return RvL10n.L("叉号", "叉號", "Cross");
                case "mark_food": return RvL10n.L("补给", "補給", "Food");
                case "mark_star": return RvL10n.L("星星", "星星", "Star");
                default: return stem;
            }
        }

        private static DecalEntry CreateDecalEntry(string id, string title, int w, int h, Color32[] pixels, bool isCustom)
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
                Title = string.IsNullOrEmpty(title) ? "Sticker" : title,
                Width = w,
                Height = h,
                Pixels = pixels,
                PreviewTex = previewTex,
                IsImportedCustom = isCustom,
            };
        }

        private static bool TryDecodeImageBytesToDecal(string id, string title, Il2CppStructArray<byte> bytes, bool isCustom, out DecalEntry entry)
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

                entry = CreateDecalEntry(id, title, dstW, dstH, dstPx, isCustom);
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

        private static void OpenImportDialogFor(ImportImageTarget target)
        {
            _importTarget = target;
            OpenImportLocalImageDialog();
        }

        private static void OpenImportLocalImageDialog()
        {
            if (_fileDialogBusy) return;
            _fileDialogBusy = true;
            _pendingImportDone = false;
            _pendingImportFilePath = null;
            string promptMsg = _importTarget == ImportImageTarget.Decal
                ? RvL10n.L("正在唤起文件选择器，请挑选本地痛车图片 (.png/.jpg/.bmp)...", "正在喚起檔案選擇器，請挑選本地痛車圖片 (.png/.jpg/.bmp)...", "Opening file chooser for PNG/JPG/BMP image...")
                : (_importTarget == ImportImageTarget.InteriorFloor
                    ? RvL10n.L("正在唤起文件选择器，请挑选自定义地板纸图片 (.png/.jpg/.bmp)...", "正在喚起檔案選擇器，請挑選自訂地板紙圖片 (.png/.jpg/.bmp)...", "Opening file chooser for custom flooring image...")
                    : RvL10n.L("正在唤起文件选择器，请挑选自定义车内墙纸图片 (.png/.jpg/.bmp)...", "正在喚起檔案選擇器，請挑選自訂車內壁紙圖片 (.png/.jpg/.bmp)...", "Opening file chooser for custom wallpaper image..."));
            SetLocalToast(promptMsg);

            IntPtr owner = IntPtr.Zero;
            try { owner = GetForegroundWindow(); } catch { }
            string title = _importTarget == ImportImageTarget.Decal
                ? RvL10n.L("选择痛车贴纸或图案图片", "選擇痛車貼紙或圖案圖片", "Select Vehicle Paint / Sticker Image")
                : (_importTarget == ImportImageTarget.InteriorFloor
                    ? RvL10n.L("选择房车车内自定义地板纸图片", "選擇房車車內自訂地板紙圖片", "Select Custom RV Flooring Image")
                    : RvL10n.L("选择房车车内自定义墙纸图片", "選擇房車車內自訂壁紙圖片", "Select Custom RV Wallpaper Image"));
            string filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)\0*.png;*.jpg;*.jpeg;*.bmp\0All Files (*.*)\0*.*\0\0";

            try
            {
                var thread = new Thread(() =>
                {
                    string chosen = null;
                    try
                    {
                        chosen = ShowNativeOpenImageDialog(title, filter, owner, "png");
                    }
                    catch
                    {
                        chosen = null;
                    }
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
                SetLocalToast(RvL10n.L("无法启动系统文件选择框！", "無法啟動系統檔案選擇框！", "Failed to start system file dialog."));
            }
        }

        private static void HandleImportedImagePath(string path)
        {
            if (_importTarget == ImportImageTarget.InteriorWall || _importTarget == ImportImageTarget.InteriorFloor)
            {
                bool isFl = _importTarget == ImportImageTarget.InteriorFloor;
                if (!RvInteriorSurfaces.ImportCustomSurfaceFromDisk(path, isFl, out var added, out string err))
                {
                    SetLocalToast(string.IsNullOrEmpty(err) ? RvL10n.L("导入失败。", "匯入失敗。", "Import failed.") : err);
                    return;
                }
                if (isFl) _workingFloorKey = added.Key;
                else _workingWallKey = added.Key;
                _interiorEditFloor = isFl;
                _interiorPage = 0;
                _rightMode = StudioRightMode.InteriorSurfaces;
                if (!_roofOpenPreview)
                {
                    _roofOpenPreview = true;
                    _geometryDirty = true;
                }
                _hasUnsavedChanges = true;
                SyncPreviewInteriorMaterials();
                RefreshRightModeVisuals();
                RefreshInteriorGrid();
                RefreshToggleVisuals();
                SetLocalToast(RvL10n.L(
                    $"已导入并预览【{added.GetTitle()}】！墙纸位于涂装下方，可直接在上面彩绘与贴纸 · 点顶部【保存并应用】生效。",
                    $"已匯入並預覽【{added.GetTitle()}】！壁紙位於塗裝下方，可直接於上方彩繪與貼紙 · 點頂部【儲存並套用】生效。",
                    $"Imported [{added.GetTitle()}] beneath paint layer! Paint or decal over it, then [Save & Apply]."));
                return;
            }

            try
            {
                if (!File.Exists(path))
                {
                    SetLocalToast(RvL10n.L("图片文件不存在或无法访问", "圖片檔案不存在或無法存取", "Image file not found."));
                    return;
                }
                byte[] raw = File.ReadAllBytes(path);
                string baseName = Path.GetFileNameWithoutExtension(path);
                if (!TryDecodeImageBytesToDecal("custom:" + DateTime.Now.Ticks, baseName, (Il2CppStructArray<byte>)raw, true, out var entry))
                {
                    SetLocalToast(RvL10n.L("图片解码失败，请确认是标准 PNG/JPG/BMP 格式！", "圖片解碼失敗，請確認是標準 PNG/JPG/BMP 格式！", "Failed to decode image (use standard PNG/JPG/BMP)."));
                    return;
                }

                try
                {
                    string safeName = SanitizeFileName(baseName) + "_" + DateTime.Now.ToString("MMdd_HHmmss") + ".png";
                    string dstPath = Path.Combine(GetCustomDecalCacheDir(), safeName);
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
                SetLocalToast(RvL10n.L($"已导入【{entry.Title}】并切到 3D 贴纸工具：点击车身/内饰/炮塔任意处即可痛车！", $"已匯入【{entry.Title}】並切到 3D 貼紙工具：點擊車身/內裝/砲塔任意處即可痛車！", $"Imported [{entry.Title}]! Click anywhere on RV to stamp!"));
            }
            catch (Exception ex)
            {
                SetLocalToast(RvL10n.L("导入图片异常: ", "匯入圖片異常: ", "Import error: ") + ex.Message);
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

            _canvasGo = new GameObject("ZedRV_3DPaintStudioCanvas");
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

            float winW = Mathf.Clamp(Screen.width * 0.92f, 1020f, 1420f);
            float winH = Mathf.Clamp(Screen.height * 0.90f, 660f, 880f);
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

            // 标题窄而清晰（12px，与左侧按钮之间留足安全间距，绝不重叠截断）
            _titleTxt = CreateText(header.rectTransform, "Title", 12, TextAnchor.MiddleLeft, new Color(0.96f, 0.72f, 0.34f, 1f), FontStyle.Bold);
            SetTopLeft(_titleTxt.rectTransform, 10f, 8f, 164f, 34f);

            float vx = 184f;
            float vw = 36f;
            AddBtn(header.rectTransform, "V_L", vx, 10f, vw, 30f, RvL10n.L("左侧", "左側", "Left"), 10, false, () => SetCameraPreset(-90f, 14f)); vx += vw + 2f;
            AddBtn(header.rectTransform, "V_R", vx, 10f, vw, 30f, RvL10n.L("右侧", "右側", "Right"), 10, false, () => SetCameraPreset(90f, 14f)); vx += vw + 2f;
            AddBtn(header.rectTransform, "V_F", vx, 10f, vw, 30f, RvL10n.L("车头", "車頭", "Front"), 10, false, () => SetCameraPreset(0f, 12f)); vx += vw + 2f;
            AddBtn(header.rectTransform, "V_B", vx, 10f, vw, 30f, RvL10n.L("车尾", "車尾", "Rear"), 10, false, () => SetCameraPreset(180f, 14f)); vx += vw + 2f;
            AddBtn(header.rectTransform, "V_T", vx, 10f, vw, 30f, RvL10n.L("车顶", "車頂", "Top"), 10, false, () => SetCameraPreset(-2f, 84f)); vx += vw + 2f;
            AddBtn(header.rectTransform, "V_Iso", vx, 10f, 38f, 30f, RvL10n.L("45°", "45°", "3/4"), 10, false, () => SetCameraPreset(42f, 22f));

            float rx = winW - 8f;
            rx -= 60f; AddBtn(header.rectTransform, "CloseBtn", rx, 9f, 60f, 32f, RvL10n.L("放弃", "放棄", "Cancel"), 11, false, () => Close(saveChanges: false));
            rx -= 104f + 4f; AddBtn(header.rectTransform, "SaveBtn", rx, 9f, 104f, 32f, RvL10n.L("保存并应用", "儲存並套用", "Save & Apply"), 11, true, () => Close(saveChanges: true), out _, out _saveTxt);
            rx -= 52f + 4f; AddBtn(header.rectTransform, "RedoBtn", rx, 9f, 52f, 32f, RvL10n.L("重做", "重做", "Redo"), 10, false, PerformRedo, out _, out _redoTxt);
            rx -= 52f + 3f; AddBtn(header.rectTransform, "UndoBtn", rx, 9f, 52f, 32f, RvL10n.L("撤销", "復原", "Undo"), 10, false, PerformUndo, out _, out _undoTxt);

            rx -= 56f + 4f;
            _slideBtn = AddBtn(header.rectTransform, "SlideBtn", rx, 9f, 56f, 32f, "", 10, false, () =>
            {
                if (!_isHeavy) return;
                _slideOutPreview = !_slideOutPreview;
                _geometryDirty = true;
                RefreshToggleVisuals();
            }, out _slideBtnBg, out _slideBtnTxt);
            _slideBtn.gameObject.SetActive(_isHeavy);
            if (!_isHeavy) rx += 56f + 4f;

            rx -= 54f + 3f;
            AddBtn(header.rectTransform, "DoorBtn", rx, 9f, 54f, 32f, "", 10, false, () =>
            {
                _doorOpenPreview = !_doorOpenPreview;
                _geometryDirty = true;
                RefreshToggleVisuals();
            }, out _, out _doorBtnTxt);

            rx -= 54f + 3f;
            AddBtn(header.rectTransform, "LightBtn", rx, 9f, 54f, 32f, "", 10, false, () =>
            {
                _headlightsPreview = !_headlightsPreview;
                if (_bodyCanvas != null) _bodyCanvas.MarkFullDirty();
                _renderDirty = true;
                RefreshToggleVisuals();
            }, out _, out _headlightBtnTxt);

            rx -= 56f + 3f;
            AddBtn(header.rectTransform, "RoofBtn", rx, 9f, 56f, 32f, "", 10, false, () =>
            {
                _roofOpenPreview = !_roofOpenPreview;
                _geometryDirty = true;
                RefreshToggleVisuals();
            }, out _roofBtnBg, out _roofBtnTxt);

            // 2. 底部状态提示条 (30px)
            float footerH = 30f;
            var footer = CreateSolidImg(_panelRt, "Footer", new Color(0.095f, 0.105f, 0.130f, 1f), raycast: false);
            SetBottomBar(footer.rectTransform, 0f, footerH, winW);
            _statusBarTxt = CreateText(footer.rectTransform, "StatusTxt", 12, TextAnchor.MiddleLeft, new Color(0.84f, 0.86f, 0.90f, 1f));
            SetStretch(_statusBarTxt.rectTransform, 14f, 14f, 0f, 0f);

            float bodyTop = headerH + 6f;
            float bodyH = winH - headerH - footerH - 12f;
            float leftW = 264f;
            float rightW = 278f;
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

            float iy = 8f;
            var tHdr = CreateText(box.rectTransform, "LHdr1", 13, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(tHdr.rectTransform, 10f, iy, w - 20f, 22f);
            tHdr.text = RvL10n.L("涂装工具", "塗裝工具", "Tools");
            iy += 24f;

            string[] toolNames =
            {
                RvL10n.L("实心画笔", "實心畫筆", "Brush"),
                RvL10n.L("柔边喷枪", "柔邊噴槍", "Airbrush"),
                RvL10n.L("3D 贴纸/痛车", "3D 貼紙/痛車", "3D Decal"),
                RvL10n.L("橡皮擦除", "橡皮擦除", "Eraser"),
                RvL10n.L("吸管取色", "吸管取色", "Eyedropper"),
                RvL10n.L("自由转车(只看不涂)", "自由轉車(只看不塗)", "Orbit Only"),
            };

            float bw = (w - 26f) * 0.5f;
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                int col = i % 2;
                int row = i / 2;
                AddBtn(box.rectTransform, "Tool_" + i, 10f + col * (bw + 6f), iy + row * 34f, bw, 29f, toolNames[i], 12, false, () =>
                {
                    _tool = (PaintTool)idx;
                    RefreshToolButtons();
                    RefreshSliderVisuals();
                    _renderDirty = true;
                }, out _toolBtnBgs[i], out _toolBtnTxts[i]);
            }
            iy += 108f;

            var pHdr = CreateText(box.rectTransform, "LHdr2", 13, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(pHdr.rectTransform, 10f, iy, w - 20f, 22f);
            pHdr.text = RvL10n.L("画笔与贴纸参数", "畫筆與貼紙參數", "Brush & Decal Settings");
            iy += 24f;

            CreateSliderRow(box.rectTransform, "Size", 10f, ref iy, w - 20f, out _sizeValTxt, out _sizeTrackRt, out _sizeFillRt, new Color(0.92f, 0.56f, 0.18f, 1f));
            CreateSliderRow(box.rectTransform, "Opacity", 10f, ref iy, w - 20f, out _opacityValTxt, out _opacityTrackRt, out _opacityFillRt, new Color(0.32f, 0.72f, 0.94f, 1f));
            CreateSliderRow(box.rectTransform, "Angle", 10f, ref iy, w - 20f, out _angleValTxt, out _angleTrackRt, out _angleFillRt, new Color(0.56f, 0.84f, 0.42f, 1f));

            iy += 6f;
            var cHdr = CreateText(box.rectTransform, "LHdr3", 13, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(cHdr.rectTransform, 10f, iy, 170f, 22f);
            cHdr.text = RvL10n.L("精选调色盘 & RGB", "精選調色盤 & RGB", "Palette & RGB");

            _activeColorPreview = CreateSolidImg(box.rectTransform, "ColorPrev", Color.white, raycast: false);
            SetTopLeft(_activeColorPreview.rectTransform, w - 58f, iy - 1f, 48f, 22f);
            AddPixelBorder(_activeColorPreview.rectTransform, Color.white);
            iy += 28f;

            float swSize = (w - 20f - 5 * 5f) / 6f;
            for (int i = 0; i < SwatchPalette.Length; i++)
            {
                int idx = i;
                int col = i % 6;
                int row = i / 6;
                float sx = 10f + col * (swSize + 5f);
                float sy = iy + row * (swSize * 0.72f + 5f);
                var border = CreateSolidImg(box.rectTransform, "SwBorder_" + i, new Color(0.30f, 0.34f, 0.40f, 1f), raycast: false);
                SetTopLeft(border.rectTransform, sx, sy, swSize, swSize * 0.72f);
                _swatchBorders[i] = border;

                AddBtn(border.rectTransform, "SwBtn_" + i, 2f, 2f, swSize - 4f, swSize * 0.72f - 4f, "", 10, false, () =>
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
            iy += 3 * (swSize * 0.72f + 5f) + 8f;

            CreateSliderRow(box.rectTransform, "R", 10f, ref iy, w - 20f, out _rValTxt, out _rTrackRt, out _rFillRt, new Color(0.90f, 0.28f, 0.28f, 1f), compact: true);
            CreateSliderRow(box.rectTransform, "G", 10f, ref iy, w - 20f, out _gValTxt, out _gTrackRt, out _gFillRt, new Color(0.30f, 0.85f, 0.36f, 1f), compact: true);
            CreateSliderRow(box.rectTransform, "B", 10f, ref iy, w - 20f, out _bValTxt, out _bTrackRt, out _bFillRt, new Color(0.28f, 0.62f, 0.96f, 1f), compact: true);

            AddBtn(box.rectTransform, "ClearCanvasBtn", 10f, h - 38f, w - 20f, 28f,
                RvL10n.L("清空全部自定义手绘与贴纸", "清空全部自訂手繪與貼紙", "Clear All Custom Paint & Decals"), 12, false, ClearAllDiyCanvas);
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

            float hw = (w - 26f) * 0.5f;
            AddBtn(box.rectTransform, "ModeExt", 10f, 6f, hw, 26f,
                RvL10n.L("车身痛车 / 贴纸", "車身痛車 / 貼紙", "Exterior Paint"), 11, false, () => SwitchRightMode(StudioRightMode.ExteriorPaint), out _modeExtBg, out _modeExtTxt);
            AddBtn(box.rectTransform, "ModeInt", 16f + hw, 6f, hw, 26f,
                RvL10n.L("内饰墙纸 & 地板", "內裝壁紙 & 地板", "Interior Wall/Floor"), 11, false, () => SwitchRightMode(StudioRightMode.InteriorSurfaces), out _modeIntBg, out _modeIntTxt);

            float contY = 36f;
            float contH = h - contY - 2f;

            // ---------------- 容器 A：车身痛车 / 内饰 / 外挂 / 机枪塔 ----------------
            var extGo = new GameObject("ExteriorRightContainer");
            extGo.hideFlags = HideFlags.HideAndDontSave;
            extGo.transform.SetParent(box.rectTransform, false);
            var extRt = extGo.AddComponent<RectTransform>();
            SetTopLeft(extRt, 0f, contY, w, contH);
            _exteriorContainerGo = extGo;

            float iy = 2f;
            var sHdr = CreateText(extRt, "RHdr1", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(sHdr.rectTransform, 10f, iy, w - 20f, 18f);
            sHdr.text = RvL10n.L("涂装质感与防误涂保护", "塗裝質感與防誤塗保護", "Surface & Protection");
            iy += 20f;

            AddBtn(extRt, "ProtectBtn", 10f, iy, w - 20f, 24f, "", 10, false, () =>
            {
                _protectGlassAndTires = !_protectGlassAndTires;
                RefreshToggleVisuals();
            }, out _protectBtnBg, out _protectBtnTxt);
            iy += 27f;

            AddBtn(extRt, "MirrorBtn", 10f, iy, hw, 24f, "", 11, false, () =>
            {
                _mirrorSymmetry = !_mirrorSymmetry;
                RefreshToggleVisuals();
                _renderDirty = true;
            }, out _mirrorBtnBg, out _mirrorBtnTxt);

            AddBtn(extRt, "ShadeBtn", 16f + hw, iy, hw, 24f, "", 11, false, () =>
            {
                _realisticShading = !_realisticShading;
                MarkAllCanvasesDirty(themeDirty: false, atlasDirty: true);
                _renderDirty = true;
                _hasUnsavedChanges = true;
                RefreshToggleVisuals();
            }, out _shadeBtnBg, out _shadeBtnTxt);
            iy += 28f;

            var bHdr = CreateText(extRt, "RHdr2", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(bHdr.rectTransform, 10f, iy, w - 20f, 18f);
            bHdr.text = RvL10n.L("底层主题漆色（同步车身与炮塔）", "底層主題漆色（同步車身與砲塔）", "Base Coat Themes (RV & Turret)");
            iy += 20f;

            var themes = RvPaintThemes.All;
            int count = Mathf.Min(10, themes.Length);
            for (int i = 0; i < count; i++)
            {
                var theme = themes[i];
                int col = i % 2;
                int row = i / 2;
                AddBtn(extRt, "Theme_" + i, 10f + col * (hw + 6f), iy + row * 22f, hw, 19f, theme.GetName(), 11, false, () =>
                {
                    _workingBasePaintId = theme.Id;
                    MarkAllCanvasesDirty(themeDirty: true, atlasDirty: true);
                    _renderDirty = true;
                    _hasUnsavedChanges = true;
                    RefreshThemeButtons();
                }, out _themeBtnBgs[i], out _themeBtnTxts[i]);
            }
            iy += 5 * 22f + 4f;

            var dHdr = CreateText(extRt, "RHdr3", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(dHdr.rectTransform, 10f, iy, w - 20f, 18f);
            dHdr.text = RvL10n.L("痛车图片导入 & 贴纸库", "痛車圖片匯入 & 貼紙庫", "Import Image & Sticker Library");
            iy += 20f;

            _importBtn = AddBtn(extRt, "ImportLocalBtn", 10f, iy, w - 20f, 28f,
                RvL10n.L("从电脑导入本地图片 (PNG / JPG)", "從電腦匯入本地圖片 (PNG / JPG)", "Import Local Image (PNG / JPG)"), 11, true,
                () => OpenImportDialogFor(ImportImageTarget.Decal), out _, out _importBtnTxt);
            iy += 32f;

            float sw3 = (w - 32f) / 3f;
            AddBtn(extRt, "DecProj", 10f, iy, sw3, 22f, "", 10, false, () =>
            {
                _decalCamProj = !_decalCamProj;
                RefreshToggleVisuals();
                _renderDirty = true;
            }, out _projBtnBg, out _projBtnTxt);
            AddBtn(extRt, "DecFlip", 16f + sw3, iy, sw3, 22f, "", 10, false, () =>
            {
                _decalFlipX = !_decalFlipX;
                RefreshToggleVisuals();
            }, out _flipBtnBg, out _flipBtnTxt);
            AddBtn(extRt, "DecCut", 22f + sw3 * 2f, iy, sw3, 22f, "", 10, false, () =>
            {
                _decalRemoveWhiteBg = !_decalRemoveWhiteBg;
                RefreshToggleVisuals();
            }, out _cutoutBtnBg, out _cutoutBtnTxt);
            iy += 26f;

            AddBtn(extRt, "TabBuiltin", 10f, iy, hw, 22f,
                RvL10n.L("官方内置贴纸", "官方內置貼紙", "Builtin Decals"), 11, false, () =>
                {
                    _decalTab = DecalSourceTab.BuiltinStickers;
                    _decalPage = 0;
                    RefreshDecalGrid();
                }, out _tabBuiltinBg, out _);
            AddBtn(extRt, "TabCustom", 16f + hw, iy, hw, 22f,
                RvL10n.L("导入痛车/涂装库", "匯入痛車/塗裝庫", "Custom & Imported"), 11, false, () =>
                {
                    _decalTab = DecalSourceTab.CustomAndLibrary;
                    _decalPage = 0;
                    RefreshDecalGrid();
                }, out _tabCustomBg, out _);
            iy += 26f;

            float availH = contH - iy - 52f;
            float cellW = (w - 32f) / 3f;
            float cellH = Mathf.Clamp((availH - 10f) / 3f, 36f, 80f);
            for (int i = 0; i < DecalGridSlots; i++)
            {
                int slotIdx = i;
                int col = i % 3;
                int row = i / 3;
                float cx = 10f + col * (cellW + 6f);
                float cy = iy + row * (cellH + 4f);

                _decalSlotBtns[i] = AddBtn(extRt, "DecSlot_" + i, cx, cy, cellW, cellH, "", 10, false, () =>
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

            _selectedDecalTxt = CreateText(extRt, "SelDecTxt", 11, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            SetTopLeft(_selectedDecalTxt.rectTransform, 10f, contH - 50f, w - 20f, 18f);

            AddBtn(extRt, "DecPrev", 10f, contH - 30f, 66f, 24f, RvL10n.L("< 上页", "< 上頁", "< Prev"), 11, false, () =>
            {
                if (_decalPage > 0) { _decalPage--; RefreshDecalGrid(); }
            });
            _decalPageTxt = CreateText(extRt, "DecPage", 11, TextAnchor.MiddleCenter, Color.white);
            SetTopLeft(_decalPageTxt.rectTransform, 80f, contH - 30f, w - 160f, 24f);
            AddBtn(extRt, "DecNext", w - 76f, contH - 30f, 66f, 24f, RvL10n.L("下页 >", "下頁 >", "Next >"), 11, false, () =>
            {
                _decalPage++; RefreshDecalGrid();
            });

            // ---------------- 容器 B：车内墙纸 & 地板纸系统 ----------------
            var intGo = new GameObject("InteriorRightContainer");
            intGo.hideFlags = HideFlags.HideAndDontSave;
            intGo.transform.SetParent(box.rectTransform, false);
            var intRt = intGo.AddComponent<RectTransform>();
            SetTopLeft(intRt, 0f, contY, w, contH);
            _interiorContainerGo = intGo;

            float ny = 2f;
            var intHdr = CreateText(intRt, "IHdr1", 12, TextAnchor.MiddleLeft, new Color(0.95f, 0.68f, 0.30f, 1f), FontStyle.Bold);
            SetTopLeft(intHdr.rectTransform, 10f, ny, w - 20f, 18f);
            intHdr.text = RvL10n.L("车厢内饰装潢（支持自定义图片）", "車廂內裝裝潢（支援自訂圖片）", "Cabin Wallpaper & Flooring");
            ny += 20f;

            AddBtn(intRt, "IntTabWall", 10f, ny, hw, 26f,
                RvL10n.L("车内墙纸", "車內壁紙", "Wallpaper"), 11, false, () =>
                {
                    _interiorEditFloor = false;
                    _interiorPage = 0;
                    RefreshInteriorGrid();
                }, out _intWallTabBg, out _intWallTabTxt);
            AddBtn(intRt, "IntTabFloor", 16f + hw, ny, hw, 26f,
                RvL10n.L("车内地板纸", "車內地板紙", "Flooring"), 11, false, () =>
                {
                    _interiorEditFloor = true;
                    _interiorPage = 0;
                    RefreshInteriorGrid();
                }, out _intFloorTabBg, out _intFloorTabTxt);
            ny += 30f;

            AddBtn(intRt, "IntImportBtn", 10f, ny, w - 20f, 30f, "", 11, true, () =>
            {
                OpenImportDialogFor(_interiorEditFloor ? ImportImageTarget.InteriorFloor : ImportImageTarget.InteriorWall);
            }, out _, out _intImportBtnTxt);
            ny += 34f;

            var tileLbl = CreateText(intRt, "IntTileLbl", 11, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            SetTopLeft(tileLbl.rectTransform, 10f, ny, 64f, 24f);
            tileLbl.text = RvL10n.L("平铺密度", "平鋪密度", "Tile Scale");
            float tbW = (w - 82f - 12f) / 4f;
            for (int t = 0; t < 4; t++)
            {
                float tv = _intTileValues[t];
                string tLbl = $"{Mathf.RoundToInt(tv)}×";
                AddBtn(intRt, "IntTile_" + t, 76f + t * (tbW + 4f), ny, tbW, 24f, tLbl, 11, false, () =>
                {
                    if (_interiorEditFloor) _workingFloorTile = tv;
                    else _workingWallTile = tv;
                    _hasUnsavedChanges = true;
                    SyncPreviewInteriorMaterials();
                    RefreshInteriorGrid();
                }, out _intTileBtnBgs[t], out _intTileBtnTxts[t]);
            }
            ny += 28f;

            AddBtn(intRt, "IntResetDefault", 10f, ny, hw, 24f,
                RvL10n.L("恢复原厂默认", "恢復原廠預設", "Reset to Default"), 11, false, () =>
                {
                    if (_interiorEditFloor) _workingFloorKey = "";
                    else _workingWallKey = "";
                    _hasUnsavedChanges = true;
                    SyncPreviewInteriorMaterials();
                    RefreshInteriorGrid();
                });
            AddBtn(intRt, "IntFocusCam", 16f + hw, ny, hw, 24f,
                RvL10n.L("车内斜俯视角", "車內斜俯視角", "Cabin Overview"), 11, false, () =>
                {
                    _roofOpenPreview = true;
                    _geometryDirty = true;
                    _camYawDeg = 42f;
                    _camPitchDeg = 48f;
                    _camFocusOffset = Vector3.zero;
                    _camDist = _isHeavy ? 7.2f : 5.8f;
                    _hoverRayValid = false;
                    _renderDirty = true;
                    RefreshToggleVisuals();
                });
            ny += 30f;

            float intAvailH = contH - ny - 54f;
            float intCellH = Mathf.Clamp((intAvailH - 10f) / 3f, 40f, 88f);
            for (int i = 0; i < DecalGridSlots; i++)
            {
                int slotIdx = i;
                int col = i % 3;
                int row = i / 3;
                float cx = 10f + col * (cellW + 6f);
                float cy = ny + row * (intCellH + 4f);

                _intSlotBtns[i] = AddBtn(intRt, "IntSlot_" + i, cx, cy, cellW, intCellH, "", 10, false, () =>
                {
                    SelectInteriorAtVisibleSlot(slotIdx);
                }, out _intSlotBgs[i], out _intSlotTxts[i]);

                var thumbBg = CreateSolidImg(_intSlotBtns[i].transform, "IntThumbBg", new Color(0.24f, 0.27f, 0.32f, 0.92f), raycast: false);
                var bgRt = thumbBg.rectTransform;
                bgRt.anchorMin = new Vector2(0f, 0f);
                bgRt.anchorMax = new Vector2(1f, 1f);
                bgRt.offsetMin = new Vector2(4f, 15f);
                bgRt.offsetMax = new Vector2(-4f, -4f);

                var rawGo = new GameObject("IntThumb");
                rawGo.hideFlags = HideFlags.HideAndDontSave;
                rawGo.transform.SetParent(_intSlotBtns[i].transform, false);
                _intSlotImgs[i] = rawGo.AddComponent<RawImage>();
                _intSlotImgs[i].raycastTarget = false;
                var rawRt = _intSlotImgs[i].rectTransform;
                rawRt.anchorMin = new Vector2(0f, 0f);
                rawRt.anchorMax = new Vector2(1f, 1f);
                rawRt.offsetMin = new Vector2(4f, 15f);
                rawRt.offsetMax = new Vector2(-4f, -4f);

                var lblRt = _intSlotTxts[i].rectTransform;
                lblRt.anchorMin = new Vector2(0f, 0f);
                lblRt.anchorMax = new Vector2(1f, 0f);
                lblRt.pivot = new Vector2(0.5f, 0f);
                lblRt.anchoredPosition = new Vector2(0f, 2f);
                lblRt.sizeDelta = new Vector2(-4f, 13f);
                _intSlotTxts[i].alignment = TextAnchor.LowerCenter;
                _intSlotTxts[i].fontSize = 9;
            }

            _intSelectedTxt = CreateText(intRt, "IntSelTxt", 11, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            SetTopLeft(_intSelectedTxt.rectTransform, 10f, contH - 50f, w - 20f, 18f);

            AddBtn(intRt, "IntPrev", 10f, contH - 30f, 66f, 24f, RvL10n.L("< 上页", "< 上頁", "< Prev"), 11, false, () =>
            {
                if (_interiorPage > 0) { _interiorPage--; RefreshInteriorGrid(); }
            });
            _intPageTxt = CreateText(intRt, "IntPage", 11, TextAnchor.MiddleCenter, Color.white);
            SetTopLeft(_intPageTxt.rectTransform, 80f, contH - 30f, w - 160f, 24f);
            AddBtn(intRt, "IntNext", w - 76f, contH - 30f, 66f, 24f, RvL10n.L("下页 >", "下頁 >", "Next >"), 11, false, () =>
            {
                _interiorPage++; RefreshInteriorGrid();
            });

            RefreshRightModeVisuals();
        }

        private static void SwitchRightMode(StudioRightMode mode)
        {
            _rightMode = mode;
            if (mode == StudioRightMode.InteriorSurfaces)
            {
                if (!_roofOpenPreview)
                {
                    _roofOpenPreview = true;
                    _geometryDirty = true;
                }
                if (_camPitchDeg < 34f)
                {
                    _camYawDeg = 42f;
                    _camPitchDeg = 48f;
                    _camDist = _isHeavy ? 7.2f : 5.8f;
                }
                _hasHoverHit = false;
                _hoverRayValid = false;
                _renderDirty = true;
                RefreshToggleVisuals();
            }
            else
            {
                _hoverRayValid = false;
                _renderDirty = true;
            }
            RefreshRightModeVisuals();
            RefreshInteriorGrid();
        }

        private static void SyncPreviewInteriorMaterials()
        {
            Texture2D wTex = RvInteriorSurfaces.ResolveTexture(_workingWallKey, false);
            if (wTex != null)
            {
                if (_previewInteriorWallMat == null)
                {
                    _previewInteriorWallMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(wTex, null);
                    _previewInteriorWallMat.name = "ZedRV_StudioPreviewWallMat";
                }
                Rv3DMeshBuilder.ApplySurfaceMaterialParams(_previewInteriorWallMat, wTex, RvInteriorSurfaces.ClampTile(_workingWallTile, false));
            }

            Texture2D fTex = RvInteriorSurfaces.ResolveTexture(_workingFloorKey, true);
            if (fTex != null)
            {
                if (_previewInteriorFloorMat == null)
                {
                    _previewInteriorFloorMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(fTex, null);
                    _previewInteriorFloorMat.name = "ZedRV_StudioPreviewFloorMat";
                }
                Rv3DMeshBuilder.ApplySurfaceMaterialParams(_previewInteriorFloorMat, fTex, RvInteriorSurfaces.ClampTile(_workingFloorTile, true));
            }
            if (_bodyCanvas != null && (!string.IsNullOrEmpty(_workingWallKey) || !string.IsNullOrEmpty(_workingFloorKey)))
                _bodyCanvas.OverlayFullDirty = true;
            _renderDirty = true;
        }

        private static void SelectInteriorAtVisibleSlot(int slotIdx)
        {
            var list = RvInteriorSurfaces.GetCatalog(_interiorEditFloor);
            int idx = _interiorPage * DecalGridSlots + slotIdx;
            if (idx < 0 || idx >= list.Count) return;
            var picked = list[idx];
            if (_interiorEditFloor) _workingFloorKey = picked.Key;
            else _workingWallKey = picked.Key;
            _hasUnsavedChanges = true;
            if (!_roofOpenPreview)
            {
                _roofOpenPreview = true;
                _geometryDirty = true;
                RefreshToggleVisuals();
            }
            SyncPreviewInteriorMaterials();
            RefreshInteriorGrid();
            SetLocalToast(RvL10n.L(
                $"已切换{(_interiorEditFloor ? "地板" : "墙纸")}：【{picked.GetTitle()}】（位于涂装下方，可直接手绘/贴纸）",
                $"已切換{(_interiorEditFloor ? "地板" : "壁紙")}：【{picked.GetTitle()}】（位於塗裝下方，可直接手繪/貼紙）",
                $"Selected {(_interiorEditFloor ? "floor" : "wall")}: [{picked.GetTitle()}] (beneath paint layer)"));
        }

        private static void RefreshRightModeVisuals()
        {
            bool isInt = _rightMode == StudioRightMode.InteriorSurfaces;
            if (_exteriorContainerGo != null) _exteriorContainerGo.SetActive(!isInt);
            if (_interiorContainerGo != null) _interiorContainerGo.SetActive(isInt);
            if (_modeExtBg != null)
                _modeExtBg.color = !isInt ? new Color(0.82f, 0.45f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_modeExtTxt != null)
                _modeExtTxt.color = !isInt ? Color.white : new Color(0.82f, 0.85f, 0.88f, 1f);
            if (_modeIntBg != null)
                _modeIntBg.color = isInt ? new Color(0.82f, 0.45f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_modeIntTxt != null)
                _modeIntTxt.color = isInt ? Color.white : new Color(0.82f, 0.85f, 0.88f, 1f);
        }

        private static void RefreshInteriorGrid()
        {
            var list = RvInteriorSurfaces.GetCatalog(_interiorEditFloor);
            int totalPages = Mathf.Max(1, (list.Count + DecalGridSlots - 1) / DecalGridSlots);
            _interiorPage = Mathf.Clamp(_interiorPage, 0, totalPages - 1);

            if (_intWallTabBg != null)
                _intWallTabBg.color = !_interiorEditFloor ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_intWallTabTxt != null)
                _intWallTabTxt.color = !_interiorEditFloor ? Color.white : new Color(0.82f, 0.85f, 0.88f, 1f);
            if (_intFloorTabBg != null)
                _intFloorTabBg.color = _interiorEditFloor ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_intFloorTabTxt != null)
                _intFloorTabTxt.color = _interiorEditFloor ? Color.white : new Color(0.82f, 0.85f, 0.88f, 1f);

            if (_intImportBtnTxt != null)
            {
                _intImportBtnTxt.text = _interiorEditFloor
                    ? RvL10n.L("从电脑导入自定义地板纸 (PNG / JPG)", "從電腦匯入自訂地板紙 (PNG / JPG)", "Import Custom Flooring (PNG / JPG)")
                    : RvL10n.L("从电脑导入自定义墙纸 (PNG / JPG)", "從電腦匯入自訂壁紙 (PNG / JPG)", "Import Custom Wallpaper (PNG / JPG)");
            }

            float curTile = _interiorEditFloor ? _workingFloorTile : _workingWallTile;
            for (int t = 0; t < _intTileBtnBgs.Length; t++)
            {
                if (_intTileBtnBgs[t] == null) continue;
                bool active = Mathf.Abs(curTile - _intTileValues[t]) < 0.15f;
                _intTileBtnBgs[t].color = active ? new Color(0.76f, 0.42f, 0.12f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
                if (_intTileBtnTxts[t] != null)
                    _intTileBtnTxts[t].color = active ? Color.white : new Color(0.84f, 0.86f, 0.90f, 1f);
            }

            string curKey = _interiorEditFloor ? _workingFloorKey : _workingWallKey;
            int start = _interiorPage * DecalGridSlots;
            for (int i = 0; i < DecalGridSlots; i++)
            {
                int idx = start + i;
                bool valid = idx < list.Count;
                if (_intSlotBtns[i] == null) continue;
                _intSlotBtns[i].interactable = valid;
                if (valid)
                {
                    var item = list[idx];
                    bool isSel = string.Equals(item.Key, curKey, StringComparison.Ordinal);
                    _intSlotBgs[i].color = isSel ? new Color(0.86f, 0.48f, 0.14f, 1f) : new Color(0.15f, 0.17f, 0.21f, 1f);
                    if (_intSlotImgs[i] != null)
                    {
                        _intSlotImgs[i].enabled = item.Texture != null;
                        _intSlotImgs[i].texture = item.Texture;
                    }
                    if (_intSlotTxts[i] != null)
                    {
                        string title = item.GetTitle();
                        _intSlotTxts[i].text = title.Length > 8 ? title.Substring(0, 7) + "…" : title;
                    }
                }
                else
                {
                    _intSlotBgs[i].color = new Color(0.11f, 0.12f, 0.15f, 0.65f);
                    if (_intSlotImgs[i] != null) { _intSlotImgs[i].enabled = false; _intSlotImgs[i].texture = null; }
                    if (_intSlotTxts[i] != null) _intSlotTxts[i].text = "";
                }
            }

            if (_intPageTxt != null) _intPageTxt.text = $"{_interiorPage + 1} / {totalPages}";
            if (_intSelectedTxt != null)
            {
                var curEntry = RvInteriorSurfaces.FindEntry(curKey, _interiorEditFloor);
                string curName = curEntry != null ? curEntry.GetTitle() : RvL10n.L("原厂默认", "原廠預設", "Default");
                _intSelectedTxt.text = _interiorEditFloor
                    ? RvL10n.L($"当前地板：{curName} ({curTile:0.#}×)", $"當前地板：{curName} ({curTile:0.#}×)", $"Floor: {curName} ({curTile:0.#}×)")
                    : RvL10n.L($"当前墙纸：{curName} ({curTile:0.#}×)", $"當前壁紙：{curName} ({curTile:0.#}×)", $"Wall: {curName} ({curTile:0.#}×)");
            }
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
            SetLocalToast(RvL10n.L($"已选中贴纸【{_selectedDecal.Title}】，点击 3D 车身/内饰/炮塔即可印涂！", $"已選中貼紙【{_selectedDecal.Title}】，點擊 3D 車身/內裝/砲塔即可印塗！", $"Selected [{_selectedDecal.Title}], click on RV or turret to stamp!"));
        }

        private static void CreateSliderRow(Transform parent, string tag, float x, ref float y, float w, out Text valTxt, out RectTransform trackRt, out RectTransform fillRt, Color fillCol, bool compact = false)
        {
            float rowH = compact ? 22f : 26f;
            float labelW = compact ? 22f : 86f;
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

            y += rowH + (compact ? 2f : 4f);
        }

        private static void RefreshUiTextsAndVisuals()
        {
            if (!_isOpen) return;
            if (_titleTxt != null && _targetRv != null)
            {
                string nm = _targetRv.GetDisplayTitle();
                if (nm.Length > 6) nm = nm.Substring(0, 5) + "…";
                string dirty = _hasUnsavedChanges ? " *" : "";
                _titleTxt.text = RvL10n.L(
                    $"3D痛车·{nm}{dirty}",
                    $"3D痛車·{nm}{dirty}",
                    $"Paint·{nm}{dirty}");
            }
            RefreshToolButtons();
            RefreshSliderVisuals();
            RefreshSwatchVisuals();
            RefreshToggleVisuals();
            RefreshThemeButtons();
            RefreshDecalGrid();
            RefreshRightModeVisuals();
            RefreshInteriorGrid();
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

        private static void RefreshSliderVisuals()
        {
            if (_sizeValTxt != null)
            {
                int disp = Mathf.RoundToInt(Mathf.Lerp(5f, 100f, _brushRadiusNorm));
                _sizeValTxt.text = _tool == PaintTool.Decal
                    ? RvL10n.L($"尺幅 {disp}%", $"尺幅 {disp}%", $"Size {disp}%")
                    : RvL10n.L($"笔径 {disp}%", $"筆徑 {disp}%", $"Size {disp}%");
            }
            if (_sizeFillRt != null) _sizeFillRt.anchorMax = new Vector2(Mathf.Clamp01(_brushRadiusNorm), 1f);

            if (_opacityValTxt != null)
                _opacityValTxt.text = RvL10n.L($"浓度 {Mathf.RoundToInt(_opacity * 100f)}%", $"濃度 {Mathf.RoundToInt(_opacity * 100f)}%", $"Alpha {Mathf.RoundToInt(_opacity * 100f)}%");
            if (_opacityFillRt != null) _opacityFillRt.anchorMax = new Vector2(Mathf.Clamp01((_opacity - 0.10f) / 0.90f), 1f);

            if (_angleValTxt != null)
                _angleValTxt.text = RvL10n.L($"旋转 {Mathf.RoundToInt(_decalAngleDeg)}°", $"旋轉 {Mathf.RoundToInt(_decalAngleDeg)}°", $"Rot {Mathf.RoundToInt(_decalAngleDeg)}°");
            if (_angleFillRt != null) _angleFillRt.anchorMax = new Vector2(Mathf.Clamp01((_decalAngleDeg + 180f) / 360f), 1f);

            if (_rValTxt != null) _rValTxt.text = $"R:{_activeColor.r}";
            if (_gValTxt != null) _gValTxt.text = $"G:{_activeColor.g}";
            if (_bValTxt != null) _bValTxt.text = $"B:{_activeColor.b}";
            if (_rFillRt != null) _rFillRt.anchorMax = new Vector2(Mathf.Clamp01(_activeColor.r / 255f), 1f);
            if (_gFillRt != null) _gFillRt.anchorMax = new Vector2(Mathf.Clamp01(_activeColor.g / 255f), 1f);
            if (_bFillRt != null) _bFillRt.anchorMax = new Vector2(Mathf.Clamp01(_activeColor.b / 255f), 1f);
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

        private static void ApplyToggleVisual(Image bg, Text txt, bool on, string text)
        {
            if (bg != null) bg.color = on ? new Color(0.20f, 0.44f, 0.32f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (txt != null) txt.text = text;
        }

        private static void RefreshToggleVisuals()
        {
            ApplyToggleVisual(_protectBtnBg, _protectBtnTxt, _protectGlassAndTires,
                _protectGlassAndTires
                    ? RvL10n.L("[√] 保护玻璃/轮胎/灯(内饰外挂可涂)", "[√] 保護玻璃/輪胎/燈(內裝外掛可塗)", "[√] Protect Glass/Tires (All Else Open)")
                    : RvL10n.L("[ ] 自由涂装全车一切(含玻璃/轮胎)", "[ ] 自由塗裝全車一切(含玻璃/輪胎)", "[ ] Free Paint Everything"));

            ApplyToggleVisual(_mirrorBtnBg, _mirrorBtnTxt, _mirrorSymmetry,
                _mirrorSymmetry ? RvL10n.L("[√] 左右镜像", "[√] 左右鏡像", "[√] Mirror X") : RvL10n.L("[ ] 单侧绘制", "[ ] 單側繪製", "[ ] Single Side"));

            ApplyToggleVisual(_shadeBtnBg, _shadeBtnTxt, _realisticShading,
                _realisticShading ? RvL10n.L("质感：烤漆光影", "質感：烤漆光影", "Shade: Baked") : RvL10n.L("质感：高饱和痛车", "質感：高飽和痛車", "Shade: Vivid"));

            ApplyToggleVisual(_projBtnBg, _projBtnTxt, _decalCamProj,
                _decalCamProj ? RvL10n.L("投影:视角", "投影:視角", "Proj:View") : RvL10n.L("投影:曲面", "投影:曲面", "Proj:Surf"));

            ApplyToggleVisual(_flipBtnBg, _flipBtnTxt, _decalFlipX,
                _decalFlipX ? RvL10n.L("翻转:左右", "翻轉:左右", "Flip:On") : RvL10n.L("翻转:正", "翻轉:正", "Flip:Off"));

            ApplyToggleVisual(_cutoutBtnBg, _cutoutBtnTxt, _decalRemoveWhiteBg,
                _decalRemoveWhiteBg ? RvL10n.L("抠白底:开", "摳白底:開", "CutW:On") : RvL10n.L("抠白底:关", "摳白底:關", "CutW:Off"));

            if (_headlightBtnTxt != null)
                _headlightBtnTxt.text = _headlightsPreview ? RvL10n.L("大灯:亮", "大燈:亮", "Light:On") : RvL10n.L("大灯:关", "大燈:關", "Light:Off");
            if (_doorBtnTxt != null)
                _doorBtnTxt.text = _doorOpenPreview ? RvL10n.L("车门:开", "車門:開", "Door:Open") : RvL10n.L("车门:关", "車門:關", "Door:Shut");
            if (_slideBtnTxt != null && _isHeavy)
                _slideBtnTxt.text = _slideOutPreview ? RvL10n.L("拓展:伸", "拓展:伸", "Slide:Out") : RvL10n.L("拓展:收", "拓展:收", "Slide:In");
            if (_slideBtnBg != null)
                _slideBtnBg.color = _slideOutPreview ? new Color(0.20f, 0.44f, 0.32f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
            if (_roofBtnTxt != null)
                _roofBtnTxt.text = _roofOpenPreview ? RvL10n.L("掀顶:开", "掀頂:開", "Roof:Open") : RvL10n.L("掀顶:关", "掀頂:關", "Roof:Shut");
            if (_roofBtnBg != null)
                _roofBtnBg.color = _roofOpenPreview ? new Color(0.20f, 0.44f, 0.32f, 1f) : new Color(0.16f, 0.185f, 0.225f, 1f);
        }

        private static void RefreshThemeButtons()
        {
            var themes = RvPaintThemes.All;
            for (int i = 0; i < themes.Length && i < _themeBtnBgs.Length; i++)
            {
                if (_themeBtnBgs[i] == null) continue;
                bool active = string.Equals(themes[i].Id, _workingBasePaintId, StringComparison.Ordinal);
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
                    ? RvL10n.L($"已选贴纸：{_selectedDecal.Title} ({_selectedDecal.Width}x{_selectedDecal.Height})", $"已選貼紙：{_selectedDecal.Title} ({_selectedDecal.Width}x{_selectedDecal.Height})", $"Sticker: {_selectedDecal.Title}")
                    : RvL10n.L("当前未选中贴纸（上方可导入本地图片）", "目前未選中貼紙（上方可匯入本地圖片）", "No sticker selected (click Import above)");
            }
        }

        private static void UpdateUndoRedoButtons()
        {
            if (_undoTxt != null)
                _undoTxt.text = RvL10n.L($"撤销({_undoStack.Count})", $"復原({_undoStack.Count})", $"Undo({_undoStack.Count})");
            if (_redoTxt != null)
                _redoTxt.text = RvL10n.L($"重做({_redoStack.Count})", $"重做({_redoStack.Count})", $"Redo({_redoStack.Count})");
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
            _statusBarTxt.text = RvL10n.L(
                "快捷键：Ctrl+Z 撤销 · Ctrl+Y 重做 · [ / ] 调整笔径或贴纸角度 · Ctrl+S 保存退出 · Esc 放弃关闭（支持车身/内饰/外挂/炮塔全车涂装）",
                "快速鍵：Ctrl+Z 復原 · Ctrl+Y 重做 · [ / ] 調整筆徑或貼紙角度 · Ctrl+S 儲存退出 · Esc 放棄關閉（支援車身/內裝/外掛/砲塔全車塗裝）",
                "Hotkeys: Ctrl+Z Undo · Ctrl+Y Redo · [ / ] Size/Angle · Ctrl+S Save & Apply · Esc Cancel (Supports Body, Interior, Add-ons & Turret)");
        }

        private static void SetLocalToast(string msg)
        {
            _toastMsg = msg;
            _toastUntil = Time.unscaledTime + 4.5f;
            UpdateStatusBarText();
        }

        private static void SetCameraPreset(float yaw, float pitch)
        {
            _camYawDeg = yaw;
            _camPitchDeg = pitch;
            _camFocusOffset = Vector3.zero;
            _hoverRayValid = false;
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

        private static void AddBorderEdge(RectTransform rt, string nm, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax, Color col)
        {
            var e = CreateSolidImg(rt, nm, col, raycast: false).rectTransform;
            e.anchorMin = aMin; e.anchorMax = aMax; e.offsetMin = oMin; e.offsetMax = oMax;
        }

        private static void AddPixelBorder(RectTransform rt, Color col)
        {
            AddBorderEdge(rt, "BTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -1f), Vector2.zero, col);
            AddBorderEdge(rt, "BBot", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), col);
            AddBorderEdge(rt, "BLft", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(1f, 0f), col);
            AddBorderEdge(rt, "BRgt", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 0f), Vector2.zero, col);
        }

        private static void AddBottomLine(RectTransform rt, Color col)
        {
            var e = CreateSolidImg(rt, "BLine", col, raycast: false).rectTransform;
            e.anchorMin = new Vector2(0f, 0f); e.anchorMax = new Vector2(1f, 0f);
            e.offsetMin = Vector2.zero; e.offsetMax = new Vector2(0f, 1f);
        }
    }
}
