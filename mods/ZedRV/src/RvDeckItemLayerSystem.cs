using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedRV
{
    internal enum RvItemSurface
    {
        Ground = 0,
        Cabin = 1,
        Roof = 2,
    }

    /// <summary>
    /// 房车弹壳与地面掉落物三层空间归属与渲染分层系统（车底地面 Ground / 车厢内部 Cabin / 车顶 Roof）：
    /// - 在 3D 车厢内部或车顶开火/丢弃产生的弹壳与物品，按 3D 地板/顶甲板局部坐标精确锚定随车移动；
    ///   人在车外盖顶时隐藏车内弹壳（绝不穿透屋顶），人在车内掀顶时隐藏车顶弹壳（绝不浮在室内头顶）。
    /// - 落在房车底盘/车顶视觉阴影投影下的真实车底地面弹壳/物品，自动把渲染层级与 SortingGroup 压到房车车身 Quad 下方并抑制穿墙外框，驶离后无损恢复。
    /// </summary>
    internal static class RvDeckItemLayerSystem
    {
        private sealed class AttachedItemEntry
        {
            public BasicItem Item;
            public RvItemSurface Surface;
            public string RvUid;
            public Vector2 BpPos;
            public int Zone; // 0=main, 1=slideout_l, 2=slideout_r, 3=roof
            public float CreatedTime;
            public bool Suppressed;
            public bool SavedSort;
            public int OrigLayerId;
            public int OrigOrder;
            public int OrigGroupLayerId;
            public int OrigGroupOrder;
        }

        private sealed class UnderHullEntry
        {
            public BasicItem Item;
            public int OrigLayerId;
            public int OrigOrder;
            public int OrigGroupLayerId;
            public int OrigGroupOrder;
        }

        private struct HullRvSnapshot
        {
            public float PosX, PosY;
            public float MinX, MaxX, MinY, MaxY;
            public int QLayer, QOrder;
            public bool IsHeavy, CabinVis;
            public float XHalf, YMin, YMax, SlideTravel;
            public RvFastPlaneProjector Proj;

            private bool HitFootprintAtZ(float wx, float wy, float testZ)
            {
                Proj.World2DToCabinBp(wx, wy, testZ, out float bx, out float by);
                if (by < YMin || by > YMax) return false;
                if (bx >= -XHalf && bx <= XHalf) return true;
                if (SlideTravel > 0.02f && by >= -0.46f && by <= +1.30f &&
                    bx >= (-XHalf - SlideTravel) && bx <= (+XHalf + SlideTravel))
                    return true;
                return false;
            }

            public bool IsOccluded(float wx, float wy)
            {
                if (wx < MinX || wx > MaxX || wy < MinY || wy > MaxY) return false;
                float dx = wx - PosX;
                float dy = wy - PosY;
                if (dx * dx + dy * dy > 52f) return false;

                if (HitFootprintAtZ(wx, wy, 0f)) return true;
                if (HitFootprintAtZ(wx, wy, IsHeavy ? 0.90f : 0.72f)) return true;
                if (!CabinVis && HitFootprintAtZ(wx, wy, IsHeavy ? 1.88f : 1.63f)) return true;
                return false;
            }
        }

        private const int MaxAttachCount = 768;
        private const float SettleSeconds = 0.42f;

        private static readonly Dictionary<IntPtr, AttachedItemEntry> _attached = new Dictionary<IntPtr, AttachedItemEntry>(128);
        private static readonly Dictionary<IntPtr, UnderHullEntry> _underHull = new Dictionary<IntPtr, UnderHullEntry>(128);
        private static readonly List<RvVehicleAttachment> _rvScratch = new List<RvVehicleAttachment>(8);
        private static readonly List<HullRvSnapshot> _hullRvs = new List<HullRvSnapshot>(8);
        private static readonly List<IntPtr> _removePtrScratch = new List<IntPtr>(32);
        private static readonly HashSet<IntPtr> _stillUnderScratch = new HashSet<IntPtr>();
        private static float _lastGroundScanAt;
        private static int _lastGroundItemCount = -1;
        private static int _lastHullRvCount = -1;
        private static float _lastRvMotionSig = float.NaN;

        internal static void Dispose()
        {
            foreach (var kv in _underHull)
            {
                if (kv.Value?.Item != null)
                {
                    RestoreGroundItemSort(kv.Value.Item, kv.Value);
                }
            }
            _underHull.Clear();

            foreach (var kv in _attached)
            {
                if (kv.Value?.Item != null)
                {
                    RestoreAttachedItemSort(kv.Value.Item, kv.Value);
                }
            }
            _attached.Clear();
            _hullRvs.Clear();
            _lastGroundScanAt = 0f;
            _lastGroundItemCount = -1;
            _lastHullRvCount = -1;
            _lastRvMotionSig = float.NaN;
        }

        internal static void OnBasicItemInitPostfix(BasicItem bi)
        {
            if (bi == null || !GameController.initFinishFlag) return;
            IntPtr ptr = bi.Pointer;
            _attached.Remove(ptr);
            _underHull.Remove(ptr);

            try
            {
                var rv = RvManager.LocalPlayerCurrentRv;
                var ctrl = rv?.CabinCtrl;
                var player = GameController.instance?.playerCharacter;
                if (rv == null || ctrl == null || rv.Vehicle == null || player == null) return;

                Vector2 itemPos = bi.transform.position;
                Vector2 playerPos = player.transform.position;
                if ((itemPos - playerPos).sqrMagnitude > 4.4f * 4.4f) return;

                // 情况一：玩家在 3D 车厢内部开火抛壳或丢物
                if (ctrl.IsLocalInsideCabin)
                {
                    var meta = ctrl.GetMeta();
                    float floorZ = meta.MainBounds.FloorZ;
                    if (!ctrl.TryWorld2DToCabinBp(itemPos, floorZ, 0, out Vector3 bp3))
                        return;

                    float bx = bp3.x;
                    float by = bp3.y;
                    int zone = -1;

                    if (ctrl.IsSlideOutPhysicallyOpen && meta.HasSlideOut)
                    {
                        if (meta.SlideOutLeftBounds != null && meta.SlideOutLeftBounds.ContainsPoint(bx, by, 0.28f))
                            zone = 1;
                        else if (meta.SlideOutRightBounds != null && meta.SlideOutRightBounds.ContainsPoint(bx, by, 0.28f))
                            zone = 2;
                    }
                    if (zone < 0 && meta.MainBounds.ContainsPoint(bx, by, 0.28f))
                    {
                        zone = 0;
                    }
                    if (zone < 0) return; // 从敞门或窗口掉出车外地面 -> 交由地面层处理

                    RvBpRect clampRect = zone == 1 ? meta.SlideOutLeftBounds :
                        (zone == 2 ? meta.SlideOutRightBounds : meta.MainBounds);
                    Vector2 clamped = ClampToRect(clampRect, bx, by, 0.08f);

                    AddAttachedEntry(bi, rv.Uid, RvItemSurface.Cabin, clamped, zone);
                    return;
                }

                // 情况二：玩家在车顶露台或操作车顶机枪塔时抛壳或丢物
                if (ctrl.IsLocalOnRoofDeck || RvRoofTurretSystem.IsLocalInTurretOf(rv))
                {
                    float roofZ = rv.Kind == RvKind.HeavyExpandable ? 1.88f : 1.63f;
                    if (!ctrl.TryWorld2DToCabinBp(itemPos, roofZ, 3, out Vector3 bp3))
                        return;

                    float rxMin = rv.Kind == RvKind.HeavyExpandable ? -1.22f : -1.02f;
                    float rxMax = rv.Kind == RvKind.HeavyExpandable ? +1.22f : +1.02f;
                    float ryMin = rv.Kind == RvKind.HeavyExpandable ? -1.62f : -1.10f;
                    float ryMax = rv.Kind == RvKind.HeavyExpandable ? +3.20f : +2.48f;

                    // 宽容 0.35m 识别站在车顶边缘/炮塔甩出弹壳；飞出过远则自然掉往地面
                    if (bp3.x < rxMin - 0.35f || bp3.x > rxMax + 0.35f ||
                        bp3.y < ryMin - 0.35f || bp3.y > ryMax + 0.35f)
                        return;

                    Vector2 clamped = new Vector2(
                        Mathf.Clamp(bp3.x, rxMin + 0.08f, rxMax - 0.08f),
                        Mathf.Clamp(bp3.y, ryMin + 0.08f, ryMax - 0.08f));
                    AddAttachedEntry(bi, rv.Uid, RvItemSurface.Roof, clamped, 3);
                }
            }
            catch { }
        }

        private static Vector2 ClampToRect(RvBpRect rect, float x, float y, float margin)
        {
            if (rect == null) return new Vector2(x, y);
            return new Vector2(
                Mathf.Clamp(x, rect.XMin + margin, rect.XMax - margin),
                Mathf.Clamp(y, rect.YMin + margin, rect.YMax - margin));
        }

        private static void AddAttachedEntry(BasicItem bi, string rvUid, RvItemSurface surface, Vector2 bpPos, int zone)
        {
            if (_attached.Count >= MaxAttachCount)
            {
                // 淘汰最早一条，防止长时间扫射囤壳超限
                IntPtr oldestPtr = IntPtr.Zero;
                float oldestTime = float.MaxValue;
                foreach (var kv in _attached)
                {
                    if (kv.Value == null) { oldestPtr = kv.Key; break; }
                    if (kv.Value.CreatedTime < oldestTime)
                    {
                        oldestTime = kv.Value.CreatedTime;
                        oldestPtr = kv.Key;
                    }
                }
                if (oldestPtr != IntPtr.Zero)
                {
                    if (_attached.TryGetValue(oldestPtr, out var oldE) && oldE?.Item != null)
                        RestoreAttachedItemSort(oldE.Item, oldE);
                    _attached.Remove(oldestPtr);
                }
            }

            var entry = new AttachedItemEntry
            {
                Item = bi,
                Surface = surface,
                RvUid = rvUid ?? "",
                BpPos = bpPos,
                Zone = zone,
                CreatedTime = Time.unscaledTime,
                Suppressed = false,
            };
            CaptureOriginalSort(bi, out entry.OrigLayerId, out entry.OrigOrder, out entry.OrigGroupLayerId, out entry.OrigGroupOrder);
            entry.SavedSort = true;
            _attached[bi.Pointer] = entry;
        }

        internal static bool ShouldSuppressOutline(BasicItem bi)
        {
            if (bi == null) return false;
            IntPtr ptr = bi.Pointer;
            if (_attached.TryGetValue(ptr, out var a) && a != null && a.Suppressed)
                return true;
            if (_underHull.ContainsKey(ptr))
                return true;
            return false;
        }

        internal static void TickLateUpdate()
        {
            try
            {
                if (!GameController.initFinishFlag) return;
                RvVehicleAttachment.PruneAndCollect(_rvScratch);
                if (_rvScratch.Count == 0 && _attached.Count == 0 && _underHull.Count == 0)
                    return;

                var player = GameController.instance?.playerCharacter;
                int playerSortLayerId = (player != null && player.foot1SR != null) ? player.foot1SR.sortingLayerID : 0;

                // 1. 更新所有附着在车厢 / 车顶层的弹壳与物品
                if (_attached.Count > 0)
                {
                    Dictionary<string, RvVehicleAttachment> rvByUid = null;
                    if (_rvScratch.Count > 0)
                    {
                        rvByUid = new Dictionary<string, RvVehicleAttachment>(_rvScratch.Count, StringComparer.Ordinal);
                        for (int i = 0; i < _rvScratch.Count; i++)
                        {
                            var rv = _rvScratch[i];
                            if (rv != null && !string.IsNullOrEmpty(rv.Uid) && rv.Vehicle != null)
                                rvByUid[rv.Uid] = rv;
                        }
                    }
                    UpdateAttachedItems(rvByUid, playerSortLayerId);
                }

                // 2. 更新落入任意房车车底/车身投影阴影下的 Ground 层物品
                UpdateGroundItemsUnderHull(playerSortLayerId);
            }
            catch { }
        }

        private static void UpdateAttachedItems(Dictionary<string, RvVehicleAttachment> rvByUid, int playerSortLayerId)
        {
            if (_attached.Count == 0) return;
            _removePtrScratch.Clear();
            float now = Time.unscaledTime;

            foreach (var kv in _attached)
            {
                IntPtr ptr = kv.Key;
                var e = kv.Value;
                if (e == null || e.Item == null || e.Item.gameObject == null || !e.Item.gameObject.activeInHierarchy)
                {
                    _removePtrScratch.Add(ptr);
                    continue;
                }

                if (rvByUid == null || !rvByUid.TryGetValue(e.RvUid, out var rv) || rv?.CabinCtrl == null)
                {
                    RestoreAttachedItemSort(e.Item, e);
                    _removePtrScratch.Add(ptr);
                    continue;
                }

                var ctrl = rv.CabinCtrl;
                var meta = ctrl.GetMeta();
                bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
                bool isRoof = e.Surface == RvItemSurface.Roof;

                float planeZ = isRoof
                    ? (isHeavy ? 1.88f : 1.63f)
                    : ((e.Zone == 1 && meta.SlideOutLeftBounds != null)
                        ? meta.SlideOutLeftBounds.FloorZ
                        : ((e.Zone == 2 && meta.SlideOutRightBounds != null)
                            ? meta.SlideOutRightBounds.FloorZ
                            : meta.MainBounds.FloorZ));

                // 在抛壳飞翔的前 0.42s 内先随原版落地，再精确钳位到车厢/车顶平面锚定随车移动
                if (now - e.CreatedTime < SettleSeconds)
                {
                    if (ctrl.TryWorld2DToCabinBp((Vector2)e.Item.transform.position, planeZ, 0, out Vector3 curBp3))
                    {
                        if (isRoof)
                        {
                            float rxMin = isHeavy ? -1.16f : -0.96f;
                            float rxMax = isHeavy ? +1.16f : +0.96f;
                            float ryMin = isHeavy ? -1.56f : -1.04f;
                            float ryMax = isHeavy ? +3.14f : +2.42f;
                            e.BpPos = new Vector2(Mathf.Clamp(curBp3.x, rxMin, rxMax), Mathf.Clamp(curBp3.y, ryMin, ryMax));
                        }
                        else
                        {
                            RvBpRect clampRect = e.Zone == 1 ? meta.SlideOutLeftBounds :
                                (e.Zone == 2 ? meta.SlideOutRightBounds : meta.MainBounds);
                            if (clampRect != null)
                                e.BpPos = ClampToRect(clampRect, curBp3.x, curBp3.y, 0.08f);
                        }
                    }
                }
                else
                {
                    float drawBpX = e.BpPos.x;
                    if (!isRoof && meta.HasSlideOut)
                    {
                        if (e.Zone == 1) drawBpX -= meta.SlideOutTravelX * (1f - ctrl.SlideOutProgress);
                        else if (e.Zone == 2) drawBpX += meta.SlideOutTravelX * (1f - ctrl.SlideOutProgress);
                    }
                    Vector2 wp = ctrl.CabinBpToWorld2D(new Vector3(drawBpX, e.BpPos.y, planeZ), 0);
                    Vector3 curPos = e.Item.transform.position;
                    e.Item.transform.position = new Vector3(wp.x, wp.y, curPos.z);
                }

                bool cabinVisible = ctrl.IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(ctrl) && !Rv3DDecorateMode.IsRoofModeActive);
                bool roofVisible = !cabinVisible;

                if (e.Surface == RvItemSurface.Cabin)
                {
                    bool slideStowed = (e.Zone == 1 || e.Zone == 2) && ctrl.SlideOutProgress < 0.82f;
                    if (!cabinVisible || slideStowed)
                    {
                        e.Suppressed = true;
                        ApplyItemRenderState(e.Item, visible: false, playerSortLayerId, -42, suppressOutline: true);
                    }
                    else
                    {
                        e.Suppressed = false;
                        // 在车厢双层模式 bgQuad(-20) 上方、角色(0) 脚下
                        ApplyItemRenderState(e.Item, visible: true, playerSortLayerId, -8, suppressOutline: false);
                    }
                }
                else // Roof
                {
                    if (!roofVisible)
                    {
                        e.Suppressed = true;
                        ApplyItemRenderState(e.Item, visible: false, playerSortLayerId, -42, suppressOutline: true);
                    }
                    else if (ctrl.IsLocalOnRoofDeck || RvRoofTurretSystem.IsLocalInTurretOf(rv))
                    {
                        e.Suppressed = false;
                        ApplyItemRenderState(e.Item, visible: true, playerSortLayerId, -6, suppressOutline: false);
                    }
                    else
                    {
                        e.Suppressed = false;
                        var qMr = rv.GetQuadMeshRendererPublic();
                        int rLayer = qMr != null ? qMr.sortingLayerID : playerSortLayerId;
                        int rOrder = qMr != null ? qMr.sortingOrder + 2 : 2;
                        ApplyItemRenderState(e.Item, visible: true, rLayer, rOrder, suppressOutline: false);
                    }
                }
            }

            for (int i = 0; i < _removePtrScratch.Count; i++)
                _attached.Remove(_removePtrScratch[i]);
        }

        private static void RestoreAllUnderHullItems()
        {
            if (_underHull.Count == 0) return;
            foreach (var kv in _underHull)
            {
                if (kv.Value?.Item != null)
                    RestoreGroundItemSort(kv.Value.Item, kv.Value);
            }
            _underHull.Clear();
        }

        private static void UpdateGroundItemsUnderHull(int playerSortLayerId)
        {
            _hullRvs.Clear();
            float allMinX = float.MaxValue, allMaxX = float.MinValue;
            float allMinY = float.MaxValue, allMaxY = float.MinValue;
            float motionSig = 0f;

            for (int r = 0; r < _rvScratch.Count; r++)
            {
                var rv = _rvScratch[r];
                var veh = rv?.Vehicle;
                var ctrl = rv?.CabinCtrl;
                if (veh == null || ctrl == null || !veh.isInScreen || veh.layerHiddenFlag)
                    continue;
                if (!ctrl.TryBuildFastPlaneProjector(out var proj))
                    continue;

                Vector3 rvPos = veh.transform.position;
                float rotZ = veh.transform.eulerAngles.z;
                bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
                float slideProg = ctrl.SlideOutProgress;
                bool cabinVis = ctrl.IsLocalInsideCabin || (Rv3DDecorateMode.IsActiveFor(ctrl) && !Rv3DDecorateMode.IsRoofModeActive);
                var qMr = rv.GetQuadMeshRendererPublic();
                int qLayer = qMr != null ? qMr.sortingLayerID : playerSortLayerId;
                int qOrder = qMr != null ? qMr.sortingOrder : 0;

                const float hullRadius = 7.25f; // 覆盖原 (itemPos - rvPos).sqrMagnitude <= 52f
                float minX = rvPos.x - hullRadius;
                float maxX = rvPos.x + hullRadius;
                float minY = rvPos.y - hullRadius;
                float maxY = rvPos.y + hullRadius;

                _hullRvs.Add(new HullRvSnapshot
                {
                    PosX = rvPos.x,
                    PosY = rvPos.y,
                    MinX = minX,
                    MaxX = maxX,
                    MinY = minY,
                    MaxY = maxY,
                    QLayer = qLayer,
                    QOrder = qOrder,
                    IsHeavy = isHeavy,
                    CabinVis = cabinVis,
                    XHalf = isHeavy ? 1.26f : 1.06f,
                    YMin = isHeavy ? -3.22f : -2.52f,
                    YMax = isHeavy ? +3.26f : +2.56f,
                    SlideTravel = (isHeavy && slideProg > 0.15f) ? ctrl.GetMeta().SlideOutTravelX * slideProg : 0f,
                    Proj = proj,
                });

                if (minX < allMinX) allMinX = minX;
                if (maxX > allMaxX) allMaxX = maxX;
                if (minY < allMinY) allMinY = minY;
                if (maxY > allMaxY) allMaxY = maxY;

                float w = 1f + r * 0.37f;
                motionSig += (rvPos.x * 1.13f + rvPos.y * 2.71f + rotZ * 0.17f + slideProg * 13.1f + (cabinVis ? 7.3f : 0f)) * w;
            }

            if (_hullRvs.Count == 0)
            {
                RestoreAllUnderHullItems();
                _lastHullRvCount = 0;
                _lastRvMotionSig = float.NaN;
                _lastGroundItemCount = -1;
                return;
            }

            var activeList = BasicItem.activeObjects;
            int itemCount = activeList != null ? activeList.Count : 0;
            if (itemCount == 0)
            {
                RestoreAllUnderHullItems();
                _lastGroundItemCount = 0;
                _lastHullRvCount = _hullRvs.Count;
                _lastRvMotionSig = motionSig;
                return;
            }

            float now = Time.unscaledTime;
            bool rvChanged = _hullRvs.Count != _lastHullRvCount ||
                             float.IsNaN(_lastRvMotionSig) ||
                             Mathf.Abs(motionSig - _lastRvMotionSig) > 0.002f;
            bool countChanged = itemCount != _lastGroundItemCount;
            float minInterval = (rvChanged || countChanged) ? 0.05f : 0.25f;
            if (_lastGroundScanAt > 0f && now - _lastGroundScanAt < minInterval)
                return;

            _lastGroundScanAt = now;
            _lastHullRvCount = _hullRvs.Count;
            _lastRvMotionSig = motionSig;
            _lastGroundItemCount = itemCount;

            _stillUnderScratch.Clear();
            int hullCount = _hullRvs.Count;
            for (int i = 0; i < itemCount; i++)
            {
                var bi = activeList[i];
                if (bi == null) continue;
                IntPtr ptr = bi.Pointer;
                if (_attached.ContainsKey(ptr)) continue;

                var tf = bi.transform;
                if (tf == null) continue;
                Vector3 itemPos3 = tf.position;
                if (itemPos3.x < allMinX || itemPos3.x > allMaxX || itemPos3.y < allMinY || itemPos3.y > allMaxY)
                    continue;

                GameObject go = bi.gameObject;
                if (go == null || !go.activeInHierarchy) continue;

                int minHullOrder = int.MaxValue;
                int hullLayer = playerSortLayerId;
                bool occluded = false;

                for (int r = 0; r < hullCount; r++)
                {
                    var snap = _hullRvs[r];
                    if (snap.IsOccluded(itemPos3.x, itemPos3.y))
                    {
                        occluded = true;
                        if (snap.QOrder < minHullOrder)
                        {
                            minHullOrder = snap.QOrder;
                            hullLayer = snap.QLayer;
                        }
                    }
                }

                if (occluded)
                {
                    _stillUnderScratch.Add(ptr);
                    if (!_underHull.TryGetValue(ptr, out var uEntry))
                    {
                        uEntry = new UnderHullEntry { Item = bi };
                        CaptureOriginalSort(bi, out uEntry.OrigLayerId, out uEntry.OrigOrder, out uEntry.OrigGroupLayerId, out uEntry.OrigGroupOrder);
                        _underHull[ptr] = uEntry;
                    }
                    int targetOrder = Mathf.Min(minHullOrder, -20) - 16;
                    ApplyItemRenderState(bi, visible: true, hullLayer, targetOrder, suppressOutline: true);
                }
            }

            if (_underHull.Count > 0)
            {
                _removePtrScratch.Clear();
                foreach (var kv in _underHull)
                {
                    if (!_stillUnderScratch.Contains(kv.Key))
                    {
                        if (kv.Value?.Item != null)
                            RestoreGroundItemSort(kv.Value.Item, kv.Value);
                        _removePtrScratch.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _removePtrScratch.Count; i++)
                    _underHull.Remove(_removePtrScratch[i]);
            }
        }

        private static void CaptureOriginalSort(
            BasicItem bi,
            out int layerId,
            out int order,
            out int grpLayerId,
            out int grpOrder)
        {
            layerId = 0;
            order = 0;
            grpLayerId = 0;
            grpOrder = 0;
            try
            {
                var sr = bi.spriteRenderer != null ? bi.spriteRenderer : bi.rootSpriteRenderer;
                if (sr != null)
                {
                    layerId = sr.sortingLayerID;
                    order = sr.sortingOrder;
                }
                if (bi.standSortingGroup != null)
                {
                    grpLayerId = bi.standSortingGroup.sortingLayerID;
                    grpOrder = bi.standSortingGroup.sortingOrder;
                }
            }
            catch { }
        }

        private static void RestoreAttachedItemSort(BasicItem bi, AttachedItemEntry e)
        {
            if (bi == null || !e.SavedSort) return;
            try
            {
                if (bi.spriteRenderer != null)
                {
                    bi.spriteRenderer.enabled = true;
                    bi.spriteRenderer.sortingLayerID = e.OrigLayerId;
                    bi.spriteRenderer.sortingOrder = e.OrigOrder;
                }
                if (bi.rootSpriteRenderer != null && bi.rootSpriteRenderer != bi.spriteRenderer)
                {
                    bi.rootSpriteRenderer.enabled = true;
                    bi.rootSpriteRenderer.sortingLayerID = e.OrigLayerId;
                    bi.rootSpriteRenderer.sortingOrder = e.OrigOrder;
                }
                if (bi.standSortingGroup != null)
                {
                    bi.standSortingGroup.sortingLayerID = e.OrigGroupLayerId;
                    bi.standSortingGroup.sortingOrder = e.OrigGroupOrder;
                }
            }
            catch { }
        }

        private static void RestoreGroundItemSort(BasicItem bi, UnderHullEntry u)
        {
            if (bi == null) return;
            try
            {
                if (bi.spriteRenderer != null)
                {
                    bi.spriteRenderer.sortingLayerID = u.OrigLayerId;
                    bi.spriteRenderer.sortingOrder = u.OrigOrder;
                }
                if (bi.rootSpriteRenderer != null && bi.rootSpriteRenderer != bi.spriteRenderer)
                {
                    bi.rootSpriteRenderer.sortingLayerID = u.OrigLayerId;
                    bi.rootSpriteRenderer.sortingOrder = u.OrigOrder;
                }
                if (bi.standSortingGroup != null)
                {
                    bi.standSortingGroup.sortingLayerID = u.OrigGroupLayerId;
                    bi.standSortingGroup.sortingOrder = u.OrigGroupOrder;
                }
            }
            catch { }
        }

        private static void ApplyItemRenderState(
            BasicItem bi,
            bool visible,
            int sortingLayerId,
            int sortingOrder,
            bool suppressOutline)
        {
            if (bi == null) return;
            try
            {
                if (bi.standSortingGroup != null)
                {
                    if (bi.standSortingGroup.sortingLayerID != sortingLayerId)
                        bi.standSortingGroup.sortingLayerID = sortingLayerId;
                    if (bi.standSortingGroup.sortingOrder != sortingOrder)
                        bi.standSortingGroup.sortingOrder = sortingOrder;
                }
                if (bi.spriteRenderer != null)
                {
                    if (bi.spriteRenderer.enabled != visible) bi.spriteRenderer.enabled = visible;
                    if (bi.spriteRenderer.sortingLayerID != sortingLayerId)
                        bi.spriteRenderer.sortingLayerID = sortingLayerId;
                    if (bi.spriteRenderer.sortingOrder != sortingOrder)
                        bi.spriteRenderer.sortingOrder = sortingOrder;
                }
                if (bi.rootSpriteRenderer != null && bi.rootSpriteRenderer != bi.spriteRenderer)
                {
                    if (bi.rootSpriteRenderer.enabled != visible) bi.rootSpriteRenderer.enabled = visible;
                    if (bi.rootSpriteRenderer.sortingLayerID != sortingLayerId)
                        bi.rootSpriteRenderer.sortingLayerID = sortingLayerId;
                    if (bi.rootSpriteRenderer.sortingOrder != sortingOrder)
                        bi.rootSpriteRenderer.sortingOrder = sortingOrder;
                }
                if (suppressOutline && bi.outlineGO != null && bi.outlineGO.activeSelf)
                {
                    bi.outlineGO.SetActive(false);
                }
            }
            catch { }
        }
    }
}
