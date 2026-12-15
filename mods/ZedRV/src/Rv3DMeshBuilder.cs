using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    internal sealed class RvBpRect
    {
        public float XMin;
        public float XMax;
        public float YMin;
        public float YMax;
        public float FloorZ;

        public float Width => XMax - XMin;
        public float Length => YMax - YMin;

        public bool ContainsPoint(float bpX, float bpY, float margin = 0f)
            => bpX >= XMin + margin && bpX <= XMax - margin && bpY >= YMin + margin && bpY <= YMax - margin;
    }

    internal sealed class RvCabinMeta
    {
        public bool HasSlideOut;
        public float SlideOutTravelX = 0.92f;
        public float JacksDropZ = -0.19f;
        public RvBpRect MainBounds = new RvBpRect { XMin = -0.92f, XMax = 0.92f, YMin = -1.04f, YMax = 2.42f, FloorZ = 0.675f };
        public RvBpRect SlideOutLeftBounds;
        public RvBpRect SlideOutRightBounds;
        public RvBpRect RoofDeckBounds = new RvBpRect { XMin = -0.88f, XMax = 0.88f, YMin = -1.00f, YMax = 2.38f, FloorZ = 1.71f };
        public bool HasRoofDeck => RoofDeckBounds != null;
        public Vector3 DoorHingeBp = new Vector3(-1.00f, -0.43f, 0.67f);
        public Vector3 DoorInsideBp = new Vector3(-0.68f, -0.70f, 0.675f);
        public Vector3 DoorOutsideBp = new Vector3(-1.42f, -0.70f, 0.05f);
        public Vector3 CabPassageBp = new Vector3(0f, -1.04f, 0.675f);
        public Vector3 LadderAnchorBp = new Vector3(0.78f, 2.66f, 0.45f);
        public Vector3 LadderRoofEntryBp = new Vector3(0.55f, 2.20f, 1.71f);
        public Vector3 TerminalBp = new Vector3(0.80f, -0.66f, 1.12f);
    }

    internal sealed class RvHdMeshCpuData
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector2[] Uvs;
        public int[] Triangles;
    }

    internal sealed class RvFurn3DSpec
    {
        public int Id;
        public string Key;
        public string Name;
        public float HalfX;
        public float HalfY;
        public float Height;
        public bool Crossable;
        public bool AllowRoof;
        public readonly List<string> NodeNames = new List<string>(3);

        public Vector2 GetHalfExtents(int yawStep)
        {
            int y = ((yawStep % 4) + 4) % 4;
            return (y == 1 || y == 3) ? new Vector2(HalfY, HalfX) : new Vector2(HalfX, HalfY);
        }
    }

    internal sealed class RvFurn3DInstance
    {
        public int AttrId;
        public GameObject RootGo;
        public Transform RootTf;
        public Transform SearchlightHeadTf;
        public Vector3 BaseScale = Vector3.one;
        public readonly List<MeshRenderer> MainRenderers = new List<MeshRenderer>(2);
        public MeshRenderer CoverLowMr;
        public MeshRenderer CoverUpMr;

        public void SetYawStep(int yawStep)
        {
            if (RootTf == null) return;
            float deg = (((yawStep % 4) + 4) % 4) * 90f;
            RootTf.localRotation = Quaternion.AngleAxis(deg, Vector3.up);
        }

        public void SetSearchlightYawStep(int lightYawStep)
        {
            if (SearchlightHeadTf == null) return;
            float deg = (((lightYawStep % 4) + 4) % 4) * 90f;
            SearchlightHeadTf.localRotation = Quaternion.AngleAxis(deg, Vector3.up);
        }

        public void Dispose()
        {
            try { if (RootGo != null) UnityEngine.Object.Destroy(RootGo); } catch { }
            MainRenderers.Clear();
            CoverLowMr = null;
            CoverUpMr = null;
            RootTf = null;
            SearchlightHeadTf = null;
            RootGo = null;
        }
    }

    internal sealed class Rv3DMeshRig
    {
        public GameObject RootGo;
        public Transform OrientTf;
        public Transform DoorNodeTf;
        public Transform SlideOutLeftTf;
        public Transform SlideOutRightTf;
        public Transform JacksExtTf;
        public Transform FurnitureRootTf;
        public Transform RoofDeckFurnitureRootTf;
        public RvCabinMeta CabinMeta;
        public Material BaseMat;
        public Material PaintedMat;
        public Texture2D FallbackTex;
        public bool OfficialPaintActive;
        public Material Mat => OfficialPaintActive && PaintedMat != null ? PaintedMat : BaseMat;
        public bool SupportsOfficialPaint => PaintedMat != null;

        internal const float TurretVisualScaleLight = 0.80f;
        internal const float TurretVisualScaleHeavy = 0.82f;
        public sealed class WheelNodeRig
        {
            public Transform Tf;
            public bool Steerable;
            public float Radius;
            public float SpinDeg;
        }

        public sealed class WallSortEntry
        {
            public MeshRenderer Mr;
            public MeshRenderer OverlayMr;   // 内墙装饰墙纸覆层渲染器（与主墙同步进入 Pass 1 / Pass 2）
            public MeshRenderer PaintOverlayMr; // 墙纸正上方的透明 3D 涂装/贴纸叠加层（墙纸置底、涂装置顶）
            public Vector3 CenterBp;         // 墙段平面基准点（Z 统一在 FloorZ，消除高度景深污染）
            public Vector2 OutwardNormalBp;  // 指向车外/拓展舱外侧的 2D 单位外法线
            public Vector2 SegA_Bp;          // 墙段起点 BP 坐标（消除无限外推误判）
            public Vector2 SegB_Bp;          // 墙段终点 BP 坐标
            public int Zone;                 // 0=main, 1=slideout_l, 2=slideout_r
            public bool IsOuterBoundary;     // 是否为全车凸包围盒绝对外边界墙
            public bool IsDoor;              // 是否为旋转车门 door_right
            public bool IsFrontWall;         // 是否为前墙 wall_front（联动驾驶室 cab/bullbar）
            public bool IsBackWall;          // 是否为后墙 wall_back（联动 rear_deck）
        }

        public sealed class SlideOutFoldPart
        {
            public GameObject Go;
            public Transform Tf;
            public Vector3 BaseLocalPos;
            public float OuterPivotUnityX;
            public bool IsRoofPart;
        }

        public readonly List<MeshRenderer> AllRenderers = new List<MeshRenderer>(28);
        public readonly Dictionary<RvUpgradeSlot, List<GameObject>> UpgradeNodes = new Dictionary<RvUpgradeSlot, List<GameObject>>();
        public readonly List<WheelNodeRig> WheelNodes = new List<WheelNodeRig>(4);
        public readonly List<GameObject> RoofCoverObjects = new List<GameObject>(4);
        public readonly List<WallSortEntry> CabinWallRenderers = new List<WallSortEntry>(12);
        public readonly List<MeshRenderer> RoofDeckRenderers = new List<MeshRenderer>(4);
        public readonly List<MeshRenderer> CabRenderers = new List<MeshRenderer>(4);
        public readonly List<SlideOutFoldPart> SlideOutFoldParts = new List<SlideOutFoldPart>(12);
        public readonly List<MeshRenderer> TurretRenderers = new List<MeshRenderer>(20);
        public readonly List<MeshRenderer> TurretBaseRenderers = new List<MeshRenderer>(8);
        public readonly List<MeshRenderer> TurretSeatRenderers = new List<MeshRenderer>(8);
        public readonly List<MeshRenderer> TurretUpperRenderers = new List<MeshRenderer>(16);
        public GameObject TurretRootGo;
        public Transform TurretYawTf;
        public Transform TurretBarrelLeftTf;
        public Transform TurretBarrelRightTf;
        public Vector3 TurretBarrelLeftBasePos;
        public Vector3 TurretBarrelRightBasePos;
        public MeshRenderer TurretMuzzleFlashL;
        public MeshRenderer TurretMuzzleFlashR;
        public Vector3 TurretMuzzleLocalLeftU = new Vector3(0f, 0f, 1.15f);
        public Vector3 TurretMuzzleLocalRightU = new Vector3(0f, 0f, 1.15f);
        public Vector3 TurretMountBp;
        public Material TurretMat;
        public Material TurretFlashMat;
        public Material InteriorWallMat;
        public Material InteriorFloorMat;
        public Material InteriorPaintOverlayMat;
        public readonly List<MeshRenderer> InteriorWallRenderers = new List<MeshRenderer>(16);
        public readonly List<MeshRenderer> InteriorFloorRenderers = new List<MeshRenderer>(6);
        public readonly List<MeshRenderer> InteriorWallPaintRenderers = new List<MeshRenderer>(16);
        public readonly List<MeshRenderer> InteriorFloorPaintRenderers = new List<MeshRenderer>(6);
        public bool InteriorWallActive;
        public bool InteriorFloorActive;
        public bool InteriorPaintOverlayActive;
        private Texture2D _lastInteriorPaintOverlayTex;
        public float ModelScale = 1f;
        private float _currentSteerDeg;
        private bool _roofCurrentlyHidden;
        private float _lastSlideOutProgress;

        public void SyncUpgrades(RvPersistentRecord rec)
        {
            if (rec == null) return;
            foreach (var kv in UpgradeNodes)
            {
                bool active = rec.GetUpgrade(kv.Key);
                var list = kv.Value;
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    var go = list[i];
                    if (go != null && go.activeSelf != active)
                        go.SetActive(active);
                }
            }
        }

        public void SetRoofOpen(bool openCabinRoof, bool hideMainSolarAndRailingsForView)
        {
            _roofCurrentlyHidden = openCabinRoof;
            for (int i = 0; i < RoofCoverObjects.Count; i++)
            {
                var go = RoofCoverObjects[i];
                if (go != null)
                {
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr != null && mr.enabled != !openCabinRoof)
                        mr.enabled = !openCabinRoof;
                }
            }
            for (int i = 0; i < SlideOutFoldParts.Count; i++)
            {
                var p = SlideOutFoldParts[i];
                if (p?.Go == null || !p.IsRoofPart) continue;
                float sx = Mathf.Clamp(_lastSlideOutProgress, 0.02f, 1f);
                if (p.Tf != null)
                {
                    p.Tf.localScale = new Vector3(sx, 1f, 1f);
                    p.Tf.localPosition = new Vector3(
                        p.BaseLocalPos.x + (p.OuterPivotUnityX - p.BaseLocalPos.x) * (1f - sx),
                        p.BaseLocalPos.y,
                        p.BaseLocalPos.z);
                }
                bool visible = _lastSlideOutProgress > 0.02f && !openCabinRoof;
                if (p.Go.activeSelf != visible) p.Go.SetActive(visible);
                var mr = p.Go.GetComponent<MeshRenderer>();
                if (mr != null && mr.enabled != visible) mr.enabled = visible;
            }

            if (UpgradeNodes.TryGetValue(RvUpgradeSlot.SolarArray, out var solarList))
            {
                for (int i = 0; i < solarList.Count; i++)
                {
                    var go = solarList[i];
                    if (go != null)
                    {
                        var mr = go.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = !hideMainSolarAndRailingsForView;
                    }
                }
            }

            if (UpgradeNodes.TryGetValue(RvUpgradeSlot.RoofRailings, out var railList))
            {
                for (int i = 0; i < railList.Count; i++)
                {
                    var go = railList[i];
                    if (go != null)
                    {
                        var mr = go.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = !hideMainSolarAndRailingsForView;
                    }
                }
            }

            if (TurretRenderers.Count > 0)
            {
                for (int i = 0; i < TurretRenderers.Count; i++)
                {
                    var mr = TurretRenderers[i];
                    if (mr == null) continue;
                    if (mr == TurretMuzzleFlashL || mr == TurretMuzzleFlashR)
                    {
                        if (hideMainSolarAndRailingsForView) mr.enabled = false;
                        continue;
                    }
                    if (mr.enabled != !hideMainSolarAndRailingsForView)
                        mr.enabled = !hideMainSolarAndRailingsForView;
                }
            }
        }

        public void SetTurretLocalYawAndRecoil(float localYawDeg, float recoilLeft, float recoilRight, bool flashL, bool flashR)
        {
            if (TurretYawTf != null)
                TurretYawTf.localRotation = Quaternion.AngleAxis(localYawDeg, Vector3.up);
            if (TurretBarrelLeftTf != null)
                TurretBarrelLeftTf.localPosition = TurretBarrelLeftBasePos + new Vector3(0f, 0f, -Mathf.Clamp(recoilLeft, 0f, 0.22f));
            if (TurretBarrelRightTf != null)
                TurretBarrelRightTf.localPosition = TurretBarrelRightBasePos + new Vector3(0f, 0f, -Mathf.Clamp(recoilRight, 0f, 0.22f));
            if (TurretMuzzleFlashL != null) TurretMuzzleFlashL.enabled = flashL;
            if (TurretMuzzleFlashR != null) TurretMuzzleFlashR.enabled = flashR;
        }

        public void SetDoorOpenAngle(float deg)
        {
            if (DoorNodeTf != null)
                DoorNodeTf.localRotation = Quaternion.AngleAxis(deg, Vector3.up);
        }

        public void SetSlideOutProgress(float t01)
        {
            if (CabinMeta == null || !CabinMeta.HasSlideOut) return;
            float clamped = Mathf.Clamp01(t01);
            _lastSlideOutProgress = clamped;
            float dx = CabinMeta.SlideOutTravelX * clamped;
            if (SlideOutLeftTf != null)
                SlideOutLeftTf.localPosition = new Vector3(-dx, 0f, 0f);
            if (SlideOutRightTf != null)
                SlideOutRightTf.localPosition = new Vector3(+dx, 0f, 0f);
            if (JacksExtTf != null)
                JacksExtTf.localPosition = new Vector3(0f, CabinMeta.JacksDropZ * clamped, 0f);

            for (int i = 0; i < SlideOutFoldParts.Count; i++)
            {
                var p = SlideOutFoldParts[i];
                if (p?.Go == null || p.Tf == null) continue;
                if (clamped > 0.02f)
                {
                    float sx = Mathf.Clamp(clamped, 0.02f, 1f);
                    p.Tf.localScale = new Vector3(sx, 1f, 1f);
                    p.Tf.localPosition = new Vector3(
                        p.BaseLocalPos.x + (p.OuterPivotUnityX - p.BaseLocalPos.x) * (1f - sx),
                        p.BaseLocalPos.y,
                        p.BaseLocalPos.z);
                }
                bool visible = clamped > 0.02f && !(p.IsRoofPart && _roofCurrentlyHidden);
                if (p.Go.activeSelf != visible) p.Go.SetActive(visible);
                if (p.IsRoofPart)
                {
                    var mr = p.Go.GetComponent<MeshRenderer>();
                    if (mr != null && mr.enabled != visible) mr.enabled = visible;
                }
            }
        }

        private void ApplySharedMaterial(Material targetMat)
        {
            if (targetMat == null) return;
            for (int i = 0; i < AllRenderers.Count; i++)
            {
                var mr = AllRenderers[i];
                if (mr == null || TurretRenderers.Contains(mr) ||
                    InteriorWallRenderers.Contains(mr) || InteriorFloorRenderers.Contains(mr) ||
                    InteriorWallPaintRenderers.Contains(mr) || InteriorFloorPaintRenderers.Contains(mr)) continue;
                if (mr.sharedMaterial != targetMat)
                    mr.sharedMaterial = targetMat;
            }
        }

        public void ApplyInteriorSurfaces(Texture2D wallTex, float wallTile, Texture2D floorTex, float floorTile)
        {
            if (wallTex != null)
            {
                if (InteriorWallMat == null)
                {
                    InteriorWallMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(wallTex, BaseMat);
                    InteriorWallMat.name = "ZedRV3DIntWallMat";
                }
                Rv3DMeshBuilder.ApplySurfaceMaterialParams(InteriorWallMat, wallTex, RvInteriorSurfaces.ClampTile(wallTile, false));
                for (int i = 0; i < InteriorWallRenderers.Count; i++)
                {
                    var mr = InteriorWallRenderers[i];
                    if (mr == null) continue;
                    if (mr.sharedMaterial != InteriorWallMat) mr.sharedMaterial = InteriorWallMat;
                    if (mr.gameObject != null && !mr.gameObject.activeSelf) mr.gameObject.SetActive(true);
                }
                InteriorWallActive = true;
            }
            else
            {
                for (int i = 0; i < InteriorWallRenderers.Count; i++)
                {
                    var mr = InteriorWallRenderers[i];
                    if (mr?.gameObject != null && mr.gameObject.activeSelf) mr.gameObject.SetActive(false);
                }
                InteriorWallActive = false;
            }

            if (floorTex != null)
            {
                if (InteriorFloorMat == null)
                {
                    InteriorFloorMat = Rv3DMeshBuilder.CreateBaseUnlitMaterial(floorTex, BaseMat);
                    InteriorFloorMat.name = "ZedRV3DIntFloorMat";
                }
                Rv3DMeshBuilder.ApplySurfaceMaterialParams(InteriorFloorMat, floorTex, RvInteriorSurfaces.ClampTile(floorTile, true));
                for (int i = 0; i < InteriorFloorRenderers.Count; i++)
                {
                    var mr = InteriorFloorRenderers[i];
                    if (mr == null) continue;
                    if (mr.sharedMaterial != InteriorFloorMat) mr.sharedMaterial = InteriorFloorMat;
                    if (mr.gameObject != null && !mr.gameObject.activeSelf) mr.gameObject.SetActive(true);
                }
                InteriorFloorActive = true;
            }
            else
            {
                for (int i = 0; i < InteriorFloorRenderers.Count; i++)
                {
                    var mr = InteriorFloorRenderers[i];
                    if (mr?.gameObject != null && mr.gameObject.activeSelf) mr.gameObject.SetActive(false);
                }
                InteriorFloorActive = false;
            }

            ApplyInteriorPaintOverlay(_lastInteriorPaintOverlayTex);
        }

        public void ApplyInteriorPaintOverlay(Texture2D diyOverlayTex)
        {
            _lastInteriorPaintOverlayTex = diyOverlayTex;
            bool showWallPaint = InteriorWallActive && diyOverlayTex != null;
            bool showFloorPaint = InteriorFloorActive && diyOverlayTex != null;
            InteriorPaintOverlayActive = showWallPaint || showFloorPaint;

            if (InteriorPaintOverlayActive)
            {
                if (InteriorPaintOverlayMat == null)
                    InteriorPaintOverlayMat = Rv3DMeshBuilder.CreateInteriorPaintOverlayMaterial(diyOverlayTex);
                if (InteriorPaintOverlayMat != null)
                {
                    if (InteriorPaintOverlayMat.mainTexture != diyOverlayTex)
                        InteriorPaintOverlayMat.mainTexture = diyOverlayTex;
                    if (InteriorPaintOverlayMat.HasProperty("_MainTex"))
                        InteriorPaintOverlayMat.SetTexture("_MainTex", diyOverlayTex);
                    if (InteriorPaintOverlayMat.HasProperty("_BaseMap"))
                        InteriorPaintOverlayMat.SetTexture("_BaseMap", diyOverlayTex);
                }
            }

            for (int i = 0; i < InteriorWallPaintRenderers.Count; i++)
            {
                var mr = InteriorWallPaintRenderers[i];
                if (mr == null) continue;
                if (showWallPaint && InteriorPaintOverlayMat != null && mr.sharedMaterial != InteriorPaintOverlayMat)
                    mr.sharedMaterial = InteriorPaintOverlayMat;
                if (mr.gameObject != null && mr.gameObject.activeSelf != showWallPaint)
                    mr.gameObject.SetActive(showWallPaint);
            }

            for (int i = 0; i < InteriorFloorPaintRenderers.Count; i++)
            {
                var mr = InteriorFloorPaintRenderers[i];
                if (mr == null) continue;
                if (showFloorPaint && InteriorPaintOverlayMat != null && mr.sharedMaterial != InteriorPaintOverlayMat)
                    mr.sharedMaterial = InteriorPaintOverlayMat;
                if (mr.gameObject != null && mr.gameObject.activeSelf != showFloorPaint)
                    mr.gameObject.SetActive(showFloorPaint);
            }
        }

        public void ApplyDirectAtlasTexture(Texture2D atlas)
        {
            if (atlas == null) return;

            if (BaseMat != null)
            {
                if (BaseMat.mainTexture != atlas) BaseMat.mainTexture = atlas;
                if (BaseMat.HasProperty("_MainTex")) BaseMat.SetTexture("_MainTex", atlas);
                if (BaseMat.HasProperty("_BaseMap")) BaseMat.SetTexture("_BaseMap", atlas);
            }

            if (PaintedMat != null)
            {
                if (PaintedMat.HasProperty("_MainTex") && PaintedMat.mainTexture != atlas) PaintedMat.mainTexture = atlas;
                if (PaintedMat.HasProperty("_MainTexture")) PaintedMat.SetTexture("_MainTexture", atlas);
                if (PaintedMat.HasProperty("_DamageTexture")) PaintedMat.SetTexture("_DamageTexture", atlas);
                if (PaintedMat.HasProperty("_MainTex")) PaintedMat.SetTexture("_MainTex", atlas);
                if (PaintedMat.HasProperty("_BaseMap")) PaintedMat.SetTexture("_BaseMap", atlas);
            }
        }

        public void ApplyPaint(RvKind kind, string paintId, bool headlightsOn = false)
        {
            Texture2D atlas = Rv3DMeshBuilder.GetVehicleTexture(kind, paintId, headlightsOn);
            ApplyDirectAtlasTexture(atlas);
        }

        public void ApplyDirectTurretTexture(Texture2D tex)
        {
            if (tex == null || TurretMat == null) return;
            if (TurretMat.mainTexture != tex) TurretMat.mainTexture = tex;
            if (TurretMat.HasProperty("_MainTex")) TurretMat.SetTexture("_MainTex", tex);
            if (TurretMat.HasProperty("_BaseMap")) TurretMat.SetTexture("_BaseMap", tex);
        }

        public void SetOfficialPaintEnabled(
            bool enabled,
            Texture2D paintLayerTex,
            Matrix4x4 rvToModel,
            float regionSize,
            Vector4 regionCenter)
        {
            if (enabled && PaintedMat != null && paintLayerTex != null)
            {
                if (PaintedMat.HasProperty("_PaintEnabled"))
                    PaintedMat.SetFloat("_PaintEnabled", 1f);
                if (PaintedMat.HasProperty("_SprayPaintTexture"))
                    PaintedMat.SetTexture("_SprayPaintTexture", paintLayerTex);
                if (PaintedMat.HasProperty("_BodyToModelMatrix"))
                    PaintedMat.SetMatrix("_BodyToModelMatrix", rvToModel);
                if (PaintedMat.HasProperty("_PaintRegionSize"))
                    PaintedMat.SetFloat("_PaintRegionSize", Mathf.Max(0.5f, regionSize));
                if (PaintedMat.HasProperty("_PaintRegionCenter"))
                    PaintedMat.SetVector("_PaintRegionCenter", regionCenter);

                OfficialPaintActive = true;
                ApplySharedMaterial(PaintedMat);
            }
            else
            {
                if (PaintedMat != null)
                {
                    if (PaintedMat.HasProperty("_PaintEnabled"))
                        PaintedMat.SetFloat("_PaintEnabled", 0f);
                    if (PaintedMat.HasProperty("_SprayPaintTexture") && VehiclePaintRenderer.clearTexture != null)
                        PaintedMat.SetTexture("_SprayPaintTexture", VehiclePaintRenderer.clearTexture);
                }

                OfficialPaintActive = false;
                ApplySharedMaterial(BaseMat);
            }
        }

        public void TemporarilySuspendOfficialPaint(out float prevEnabled, out Texture prevLayerTex)
        {
            prevEnabled = OfficialPaintActive ? 1f : 0f;
            prevLayerTex = null;
            try
            {
                if (PaintedMat != null && PaintedMat.HasProperty("_SprayPaintTexture"))
                    prevLayerTex = PaintedMat.GetTexture("_SprayPaintTexture");
                OfficialPaintActive = false;
                ApplySharedMaterial(BaseMat);
            }
            catch { }
        }

        public void RestoreOfficialPaint(float prevEnabled, Texture prevLayerTex)
        {
            try
            {
                if (prevEnabled > 0.5f && PaintedMat != null)
                {
                    if (PaintedMat.HasProperty("_PaintEnabled"))
                        PaintedMat.SetFloat("_PaintEnabled", 1f);
                    if (PaintedMat.HasProperty("_SprayPaintTexture"))
                    {
                        Texture t = prevLayerTex != null ? prevLayerTex : (Texture)VehiclePaintRenderer.clearTexture;
                        if (t != null) PaintedMat.SetTexture("_SprayPaintTexture", t);
                    }
                    OfficialPaintActive = true;
                    ApplySharedMaterial(PaintedMat);
                }
                else
                {
                    OfficialPaintActive = false;
                    ApplySharedMaterial(BaseMat);
                }
            }
            catch { }
        }

        public bool UpdateWheels(float signedForwardDist, float steerNormalized, float maxSteerDeg, float dt)
        {
            if (WheelNodes.Count == 0) return false;

            float targetSteer = Mathf.Clamp(steerNormalized, -1f, 1f) * maxSteerDeg;
            float nextSteer = Mathf.MoveTowards(_currentSteerDeg, targetSteer, 240f * Mathf.Max(0.001f, dt));
            bool steerChanged = Mathf.Abs(nextSteer - _currentSteerDeg) > 1e-4f;
            bool rolled = Mathf.Abs(signedForwardDist) > 1e-4f;
            if (!steerChanged && !rolled) return false;

            _currentSteerDeg = nextSteer;
            Quaternion steerQ = Quaternion.AngleAxis(_currentSteerDeg, Vector3.up);

            for (int i = 0; i < WheelNodes.Count; i++)
            {
                var w = WheelNodes[i];
                if (w == null || w.Tf == null) continue;
                if (rolled)
                {
                    float worldRadius = Mathf.Max(0.15f, w.Radius * 1.18f);
                    w.SpinDeg = Mathf.Repeat(w.SpinDeg + (signedForwardDist / worldRadius) * Mathf.Rad2Deg, 360f);
                }
                Quaternion spinQ = Quaternion.AngleAxis(w.SpinDeg, Vector3.right);
                w.Tf.localRotation = w.Steerable ? (steerQ * spinQ) : spinQ;
            }

            return true;
        }

        public void EnsureMaterialsValid(RvKind kind)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            if (TurretMat == null)
            {
                TurretMat = Rv3DMeshBuilder.CreateInstanceTurretMaterial(isHeavy, BaseMat);
            }
            if (TurretFlashMat == null)
            {
                TurretFlashMat = Rv3DMeshBuilder.CreateInstanceTurretFlashMaterial(BaseMat);
            }

            if (TurretMat != null || TurretFlashMat != null)
            {
                for (int i = 0; i < TurretRenderers.Count; i++)
                {
                    var mr = TurretRenderers[i];
                    if (mr == null) continue;
                    bool isFlash = (mr == TurretMuzzleFlashL || mr == TurretMuzzleFlashR);
                    Material want = isFlash ? TurretFlashMat : TurretMat;
                    if (want != null && mr.sharedMaterial != want)
                        mr.sharedMaterial = want;
                }
            }

            Material bodyWant = Mat;
            if (bodyWant != null)
            {
                for (int i = 0; i < AllRenderers.Count; i++)
                {
                    var mr = AllRenderers[i];
                    if (mr == null || TurretRenderers.Contains(mr) ||
                        InteriorWallRenderers.Contains(mr) || InteriorFloorRenderers.Contains(mr) ||
                        InteriorWallPaintRenderers.Contains(mr) || InteriorFloorPaintRenderers.Contains(mr)) continue;
                    if (mr.sharedMaterial == null)
                        mr.sharedMaterial = bodyWant;
                }
            }
            if (InteriorWallActive && InteriorWallMat != null)
            {
                for (int i = 0; i < InteriorWallRenderers.Count; i++)
                {
                    var mr = InteriorWallRenderers[i];
                    if (mr != null && mr.sharedMaterial != InteriorWallMat) mr.sharedMaterial = InteriorWallMat;
                }
            }
            if (InteriorFloorActive && InteriorFloorMat != null)
            {
                for (int i = 0; i < InteriorFloorRenderers.Count; i++)
                {
                    var mr = InteriorFloorRenderers[i];
                    if (mr != null && mr.sharedMaterial != InteriorFloorMat) mr.sharedMaterial = InteriorFloorMat;
                }
            }
            if (InteriorPaintOverlayActive && InteriorPaintOverlayMat != null)
            {
                for (int i = 0; i < InteriorWallPaintRenderers.Count; i++)
                {
                    var mr = InteriorWallPaintRenderers[i];
                    if (mr != null && mr.sharedMaterial != InteriorPaintOverlayMat) mr.sharedMaterial = InteriorPaintOverlayMat;
                }
                for (int i = 0; i < InteriorFloorPaintRenderers.Count; i++)
                {
                    var mr = InteriorFloorPaintRenderers[i];
                    if (mr != null && mr.sharedMaterial != InteriorPaintOverlayMat) mr.sharedMaterial = InteriorPaintOverlayMat;
                }
            }
        }

        public void Dispose()
        {
            try { if (RootGo != null) UnityEngine.Object.Destroy(RootGo); } catch { }
            try { if (BaseMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(BaseMat)) UnityEngine.Object.Destroy(BaseMat); } catch { }
            try { if (PaintedMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(PaintedMat)) UnityEngine.Object.Destroy(PaintedMat); } catch { }
            try { if (TurretMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(TurretMat)) UnityEngine.Object.Destroy(TurretMat); } catch { }
            try { if (TurretFlashMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(TurretFlashMat)) UnityEngine.Object.Destroy(TurretFlashMat); } catch { }
            try { if (InteriorWallMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(InteriorWallMat)) UnityEngine.Object.Destroy(InteriorWallMat); } catch { }
            try { if (InteriorFloorMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(InteriorFloorMat)) UnityEngine.Object.Destroy(InteriorFloorMat); } catch { }
            try { if (InteriorPaintOverlayMat != null && !Rv3DMeshBuilder.IsSharedStaticMaterial(InteriorPaintOverlayMat)) UnityEngine.Object.Destroy(InteriorPaintOverlayMat); } catch { }
            try { if (FallbackTex != null) UnityEngine.Object.Destroy(FallbackTex); } catch { }
            AllRenderers.Clear();
            UpgradeNodes.Clear();
            WheelNodes.Clear();
            RoofCoverObjects.Clear();
            CabinWallRenderers.Clear();
            RoofDeckRenderers.Clear();
            CabRenderers.Clear();
            SlideOutFoldParts.Clear();
            TurretRenderers.Clear();
            InteriorWallRenderers.Clear();
            InteriorFloorRenderers.Clear();
            InteriorWallPaintRenderers.Clear();
            InteriorFloorPaintRenderers.Clear();
            InteriorWallMat = null;
            InteriorFloorMat = null;
            InteriorPaintOverlayMat = null;
            InteriorWallActive = false;
            InteriorFloorActive = false;
            InteriorPaintOverlayActive = false;
            _lastInteriorPaintOverlayTex = null;
            TurretRootGo = null;
            TurretYawTf = null;
            TurretBarrelLeftTf = null;
            TurretBarrelRightTf = null;
            TurretMuzzleFlashL = null;
            TurretMuzzleFlashR = null;
            TurretMat = null;
            TurretFlashMat = null;
            DoorNodeTf = null;
            SlideOutLeftTf = null;
            SlideOutRightTf = null;
            JacksExtTf = null;
            FurnitureRootTf = null;
            RoofDeckFurnitureRootTf = null;
        }
    }

    internal static class Rv3DMeshBuilder
    {
        internal const float LIGHT_3D_SCALE = 1.76f;
        internal const float HEAVY_3D_SCALE = 1.94f;

        internal static float GetDrivingModelScale(RvKind kind)
            => kind == RvKind.HeavyExpandable ? HEAVY_3D_SCALE : LIGHT_3D_SCALE;

        private const int MatCount = 23;
        private const int AtlasWidth = 256;   // 16 brightness columns x 16px (row 7 = diagonal hazard bar)
        private const int AtlasHeight = 512;  // 32 material rows x 16px

        private static readonly Vector3 KeyLightDirBp = new Vector3(0.52f, -0.60f, 0.74f).normalized;
        private static readonly Vector3 RimLightDirBp = new Vector3(-0.62f, 0.48f, 0.45f).normalized;

        private sealed class RvBasePalette
        {
            public Color32[] Cols;
            public Color32 HazardB;
            public Color32 SpecTint;
        }

        internal sealed class RvHdModelBundle
        {
            public sealed class WheelMeta
            {
                public string NodeName;
                public bool Steerable;
                public float Radius;
            }

            public bool IsHeavy;
            public string ModelDir = "";
            public string DefaultOffFile = "";
            public string DefaultOnFile = "";
            public string PaintMaskFile = "";
            public bool PaintPixelsLoaded;
            public readonly Dictionary<string, Mesh> Nodes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            public readonly Dictionary<string, RvHdMeshCpuData> NodeCpuData = new Dictionary<string, RvHdMeshCpuData>(StringComparer.Ordinal);
            public readonly Dictionary<string, Mesh> InteriorWallMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            public readonly Dictionary<string, Mesh> InteriorFloorMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            public readonly Dictionary<string, Mesh> InteriorWallPaintMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            public readonly Dictionary<string, Mesh> InteriorFloorPaintMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            public readonly Dictionary<string, Vector3> NodePivotsUnity = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            public readonly Dictionary<string, WheelMeta> WheelMetas = new Dictionary<string, WheelMeta>(StringComparer.Ordinal);
            public RvCabinMeta CabinMeta = new RvCabinMeta();
            public Texture2D DefaultOffTex;
            public Texture2D DefaultOnTex;
            public Color32[] DefaultOffPixels;
            public Color32[] DefaultOnPixels;
            public Color32[] PaintMaskPixels;
            public FilterMode FilterMode = FilterMode.Bilinear;
            public int TexWidth;
            public int TexHeight;
        }

        internal sealed class RvHdTurretBundle
        {
            public Mesh BaseMesh;
            public RvHdMeshCpuData BaseCpu;
            public Vector3 BasePivotU;
            public Mesh SeatMesh;
            public RvHdMeshCpuData SeatCpu;
            public Vector3 SeatPivotU;
            public Mesh YawMesh;
            public RvHdMeshCpuData YawCpu;
            public Vector3 YawPivotU;
            public Mesh BarrelLMesh;
            public RvHdMeshCpuData BarrelLCpu;
            public Vector3 BarrelLPivotU;
            public Vector3 MuzzleLLocalU;
            public Mesh BarrelRMesh;
            public RvHdMeshCpuData BarrelRCpu;
            public Vector3 BarrelRPivotU;
            public Vector3 MuzzleRLocalU;
            public Texture2D TurretTex;
            public Color32[] DefaultPixels;
            public bool PixelsLoaded;
            public int TexWidth;
            public int TexHeight;
            public Material TurretMat;
        }

        private static bool _loaded;
        private static bool _hdLightLoaded;
        private static bool _hdHeavyLoaded;
        private static bool _hdFurnLoaded;
        private static bool _hdLightTurretLoaded;
        private static bool _hdHeavyTurretLoaded;
        private static string _furnRootDir = "";
        private static int _bgPreloadStarted;
        private static readonly ConcurrentDictionary<string, byte[]> _preloadedFileBytes = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private static RvHdModelBundle _lightHdBundle;
        private static RvHdModelBundle _heavyHdBundle;
        private static RvHdTurretBundle _lightHdTurret;
        private static RvHdTurretBundle _heavyHdTurret;
        private static Texture2D _furnAtlasTex;
        private static Material _furnOpaqueMat;
        private static Material _furnAdvBenchMat;
        private static Material _furnAdvKitchenMat;
        private static Texture2D _ghostWhiteTex;
        private static Material _furnGhostValidMat;
        private static Material _furnGhostInvalidMat;
        private static readonly Dictionary<string, Mesh> _furnMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Vector3> _furnPivotsUnity = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        private static readonly Dictionary<int, RvFurn3DSpec> _furnSpecsById = new Dictionary<int, RvFurn3DSpec>(16);
        private static readonly List<RvFurn3DSpec> _furnSpecsOrdered = new List<RvFurn3DSpec>(16);
        private static RvBasePalette _lightBasePal;
        private static RvBasePalette _heavyBasePal;
        private static Texture2D _lightAtlas;
        private static Texture2D _heavyAtlas;
        private static readonly Dictionary<string, Texture2D> _paintedAtlasCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Texture2D> _hdPaintedTexCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Mesh> _lightMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Mesh> _heavyMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);

        private static readonly HashSet<string> UpgradeNodeNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "bullbar", "spikes", "armor", "shutters", "shutters_door", "shutters_sl", "shutters_sr", "solar", "awning", "railings",
        };

        private static readonly KeyValuePair<RvUpgradeSlot, string>[] UpgradeNodeMap =
        {
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.Bullbar, "bullbar"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.FrontSpikes, "spikes"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.CompositeArmor, "armor"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.WindowShutters, "shutters"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.WindowShutters, "shutters_door"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.WindowShutters, "shutters_sl"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.WindowShutters, "shutters_sr"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.SolarArray, "solar"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.AwningKit, "awning"),
            new KeyValuePair<RvUpgradeSlot, string>(RvUpgradeSlot.RoofRailings, "railings"),
        };

        internal static void StartBackgroundAssetPreload(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return;
            if (Interlocked.CompareExchange(ref _bgPreloadStarted, 1, 0) != 0) return;
            Task.Run(() =>
            {
                try
                {
                    void PreloadDir(string dir, params string[] patterns)
                    {
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                        for (int p = 0; p < patterns.Length; p++)
                        {
                            string[] files;
                            try { files = Directory.GetFiles(dir, patterns[p]); }
                            catch { continue; }
                            for (int i = 0; i < files.Length; i++)
                            {
                                string f = files[i];
                                if (_preloadedFileBytes.ContainsKey(f)) continue;
                                try { _preloadedFileBytes.TryAdd(f, File.ReadAllBytes(f)); } catch { }
                            }
                        }
                    }

                    string hdRoot = FindHdRvDirectory(modDirectory);
                    if (!string.IsNullOrEmpty(hdRoot))
                    {
                        PreloadDir(Path.Combine(hdRoot, "rv_light"), "manifest.json", "*.tmesh", "tex_default_off.png");
                        PreloadDir(Path.Combine(hdRoot, "rv_heavy"), "manifest.json", "*.tmesh", "tex_default_off.png");
                    }
                    string fRoot = FindHdFurnitureDirectory(modDirectory);
                    if (!string.IsNullOrEmpty(fRoot))
                    {
                        PreloadDir(fRoot, "manifest.json", "tex_furn_atlas.png", "*.tmesh");
                    }
                    string tRoot = FindHdTurretsDirectory(modDirectory);
                    if (!string.IsNullOrEmpty(tRoot))
                    {
                        PreloadDir(tRoot, "manifest.json", "*.tmesh", "*.png");
                    }
                }
                catch { }
            });
        }

        private static byte[] ReadFileBytesFast(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (_preloadedFileBytes.TryRemove(path, out var cached) && cached != null)
                return cached;
            return File.ReadAllBytes(path);
        }

        internal static bool EnsureBlueprintLoadedForKind(bool isHeavy, string modDirectory)
        {
            EnsureHdModelLoaded(isHeavy, modDirectory);
            var target = isHeavy ? _heavyHdBundle : _lightHdBundle;
            if (target != null && target.Nodes.Count > 0)
            {
                return true;
            }
            return EnsureBlueprintLoaded(modDirectory);
        }

        internal static bool EnsureBlueprintLoaded(string modDirectory)
        {
            EnsureHdModelLoaded(false, modDirectory);
            EnsureHdModelLoaded(true, modDirectory);
            if (!_hdFurnLoaded) LoadHdFurnitureBundle(modDirectory);
            EnsureHdTurretLoaded(false, modDirectory);
            EnsureHdTurretLoaded(true, modDirectory);

            bool hasHdAll = (_lightHdBundle != null && _lightHdBundle.Nodes.Count > 0) &&
                            (_heavyHdBundle != null && _heavyHdBundle.Nodes.Count > 0);
            if (hasHdAll)
            {
                _loaded = true;
                return true;
            }

            if (_loaded && _lightMeshes.Count > 0 && _heavyMeshes.Count > 0)
                return true;

            try
            {
                string bpPath = FindBlueprintPath(modDirectory);
                if (string.IsNullOrEmpty(bpPath) || !File.Exists(bpPath))
                {
                    if (_lightHdBundle != null && _lightHdBundle.Nodes.Count > 0 &&
                        _heavyHdBundle != null && _heavyHdBundle.Nodes.Count > 0)
                    {
                        _loaded = true;
                        return true;
                    }
                    ZedRVPlugin.LogError("未找到 3D 房车蓝图文件 rv_3d_blueprint.json: " + (bpPath ?? "(null)"));
                    return false;
                }

                string json = File.ReadAllText(bpPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("palettes", out var palEl))
                {
                    if (palEl.TryGetProperty("light_vintage", out var lPal))
                    {
                        _lightBasePal = ParsePalette(lPal);
                        _lightAtlas = BuildAtlasFromPalette("ZedRV_Atlas_Light", _lightBasePal);
                    }
                    if (palEl.TryGetProperty("heavy_industrial", out var hPal))
                    {
                        _heavyBasePal = ParsePalette(hPal);
                        _heavyAtlas = BuildAtlasFromPalette("ZedRV_Atlas_Heavy", _heavyBasePal);
                    }
                }

                _lightMeshes.Clear();
                _heavyMeshes.Clear();

                if (root.TryGetProperty("models", out var modelsEl))
                {
                    if (modelsEl.TryGetProperty("light", out var lMod) && lMod.TryGetProperty("parts", out var lParts))
                        LoadPartsDict("light", lParts, _lightMeshes);
                    if (modelsEl.TryGetProperty("heavy", out var hMod) && hMod.TryGetProperty("parts", out var hParts))
                        LoadPartsDict("heavy", hParts, _heavyMeshes);
                }

                bool hasLegacy = _lightMeshes.Count > 0 && _heavyMeshes.Count > 0;
                bool hasHd = (_lightHdBundle != null && _lightHdBundle.Nodes.Count > 0) &&
                             (_heavyHdBundle != null && _heavyHdBundle.Nodes.Count > 0);
                _loaded = hasLegacy || hasHd;
                ZedRVPlugin.LogInfo($"已加载 3D 房车蓝图: legacy(light={_lightMeshes.Count}, heavy={_heavyMeshes.Count}), hd={hasHd}");
                return _loaded;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("加载 3D 房车蓝图失败: " + ex);
                bool hasHd = (_lightHdBundle != null && _lightHdBundle.Nodes.Count > 0) &&
                             (_heavyHdBundle != null && _heavyHdBundle.Nodes.Count > 0);
                if (hasHd)
                {
                    _loaded = true;
                    return true;
                }
                return false;
            }
        }

        private static string FindBlueprintPath(string modDirectory)
        {
            if (!string.IsNullOrEmpty(modDirectory))
            {
                string p1 = Path.Combine(modDirectory, "assets", "rv_3d_blueprint.json");
                if (File.Exists(p1)) return p1;

                string p2 = Path.Combine(modDirectory, "..", "..", "ZedModKit", "tools", "RvPreviewStudio", "rv_3d_blueprint.json");
                if (File.Exists(p2)) return p2;
            }
            return null;
        }

        private static void LoadPartsDict(string modelKey, JsonElement partsEl, Dictionary<string, Mesh> target)
        {
            foreach (var prop in partsEl.EnumerateObject())
            {
                Mesh m = BuildPartMesh(modelKey, prop.Name, prop.Value);
                if (m != null) target[prop.Name] = m;
            }
        }

        internal static Vector3 MapPointBpToUnity(Vector3 bp)
        {
            // Exact ZedTitanMech coordinate mapping: bp(+X=Left,-Y=Forward,+Z=Up) -> Unity(+X=Right,+Y=Up,+Z=Forward)
            return new Vector3(-bp.x, bp.z, -bp.y);
        }

        internal static Vector3 MapPointUnityToBp(Vector3 u)
        {
            return new Vector3(-u.x, -u.z, u.y);
        }

        private static bool IsEmissiveMat(int matId)
        {
            return matId == 8 || matId == 9 || matId == 10 || matId == 13 ||
                   matId == 15 || matId == 16 || matId == 17 || matId == 18;
        }

        private static float ComputeFacetShadeUnit(int matId, Vector3 bpNorm)
        {
            if (IsEmissiveMat(matId)) return 1.0f;
            float ndotl = Mathf.Clamp01(Vector3.Dot(bpNorm, KeyLightDirBp));
            float ndotrim = Mathf.Clamp01(Vector3.Dot(bpNorm, RimLightDirBp));
            float hemi = 0.5f + 0.5f * bpNorm.z;
            return Mathf.Clamp01(0.24f * hemi + 0.54f * ndotl + 0.22f * ndotrim);
        }

        private static Mesh BuildPartMesh(string modelKey, string nodeName, JsonElement smEl)
        {
            var vertsEl = smEl.GetProperty("verts");
            var trisEl = smEl.GetProperty("tris");
            var matsEl = smEl.GetProperty("mats");

            int rawVCount = vertsEl.GetArrayLength();
            if (rawVCount <= 0) return null;

            var bpVerts = new Vector3[rawVCount];
            int vi = 0;
            foreach (var vItem in vertsEl.EnumerateArray())
            {
                bpVerts[vi++] = new Vector3(vItem[0].GetSingle(), vItem[1].GetSingle(), vItem[2].GetSingle());
            }

            int triCount = trisEl.GetArrayLength();
            if (triCount <= 0) return null;

            int outVCount = triCount * 3;
            var outVerts = new Vector3[outVCount];
            var outNormals = new Vector3[outVCount];
            var outUvs = new Vector2[outVCount];
            var outTris = new int[outVCount];

            int ti = 0;
            using var triEnum = trisEl.EnumerateArray();
            using var matEnum = matsEl.EnumerateArray();
            while (triEnum.MoveNext() && matEnum.MoveNext())
            {
                var tArr = triEnum.Current;
                int i0 = tArr[0].GetInt32();
                int i1 = tArr[1].GetInt32();
                int i2 = tArr[2].GetInt32();
                int matId = Mathf.Clamp(matEnum.Current.GetInt32(), 0, MatCount - 1);

                Vector3 bp0 = bpVerts[i0];
                Vector3 bp1 = bpVerts[i1];
                Vector3 bp2 = bpVerts[i2];

                Vector3 bpNorm = Vector3.Cross(bp1 - bp0, bp2 - bp0);
                if (bpNorm.sqrMagnitude > 1e-10f) bpNorm.Normalize();
                else bpNorm = Vector3.forward;

                // Reverse winding [i0, i2, i1] because det(MapPointBpToUnity) = -1 -> strictly outward CW in Unity!
                Vector3 un0 = MapPointBpToUnity(bp0);
                Vector3 un1 = MapPointBpToUnity(bp2);
                Vector3 un2 = MapPointBpToUnity(bp1);

                Vector3 uNorm = Vector3.Cross(un1 - un0, un2 - un0);
                if (uNorm.sqrMagnitude > 1e-10f) uNorm.Normalize();
                else uNorm = Vector3.up;

                int baseIdx = ti * 3;
                outVerts[baseIdx] = un0;
                outVerts[baseIdx + 1] = un1;
                outVerts[baseIdx + 2] = un2;

                outNormals[baseIdx] = uNorm;
                outNormals[baseIdx + 1] = uNorm;
                outNormals[baseIdx + 2] = uNorm;

                outTris[baseIdx] = baseIdx;
                outTris[baseIdx + 1] = baseIdx + 1;
                outTris[baseIdx + 2] = baseIdx + 2;

                float vCenter = (matId * 16f + 8f) / AtlasHeight;
                if (matId == 7) // MAT_HAZARD continuous 45-deg diagonal band
                {
                    float uA = 0.5f + (bp0.x + bp0.y + bp0.z) * 0.24f;
                    float uB = 0.5f + (bp2.x + bp2.y + bp2.z) * 0.24f;
                    float uC = 0.5f + (bp1.x + bp1.y + bp1.z) * 0.24f;
                    outUvs[baseIdx] = new Vector2(Mathf.Clamp(uA, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 1] = new Vector2(Mathf.Clamp(uB, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 2] = new Vector2(Mathf.Clamp(uC, 0.03f, 0.97f), vCenter);
                }
                else
                {
                    float shade = ComputeFacetShadeUnit(matId, bpNorm);
                    int col = Mathf.Clamp(Mathf.RoundToInt(shade * 15f), 0, 15);
                    float uCenter = (col * 16f + 8f) / AtlasWidth;
                    var uvConst = new Vector2(uCenter, vCenter);
                    outUvs[baseIdx] = uvConst;
                    outUvs[baseIdx + 1] = uvConst;
                    outUvs[baseIdx + 2] = uvConst;
                }

                ti++;
            }

            var mesh = new Mesh();
            mesh.name = $"ZedRVMesh_{modelKey}_{nodeName}";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)outVerts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)outNormals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)outUvs);
            mesh.SetTriangles((Il2CppStructArray<int>)outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Color32 ReadRgb(JsonElement el, string key, Color32 def)
        {
            if (!el.TryGetProperty(key, out var cEl) || cEl.GetArrayLength() < 3) return def;
            return new Color32((byte)cEl[0].GetInt32(), (byte)cEl[1].GetInt32(), (byte)cEl[2].GetInt32(), 255);
        }

        private static RvBasePalette ParsePalette(JsonElement palEl)
        {
            var cols = new Color32[MatCount];
            cols[0] = ReadRgb(palEl, "armor_main", new Color32(180, 174, 158, 255));
            cols[1] = ReadRgb(palEl, "armor_light", new Color32(210, 204, 188, 255));
            cols[2] = ReadRgb(palEl, "armor_dark", new Color32(118, 112, 98, 255));
            cols[3] = ReadRgb(palEl, "frame", new Color32(48, 52, 58, 255));
            cols[4] = ReadRgb(palEl, "chrome", new Color32(176, 184, 194, 255));
            cols[5] = ReadRgb(palEl, "brass", new Color32(148, 98, 58, 255));
            cols[6] = ReadRgb(palEl, "trim", new Color32(206, 146, 56, 255));
            cols[7] = ReadRgb(palEl, "hazard_a", new Color32(214, 152, 42, 255));
            var hazardB = ReadRgb(palEl, "hazard_b", new Color32(28, 30, 34, 255));
            cols[8] = ReadRgb(palEl, "glow_visor", new Color32(250, 180, 52, 255));
            cols[9] = ReadRgb(palEl, "glow_lamp", new Color32(255, 242, 178, 255));
            cols[10] = ReadRgb(palEl, "glow_core", new Color32(68, 214, 244, 255));
            cols[11] = ReadRgb(palEl, "rocket_tip", new Color32(208, 48, 44, 255));
            cols[12] = ReadRgb(palEl, "bore", new Color32(26, 28, 32, 255));
            cols[13] = new Color32(255, 206, 72, 255);
            cols[14] = ReadRgb(palEl, "skin", new Color32(210, 166, 132, 255));
            cols[15] = ReadRgb(palEl, "energy_cyan", new Color32(68, 228, 255, 255));
            cols[16] = ReadRgb(palEl, "acid_green", new Color32(146, 244, 54, 255));
            cols[17] = ReadRgb(palEl, "plasma_orange", new Color32(255, 118, 34, 255));
            cols[18] = ReadRgb(palEl, "shield_cyan", new Color32(96, 232, 255, 255));
            cols[19] = ReadRgb(palEl, "concrete", new Color32(64, 82, 96, 255));
            cols[20] = ReadRgb(palEl, "tank_green", new Color32(104, 120, 90, 255));
            cols[21] = ReadRgb(palEl, "tank_red", new Color32(36, 52, 76, 255));
            cols[22] = ReadRgb(palEl, "white_armor", new Color32(236, 234, 224, 255));
            var specTint = ReadRgb(palEl, "spec_tint", new Color32(228, 232, 238, 255));

            return new RvBasePalette
            {
                Cols = cols,
                HazardB = hazardB,
                SpecTint = specTint,
            };
        }

        private static Texture2D BuildAtlasFromPalette(string texName, RvBasePalette pal)
        {
            var cols = pal.Cols;
            var hazardB = pal.HazardB;
            var specTint = pal.SpecTint;

            var pixels = new Color32[AtlasWidth * AtlasHeight];
            var bgFill = new Color32(32, 34, 38, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bgFill;

            for (int matId = 0; matId < MatCount; matId++)
            {
                int y0 = matId * 16;
                int y1 = y0 + 16;

                if (matId == 7)
                {
                    for (int x = 0; x < AtlasWidth; x++)
                    {
                        bool useA = ((x / 8) % 2) == 0;
                        Color32 c = useA ? cols[7] : hazardB;
                        for (int y = y0; y < y1; y++)
                            pixels[y * AtlasWidth + x] = c;
                    }
                    continue;
                }

                bool isEmissive = IsEmissiveMat(matId);
                Color32 src = cols[matId];
                for (int col = 0; col < 16; col++)
                {
                    float u = col / 15f;
                    float mul = isEmissive ? 1.0f : (0.46f + 0.68f * u);
                    float spec = (!isEmissive && (matId == 4 || matId == 5 || matId == 6))
                        ? Mathf.Pow(u, 6f) * 36f
                        : Mathf.Pow(u, 8f) * 12f;

                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(src.r * mul + specTint.r * (spec / 255f)), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(src.g * mul + specTint.g * (spec / 255f)), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(src.b * mul + specTint.b * (spec / 255f)), 0, 255);
                    var cellCol = new Color32(r, g, b, 255);

                    int x0 = col * 16;
                    for (int y = y0; y < y1; y++)
                    {
                        int rowStart = y * AtlasWidth + x0;
                        for (int px = 0; px < 16; px++)
                            pixels[rowStart + px] = cellCol;
                    }
                }
            }

            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false);
            tex.name = texName;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);
            return tex;
        }

        internal static RvHdModelBundle GetHdModelBundle(RvKind kind, bool requirePaintPixels = true)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            EnsureHdModelLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            var bundle = isHeavy ? _heavyHdBundle : _lightHdBundle;
            if (requirePaintPixels && bundle != null)
                EnsureBundlePaintPixelsLoaded(bundle);
            return bundle;
        }

        internal static RvHdTurretBundle GetHdTurretBundle(RvKind kind, bool requirePaintPixels = true)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            EnsureHdTurretLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            var tb = isHeavy ? _heavyHdTurret : _lightHdTurret;
            if (requirePaintPixels && tb != null)
                EnsureTurretPaintPixelsLoaded(tb);
            return tb;
        }

        internal static bool TryGetHdTurretStudioParts(
            RvKind kind,
            out RvHdTurretBundle turretBundle,
            out List<(string nodeName, Mesh mesh, RvHdMeshCpuData cpu, Vector3 localOffsetInRig)> parts)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            EnsureHdModelLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            EnsureHdTurretLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            turretBundle = isHeavy ? _heavyHdTurret : _lightHdTurret;
            var bundle = isHeavy ? _heavyHdBundle : _lightHdBundle;
            if (turretBundle == null || turretBundle.BaseMesh == null || turretBundle.YawMesh == null || turretBundle.BarrelLMesh == null)
            {
                parts = null;
                return false;
            }

            float floorZ = bundle?.CabinMeta?.RoofDeckBounds != null
                ? bundle.CabinMeta.RoofDeckBounds.FloorZ
                : (isHeavy ? 1.90f : 1.71f);
            Vector3 mountBp = isHeavy
                ? new Vector3(0f, +2.36f, floorZ + 0.005f)
                : new Vector3(0f, -0.35f, floorZ + 0.005f);
            Vector3 mountU = MapPointBpToUnity(mountBp);

            parts = new List<(string nodeName, Mesh mesh, RvHdMeshCpuData cpu, Vector3 localOffsetInRig)>(5)
            {
                ("turret_base", turretBundle.BaseMesh, turretBundle.BaseCpu, mountU + turretBundle.BasePivotU),
                ("turret_yaw", turretBundle.YawMesh, turretBundle.YawCpu, mountU + turretBundle.YawPivotU),
                ("turret_barrel_l", turretBundle.BarrelLMesh, turretBundle.BarrelLCpu, mountU + turretBundle.BarrelLPivotU),
            };
            if (turretBundle.SeatMesh != null)
                parts.Add(("turret_seat", turretBundle.SeatMesh, turretBundle.SeatCpu, mountU + turretBundle.SeatPivotU));
            if (isHeavy && turretBundle.BarrelRMesh != null)
                parts.Add(("turret_barrel_r", turretBundle.BarrelRMesh, turretBundle.BarrelRCpu, mountU + turretBundle.BarrelRPivotU));
            return true;
        }

        internal static bool TryGetHdTurretRenderInfo(RvKind kind, out Material sharedTurretMat, out List<(Mesh mesh, Vector3 localOffsetInRig)> parts)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            EnsureHdModelLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            EnsureHdTurretLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            var hdAsset = isHeavy ? _heavyHdTurret : _lightHdTurret;
            var bundle = isHeavy ? _heavyHdBundle : _lightHdBundle;
            if (hdAsset == null || hdAsset.BaseMesh == null || hdAsset.YawMesh == null || hdAsset.BarrelLMesh == null)
            {
                sharedTurretMat = null;
                parts = null;
                return false;
            }

            sharedTurretMat = hdAsset.TurretMat;
            float floorZ = bundle?.CabinMeta?.RoofDeckBounds != null
                ? bundle.CabinMeta.RoofDeckBounds.FloorZ
                : (isHeavy ? 1.90f : 1.71f);
            Vector3 mountBp = isHeavy
                ? new Vector3(0f, +2.36f, floorZ + 0.005f)
                : new Vector3(0f, -0.35f, floorZ + 0.005f);
            Vector3 mountU = MapPointBpToUnity(mountBp);

            parts = new List<(Mesh mesh, Vector3 localOffsetInRig)>(5)
            {
                (hdAsset.BaseMesh, mountU + hdAsset.BasePivotU),
                (hdAsset.YawMesh, mountU + hdAsset.YawPivotU),
                (hdAsset.BarrelLMesh, mountU + hdAsset.BarrelLPivotU),
            };
            if (hdAsset.SeatMesh != null)
                parts.Add((hdAsset.SeatMesh, mountU + hdAsset.SeatPivotU));
            if (isHeavy && hdAsset.BarrelRMesh != null)
                parts.Add((hdAsset.BarrelRMesh, mountU + hdAsset.BarrelRPivotU));
            return true;
        }

        internal static void ComputeThemeBasePixels(RvHdModelBundle bundle, bool isHeavy, string paintId, bool headlightsOn, Color32[] dstPixels)
        {
            if (bundle == null || dstPixels == null) return;
            EnsureBundlePaintPixelsLoaded(bundle);
            Color32[] defPixels = headlightsOn
                ? (bundle.DefaultOnPixels ?? bundle.DefaultOffPixels)
                : (bundle.DefaultOffPixels ?? bundle.DefaultOnPixels);
            if (defPixels == null || defPixels.Length != dstPixels.Length) return;

            string norm = RvPaintThemes.NormalizeId(paintId);
            if (string.Equals(norm, "default", StringComparison.Ordinal) ||
                bundle.PaintMaskPixels == null ||
                bundle.PaintMaskPixels.Length != dstPixels.Length)
            {
                Array.Copy(defPixels, dstPixels, dstPixels.Length);
                return;
            }

            var theme = RvPaintThemes.GetById(norm);
            Color32 c1 = isHeavy ? theme.HeavyArmorMain : theme.LightBodyMain;
            Color32 c2 = isHeavy ? theme.HeavyArmorLight : theme.LightBodyLight;
            Color32 c3 = isHeavy ? theme.HeavyArmorDark : theme.LightBodyDark;
            Color32 c4 = isHeavy ? theme.HeavyTrim : theme.LightStripe;
            Color32 c5 = theme.HeavyHazard;
            Color32 c6 = theme.AwningMain;

            Color32[] maskPx = bundle.PaintMaskPixels;
            int totalPx = dstPixels.Length;

            for (int i = 0; i < totalPx; i++)
            {
                Color32 m = maskPx[i];
                int code = (m.r + 20) / 40;
                if (code <= 0 || code > 6)
                {
                    dstPixels[i] = defPixels[i];
                    continue;
                }

                Color32 zoneCol;
                switch (code)
                {
                    case 1: zoneCol = c1; break;
                    case 2: zoneCol = c2; break;
                    case 3: zoneCol = c3; break;
                    case 4: zoneCol = c4; break;
                    case 5: zoneCol = c5; break;
                    default: zoneCol = c6; break;
                }

                float lit = (m.g / 255f) * 1.45f;
                float chip = m.b / 255f;
                float invChip = 1f - chip;
                float br = (zoneCol.r * invChip + 182f * chip) * lit;
                float bg = (zoneCol.g * invChip + 190f * chip) * lit;
                float bb = (zoneCol.b * invChip + 202f * chip) * lit;

                dstPixels[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(br), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(bg), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(bb), 0, 255),
                    255);
            }
        }

        internal static void ComputeTurretThemeBasePixels(
            RvHdTurretBundle turretBundle,
            bool isHeavy,
            string paintId,
            Color32[] dstPixels)
        {
            if (turretBundle == null || dstPixels == null) return;
            EnsureTurretPaintPixelsLoaded(turretBundle);
            if (turretBundle.DefaultPixels == null) return;
            Color32[] srcPx = turretBundle.DefaultPixels;
            int n = Mathf.Min(srcPx.Length, dstPixels.Length);
            if (n <= 0) return;

            string norm = RvPaintThemes.NormalizeId(paintId);
            if (string.Equals(norm, "default", StringComparison.Ordinal))
            {
                Array.Copy(srcPx, dstPixels, n);
                return;
            }

            var theme = RvPaintThemes.GetById(norm);
            Color32 armorMain = isHeavy ? theme.HeavyArmorMain : theme.LightBodyMain;
            Color32 trimCol = isHeavy ? theme.HeavyTrim : theme.LightStripe;

            float amR = armorMain.r * (1f / 255f);
            float amG = armorMain.g * (1f / 255f);
            float amB = armorMain.b * (1f / 255f);
            float tmR = trimCol.r * (1f / 255f);
            float tmG = trimCol.g * (1f / 255f);
            float tmB = trimCol.b * (1f / 255f);

            for (int i = 0; i < n; i++)
            {
                Color32 s = srcPx[i];
                int maxC = s.r > s.g ? (s.r > s.b ? s.r : s.b) : (s.g > s.b ? s.g : s.b);
                int minC = s.r < s.g ? (s.r < s.b ? s.r : s.b) : (s.g < s.b ? s.g : s.b);
                int chroma = maxC - minC;
                float val = maxC * (1f / 255f);

                // 排除最深炭黑枪膛/橡胶与高饱和黄铜弹链，为金属盾甲及工程条应用主题色
                if (val > 0.16f && chroma <= 36)
                {
                    float tintR = val * (amR * 1.48f + 0.14f);
                    float tintG = val * (amG * 1.48f + 0.14f);
                    float tintB = val * (amB * 1.48f + 0.14f);
                    dstPixels[i] = new Color32(
                        (byte)Mathf.Clamp((int)(s.r * 0.22f + tintR * 255f * 0.78f + 0.5f), 0, 255),
                        (byte)Mathf.Clamp((int)(s.g * 0.22f + tintG * 255f * 0.78f + 0.5f), 0, 255),
                        (byte)Mathf.Clamp((int)(s.b * 0.22f + tintB * 255f * 0.78f + 0.5f), 0, 255),
                        255);
                }
                else if (s.r > s.g + 26 && s.g > s.b + 16 && chroma > 55)
                {
                    float boost = val * 1.35f;
                    dstPixels[i] = new Color32(
                        (byte)Mathf.Clamp((int)(s.r * 0.35f + tmR * boost * 255f * 0.65f + 0.5f), 0, 255),
                        (byte)Mathf.Clamp((int)(s.g * 0.35f + tmG * boost * 255f * 0.65f + 0.5f), 0, 255),
                        (byte)Mathf.Clamp((int)(s.b * 0.35f + tmB * boost * 255f * 0.65f + 0.5f), 0, 255),
                        255);
                }
                else
                {
                    dstPixels[i] = s;
                }
            }
        }

        internal static void CompositeBodyDiyRegion(
            Color32[] themeBase,
            Color32[] maskPx,
            Color32[] customLayerPixels,
            bool realisticShading,
            Color32[] dstPixels,
            int texW,
            int texH,
            int x0,
            int y0,
            int x1,
            int y1)
        {
            if (themeBase == null || dstPixels == null || texW <= 0 || texH <= 0) return;
            x0 = Mathf.Clamp(x0, 0, texW - 1);
            x1 = Mathf.Clamp(x1, 0, texW - 1);
            y0 = Mathf.Clamp(y0, 0, texH - 1);
            y1 = Mathf.Clamp(y1, 0, texH - 1);
            if (x0 > x1 || y0 > y1) return;

            bool hasCustom = customLayerPixels != null && customLayerPixels.Length == texW * texH;
            bool hasMask = maskPx != null && maskPx.Length == texW * texH;

            for (int py = y0; py <= y1; py++)
            {
                int row = py * texW;
                for (int px = x0; px <= x1; px++)
                {
                    int i = row + px;
                    Color32 bg = themeBase[i];
                    if (!hasCustom)
                    {
                        dstPixels[i] = bg;
                        continue;
                    }

                    Color32 src = customLayerPixels[i];
                    if (src.a == 0)
                    {
                        dstPixels[i] = bg;
                        continue;
                    }

                    float pr = src.r;
                    float pg = src.g;
                    float pb = src.b;

                    if (realisticShading)
                    {
                        int code = 0;
                        Color32 m = default;
                        if (hasMask)
                        {
                            m = maskPx[i];
                            code = (m.r + 20) / 40;
                        }

                        if (code > 0 && code <= 6)
                        {
                            float lit = Mathf.Clamp((m.g * (1f / 255f)) * 1.45f, 0.34f, 1.24f);
                            float chip = (m.b * (1f / 255f)) * 0.20f;
                            float invChip = 1f - chip;
                            pr = (pr * invChip + 184f * chip) * lit;
                            pg = (pg * invChip + 192f * chip) * lit;
                            pb = (pb * invChip + 204f * chip) * lit;
                        }
                        else
                        {
                            // 内壁 / 木地板 / 外挂牛栏杠与护栏沿用原纹理立体明暗，拒绝平涂发死
                            float luma = (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) * (1f / 255f);
                            float shade = Mathf.Clamp(luma * 1.42f + 0.22f, 0.42f, 1.20f);
                            pr *= shade;
                            pg *= shade;
                            pb *= shade;
                        }
                    }

                    if (src.a == 255)
                    {
                        dstPixels[i] = new Color32(
                            (byte)Mathf.Clamp((int)(pr + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(pg + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(pb + 0.5f), 0, 255),
                            255);
                    }
                    else
                    {
                        float a = src.a * (1f / 255f);
                        float invA = 1f - a;
                        dstPixels[i] = new Color32(
                            (byte)Mathf.Clamp((int)(bg.r * invA + pr * a + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(bg.g * invA + pg * a + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(bg.b * invA + pb * a + 0.5f), 0, 255),
                            255);
                    }
                }
            }
        }

        internal static void CompositeTurretDiyRegion(
            Color32[] themeBase,
            Color32[] customLayerPixels,
            bool realisticShading,
            Color32[] dstPixels,
            int texW,
            int texH,
            int x0,
            int y0,
            int x1,
            int y1)
        {
            if (themeBase == null || dstPixels == null || texW <= 0 || texH <= 0) return;
            x0 = Mathf.Clamp(x0, 0, texW - 1);
            x1 = Mathf.Clamp(x1, 0, texW - 1);
            y0 = Mathf.Clamp(y0, 0, texH - 1);
            y1 = Mathf.Clamp(y1, 0, texH - 1);
            if (x0 > x1 || y0 > y1) return;

            bool hasCustom = customLayerPixels != null && customLayerPixels.Length == texW * texH;
            for (int py = y0; py <= y1; py++)
            {
                int row = py * texW;
                for (int px = x0; px <= x1; px++)
                {
                    int i = row + px;
                    Color32 bg = themeBase[i];
                    if (!hasCustom)
                    {
                        dstPixels[i] = bg;
                        continue;
                    }

                    Color32 src = customLayerPixels[i];
                    if (src.a == 0)
                    {
                        dstPixels[i] = bg;
                        continue;
                    }

                    float pr = src.r;
                    float pg = src.g;
                    float pb = src.b;
                    if (realisticShading)
                    {
                        float luma = (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) * (1f / 255f);
                        float shade = Mathf.Clamp(luma * 1.42f + 0.24f, 0.42f, 1.22f);
                        pr *= shade;
                        pg *= shade;
                        pb *= shade;
                    }

                    if (src.a == 255)
                    {
                        dstPixels[i] = new Color32(
                            (byte)Mathf.Clamp((int)(pr + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(pg + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(pb + 0.5f), 0, 255),
                            255);
                    }
                    else
                    {
                        float a = src.a * (1f / 255f);
                        float invA = 1f - a;
                        dstPixels[i] = new Color32(
                            (byte)Mathf.Clamp((int)(bg.r * invA + pr * a + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(bg.g * invA + pg * a + 0.5f), 0, 255),
                            (byte)Mathf.Clamp((int)(bg.b * invA + pb * a + 0.5f), 0, 255),
                            255);
                    }
                }
            }
        }

        internal static void CompositeCustomDiyOntoPixels(
            RvHdModelBundle bundle,
            bool isHeavy,
            string basePaintId,
            bool headlightsOn,
            Color32[] customLayerPixels,
            bool realisticShading,
            Color32[] dstPixels)
        {
            if (bundle == null || dstPixels == null) return;
            ComputeThemeBasePixels(bundle, isHeavy, basePaintId, headlightsOn, dstPixels);
            if (customLayerPixels == null || customLayerPixels.Length != dstPixels.Length) return;
            CompositeBodyDiyRegion(
                dstPixels,
                bundle.PaintMaskPixels,
                customLayerPixels,
                realisticShading,
                dstPixels,
                bundle.TexWidth,
                bundle.TexHeight,
                0,
                0,
                bundle.TexWidth - 1,
                bundle.TexHeight - 1);
        }

        internal static Texture2D GetVehicleTexture(RvKind kind, string paintId, bool headlightsOn)
        {
            string norm = RvPaintThemes.NormalizeId(paintId);
            bool isHeavy = kind == RvKind.HeavyExpandable;
            var bundle = isHeavy ? _heavyHdBundle : _lightHdBundle;

            if (bundle != null && bundle.Nodes.Count > 0)
            {
                if (headlightsOn && bundle.DefaultOnTex == null)
                    EnsureBundleDefaultOnTex(bundle);

                Texture2D defTex = headlightsOn
                    ? (bundle.DefaultOnTex ?? bundle.DefaultOffTex)
                    : (bundle.DefaultOffTex ?? bundle.DefaultOnTex);

                if (string.Equals(norm, "default", StringComparison.Ordinal))
                {
                    return defTex ?? GetPaintedAtlas(kind, paintId);
                }

                EnsureBundlePaintPixelsLoaded(bundle);
                if (bundle.PaintMaskPixels == null ||
                    bundle.TexWidth <= 0 ||
                    bundle.TexHeight <= 0)
                {
                    return defTex ?? GetPaintedAtlas(kind, paintId);
                }

                string cacheKey = $"{(int)kind}:{norm}:{(headlightsOn ? 1 : 0)}";
                if (_hdPaintedTexCache.TryGetValue(cacheKey, out var cachedHd) && cachedHd != null)
                    return cachedHd;

                Color32[] defPixels = headlightsOn
                    ? (bundle.DefaultOnPixels ?? bundle.DefaultOffPixels)
                    : (bundle.DefaultOffPixels ?? bundle.DefaultOnPixels);

                if (defPixels == null || defPixels.Length != bundle.PaintMaskPixels.Length)
                    return defTex ?? GetPaintedAtlas(kind, paintId);

                var outPx = new Color32[defPixels.Length];
                ComputeThemeBasePixels(bundle, isHeavy, norm, headlightsOn, outPx);

                var paintedTex = new Texture2D(bundle.TexWidth, bundle.TexHeight, TextureFormat.RGBA32, false);
                paintedTex.name = $"ZedRV_HD_{kind}_{norm}_{(headlightsOn ? "on" : "off")}";
                paintedTex.filterMode = bundle.FilterMode;
                paintedTex.wrapMode = TextureWrapMode.Clamp;
                paintedTex.hideFlags = HideFlags.HideAndDontSave;
                paintedTex.SetPixels32((Il2CppStructArray<Color32>)outPx);
                paintedTex.Apply(false, false);
                _hdPaintedTexCache[cacheKey] = paintedTex;
                return paintedTex;
            }

            return GetPaintedAtlas(kind, paintId);
        }

        internal static Texture2D EnsureBundleDefaultOnTex(RvHdModelBundle bundle)
        {
            if (bundle == null) return null;
            if (bundle.DefaultOnTex != null) return bundle.DefaultOnTex;
            if (!string.IsNullOrEmpty(bundle.ModelDir) && !string.IsNullOrEmpty(bundle.DefaultOnFile))
            {
                string onPath = Path.Combine(bundle.ModelDir, bundle.DefaultOnFile);
                if (File.Exists(onPath))
                {
                    string tag = bundle.IsHeavy ? "heavy" : "light";
                    bundle.DefaultOnTex = LoadHdPngTexture(onPath, bundle.FilterMode, $"ZedRV_HD_{tag}_On");
                    if (bundle.DefaultOnTex != null && bundle.TexWidth <= 0)
                    {
                        bundle.TexWidth = bundle.DefaultOnTex.width;
                        bundle.TexHeight = bundle.DefaultOnTex.height;
                    }
                }
            }
            return bundle.DefaultOnTex;
        }

        internal static void EnsureBundlePaintPixelsLoaded(RvHdModelBundle bundle)
        {
            if (bundle == null || bundle.PaintPixelsLoaded) return;
            bundle.PaintPixelsLoaded = true;
            try
            {
                if (bundle.DefaultOffTex != null && bundle.DefaultOffPixels == null)
                    bundle.DefaultOffPixels = ReadPixels32Managed(bundle.DefaultOffTex);

                var onTex = EnsureBundleDefaultOnTex(bundle);
                if (onTex != null && bundle.DefaultOnPixels == null)
                    bundle.DefaultOnPixels = ReadPixels32Managed(onTex);

                if (bundle.PaintMaskPixels == null && !string.IsNullOrEmpty(bundle.ModelDir) && !string.IsNullOrEmpty(bundle.PaintMaskFile))
                {
                    string maskPath = Path.Combine(bundle.ModelDir, bundle.PaintMaskFile);
                    if (File.Exists(maskPath))
                    {
                        string tag = bundle.IsHeavy ? "heavy" : "light";
                        var maskTex = LoadHdPngTexture(maskPath, FilterMode.Point, $"ZedRV_HD_{tag}_Mask");
                        if (maskTex != null)
                        {
                            bundle.PaintMaskPixels = ReadPixels32Managed(maskTex);
                            UnityEngine.Object.Destroy(maskTex);
                        }
                    }
                }
            }
            catch { }
        }

        internal static void EnsureTurretPaintPixelsLoaded(RvHdTurretBundle tb)
        {
            if (tb == null || tb.PixelsLoaded) return;
            tb.PixelsLoaded = true;
            try
            {
                if (tb.TurretTex != null && tb.DefaultPixels == null)
                    tb.DefaultPixels = ReadPixels32Managed(tb.TurretTex);
            }
            catch { }
        }

        private static void EnsureHdModelLoaded(bool isHeavy, string modDirectory)
        {
            if (isHeavy)
            {
                if (_hdHeavyLoaded) return;
                _hdHeavyLoaded = true;
            }
            else
            {
                if (_hdLightLoaded) return;
                _hdLightLoaded = true;
            }

            try
            {
                string hdRoot = FindHdRvDirectory(modDirectory);
                if (string.IsNullOrEmpty(hdRoot) || !Directory.Exists(hdRoot))
                    return;

                if (isHeavy)
                {
                    _heavyHdBundle = LoadOneHdModel(Path.Combine(hdRoot, "rv_heavy"), "heavy", out int hTris);
                    if (_heavyHdBundle != null && _heavyHdBundle.Nodes.Count > 0)
                        ZedRVPlugin.LogInfo($"按需加载高清 3D 重型房车资产: {_heavyHdBundle.Nodes.Count} nodes, {hTris} tris");
                }
                else
                {
                    _lightHdBundle = LoadOneHdModel(Path.Combine(hdRoot, "rv_light"), "light", out int lTris);
                    if (_lightHdBundle != null && _lightHdBundle.Nodes.Count > 0)
                        ZedRVPlugin.LogInfo($"按需加载高清 3D 轻型房车资产: {_lightHdBundle.Nodes.Count} nodes, {lTris} tris");
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("加载高清 3D 房车资产包失败，将降级使用旧蓝图: " + ex.Message);
            }
        }

        private static string FindHdRvDirectory(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return null;
            string pDeployed = Path.Combine(modDirectory, "assets", "hd_rv");
            if (Directory.Exists(pDeployed)) return pDeployed;

            string pStaging = Path.Combine(modDirectory, "..", "..", "ZedModKit", "assets_staging", "hd_rv");
            if (Directory.Exists(pStaging)) return pStaging;
            return null;
        }

        private static RvHdModelBundle LoadOneHdModel(string modelDir, string modelTag, out int totalTris)
        {
            totalTris = 0;
            if (string.IsNullOrEmpty(modelDir) || !Directory.Exists(modelDir)) return null;

            string manifestPath = Path.Combine(modelDir, "manifest.json");
            if (!File.Exists(manifestPath)) return null;

            string mfJson = File.ReadAllText(manifestPath);
            using var mfDoc = JsonDocument.Parse(mfJson);
            var mfRoot = mfDoc.RootElement;

            var bundle = new RvHdModelBundle();
            bundle.IsHeavy = modelTag == "heavy";
            bundle.ModelDir = modelDir;
            if (mfRoot.TryGetProperty("filter_mode", out var fmEl) &&
                string.Equals(fmEl.GetString(), "point", StringComparison.OrdinalIgnoreCase))
            {
                bundle.FilterMode = FilterMode.Point;
            }
            else
            {
                bundle.FilterMode = FilterMode.Bilinear;
            }

            if (mfRoot.TryGetProperty("textures", out var texEl) && texEl.ValueKind == JsonValueKind.Object)
            {
                string offName = texEl.TryGetProperty("default_off", out var oEl) ? oEl.GetString() : "tex_default_off.png";
                string onName = texEl.TryGetProperty("default_on", out var onEl) ? onEl.GetString() : "tex_default_on.png";
                string maskName = texEl.TryGetProperty("paint_mask", out var mkEl) ? mkEl.GetString() : "tex_paint_mask.png";
                bundle.DefaultOffFile = offName ?? "";
                bundle.DefaultOnFile = onName ?? "";
                bundle.PaintMaskFile = maskName ?? "";

                if (!string.IsNullOrEmpty(offName))
                {
                    string offPath = Path.Combine(modelDir, offName);
                    if (File.Exists(offPath))
                    {
                        bundle.DefaultOffTex = LoadHdPngTexture(offPath, bundle.FilterMode, $"ZedRV_HD_{modelTag}_Off");
                        if (bundle.DefaultOffTex != null)
                        {
                            bundle.TexWidth = bundle.DefaultOffTex.width;
                            bundle.TexHeight = bundle.DefaultOffTex.height;
                        }
                    }
                }
            }

            if (mfRoot.TryGetProperty("pivots_bp", out var pivEl) && pivEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in pivEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Array && prop.Value.GetArrayLength() >= 3)
                    {
                        var bp = new Vector3(
                            prop.Value[0].GetSingle(),
                            prop.Value[1].GetSingle(),
                            prop.Value[2].GetSingle());
                        bundle.NodePivotsUnity[prop.Name] = MapPointBpToUnity(bp);
                    }
                }
            }

            if (mfRoot.TryGetProperty("wheels", out var whEl) && whEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var wItem in whEl.EnumerateArray())
                {
                    if (wItem.ValueKind != JsonValueKind.Object) continue;
                    string wNode = wItem.TryGetProperty("node", out var nEl) ? nEl.GetString() : null;
                    if (string.IsNullOrEmpty(wNode)) continue;
                    bool steerable = wItem.TryGetProperty("steerable", out var sEl) &&
                                     sEl.ValueKind == JsonValueKind.True;
                    float rad = wItem.TryGetProperty("radius", out var rEl) ? rEl.GetSingle() : 0.35f;
                    bundle.WheelMetas[wNode] = new RvHdModelBundle.WheelMeta
                    {
                        NodeName = wNode,
                        Steerable = steerable,
                        Radius = Mathf.Max(0.15f, rad),
                    };
                }
            }

            if (mfRoot.TryGetProperty("cabin", out var cabEl) && cabEl.ValueKind == JsonValueKind.Object)
            {
                bundle.CabinMeta = ParseCabinMeta(cabEl, modelTag == "heavy");
            }
            else
            {
                bundle.CabinMeta = CreateDefaultCabinMeta(modelTag == "heavy");
            }

            if (mfRoot.TryGetProperty("nodes", out var nodesEl) && nodesEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in nodesEl.EnumerateObject())
                {
                    string nodeName = prop.Name;
                    string relFile = prop.Value.GetString();
                    if (string.IsNullOrEmpty(relFile)) continue;
                    string tmPath = Path.Combine(modelDir, relFile);
                    if (!File.Exists(tmPath)) continue;

                    Mesh hdMesh = ReadTmeshFile(tmPath, $"ZedRV_HD_{modelTag}_{nodeName}", out int triCnt, out var cpuData);
                    if (hdMesh != null)
                    {
                        bundle.Nodes[nodeName] = hdMesh;
                        if (cpuData != null) bundle.NodeCpuData[nodeName] = cpuData;
                        totalTris += triCnt;
                    }
                }
            }

            if (bundle.Nodes.Count > 0)
            {
                BuildInteriorOverlayMeshesForBundle(bundle);
            }

            return bundle.Nodes.Count > 0 ? bundle : null;
        }

        private static void BuildInteriorOverlayMeshesForBundle(RvHdModelBundle bundle)
        {
            if (bundle == null || bundle.NodeCpuData.Count == 0) return;
            bool isHeavy = bundle.IsHeavy;
            float zMin = isHeavy ? 0.880f : 0.675f;
            float wallH = isHeavy ? 1.000f : 0.945f;
            float xRefMin = isHeavy ? -1.140f : -0.960f;
            float xRefMax = isHeavy ? +1.140f : +0.960f;
            float yRefMin = isHeavy ? -1.590f : -1.080f;
            float yRefMax = isHeavy ? +1.750f : +2.460f;

            void ExtractFloor(string nodeName, float planeZ, float slideShiftX)
            {
                if (!bundle.NodeCpuData.TryGetValue(nodeName, out var cpu) || cpu == null) return;
                var verts = cpu.Vertices;
                var norms = cpu.Normals;
                var uvs = cpu.Uvs;
                bool hasUvs = uvs != null && uvs.Length == verts.Length;
                var tris = cpu.Triangles;
                Vector3 targetNormU = MapPointBpToUnity(new Vector3(0f, 0f, 1f)).normalized;

                var outV = new List<Vector3>(18);
                var outN = new List<Vector3>(18);
                var outUv = new List<Vector2>(18);
                var outT = new List<int>(18);

                var outPaintV = new List<Vector3>(18);
                var outPaintN = new List<Vector3>(18);
                var outPaintUv = new List<Vector2>(18);
                var outPaintT = new List<int>(18);

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    Vector3 v0 = verts[i0], v1 = verts[i1], v2 = verts[i2];
                    Vector3 gN = Vector3.Cross(v1 - v0, v2 - v0);
                    if (gN.sqrMagnitude < 1e-10f) continue;
                    gN.Normalize();
                    if (Vector3.Dot(gN, targetNormU) < 0.90f) continue;

                    Vector3 vnAvg = (norms[i0] + norms[i1] + norms[i2]);
                    if (vnAvg.sqrMagnitude > 1e-8f && Vector3.Dot(vnAvg.normalized, targetNormU) < 0.90f) continue;

                    Vector3 bp0 = MapPointUnityToBp(v0);
                    Vector3 bp1 = MapPointUnityToBp(v1);
                    Vector3 bp2 = MapPointUnityToBp(v2);
                    if (Mathf.Abs(bp0.z - planeZ) > 0.015f ||
                        Mathf.Abs(bp1.z - planeZ) > 0.015f ||
                        Mathf.Abs(bp2.z - planeZ) > 0.015f)
                        continue;

                    int b = outV.Count;
                    Vector3 lift = targetNormU * 0.0035f;
                    outV.Add(v0 + lift); outV.Add(v1 + lift); outV.Add(v2 + lift);
                    outN.Add(targetNormU); outN.Add(targetNormU); outN.Add(targetNormU);
                    outUv.Add(new Vector2(((bp0.x + slideShiftX) + 2.20f) / 2.20f, (bp0.y + 1.80f) / 2.20f));
                    outUv.Add(new Vector2(((bp1.x + slideShiftX) + 2.20f) / 2.20f, (bp1.y + 1.80f) / 2.20f));
                    outUv.Add(new Vector2(((bp2.x + slideShiftX) + 2.20f) / 2.20f, (bp2.y + 1.80f) / 2.20f));
                    outT.Add(b); outT.Add(b + 1); outT.Add(b + 2);

                    if (hasUvs)
                    {
                        int pb = outPaintV.Count;
                        Vector3 liftPaint = targetNormU * 0.0068f;
                        outPaintV.Add(v0 + liftPaint); outPaintV.Add(v1 + liftPaint); outPaintV.Add(v2 + liftPaint);
                        outPaintN.Add(targetNormU); outPaintN.Add(targetNormU); outPaintN.Add(targetNormU);
                        outPaintUv.Add(uvs[i0]); outPaintUv.Add(uvs[i1]); outPaintUv.Add(uvs[i2]);
                        outPaintT.Add(pb); outPaintT.Add(pb + 1); outPaintT.Add(pb + 2);
                    }
                }

                if (outV.Count > 0)
                {
                    var m = new Mesh { name = $"ZedRV_IntFloor_{bundle.IsHeavy}_{nodeName}", hideFlags = HideFlags.HideAndDontSave };
                    m.SetVertices((Il2CppStructArray<Vector3>)outV.ToArray());
                    m.SetNormals((Il2CppStructArray<Vector3>)outN.ToArray());
                    m.SetUVs(0, (Il2CppStructArray<Vector2>)outUv.ToArray());
                    m.SetTriangles((Il2CppStructArray<int>)outT.ToArray(), 0);
                    m.RecalculateBounds();
                    bundle.InteriorFloorMeshes[nodeName] = m;
                }
                if (outPaintV.Count > 0)
                {
                    var pm = new Mesh { name = $"ZedRV_IntFloorPaint_{bundle.IsHeavy}_{nodeName}", hideFlags = HideFlags.HideAndDontSave };
                    pm.SetVertices((Il2CppStructArray<Vector3>)outPaintV.ToArray());
                    pm.SetNormals((Il2CppStructArray<Vector3>)outPaintN.ToArray());
                    pm.SetUVs(0, (Il2CppStructArray<Vector2>)outPaintUv.ToArray());
                    pm.SetTriangles((Il2CppStructArray<int>)outPaintT.ToArray(), 0);
                    pm.RecalculateBounds();
                    bundle.InteriorFloorPaintMeshes[nodeName] = pm;
                }
            }

            // axisMode: 0=X平面, 1=Y平面
            void ExtractWall(string nodeName, Vector3 inNormBp, int axisMode, float planeCoord)
            {
                if (!bundle.NodeCpuData.TryGetValue(nodeName, out var cpu) || cpu == null) return;
                var verts = cpu.Vertices;
                var norms = cpu.Normals;
                var uvs = cpu.Uvs;
                bool hasUvs = uvs != null && uvs.Length == verts.Length;
                var tris = cpu.Triangles;
                Vector3 targetNormU = MapPointBpToUnity(inNormBp).normalized;

                var outV = new List<Vector3>(36);
                var outN = new List<Vector3>(36);
                var outUv = new List<Vector2>(36);
                var outT = new List<int>(36);

                var outPaintV = new List<Vector3>(36);
                var outPaintN = new List<Vector3>(36);
                var outPaintUv = new List<Vector2>(36);
                var outPaintT = new List<int>(36);

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    Vector3 v0 = verts[i0], v1 = verts[i1], v2 = verts[i2];
                    Vector3 gN = Vector3.Cross(v1 - v0, v2 - v0);
                    if (gN.sqrMagnitude < 1e-10f) continue;
                    gN.Normalize();
                    if (Vector3.Dot(gN, targetNormU) < 0.90f) continue;

                    Vector3 vnAvg = (norms[i0] + norms[i1] + norms[i2]);
                    if (vnAvg.sqrMagnitude > 1e-8f && Vector3.Dot(vnAvg.normalized, targetNormU) < 0.90f) continue;

                    Vector3 bp0 = MapPointUnityToBp(v0);
                    Vector3 bp1 = MapPointUnityToBp(v1);
                    Vector3 bp2 = MapPointUnityToBp(v2);

                    float c0 = axisMode == 0 ? bp0.x : bp0.y;
                    float c1 = axisMode == 0 ? bp1.x : bp1.y;
                    float c2 = axisMode == 0 ? bp2.x : bp2.y;
                    if (Mathf.Abs(c0 - planeCoord) > 0.015f ||
                        Mathf.Abs(c1 - planeCoord) > 0.015f ||
                        Mathf.Abs(c2 - planeCoord) > 0.015f)
                        continue;

                    Vector2 MapWallUv(Vector3 bp)
                    {
                        float uCoord;
                        if (inNormBp.y > 0.5f) uCoord = (xRefMax - bp.x) / wallH;       // 前墙 (0,+1,0)
                        else if (inNormBp.y < -0.5f) uCoord = (bp.x - xRefMin) / wallH; // 后墙 (0,-1,0)
                        else if (inNormBp.x < -0.5f) uCoord = (yRefMax - bp.y) / wallH; // 左墙 (-1,0,0)
                        else uCoord = (bp.y - yRefMin) / wallH;                         // 右墙 (+1,0,0)
                        float vCoord = (bp.z - zMin) / wallH;
                        return new Vector2(uCoord, vCoord);
                    }

                    int b = outV.Count;
                    Vector3 lift = targetNormU * 0.0035f;
                    outV.Add(v0 + lift); outV.Add(v1 + lift); outV.Add(v2 + lift);
                    outN.Add(targetNormU); outN.Add(targetNormU); outN.Add(targetNormU);
                    outUv.Add(MapWallUv(bp0)); outUv.Add(MapWallUv(bp1)); outUv.Add(MapWallUv(bp2));
                    outT.Add(b); outT.Add(b + 1); outT.Add(b + 2);

                    if (hasUvs)
                    {
                        int pb = outPaintV.Count;
                        Vector3 liftPaint = targetNormU * 0.0068f;
                        outPaintV.Add(v0 + liftPaint); outPaintV.Add(v1 + liftPaint); outPaintV.Add(v2 + liftPaint);
                        outPaintN.Add(targetNormU); outPaintN.Add(targetNormU); outPaintN.Add(targetNormU);
                        outPaintUv.Add(uvs[i0]); outPaintUv.Add(uvs[i1]); outPaintUv.Add(uvs[i2]);
                        outPaintT.Add(pb); outPaintT.Add(pb + 1); outPaintT.Add(pb + 2);
                    }
                }

                if (outV.Count > 0)
                {
                    var m = new Mesh { name = $"ZedRV_IntWall_{bundle.IsHeavy}_{nodeName}", hideFlags = HideFlags.HideAndDontSave };
                    m.SetVertices((Il2CppStructArray<Vector3>)outV.ToArray());
                    m.SetNormals((Il2CppStructArray<Vector3>)outN.ToArray());
                    m.SetUVs(0, (Il2CppStructArray<Vector2>)outUv.ToArray());
                    m.SetTriangles((Il2CppStructArray<int>)outT.ToArray(), 0);
                    m.RecalculateBounds();
                    bundle.InteriorWallMeshes[nodeName] = m;
                }
                if (outPaintV.Count > 0)
                {
                    var pm = new Mesh { name = $"ZedRV_IntWallPaint_{bundle.IsHeavy}_{nodeName}", hideFlags = HideFlags.HideAndDontSave };
                    pm.SetVertices((Il2CppStructArray<Vector3>)outPaintV.ToArray());
                    pm.SetNormals((Il2CppStructArray<Vector3>)outPaintN.ToArray());
                    pm.SetUVs(0, (Il2CppStructArray<Vector2>)outPaintUv.ToArray());
                    pm.SetTriangles((Il2CppStructArray<int>)outPaintT.ToArray(), 0);
                    pm.RecalculateBounds();
                    bundle.InteriorWallPaintMeshes[nodeName] = pm;
                }
            }

            if (isHeavy)
            {
                ExtractFloor("cabin_floor", 0.885f, 0f);
                ExtractFloor("slideout_left_floor", 0.880f, +0.92f);
                ExtractFloor("slideout_right_floor", 0.880f, -0.92f);

                ExtractWall("wall_front", new Vector3(0f, +1f, 0f), 1, -1.590f);
                ExtractWall("wall_back", new Vector3(0f, -1f, 0f), 1, +1.750f);
                ExtractWall("wall_left_front", new Vector3(-1f, 0f, 0f), 0, +1.140f);
                ExtractWall("wall_left_back", new Vector3(-1f, 0f, 0f), 0, +1.140f);
                ExtractWall("wall_right_front", new Vector3(+1f, 0f, 0f), 0, -1.140f);
                ExtractWall("wall_right_back", new Vector3(+1f, 0f, 0f), 0, -1.140f);
                ExtractWall("slideout_left_wall_front", new Vector3(0f, +1f, 0f), 1, -0.375f);
                ExtractWall("slideout_left_wall_back", new Vector3(0f, -1f, 0f), 1, +1.215f);
                ExtractWall("slideout_left_wall_outer", new Vector3(-1f, 0f, 0f), 0, +1.195f);
                ExtractWall("slideout_right_wall_front", new Vector3(0f, +1f, 0f), 1, -0.375f);
                ExtractWall("slideout_right_wall_back", new Vector3(0f, -1f, 0f), 1, +1.215f);
                ExtractWall("slideout_right_wall_outer", new Vector3(+1f, 0f, 0f), 0, -1.195f);
            }
            else
            {
                ExtractFloor("cabin_floor", 0.675f, 0f);

                ExtractWall("wall_front", new Vector3(0f, +1f, 0f), 1, -1.080f);
                ExtractWall("wall_back", new Vector3(0f, -1f, 0f), 1, +2.460f);
                ExtractWall("wall_left", new Vector3(-1f, 0f, 0f), 0, +0.960f);
                ExtractWall("wall_right", new Vector3(+1f, 0f, 0f), 0, -0.960f);
            }

            ZedRVPlugin.LogInfo(
                $"已动态提取房车 3D 内饰覆层 ({(isHeavy ? "heavy" : "light")}): 内墙={bundle.InteriorWallMeshes.Count} 块, 地板={bundle.InteriorFloorMeshes.Count} 块");
        }

        private static Color32[] ReadPixels32Managed(Texture2D tex)
        {
            if (tex == null) return null;
            var ilArr = tex.GetPixels32();
            if (ilArr == null) return null;
            int n = ilArr.Length;
            var managed = new Color32[n];
            for (int i = 0; i < n; i++) managed[i] = ilArr[i];
            return managed;
        }

        private static Texture2D LoadHdPngTexture(string pngPath, FilterMode filterMode, string texName)
        {
            byte[] raw = ReadFileBytesFast(pngPath);
            if (raw == null || raw.Length < 16) return null;

            var il2cppBytes = new Il2CppStructArray<byte>(raw.Length);
            for (int i = 0; i < raw.Length; i++) il2cppBytes[i] = raw[i];

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.name = texName ?? "ZedRV_HdTex";
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (!ImageConversion.LoadImage(tex, il2cppBytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.filterMode = filterMode;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        private static Mesh ReadTmeshFile(string tmeshPath, string meshName, out int triCount)
        {
            return ReadTmeshFile(tmeshPath, meshName, out triCount, out _);
        }

        private static Mesh ReadTmeshFile(string tmeshPath, string meshName, out int triCount, out RvHdMeshCpuData cpuData)
        {
            triCount = 0;
            cpuData = null;
            byte[] raw = ReadFileBytesFast(tmeshPath);
            if (raw == null || raw.Length < 16) return null;
            using var ms = new MemoryStream(raw, false);
            using var br = new BinaryReader(ms);

            byte m0 = br.ReadByte();
            byte m1 = br.ReadByte();
            byte m2 = br.ReadByte();
            byte m3 = br.ReadByte();
            if (m0 != (byte)'T' || m1 != (byte)'M' || m2 != (byte)'S' || m3 != (byte)'H')
            {
                ZedRVPlugin.LogError($"Invalid tmesh magic in {tmeshPath}");
                return null;
            }

            ushort version = br.ReadUInt16();
            ushort flags = br.ReadUInt16();
            int vertexCount = br.ReadInt32();
            int indexCount = br.ReadInt32();

            if (version != 1 || vertexCount <= 0 || vertexCount >= 65535 || indexCount <= 0 || (indexCount % 3) != 0)
            {
                ZedRVPlugin.LogError($"Invalid tmesh header in {tmeshPath}: v={version}, verts={vertexCount}, idx={indexCount}");
                return null;
            }

            long expectedBytes = 16L + (long)vertexCount * 32L + (long)indexCount * 4L;
            if (ms.Length < expectedBytes)
            {
                ZedRVPlugin.LogError($"Truncated tmesh file {tmeshPath}: actual={ms.Length}, expected={expectedBytes}");
                return null;
            }

            bool isUnityLocal = (flags & 1) != 0;
            var verts = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            var tris = new int[indexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                float x = br.ReadSingle();
                float y = br.ReadSingle();
                float z = br.ReadSingle();
                verts[i] = isUnityLocal ? new Vector3(x, y, z) : MapPointBpToUnity(new Vector3(x, y, z));
            }
            for (int i = 0; i < vertexCount; i++)
            {
                float nx = br.ReadSingle();
                float ny = br.ReadSingle();
                float nz = br.ReadSingle();
                Vector3 n = isUnityLocal ? new Vector3(nx, ny, nz) : MapPointBpToUnity(new Vector3(nx, ny, nz));
                normals[i] = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
            }
            for (int i = 0; i < vertexCount; i++)
            {
                float u = br.ReadSingle();
                float v = br.ReadSingle();
                uvs[i] = new Vector2(u, v);
            }
            for (int i = 0; i < indexCount; i += 3)
            {
                int i0 = br.ReadInt32();
                int i1 = br.ReadInt32();
                int i2 = br.ReadInt32();
                if (i0 < 0 || i0 >= vertexCount || i1 < 0 || i1 >= vertexCount || i2 < 0 || i2 >= vertexCount)
                {
                    ZedRVPlugin.LogError($"Index out of range in {tmeshPath}");
                    return null;
                }
                if (isUnityLocal)
                {
                    tris[i] = i0;
                    tris[i + 1] = i1;
                    tris[i + 2] = i2;
                }
                else
                {
                    // BP -> Unity 行列式 -1，必须反转三角形绕序 [i0, i2, i1]
                    tris[i] = i0;
                    tris[i + 1] = i2;
                    tris[i + 2] = i1;
                }
            }

            triCount = indexCount / 3;
            cpuData = new RvHdMeshCpuData
            {
                Vertices = verts,
                Normals = normals,
                Uvs = uvs,
                Triangles = tris,
            };
            var mesh = new Mesh();
            mesh.name = meshName;
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)verts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)normals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
            mesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static Texture2D GetPaintedAtlas(RvKind kind, string paintId)
        {
            string norm = RvPaintThemes.NormalizeId(paintId);
            bool isHeavy = kind == RvKind.HeavyExpandable;
            Texture2D defAtlas = isHeavy ? _heavyAtlas : _lightAtlas;
            if (string.Equals(norm, "default", StringComparison.Ordinal))
                return defAtlas;

            string key = $"{(int)kind}:{norm}";
            if (_paintedAtlasCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var basePal = isHeavy ? _heavyBasePal : _lightBasePal;
            if (basePal == null || basePal.Cols == null)
                return defAtlas;

            var theme = RvPaintThemes.GetById(norm);
            var cols = (Color32[])basePal.Cols.Clone();
            if (isHeavy)
            {
                cols[0] = theme.HeavyArmorMain;
                cols[1] = theme.HeavyArmorLight;
                cols[2] = theme.HeavyArmorDark;
                cols[5] = theme.HeavyTrim;
                cols[6] = theme.HeavyTrim;
                cols[7] = theme.HeavyHazard;
                cols[20] = theme.AwningMain;
                cols[22] = theme.HeavyArmorLight;
            }
            else
            {
                cols[0] = theme.LightBodyMain;
                cols[1] = theme.LightBodyLight;
                cols[2] = theme.LightBodyDark;
                cols[5] = theme.LightStripe;
                cols[6] = theme.LightStripe;
                cols[7] = theme.HeavyHazard;
                cols[20] = theme.AwningMain;
                cols[22] = theme.LightBodyLight;
            }

            var cloned = new RvBasePalette
            {
                Cols = cols,
                HazardB = basePal.HazardB,
                SpecTint = basePal.SpecTint,
            };
            var tex = BuildAtlasFromPalette($"ZedRV_Atlas_{kind}_{norm}", cloned);
            _paintedAtlasCache[key] = tex;
            return tex;
        }

        private static Texture2D CreateEmergencyFallbackTex(bool isHeavy)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            Color32 c = isHeavy ? new Color32(78, 84, 94, 255) : new Color32(224, 214, 192, 255);
            tex.SetPixels32((Il2CppStructArray<Color32>)new[] { c, c, c, c });
            tex.Apply(false, false);
            return tex;
        }

        internal static Material CreateBaseUnlitMaterial(Texture2D tex, Material fallbackRef)
        {
            Shader sh = null;
            string[] cands = { "Universal Render Pipeline/Unlit", "Unlit/Texture", "Sprites/Default" };
            for (int i = 0; i < cands.Length; i++)
            {
                sh = Shader.Find(cands[i]);
                if (sh != null) break;
            }
            Material mat = sh != null
                ? new Material(sh)
                : (fallbackRef != null ? new Material(fallbackRef) : new Material(Shader.Find("Standard")));
            mat.name = "ZedRV3DBaseMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            // Strictly cull backfaces matching ZedTitanMech (_Cull = 2) with our [i0, i2, i1] outward winding
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.mainTexture = tex;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            return mat;
        }

        internal static void ApplySurfaceMaterialParams(Material mat, Texture2D tex, float tile)
        {
            if (mat == null || tex == null) return;
            Vector2 sc = new Vector2(tile, tile);
            mat.mainTexture = tex;
            mat.mainTextureScale = sc;
            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", tex);
                mat.SetTextureScale("_MainTex", sc);
            }
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", sc);
            }
            if (mat.HasProperty("_BaseMap_ST")) mat.SetVector("_BaseMap_ST", new Vector4(sc.x, sc.y, 0f, 0f));
            if (mat.HasProperty("_MainTex_ST")) mat.SetVector("_MainTex_ST", new Vector4(sc.x, sc.y, 0f, 0f));
        }

        internal static Material CreateInteriorPaintOverlayMaterial(Texture2D tex)
        {
            Shader sh = Shader.Find("Sprites/Default");
            bool isSprite = sh != null;
            if (!isSprite)
            {
                string[] cands = { "Universal Render Pipeline/Unlit", "Unlit/Transparent" };
                for (int i = 0; i < cands.Length; i++)
                {
                    sh = Shader.Find(cands[i]);
                    if (sh != null) break;
                }
            }
            Material mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = "ZedRV3DIntPaintOverlayMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (!isSprite)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.renderQueue = 3000;
            mat.mainTexture = tex;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            return mat;
        }

        private static Material CreateOfficialPaintedMaterial(Texture2D tex)
        {
            Shader sh = BasicVehicle.paintedBodyShader;
            if (sh == null)
            {
                try { sh = Resources.Load<Shader>("Shaders/VehicleUnlitPainted"); } catch { }
            }
            if (sh == null) return null;

            Material mat = new Material(sh);
            mat.name = "ZedRV3DPaintedMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);

            if (mat.HasProperty("_MainTex")) mat.mainTexture = tex;
            if (mat.HasProperty("_MainTexture")) mat.SetTexture("_MainTexture", tex);
            if (mat.HasProperty("_DamageTexture")) mat.SetTexture("_DamageTexture", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_VehicleDamageFloat")) mat.SetFloat("_VehicleDamageFloat", 0f);
            if (mat.HasProperty("_PaintEnabled")) mat.SetFloat("_PaintEnabled", 0f);
            if (mat.HasProperty("_SprayPaintTexture") && VehiclePaintRenderer.clearTexture != null)
                mat.SetTexture("_SprayPaintTexture", VehiclePaintRenderer.clearTexture);
            if (mat.HasProperty("_BodyToModelMatrix")) mat.SetMatrix("_BodyToModelMatrix", Matrix4x4.identity);
            if (mat.HasProperty("_PaintRegionSize")) mat.SetFloat("_PaintRegionSize", 10f);
            if (mat.HasProperty("_PaintRegionCenter")) mat.SetVector("_PaintRegionCenter", Vector4.zero);
            return mat;
        }

        private static RvBpRect ParseBpRect(JsonElement el, RvBpRect defVal)
        {
            if (el.ValueKind != JsonValueKind.Object) return defVal;
            return new RvBpRect
            {
                XMin = el.TryGetProperty("xmin", out var v0) ? v0.GetSingle() : defVal.XMin,
                XMax = el.TryGetProperty("xmax", out var v1) ? v1.GetSingle() : defVal.XMax,
                YMin = el.TryGetProperty("ymin", out var v2) ? v2.GetSingle() : defVal.YMin,
                YMax = el.TryGetProperty("ymax", out var v3) ? v3.GetSingle() : defVal.YMax,
                FloorZ = el.TryGetProperty("floor_z", out var v4) ? v4.GetSingle() : defVal.FloorZ,
            };
        }

        private static Vector3 ParseVec3(JsonElement el, Vector3 defVal)
        {
            if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() < 3) return defVal;
            return new Vector3(el[0].GetSingle(), el[1].GetSingle(), el[2].GetSingle());
        }

        internal static RvCabinMeta BuildCabinMetaForKind(RvKind kind)
        {
            EnsureBlueprintLoaded(ZedRVPlugin.ModDirectory);
            var b = kind == RvKind.HeavyExpandable ? _heavyHdBundle : _lightHdBundle;
            if (b != null && b.CabinMeta != null) return b.CabinMeta;
            return CreateDefaultCabinMeta(kind == RvKind.HeavyExpandable);
        }

        private static RvCabinMeta CreateDefaultCabinMeta(bool isHeavy)
        {
            if (!isHeavy) return new RvCabinMeta();
            return new RvCabinMeta
            {
                HasSlideOut = true,
                SlideOutTravelX = 0.92f,
                JacksDropZ = -0.19f,
                MainBounds = new RvBpRect { XMin = -1.11f, XMax = 1.11f, YMin = -1.56f, YMax = 1.72f, FloorZ = 0.885f },
                SlideOutLeftBounds = new RvBpRect { XMin = 1.11f, XMax = 2.09f, YMin = -0.36f, YMax = 1.20f, FloorZ = 0.880f },
                SlideOutRightBounds = new RvBpRect { XMin = -2.09f, XMax = -1.11f, YMin = -0.36f, YMax = 1.20f, FloorZ = 0.880f },
                RoofDeckBounds = new RvBpRect { XMin = -1.08f, XMax = 1.08f, YMin = -1.50f, YMax = 3.16f, FloorZ = 1.90f },
                DoorHingeBp = new Vector3(-1.19f, -0.75f, 0.88f),
                DoorInsideBp = new Vector3(-0.82f, -1.06f, 0.885f),
                DoorOutsideBp = new Vector3(-1.62f, -1.06f, 0.05f),
                CabPassageBp = new Vector3(0f, -1.54f, 0.885f),
                LadderAnchorBp = new Vector3(-1.15f, 2.64f, 0.45f),
                LadderRoofEntryBp = new Vector3(-0.68f, 2.55f, 1.90f),
                TerminalBp = new Vector3(0.98f, -1.06f, 1.08f),
            };
        }

        private static RvCabinMeta ParseCabinMeta(JsonElement cabEl, bool isHeavy)
        {
            var m = CreateDefaultCabinMeta(isHeavy);
            if (cabEl.TryGetProperty("has_slideout", out var hsEl)) m.HasSlideOut = hsEl.ValueKind == JsonValueKind.True;
            if (cabEl.TryGetProperty("slideout_travel_x", out var trEl)) m.SlideOutTravelX = trEl.GetSingle();
            if (cabEl.TryGetProperty("jacks_drop_z", out var jdEl)) m.JacksDropZ = jdEl.GetSingle();
            if (cabEl.TryGetProperty("main_bounds_bp", out var mbEl)) m.MainBounds = ParseBpRect(mbEl, m.MainBounds);
            if (cabEl.TryGetProperty("slideout_left_bounds_bp", out var slEl)) m.SlideOutLeftBounds = ParseBpRect(slEl, m.SlideOutLeftBounds);
            if (cabEl.TryGetProperty("slideout_right_bounds_bp", out var srEl)) m.SlideOutRightBounds = ParseBpRect(srEl, m.SlideOutRightBounds);
            if (cabEl.TryGetProperty("roof_deck_bounds_bp", out var rdEl)) m.RoofDeckBounds = ParseBpRect(rdEl, m.RoofDeckBounds);
            if (cabEl.TryGetProperty("door_bp", out var dEl) && dEl.ValueKind == JsonValueKind.Object)
            {
                if (dEl.TryGetProperty("hinge", out var dh)) m.DoorHingeBp = ParseVec3(dh, m.DoorHingeBp);
                if (dEl.TryGetProperty("inside", out var di)) m.DoorInsideBp = ParseVec3(di, m.DoorInsideBp);
                if (dEl.TryGetProperty("outside", out var doEl)) m.DoorOutsideBp = ParseVec3(doEl, m.DoorOutsideBp);
            }
            if (cabEl.TryGetProperty("cab_passage_bp", out var cpEl)) m.CabPassageBp = ParseVec3(cpEl, m.CabPassageBp);
            if (cabEl.TryGetProperty("ladder_bp", out var lEl) && lEl.ValueKind == JsonValueKind.Object)
            {
                if (lEl.TryGetProperty("anchor", out var la)) m.LadderAnchorBp = ParseVec3(la, m.LadderAnchorBp);
                if (lEl.TryGetProperty("roof_entry", out var lr)) m.LadderRoofEntryBp = ParseVec3(lr, m.LadderRoofEntryBp);
            }
            if (cabEl.TryGetProperty("terminal_bp", out var tEl)) m.TerminalBp = ParseVec3(tEl, m.TerminalBp);
            return m;
        }

        private static string FindHdFurnitureDirectory(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return null;
            string p1 = Path.Combine(modDirectory, "assets", "hd_rv_furniture");
            if (Directory.Exists(p1)) return p1;
            string p2 = Path.Combine(modDirectory, "..", "..", "ZedModKit", "assets_staging", "hd_rv_furniture");
            if (Directory.Exists(p2)) return p2;
            return null;
        }

        private static string FindHdTurretsDirectory(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return null;
            string p1 = Path.Combine(modDirectory, "assets", "hd_rv_turrets");
            if (Directory.Exists(p1)) return p1;
            string p2 = Path.Combine(modDirectory, "..", "..", "ZedModKit", "assets_staging", "hd_rv_turrets");
            if (Directory.Exists(p2)) return p2;
            return null;
        }

        private static void EnsureHdTurretLoaded(bool isHeavy, string modDirectory)
        {
            if (isHeavy)
            {
                if (_hdHeavyTurretLoaded) return;
                _hdHeavyTurretLoaded = true;
            }
            else
            {
                if (_hdLightTurretLoaded) return;
                _hdLightTurretLoaded = true;
            }

            try
            {
                string dir = FindHdTurretsDirectory(modDirectory);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                string mfPath = Path.Combine(dir, "manifest.json");
                if (!File.Exists(mfPath)) return;

                using var doc = JsonDocument.Parse(File.ReadAllText(mfPath));
                if (!doc.RootElement.TryGetProperty("turrets", out var turretsEl) || turretsEl.ValueKind != JsonValueKind.Object)
                    return;

                if (isHeavy) _heavyHdTurret = LoadOneHdTurret(dir, "turret_heavy", turretsEl);
                else _lightHdTurret = LoadOneHdTurret(dir, "turret_light", turretsEl);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("加载高精 3D 机枪塔包失败，将热降级使用程序化炮塔: " + ex.Message);
            }
        }

        private static RvHdTurretBundle LoadOneHdTurret(string dir, string key, JsonElement turretsEl)
        {
            if (!turretsEl.TryGetProperty(key, out var itemEl) || itemEl.ValueKind != JsonValueKind.Object)
                return null;

            string texFile = itemEl.TryGetProperty("tex", out var tEl) ? tEl.GetString() : null;
            if (string.IsNullOrEmpty(texFile)) return null;
            string texPath = Path.Combine(dir, texFile);
            if (!File.Exists(texPath)) return null;
            var tex = LoadHdPngTexture(texPath, FilterMode.Bilinear, "ZedRV_HD_" + key);
            if (tex == null) return null;

            bool TryReadPart(string partName, out Mesh mesh, out RvHdMeshCpuData cpuData, out Vector3 pivotU, out Vector3 muzzleU)
            {
                mesh = null;
                cpuData = null;
                pivotU = Vector3.zero;
                muzzleU = new Vector3(0f, 0f, 0.70f);
                if (!itemEl.TryGetProperty(partName, out var pEl) || pEl.ValueKind != JsonValueKind.Object)
                    return false;
                string node = pEl.TryGetProperty("node", out var nEl) ? nEl.GetString() : null;
                if (string.IsNullOrEmpty(node)) return false;
                string tmPath = Path.Combine(dir, node + ".tmesh");
                if (!File.Exists(tmPath)) return false;
                mesh = ReadTmeshFile(tmPath, "ZedRV_HD_" + node, out _, out cpuData);
                if (mesh == null) return false;
                if (pEl.TryGetProperty("pivot_bp", out var pvEl))
                    pivotU = MapPointBpToUnity(ParseVec3(pvEl, Vector3.zero));
                if (pEl.TryGetProperty("muzzle_local_unity", out var mzEl))
                    muzzleU = ParseVec3(mzEl, muzzleU);
                return true;
            }

            if (!TryReadPart("base", out var baseM, out var baseCpu, out var baseP, out _)) return null;
            TryReadPart("seat", out var seatM, out var seatCpu, out var seatP, out _);
            if (!TryReadPart("yaw", out var yawM, out var yawCpu, out var yawP, out _)) return null;
            if (!TryReadPart("barrel_l", out var blM, out var blCpu, out var blP, out var blMuz)) return null;

            TryReadPart("barrel_r", out var brM, out var brCpu, out var brP, out var brMuz);

            return new RvHdTurretBundle
            {
                BaseMesh = baseM,
                BaseCpu = baseCpu,
                BasePivotU = baseP,
                SeatMesh = seatM,
                SeatCpu = seatCpu,
                SeatPivotU = seatP,
                YawMesh = yawM,
                YawCpu = yawCpu,
                YawPivotU = yawP,
                BarrelLMesh = blM,
                BarrelLCpu = blCpu,
                BarrelLPivotU = blP,
                MuzzleLLocalU = blMuz,
                BarrelRMesh = brM,
                BarrelRCpu = brCpu,
                BarrelRPivotU = brP,
                MuzzleRLocalU = brMuz,
                TurretTex = tex,
                TexWidth = tex.width,
                TexHeight = tex.height,
                TurretMat = CreateBaseUnlitMaterial(tex, null),
            };
        }

        internal static bool IsSharedStaticMaterial(Material m)
        {
            if (m == null) return false;
            if (_lightHdTurret != null && m == _lightHdTurret.TurretMat) return true;
            if (_heavyHdTurret != null && m == _heavyHdTurret.TurretMat) return true;
            if (m == _furnOpaqueMat || m == _furnAdvBenchMat || m == _furnAdvKitchenMat || m == _furnGhostValidMat || m == _furnGhostInvalidMat) return true;
            return false;
        }

        internal static Material CreateInstanceTurretMaterial(bool isHeavy, Material fallbackRef)
        {
            EnsureHdTurretLoaded(isHeavy, ZedRVPlugin.ModDirectory);
            var hdAsset = isHeavy ? _heavyHdTurret : _lightHdTurret;
            if (hdAsset != null && hdAsset.TurretTex != null)
            {
                var inst = CreateBaseUnlitMaterial(hdAsset.TurretTex, fallbackRef);
                inst.name = "ZedRV3DTurretInstMat";
                return inst;
            }
            EnsureTurretTextures();
            var fallback = CreateBaseUnlitMaterial(_turretPaletteTex, fallbackRef);
            fallback.name = "ZedRV3DTurretInstMat";
            return fallback;
        }

        internal static Material CreateInstanceTurretFlashMaterial(Material fallbackRef)
        {
            EnsureTurretTextures();
            var m = CreateBaseUnlitMaterial(_turretFlashTex, fallbackRef);
            m.name = "ZedRV3DTurretFlashInstMat";
            return m;
        }

        private static Material CreateFurnitureGhostMaterial(Color tint)
        {
            if (_ghostWhiteTex == null)
            {
                _ghostWhiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _ghostWhiteTex.SetPixel(0, 0, Color.white);
                _ghostWhiteTex.Apply();
            }
            Shader sh = null;
            string[] cands = { "Sprites/Default", "Universal Render Pipeline/Unlit", "Unlit/Color" };
            for (int i = 0; i < cands.Length; i++)
            {
                sh = Shader.Find(cands[i]);
                if (sh != null) break;
            }
            Material mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = "ZedRV3DFurnGhostMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.mainTexture = _ghostWhiteTex;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _ghostWhiteTex);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _ghostWhiteTex);
            mat.color = tint;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.renderQueue = 3000;
            return mat;
        }

        internal static void LoadHdFurnitureBundle(string modDirectory)
        {
            _hdFurnLoaded = true;
            try
            {
                string fRoot = FindHdFurnitureDirectory(modDirectory);
                if (string.IsNullOrEmpty(fRoot) || !Directory.Exists(fRoot))
                {
                    ZedRVPlugin.LogWarn("未找到 3D 家具资产目录 hd_rv_furniture。");
                    return;
                }
                _furnRootDir = fRoot;
                string mfPath = Path.Combine(fRoot, "manifest.json");
                if (!File.Exists(mfPath)) return;

                string json = File.ReadAllText(mfPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string atlasFile = root.TryGetProperty("atlas", out var aEl) ? aEl.GetString() : "tex_furn_atlas.png";
                FilterMode fm = (root.TryGetProperty("filter_mode", out var fmEl) && string.Equals(fmEl.GetString(), "point", StringComparison.OrdinalIgnoreCase))
                    ? FilterMode.Point : FilterMode.Bilinear;

                string atlasPath = Path.Combine(fRoot, atlasFile ?? "tex_furn_atlas.png");
                if (File.Exists(atlasPath))
                    _furnAtlasTex = LoadHdPngTexture(atlasPath, fm, "ZedRV_3DFurnAtlas");
                if (_furnAtlasTex == null)
                    _furnAtlasTex = CreateEmergencyFallbackTex(false);

                _furnOpaqueMat = CreateBaseUnlitMaterial(_furnAtlasTex, null);
                _furnOpaqueMat.name = "ZedRV3DFurnOpaqueMat";
                _furnAdvBenchMat = CreateBaseUnlitMaterial(_furnAtlasTex, null);
                _furnAdvBenchMat.name = "ZedRV3DFurnAdvBenchMat";
                Color benchTint = new Color(0.70f, 0.88f, 1.08f, 1f);
                _furnAdvBenchMat.color = benchTint;
                if (_furnAdvBenchMat.HasProperty("_Color")) _furnAdvBenchMat.SetColor("_Color", benchTint);
                if (_furnAdvBenchMat.HasProperty("_BaseColor")) _furnAdvBenchMat.SetColor("_BaseColor", benchTint);

                _furnAdvKitchenMat = CreateBaseUnlitMaterial(_furnAtlasTex, null);
                _furnAdvKitchenMat.name = "ZedRV3DFurnAdvKitchenMat";
                Color kitchenTint = new Color(0.72f, 1.06f, 0.86f, 1f);
                _furnAdvKitchenMat.color = kitchenTint;
                if (_furnAdvKitchenMat.HasProperty("_Color")) _furnAdvKitchenMat.SetColor("_Color", kitchenTint);
                if (_furnAdvKitchenMat.HasProperty("_BaseColor")) _furnAdvKitchenMat.SetColor("_BaseColor", kitchenTint);

                _furnGhostValidMat = CreateFurnitureGhostMaterial(new Color(0.24f, 0.94f, 0.44f, 0.54f));
                _furnGhostInvalidMat = CreateFurnitureGhostMaterial(new Color(0.96f, 0.24f, 0.24f, 0.58f));

                _furnPivotsUnity.Clear();
                if (root.TryGetProperty("pivots_bp", out var pivEl) && pivEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in pivEl.EnumerateObject())
                    {
                        if (p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() >= 3)
                        {
                            var bp = new Vector3(p.Value[0].GetSingle(), p.Value[1].GetSingle(), p.Value[2].GetSingle());
                            _furnPivotsUnity[p.Name] = MapPointBpToUnity(bp);
                        }
                    }
                }

                _furnMeshes.Clear();
                _furnSpecsById.Clear();
                _furnSpecsOrdered.Clear();

                if (root.TryGetProperty("items", out var itemsEl) && itemsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var itEl in itemsEl.EnumerateArray())
                    {
                        var spec = new RvFurn3DSpec
                        {
                            Id = itEl.TryGetProperty("id", out var idEl) ? idEl.GetInt32() : -1,
                            Key = itEl.TryGetProperty("key", out var kEl) ? (kEl.GetString() ?? "") : "",
                            Name = itEl.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "",
                            HalfX = itEl.TryGetProperty("halfX", out var hxEl) ? hxEl.GetSingle() : 0.35f,
                            HalfY = itEl.TryGetProperty("halfY", out var hyEl) ? hyEl.GetSingle() : 0.30f,
                            Height = itEl.TryGetProperty("h", out var hEl) ? hEl.GetSingle() : 0.50f,
                            Crossable = itEl.TryGetProperty("crossable", out var crEl) && crEl.ValueKind == JsonValueKind.True,
                            AllowRoof = itEl.TryGetProperty("allow_roof", out var arEl) && arEl.ValueKind == JsonValueKind.True,
                        };
                        if (itEl.TryGetProperty("nodes", out var ndEl) && ndEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var nnEl in ndEl.EnumerateArray())
                            {
                                string nn = nnEl.GetString();
                                if (!string.IsNullOrEmpty(nn)) spec.NodeNames.Add(nn);
                            }
                        }
                        if (spec.Id >= 0)
                        {
                            _furnSpecsById[spec.Id] = spec;
                            _furnSpecsOrdered.Add(spec);
                        }
                    }
                }
                ZedRVPlugin.LogInfo($"已注册房车专属 3D 家具目录: {_furnSpecsOrdered.Count} 款（按需懒加载网格）");
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("加载房车 3D 家具资产异常: " + ex);
            }
        }

        internal static bool TryGetFurn3DSpec(int attrId, out RvFurn3DSpec spec)
        {
            if (!_hdFurnLoaded) LoadHdFurnitureBundle(ZedRVPlugin.ModDirectory);
            return _furnSpecsById.TryGetValue(attrId, out spec);
        }

        internal static List<RvFurn3DSpec> GetAllFurn3DSpecs()
        {
            if (!_hdFurnLoaded) LoadHdFurnitureBundle(ZedRVPlugin.ModDirectory);
            return _furnSpecsOrdered;
        }

        internal static RvFurn3DInstance SpawnFurniture3DInstance(
            int attrId,
            Transform parent,
            int renderLayer,
            bool isGhost = false,
            bool ghostValid = true,
            Vector3? baseScaleOverride = null,
            bool upgradedStation = false)
        {
            if (!TryGetFurn3DSpec(attrId, out var spec) || parent == null) return null;

            Vector3 sc = baseScaleOverride ?? Vector3.one;
            var inst = new RvFurn3DInstance { AttrId = attrId, BaseScale = sc };
            var root = new GameObject($"RV3DFurn_{attrId}{(isGhost ? "_Ghost" : "")}");
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = renderLayer;
            var tf = root.transform;
            tf.SetParent(parent, false);
            tf.localPosition = Vector3.zero;
            tf.localRotation = Quaternion.identity;
            tf.localScale = sc;
            inst.RootGo = root;
            inst.RootTf = tf;

            Material targetMat = isGhost
                ? (ghostValid ? _furnGhostValidMat : _furnGhostInvalidMat)
                : ((upgradedStation && attrId == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID) || attrId == RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID
                    ? (_furnAdvBenchMat ?? _furnOpaqueMat)
                    : ((upgradedStation && attrId == RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID) || attrId == RvCatalogAndAssets.FURN_ADV_KITCHEN_ID
                        ? (_furnAdvKitchenMat ?? _furnOpaqueMat)
                        : _furnOpaqueMat));

            for (int i = 0; i < spec.NodeNames.Count; i++)
            {
                string nn = spec.NodeNames[i];
                if (!_furnMeshes.TryGetValue(nn, out var mesh) || mesh == null)
                {
                    if (!string.IsNullOrEmpty(_furnRootDir))
                    {
                        string tmPath = Path.Combine(_furnRootDir, nn + ".tmesh");
                        if (File.Exists(tmPath))
                        {
                            mesh = ReadTmeshFile(tmPath, "ZedRV_Furn_" + nn, out _);
                            if (mesh != null) _furnMeshes[nn] = mesh;
                        }
                    }
                    if (mesh == null) continue;
                }
                var nGo = new GameObject(nn);
                nGo.hideFlags = HideFlags.HideAndDontSave;
                nGo.layer = renderLayer;
                nGo.transform.SetParent(tf, false);
                Vector3 piv = _furnPivotsUnity.TryGetValue(nn, out var p) ? p : Vector3.zero;
                nGo.transform.localPosition = piv;
                nGo.transform.localRotation = Quaternion.identity;
                nGo.transform.localScale = Vector3.one;

                var mf = nGo.AddComponent<MeshFilter>();
                var mr = nGo.AddComponent<MeshRenderer>();
                mf.sharedMesh = mesh;
                if (targetMat != null) mr.sharedMaterial = targetMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                if (string.Equals(nn, "furn_compact_bunk_cover_low", StringComparison.Ordinal))
                {
                    if (isGhost) mr.enabled = false;
                    inst.CoverLowMr = mr;
                }
                else if (string.Equals(nn, "furn_compact_bunk_cover_up", StringComparison.Ordinal))
                {
                    if (isGhost) mr.enabled = false;
                    inst.CoverUpMr = mr;
                }
                else
                {
                    inst.MainRenderers.Add(mr);
                    if (string.Equals(nn, "furn_roof_searchlight_head", StringComparison.Ordinal))
                        inst.SearchlightHeadTf = nGo.transform;
                }
            }
            return inst;
        }

        internal static void UpdateGhostInstanceValidity(RvFurn3DInstance ghost, bool valid)
        {
            if (ghost == null) return;
            Material mat = valid ? _furnGhostValidMat : _furnGhostInvalidMat;
            if (mat == null) return;
            for (int i = 0; i < ghost.MainRenderers.Count; i++)
            {
                var mr = ghost.MainRenderers[i];
                if (mr != null && mr.sharedMaterial != mat) mr.sharedMaterial = mat;
            }
        }

        internal static Rv3DMeshRig BuildForVehicle(
            Transform modelParent,
            Vector3 hostForwardLocal,
            Vector3 hostBoundsSize,
            RvKind kind,
            Material fallbackRef,
            int renderLayer = 19,
            bool includeTurret = true)
        {
            bool isHeavy = kind == RvKind.HeavyExpandable;
            EnsureBlueprintLoadedForKind(isHeavy, ZedRVPlugin.ModDirectory);
            var rig = new Rv3DMeshRig();

            Texture2D atlas = GetVehicleTexture(kind, "default", false);
            if (atlas == null)
            {
                rig.FallbackTex = CreateEmergencyFallbackTex(isHeavy);
                atlas = rig.FallbackTex;
            }
            rig.BaseMat = CreateBaseUnlitMaterial(atlas, fallbackRef);
            rig.PaintedMat = CreateOfficialPaintedMaterial(atlas);
            rig.OfficialPaintActive = false;

            // Outer node cancels out host prefab scale (e.g. Vehicle5 localScale=(2,2,2)) cleanly before rotation
            var scaleRoot = new GameObject("ZedRV_3DRoot");
            scaleRoot.hideFlags = HideFlags.HideAndDontSave;
            scaleRoot.layer = renderLayer;
            var stf = scaleRoot.transform;
            stf.SetParent(modelParent, false);
            stf.localPosition = Vector3.zero;
            Vector3 pScale = modelParent != null ? modelParent.localScale : Vector3.one;
            float invX = Mathf.Abs(pScale.x) > 1e-4f ? 1f / pScale.x : 1f;
            float invY = Mathf.Abs(pScale.y) > 1e-4f ? 1f / pScale.y : 1f;
            float invZ = Mathf.Abs(pScale.z) > 1e-4f ? 1f / pScale.z : 1f;
            stf.localScale = new Vector3(invX, invY, invZ);
            rig.RootGo = scaleRoot;

            var orientGo = new GameObject("ZedRV_Orient");
            orientGo.hideFlags = HideFlags.HideAndDontSave;
            orientGo.layer = renderLayer;
            var rtf = orientGo.transform;
            rtf.SetParent(stf, false);
            rtf.localPosition = Vector3.zero;
            Vector3 fwd = hostForwardLocal.sqrMagnitude > 0.01f ? hostForwardLocal.normalized : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            rtf.localRotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            float modelScale = GetDrivingModelScale(kind);
            rtf.localScale = new Vector3(modelScale, modelScale, modelScale);
            rig.OrientTf = rtf;
            rig.ModelScale = modelScale;

            var hdBundle = isHeavy ? _heavyHdBundle : _lightHdBundle;
            bool useHd = hdBundle != null && hdBundle.Nodes.Count > 0;
            rig.CabinMeta = useHd ? hdBundle.CabinMeta : CreateDefaultCabinMeta(isHeavy);

            // 创建专用容器节点（拓展舱移动组、3D 家具父节点）
            Transform MakeChildContainer(string cName)
            {
                var cGo = new GameObject(cName);
                cGo.hideFlags = HideFlags.HideAndDontSave;
                cGo.layer = renderLayer;
                cGo.transform.SetParent(rtf, false);
                cGo.transform.localPosition = Vector3.zero;
                cGo.transform.localRotation = Quaternion.identity;
                cGo.transform.localScale = Vector3.one;
                return cGo.transform;
            }

            if (isHeavy)
            {
                rig.SlideOutLeftTf = MakeChildContainer("ZedRV_SlideOutLeft");
                rig.SlideOutRightTf = MakeChildContainer("ZedRV_SlideOutRight");
                rig.JacksExtTf = MakeChildContainer("ZedRV_JacksExt");
            }
            rig.FurnitureRootTf = MakeChildContainer("ZedRV_FurnMain");
            rig.RoofDeckFurnitureRootTf = MakeChildContainer("ZedRV_FurnRoofDeck");

            var meshDict = useHd ? hdBundle.Nodes : (isHeavy ? _heavyMeshes : _lightMeshes);

            void SpawnNode(string nodeName, RvUpgradeSlot? upgradeSlot)
            {
                if (!meshDict.TryGetValue(nodeName, out var mesh) || mesh == null)
                    return;

                Transform targetParent = rtf;
                int wallZone = 0;
                bool parentedAtSharedPivot = false;
                if (nodeName == "shutters_door" && rig.DoorNodeTf != null)
                {
                    targetParent = rig.DoorNodeTf;
                    parentedAtSharedPivot = true;
                }
                else if (isHeavy)
                {
                    if (nodeName.StartsWith("slideout_left", StringComparison.Ordinal) || nodeName == "shutters_sl")
                    {
                        targetParent = rig.SlideOutLeftTf;
                        wallZone = 1;
                    }
                    else if (nodeName.StartsWith("slideout_right", StringComparison.Ordinal) || nodeName == "shutters_sr" || nodeName == "awning")
                    {
                        targetParent = rig.SlideOutRightTf;
                        wallZone = 2;
                    }
                    else if (nodeName == "jacks_ext")
                    {
                        targetParent = rig.JacksExtTf;
                    }
                }

                var go = new GameObject("RV3D_" + nodeName);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = renderLayer;
                go.transform.SetParent(targetParent, false);
                Vector3 pivotUnity = Vector3.zero;
                if (!parentedAtSharedPivot && useHd && hdBundle.NodePivotsUnity.TryGetValue(nodeName, out var pv))
                    pivotUnity = pv;
                go.transform.localPosition = pivotUnity;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mf.sharedMesh = mesh;
                mr.sharedMaterial = rig.BaseMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                rig.AllRenderers.Add(mr);

                MeshRenderer wallOverlayMr = null;
                MeshRenderer wallPaintOverlayMr = null;
                if (useHd && hdBundle.InteriorFloorMeshes.TryGetValue(nodeName, out var flOvMesh) && flOvMesh != null)
                {
                    var fGo = new GameObject("RV3D_IntFloor_" + nodeName);
                    fGo.hideFlags = HideFlags.HideAndDontSave;
                    fGo.layer = renderLayer;
                    fGo.transform.SetParent(go.transform, false);
                    fGo.transform.localPosition = Vector3.zero;
                    fGo.transform.localRotation = Quaternion.identity;
                    fGo.transform.localScale = Vector3.one;
                    var fMf = fGo.AddComponent<MeshFilter>();
                    var fMr = fGo.AddComponent<MeshRenderer>();
                    fMf.sharedMesh = flOvMesh;
                    fMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    fMr.receiveShadows = false;
                    fGo.SetActive(false);
                    rig.AllRenderers.Add(fMr);
                    rig.InteriorFloorRenderers.Add(fMr);
                }
                if (useHd && hdBundle.InteriorFloorPaintMeshes.TryGetValue(nodeName, out var flPaintMesh) && flPaintMesh != null)
                {
                    var fpGo = new GameObject("RV3D_IntFloorPaint_" + nodeName);
                    fpGo.hideFlags = HideFlags.HideAndDontSave;
                    fpGo.layer = renderLayer;
                    fpGo.transform.SetParent(go.transform, false);
                    fpGo.transform.localPosition = Vector3.zero;
                    fpGo.transform.localRotation = Quaternion.identity;
                    fpGo.transform.localScale = Vector3.one;
                    var fpMf = fpGo.AddComponent<MeshFilter>();
                    var fpMr = fpGo.AddComponent<MeshRenderer>();
                    fpMf.sharedMesh = flPaintMesh;
                    fpMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    fpMr.receiveShadows = false;
                    fpGo.SetActive(false);
                    rig.AllRenderers.Add(fpMr);
                    rig.InteriorFloorPaintRenderers.Add(fpMr);
                }
                if (useHd && hdBundle.InteriorWallMeshes.TryGetValue(nodeName, out var wlOvMesh) && wlOvMesh != null)
                {
                    var wGo = new GameObject("RV3D_IntWall_" + nodeName);
                    wGo.hideFlags = HideFlags.HideAndDontSave;
                    wGo.layer = renderLayer;
                    wGo.transform.SetParent(go.transform, false);
                    wGo.transform.localPosition = Vector3.zero;
                    wGo.transform.localRotation = Quaternion.identity;
                    wGo.transform.localScale = Vector3.one;
                    var wMf = wGo.AddComponent<MeshFilter>();
                    var wMr = wGo.AddComponent<MeshRenderer>();
                    wMf.sharedMesh = wlOvMesh;
                    wMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    wMr.receiveShadows = false;
                    wGo.SetActive(false);
                    rig.AllRenderers.Add(wMr);
                    rig.InteriorWallRenderers.Add(wMr);
                    wallOverlayMr = wMr;
                }
                if (useHd && hdBundle.InteriorWallPaintMeshes.TryGetValue(nodeName, out var wlPaintMesh) && wlPaintMesh != null)
                {
                    var wpGo = new GameObject("RV3D_IntWallPaint_" + nodeName);
                    wpGo.hideFlags = HideFlags.HideAndDontSave;
                    wpGo.layer = renderLayer;
                    wpGo.transform.SetParent(go.transform, false);
                    wpGo.transform.localPosition = Vector3.zero;
                    wpGo.transform.localRotation = Quaternion.identity;
                    wpGo.transform.localScale = Vector3.one;
                    var wpMf = wpGo.AddComponent<MeshFilter>();
                    var wpMr = wpGo.AddComponent<MeshRenderer>();
                    wpMf.sharedMesh = wlPaintMesh;
                    wpMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    wpMr.receiveShadows = false;
                    wpGo.SetActive(false);
                    rig.AllRenderers.Add(wpMr);
                    rig.InteriorWallPaintRenderers.Add(wpMr);
                    wallPaintOverlayMr = wpMr;
                }

                if (nodeName == "door_right")
                    rig.DoorNodeTf = go.transform;

                if (isHeavy &&
                    (nodeName == "slideout_left_wall_front" || nodeName == "slideout_left_wall_back" ||
                     nodeName == "slideout_left_floor" || nodeName == "slideout_left_roof" ||
                     nodeName == "slideout_right_wall_front" || nodeName == "slideout_right_wall_back" ||
                     nodeName == "slideout_right_floor" || nodeName == "slideout_right_roof"))
                {
                    bool isLeft = nodeName.StartsWith("slideout_left", StringComparison.Ordinal);
                    bool isRoofPart = nodeName.EndsWith("_roof", StringComparison.Ordinal);
                    rig.SlideOutFoldParts.Add(new Rv3DMeshRig.SlideOutFoldPart
                    {
                        Go = go,
                        Tf = go.transform,
                        BaseLocalPos = pivotUnity,
                        OuterPivotUnityX = isLeft ? -1.28f : +1.28f,
                        IsRoofPart = isRoofPart,
                    });
                }

                if (nodeName == "roof" || nodeName == "slideout_left_roof" || nodeName == "slideout_right_roof")
                {
                    rig.RoofCoverObjects.Add(go);
                }
                else if (nodeName == "cab" || nodeName == "bullbar")
                {
                    rig.CabRenderers.Add(mr);
                }
                else if (nodeName == "rear_deck")
                {
                    rig.RoofDeckRenderers.Add(mr);
                }
                else if (nodeName == "wall_front" || nodeName == "wall_back" ||
                         nodeName == "wall_left" || nodeName == "wall_right" ||
                         nodeName == "wall_left_front" || nodeName == "wall_left_back" ||
                         nodeName == "wall_right_front" || nodeName == "wall_right_back" ||
                         nodeName == "door_right" || nodeName == "shutters_door" ||
                         nodeName == "slideout_left" || nodeName == "slideout_right" ||
                         nodeName == "slideout_left_wall_front" || nodeName == "slideout_left_wall_back" ||
                         nodeName == "slideout_left_wall_outer" || nodeName == "shutters_sl" ||
                         nodeName == "slideout_right_wall_front" || nodeName == "slideout_right_wall_back" ||
                         nodeName == "slideout_right_wall_outer" || nodeName == "shutters_sr" ||
                         nodeName == "awning")
                {
                    float wallFloorZ = isHeavy ? 0.885f : 0.72f;
                    Vector3 centerBp = new Vector3(0f, 0f, wallFloorZ);
                    Vector2 outNorm = new Vector2(0f, -1f);
                    Vector2 segA = Vector2.zero;
                    Vector2 segB = Vector2.zero;
                    bool isOuter = false;
                    bool isDoor = false;
                    bool isFront = false;
                    bool isBack = false;

                    if (nodeName == "wall_front")
                    {
                        float fy = isHeavy ? -1.64f : -1.12f;
                        float fxHalf = isHeavy ? 1.24f : 1.04f;
                        centerBp = new Vector3(0f, fy, wallFloorZ);
                        segA = new Vector2(-fxHalf, fy);
                        segB = new Vector2(+fxHalf, fy);
                        outNorm = new Vector2(0f, -1f);
                        isOuter = true;
                        isFront = true;
                    }
                    else if (nodeName == "wall_back")
                    {
                        float by = isHeavy ? +1.80f : +2.50f;
                        float bxHalf = isHeavy ? 1.24f : 1.04f;
                        centerBp = new Vector3(0f, by, wallFloorZ);
                        segA = new Vector2(-bxHalf, by);
                        segB = new Vector2(+bxHalf, by);
                        outNorm = new Vector2(0f, +1f);
                        isOuter = true;
                        isBack = true;
                    }
                    else if (nodeName == "wall_left")
                    {
                        float lx = isHeavy ? +1.19f : +1.00f;
                        centerBp = new Vector3(lx, isHeavy ? +0.10f : +0.70f, wallFloorZ);
                        segA = new Vector2(lx, isHeavy ? -1.64f : -1.12f);
                        segB = new Vector2(lx, isHeavy ? +1.80f : +2.50f);
                        outNorm = new Vector2(+1f, 0f);
                        isOuter = !isHeavy;
                    }
                    else if (nodeName == "wall_right")
                    {
                        float rx = isHeavy ? -1.19f : -1.00f;
                        centerBp = new Vector3(rx, isHeavy ? +0.10f : +0.70f, wallFloorZ);
                        segA = new Vector2(rx, isHeavy ? -1.64f : -1.12f);
                        segB = new Vector2(rx, isHeavy ? +1.80f : +2.50f);
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = !isHeavy;
                    }
                    else if (nodeName == "wall_left_front")
                    {
                        centerBp = new Vector3(+1.19f, -1.06f, wallFloorZ);
                        segA = new Vector2(+1.19f, -1.69f);
                        segB = new Vector2(+1.19f, -0.44f);
                        outNorm = new Vector2(+1f, 0f);
                        isOuter = false;
                    }
                    else if (nodeName == "wall_left_back")
                    {
                        centerBp = new Vector3(+1.19f, +1.565f, wallFloorZ);
                        segA = new Vector2(+1.19f, +1.28f);
                        segB = new Vector2(+1.19f, +1.85f);
                        outNorm = new Vector2(+1f, 0f);
                        isOuter = false;
                    }
                    else if (nodeName == "wall_right_front")
                    {
                        centerBp = new Vector3(-1.19f, -1.06f, wallFloorZ);
                        segA = new Vector2(-1.19f, -1.69f);
                        segB = new Vector2(-1.19f, -0.44f);
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = false;
                    }
                    else if (nodeName == "wall_right_back")
                    {
                        centerBp = new Vector3(-1.19f, +1.565f, wallFloorZ);
                        segA = new Vector2(-1.19f, +1.28f);
                        segB = new Vector2(-1.19f, +1.85f);
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = false;
                    }
                    else if (nodeName == "door_right" || nodeName == "shutters_door")
                    {
                        float dx = isHeavy ? -1.20f : -1.00f;
                        centerBp = new Vector3(dx, isHeavy ? -1.06f : -0.70f, wallFloorZ);
                        segA = new Vector2(dx, isHeavy ? -1.38f : -0.98f);
                        segB = new Vector2(dx, isHeavy ? -0.74f : -0.42f);
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = !isHeavy;
                        isDoor = true;
                    }
                    else if (nodeName == "slideout_left")
                    {
                        centerBp = new Vector3(+1.24f, +0.42f, wallFloorZ);
                        segA = new Vector2(+1.24f, -0.46f);
                        segB = new Vector2(+1.24f, +1.30f);
                        outNorm = new Vector2(+1f, 0f);
                        isOuter = true;
                    }
                    else if (nodeName == "slideout_right")
                    {
                        centerBp = new Vector3(-1.24f, +0.42f, wallFloorZ);
                        segA = new Vector2(-1.24f, -0.46f);
                        segB = new Vector2(-1.24f, +1.30f);
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = true;
                    }
                    else if (nodeName == "slideout_left_wall_front")
                    {
                        centerBp = new Vector3(+0.73f, -0.405f, wallFloorZ);
                        segA = new Vector2(+0.18f, -0.405f);
                        segB = new Vector2(+1.195f, -0.405f);
                        outNorm = new Vector2(0f, -1f);
                        isOuter = false;
                    }
                    else if (nodeName == "slideout_left_wall_back")
                    {
                        centerBp = new Vector3(+0.73f, +1.245f, wallFloorZ);
                        segA = new Vector2(+0.18f, +1.245f);
                        segB = new Vector2(+1.195f, +1.245f);
                        outNorm = new Vector2(0f, +1f);
                        isOuter = false;
                    }
                    else if (nodeName == "slideout_left_wall_outer" || nodeName == "shutters_sl")
                    {
                        float cx = nodeName == "shutters_sl" ? +1.32f : +1.24f;
                        centerBp = new Vector3(cx, +0.42f, wallFloorZ);
                        segA = new Vector2(cx, -0.46f);
                        segB = new Vector2(cx, +1.30f);
                        outNorm = new Vector2(+1f, 0f);
                        isOuter = true;
                    }
                    else if (nodeName == "slideout_right_wall_front")
                    {
                        centerBp = new Vector3(-0.73f, -0.405f, wallFloorZ);
                        segA = new Vector2(-1.195f, -0.405f);
                        segB = new Vector2(-0.18f, -0.405f);
                        outNorm = new Vector2(0f, -1f);
                        isOuter = false;
                    }
                    else if (nodeName == "slideout_right_wall_back")
                    {
                        centerBp = new Vector3(-0.73f, +1.245f, wallFloorZ);
                        segA = new Vector2(-1.195f, +1.245f);
                        segB = new Vector2(-0.18f, +1.245f);
                        outNorm = new Vector2(0f, +1f);
                        isOuter = false;
                    }
                    else if (nodeName == "slideout_right_wall_outer" || nodeName == "shutters_sr" || nodeName == "awning")
                    {
                        float cx = nodeName == "awning"
                            ? (isHeavy ? -1.35f : -1.08f)
                            : (nodeName == "shutters_sr" ? -1.32f : -1.24f);
                        float cy = nodeName == "awning"
                            ? (isHeavy ? +0.42f : +1.09f)
                            : +0.42f;
                        centerBp = new Vector3(cx, cy, wallFloorZ);
                        if (nodeName == "awning")
                        {
                            segA = new Vector2(cx, isHeavy ? -0.44f : -0.05f);
                            segB = new Vector2(cx, isHeavy ? +1.28f : +2.25f);
                        }
                        else
                        {
                            segA = new Vector2(cx, -0.46f);
                            segB = new Vector2(cx, +1.30f);
                        }
                        outNorm = new Vector2(-1f, 0f);
                        isOuter = true;
                    }

                    rig.CabinWallRenderers.Add(new Rv3DMeshRig.WallSortEntry
                    {
                        Mr = mr,
                        OverlayMr = wallOverlayMr,
                        PaintOverlayMr = wallPaintOverlayMr,
                        CenterBp = centerBp,
                        OutwardNormalBp = outNorm,
                        SegA_Bp = segA,
                        SegB_Bp = segB,
                        Zone = wallZone,
                        IsOuterBoundary = isOuter,
                        IsDoor = isDoor,
                        IsFrontWall = isFront,
                        IsBackWall = isBack,
                    });
                }

                if (useHd && hdBundle.WheelMetas.TryGetValue(nodeName, out var wm))
                {
                    rig.WheelNodes.Add(new Rv3DMeshRig.WheelNodeRig
                    {
                        Tf = go.transform,
                        Steerable = wm.Steerable,
                        Radius = wm.Radius,
                        SpinDeg = 0f,
                    });
                }

                if (upgradeSlot.HasValue)
                {
                    if (!rig.UpgradeNodes.TryGetValue(upgradeSlot.Value, out var uList))
                    {
                        uList = new List<GameObject>(3);
                        rig.UpgradeNodes[upgradeSlot.Value] = uList;
                    }
                    uList.Add(go);
                    go.SetActive(false);
                }
            }

            if (useHd)
            {
                foreach (var kv in meshDict)
                {
                    if (!UpgradeNodeNames.Contains(kv.Key))
                        SpawnNode(kv.Key, null);
                }
            }
            else
            {
                SpawnNode("base", null);
            }

            for (int i = 0; i < UpgradeNodeMap.Length; i++)
            {
                SpawnNode(UpgradeNodeMap[i].Value, UpgradeNodeMap[i].Key);
            }

            if (includeTurret)
            {
                BuildProceduralRoofTurret(rig, isHeavy, renderLayer);
            }
            else
            {
                float floorZ = rig.CabinMeta != null ? rig.CabinMeta.RoofDeckBounds.FloorZ : (isHeavy ? 1.90f : 1.71f);
                rig.TurretMountBp = isHeavy
                    ? new Vector3(0f, +2.36f, floorZ + 0.005f)
                    : new Vector3(0f, -0.35f, floorZ + 0.005f);
            }

            return rig;
        }

        internal static void EnsureRoofTurretBuiltForRig(Rv3DMeshRig rig, RvKind kind, int renderLayer)
        {
            if (rig == null || rig.TurretRootGo != null) return;
            BuildProceduralRoofTurret(rig, kind == RvKind.HeavyExpandable, renderLayer);
        }

        private static Texture2D _turretPaletteTex;
        private static Texture2D _turretFlashTex;

        private static void EnsureTurretTextures()
        {
            if (_turretPaletteTex == null)
            {
                // 8 色块：0=底座暗钢, 1=防弹钢盾灰, 2=枪匣铁, 3=高亮铬钢, 4=琥珀战术条, 5=黄铜弹链, 6=墨黑握把, 7=深绿弹箱
                var cols = new Color32[]
                {
                    new Color32(42, 46, 52, 255),
                    new Color32(82, 88, 96, 255),
                    new Color32(30, 32, 36, 255),
                    new Color32(150, 158, 168, 255),
                    new Color32(218, 134, 42, 255),
                    new Color32(198, 154, 62, 255),
                    new Color32(22, 23, 25, 255),
                    new Color32(64, 78, 54, 255),
                };
                _turretPaletteTex = new Texture2D(64, 8, TextureFormat.RGBA32, false);
                _turretPaletteTex.hideFlags = HideFlags.HideAndDontSave;
                _turretPaletteTex.filterMode = FilterMode.Point;
                var px = new Color32[64 * 8];
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        int idx = Mathf.Clamp(x / 8, 0, 7);
                        px[y * 64 + x] = cols[idx];
                    }
                }
                _turretPaletteTex.SetPixels32(px);
                _turretPaletteTex.Apply(false, false);
            }
            if (_turretFlashTex == null)
            {
                _turretFlashTex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                _turretFlashTex.hideFlags = HideFlags.HideAndDontSave;
                var px = new Color32[16];
                var c = new Color32(255, 212, 92, 255);
                for (int i = 0; i < 16; i++) px[i] = c;
                _turretFlashTex.SetPixels32(px);
                _turretFlashTex.Apply(false, false);
            }
        }

        private static Mesh BuildTurretBoxMesh(string meshName, Vector3 center, Vector3 size, int colorIdx)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float uMid = (colorIdx * 8f + 4f) / 64f;
            Vector2 uv = new Vector2(uMid, 0.5f);

            var corners = new Vector3[]
            {
                center + new Vector3(-hx, -hy, -hz),
                center + new Vector3(+hx, -hy, -hz),
                center + new Vector3(+hx, +hy, -hz),
                center + new Vector3(-hx, +hy, -hz),
                center + new Vector3(-hx, -hy, +hz),
                center + new Vector3(+hx, -hy, +hz),
                center + new Vector3(+hx, +hy, +hz),
                center + new Vector3(-hx, +hy, +hz),
            };
            int[,] faces =
            {
                {0,1,2,3}, // -Z back
                {5,4,7,6}, // +Z front
                {4,0,3,7}, // -X left
                {1,5,6,2}, // +X right
                {3,2,6,7}, // +Y top
                {4,5,1,0}, // -Y bottom
            };
            Vector3[] norms =
            {
                Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down
            };
            var verts = new Vector3[24];
            var nrms = new Vector3[24];
            var uvs = new Vector2[24];
            var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int vi = f * 4;
                verts[vi + 0] = corners[faces[f, 0]];
                verts[vi + 1] = corners[faces[f, 1]];
                verts[vi + 2] = corners[faces[f, 2]];
                verts[vi + 3] = corners[faces[f, 3]];
                for (int k = 0; k < 4; k++)
                {
                    nrms[vi + k] = norms[f];
                    uvs[vi + k] = uv;
                }
                int ti = f * 6;
                tris[ti + 0] = vi + 0;
                tris[ti + 1] = vi + 2;
                tris[ti + 2] = vi + 1;
                tris[ti + 3] = vi + 0;
                tris[ti + 4] = vi + 3;
                tris[ti + 5] = vi + 2;
            }
            var m = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices((Il2CppStructArray<Vector3>)verts);
            m.SetNormals((Il2CppStructArray<Vector3>)nrms);
            m.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
            m.SetTriangles((Il2CppStructArray<int>)tris, 0);
            m.RecalculateBounds();
            return m;
        }

        private static void BuildProceduralRoofTurret(Rv3DMeshRig rig, bool isHeavy, int renderLayer)
        {
            if (rig == null || rig.OrientTf == null) return;
            EnsureTurretTextures();
            EnsureHdTurretLoaded(isHeavy, ZedRVPlugin.ModDirectory);

            rig.TurretFlashMat = CreateInstanceTurretFlashMaterial(rig.BaseMat);

            // 安装锚点：避开太阳能板与后护栏，重型位于狙击平台中央 (+2.36)，轻型位于前顶 (-0.35)
            float floorZ = rig.CabinMeta != null ? rig.CabinMeta.RoofDeckBounds.FloorZ : (isHeavy ? 1.90f : 1.71f);
            Vector3 mountBp = isHeavy
                ? new Vector3(0f, +2.36f, floorZ + 0.005f)
                : new Vector3(0f, -0.35f, floorZ + 0.005f);
            rig.TurretMountBp = mountBp;

            var root = new GameObject("RV3D_RoofTurret");
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = renderLayer;
            root.transform.SetParent(rig.OrientTf, false);
            root.transform.localPosition = MapPointBpToUnity(mountBp);
            root.transform.localRotation = Quaternion.identity;
            float turScale = isHeavy ? Rv3DMeshRig.TurretVisualScaleHeavy : Rv3DMeshRig.TurretVisualScaleLight;
            root.transform.localScale = new Vector3(turScale, turScale, turScale);
            rig.TurretRootGo = root;

            var hdAsset = isHeavy ? _heavyHdTurret : _lightHdTurret;
            if (hdAsset != null && hdAsset.BaseMesh != null && hdAsset.YawMesh != null && hdAsset.BarrelLMesh != null)
            {
                rig.TurretMat = CreateInstanceTurretMaterial(isHeavy, rig.BaseMat);

                // role: 0=base(Pass1), 1=seat(独立前后夹心), 2=upper(盾/机匣/炮管, 独立前后夹心)
                MeshRenderer AttachHdMeshPart(string name, Transform parent, Vector3 localPos, Mesh mesh, int role, bool isFlash = false)
                {
                    var go = new GameObject(name);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.layer = renderLayer;
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = localPos;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    var mf = go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mf.sharedMesh = mesh;
                    mr.sharedMaterial = isFlash ? rig.TurretFlashMat : rig.TurretMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    rig.AllRenderers.Add(mr);
                    rig.TurretRenderers.Add(mr);
                    if (role == 0) rig.TurretBaseRenderers.Add(mr);
                    else if (role == 1) rig.TurretSeatRenderers.Add(mr);
                    else rig.TurretUpperRenderers.Add(mr);
                    return mr;
                }

                // 1. 高精 3D 底座转盘（永驻 Pass 1 背景层）
                AttachHdMeshPart("HD_TurretBase", root.transform, hdAsset.BasePivotU, hdAsset.BaseMesh, role: 0);

                // 2. 高精 3D 旋转防弹盾/机匣/弹箱弹链总成（按深度自动进入 Pass 1 / Pass 2 立体夹心）
                var yawGo = new GameObject("TurretYawPivot");
                yawGo.hideFlags = HideFlags.HideAndDontSave;
                yawGo.layer = renderLayer;
                yawGo.transform.SetParent(root.transform, false);
                yawGo.transform.localPosition = hdAsset.YawPivotU;
                yawGo.transform.localRotation = Quaternion.identity;
                yawGo.transform.localScale = Vector3.one;
                rig.TurretYawTf = yawGo.transform;

                AttachHdMeshPart("HD_TurretYaw", yawGo.transform, Vector3.zero, hdAsset.YawMesh, role: 2);

                // 2.5 独立座舱/座椅与后围甲（跟随 TurretYawPivot 旋转，但按自身深度独立前后夹心）
                if (hdAsset.SeatMesh != null)
                {
                    AttachHdMeshPart("HD_TurretSeat", yawGo.transform, hdAsset.SeatPivotU - hdAsset.YawPivotU, hdAsset.SeatMesh, role: 1);
                }

                // 3. 左枪管枢轴（保持精确偏移，后坐力沿局部 -Z 滑动）
                var bLGo = new GameObject("BarrelLeftPivot");
                bLGo.hideFlags = HideFlags.HideAndDontSave;
                bLGo.layer = renderLayer;
                bLGo.transform.SetParent(yawGo.transform, false);
                bLGo.transform.localPosition = hdAsset.BarrelLPivotU - hdAsset.YawPivotU;
                rig.TurretBarrelLeftTf = bLGo.transform;
                rig.TurretBarrelLeftBasePos = bLGo.transform.localPosition;
                AttachHdMeshPart("HD_BarrelL", bLGo.transform, Vector3.zero, hdAsset.BarrelLMesh, role: 2);
                rig.TurretMuzzleLocalLeftU = hdAsset.MuzzleLLocalU;
                Vector3 flashSize = isHeavy ? new Vector3(0.20f, 0.20f, 0.34f) : new Vector3(0.14f, 0.14f, 0.26f);
                rig.TurretMuzzleFlashL = AttachHdMeshPart(
                    "FlashL", bLGo.transform, Vector3.zero,
                    BuildTurretBoxMesh("Turret_FlashL", hdAsset.MuzzleLLocalU, flashSize, 0),
                    role: 2, isFlash: true);
                rig.TurretMuzzleFlashL.enabled = false;

                // 4. 重型双联右枪管枢轴
                if (isHeavy && hdAsset.BarrelRMesh != null)
                {
                    var bRGo = new GameObject("BarrelRightPivot");
                    bRGo.hideFlags = HideFlags.HideAndDontSave;
                    bRGo.layer = renderLayer;
                    bRGo.transform.SetParent(yawGo.transform, false);
                    bRGo.transform.localPosition = hdAsset.BarrelRPivotU - hdAsset.YawPivotU;
                    rig.TurretBarrelRightTf = bRGo.transform;
                    rig.TurretBarrelRightBasePos = bRGo.transform.localPosition;
                    AttachHdMeshPart("HD_BarrelR", bRGo.transform, Vector3.zero, hdAsset.BarrelRMesh, role: 2);
                    rig.TurretMuzzleLocalRightU = hdAsset.MuzzleRLocalU;
                    rig.TurretMuzzleFlashR = AttachHdMeshPart(
                        "FlashR", bRGo.transform, Vector3.zero,
                        BuildTurretBoxMesh("Turret_FlashR", hdAsset.MuzzleRLocalU, flashSize, 0),
                        role: 2, isFlash: true);
                    rig.TurretMuzzleFlashR.enabled = false;
                }
                else
                {
                    rig.TurretMuzzleLocalRightU = hdAsset.MuzzleLLocalU;
                }
            }
            else
            {
                rig.TurretMat = CreateBaseUnlitMaterial(_turretPaletteTex, rig.BaseMat);

                MeshRenderer AddPart(string n, Transform parent, Vector3 localPos, Vector3 center, Vector3 size, int colIdx, bool isBasePart, bool isFlash = false)
                {
                    var go = new GameObject(n);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.layer = renderLayer;
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = localPos;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    var mf = go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mf.sharedMesh = BuildTurretBoxMesh("Turret_" + n, center, size, colIdx);
                    mr.sharedMaterial = isFlash ? rig.TurretFlashMat : rig.TurretMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    rig.AllRenderers.Add(mr);
                    rig.TurretRenderers.Add(mr);
                    if (isBasePart) rig.TurretBaseRenderers.Add(mr);
                    else rig.TurretUpperRenderers.Add(mr);
                    return mr;
                }

                AddPart("BaseRing", root.transform, Vector3.zero, new Vector3(0f, 0.04f, 0f), new Vector3(isHeavy ? 0.64f : 0.50f, 0.08f, isHeavy ? 0.64f : 0.50f), 0, true);
                AddPart("PedestalCol", root.transform, Vector3.zero, new Vector3(0f, 0.16f, 0f), new Vector3(0.24f, 0.22f, 0.24f), 2, true);
                AddPart("RingAmber", root.transform, Vector3.zero, new Vector3(0f, 0.09f, 0f), new Vector3(isHeavy ? 0.52f : 0.40f, 0.03f, isHeavy ? 0.52f : 0.40f), 4, true);

                var yawGo = new GameObject("TurretYawPivot");
                yawGo.hideFlags = HideFlags.HideAndDontSave;
                yawGo.layer = renderLayer;
                yawGo.transform.SetParent(root.transform, false);
                yawGo.transform.localPosition = new Vector3(0f, 0.28f, 0f);
                yawGo.transform.localRotation = Quaternion.identity;
                yawGo.transform.localScale = Vector3.one;
                rig.TurretYawTf = yawGo.transform;

                float shieldW = isHeavy ? 0.68f : 0.50f;
                float shieldH = isHeavy ? 0.34f : 0.28f;
                AddPart("ShieldL", yawGo.transform, Vector3.zero, new Vector3(-shieldW * 0.29f, 0.14f, 0.18f), new Vector3(shieldW * 0.42f, shieldH, 0.045f), 1, false);
                AddPart("ShieldR", yawGo.transform, Vector3.zero, new Vector3(+shieldW * 0.29f, 0.14f, 0.18f), new Vector3(shieldW * 0.42f, shieldH, 0.045f), 1, false);
                AddPart("ShieldLower", yawGo.transform, Vector3.zero, new Vector3(0f, 0.03f, 0.18f), new Vector3(shieldW, 0.12f, 0.045f), 0, false);
                AddPart("ShieldStripe", yawGo.transform, Vector3.zero, new Vector3(0f, shieldH * 0.65f, 0.195f), new Vector3(shieldW * 0.85f, 0.03f, 0.02f), 4, false);

                AddPart("Receiver", yawGo.transform, Vector3.zero, new Vector3(0f, 0.13f, -0.02f), new Vector3(isHeavy ? 0.30f : 0.18f, 0.14f, 0.42f), 2, false);
                AddPart("GripBar", yawGo.transform, Vector3.zero, new Vector3(0f, 0.11f, -0.25f), new Vector3(0.24f, 0.06f, 0.05f), 6, false);

                if (isHeavy)
                {
                    AddPart("AmmoDrumL", yawGo.transform, Vector3.zero, new Vector3(-0.24f, 0.10f, 0.02f), new Vector3(0.14f, 0.16f, 0.22f), 7, false);
                    AddPart("AmmoDrumR", yawGo.transform, Vector3.zero, new Vector3(+0.24f, 0.10f, 0.02f), new Vector3(0.14f, 0.16f, 0.22f), 7, false);
                    AddPart("AmmoBelt", yawGo.transform, Vector3.zero, new Vector3(0f, 0.17f, 0.04f), new Vector3(0.38f, 0.035f, 0.08f), 5, false);

                    var bLGo = new GameObject("BarrelLeftPivot");
                    bLGo.hideFlags = HideFlags.HideAndDontSave; bLGo.layer = renderLayer;
                    bLGo.transform.SetParent(yawGo.transform, false);
                    bLGo.transform.localPosition = new Vector3(-0.085f, 0.14f, 0.18f);
                    rig.TurretBarrelLeftTf = bLGo.transform;
                    rig.TurretBarrelLeftBasePos = bLGo.transform.localPosition;
                    AddPart("BarrelL", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.34f), new Vector3(0.055f, 0.055f, 0.68f), 3, false);
                    AddPart("MuzzleL", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.69f), new Vector3(0.08f, 0.08f, 0.09f), 2, false);
                    rig.TurretMuzzleLocalLeftU = new Vector3(0f, 0f, 0.74f);
                    rig.TurretMuzzleFlashL = AddPart("FlashL", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.84f), new Vector3(0.10f, 0.10f, 0.18f), 0, false, isFlash: true);
                    rig.TurretMuzzleFlashL.enabled = false;

                    var bRGo = new GameObject("BarrelRightPivot");
                    bRGo.hideFlags = HideFlags.HideAndDontSave; bRGo.layer = renderLayer;
                    bRGo.transform.SetParent(yawGo.transform, false);
                    bRGo.transform.localPosition = new Vector3(+0.085f, 0.14f, 0.18f);
                    rig.TurretBarrelRightTf = bRGo.transform;
                    rig.TurretBarrelRightBasePos = bRGo.transform.localPosition;
                    AddPart("BarrelR", bRGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.34f), new Vector3(0.055f, 0.055f, 0.68f), 3, false);
                    AddPart("MuzzleR", bRGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.69f), new Vector3(0.08f, 0.08f, 0.09f), 2, false);
                    rig.TurretMuzzleLocalRightU = new Vector3(0f, 0f, 0.74f);
                    rig.TurretMuzzleFlashR = AddPart("FlashR", bRGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.84f), new Vector3(0.10f, 0.10f, 0.18f), 0, false, isFlash: true);
                    rig.TurretMuzzleFlashR.enabled = false;
                }
                else
                {
                    AddPart("AmmoBox", yawGo.transform, Vector3.zero, new Vector3(-0.16f, 0.10f, 0.02f), new Vector3(0.13f, 0.14f, 0.20f), 7, false);
                    AddPart("AmmoBelt", yawGo.transform, Vector3.zero, new Vector3(-0.08f, 0.16f, 0.03f), new Vector3(0.14f, 0.03f, 0.07f), 5, false);

                    var bLGo = new GameObject("BarrelLeftPivot");
                    bLGo.hideFlags = HideFlags.HideAndDontSave; bLGo.layer = renderLayer;
                    bLGo.transform.SetParent(yawGo.transform, false);
                    bLGo.transform.localPosition = new Vector3(0f, 0.14f, 0.18f);
                    rig.TurretBarrelLeftTf = bLGo.transform;
                    rig.TurretBarrelLeftBasePos = bLGo.transform.localPosition;
                    AddPart("Barrel", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.30f), new Vector3(0.06f, 0.06f, 0.60f), 3, false);
                    AddPart("Muzzle", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.61f), new Vector3(0.085f, 0.085f, 0.08f), 2, false);
                    rig.TurretMuzzleLocalLeftU = new Vector3(0f, 0f, 0.66f);
                    rig.TurretMuzzleLocalRightU = new Vector3(0f, 0f, 0.66f);
                    rig.TurretMuzzleFlashL = AddPart("Flash", bLGo.transform, Vector3.zero, new Vector3(0f, 0f, 0.75f), new Vector3(0.10f, 0.10f, 0.18f), 0, false, isFlash: true);
                    rig.TurretMuzzleFlashL.enabled = false;
                }
            }

            if (!rig.UpgradeNodes.TryGetValue(RvUpgradeSlot.RoofTurret, out var turList))
            {
                turList = new List<GameObject>(2);
                rig.UpgradeNodes[RvUpgradeSlot.RoofTurret] = turList;
            }
            turList.Add(root);
            root.SetActive(false);
        }
    }
}
