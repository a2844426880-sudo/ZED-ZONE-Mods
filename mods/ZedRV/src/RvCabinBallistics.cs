using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    /// <summary>
    /// 房车生活舱装甲围墙防穿透与窗口射界系统：
    /// - 玩家在 3D 房车车厢内向外射击（或外部子弹射向有玩家的车厢内）时：
    ///   只有【未关闭防弹百叶的真 3D 车窗（含重型双侧拓展舱外窗）】与【敞开状态的防爆车门】允许子弹穿过；
    ///   其余装甲实墙与前/后隔断一律拦截子弹并触发金属跳弹火花 + 音效（同时彻底防止高速步枪及贴墙长枪管直接透射）。
    /// - 采用与车厢地板 (FloorZ) 对齐的零视差差分射线算法与凹面十字拓展舱全段顺序求交，消除 48° 俯视高度视差造成的车尾漏弹。
    /// - 车顶平台 / 车顶机枪塔 / 驾驶位不受生活舱墙体限制。
    /// </summary>
    internal static class RvCabinBallistics
    {
        private struct WallSeg
        {
            public Vector2 A;
            public Vector2 B;
            public bool IsHorizontal;
            public Vector2 OutNormal;
            public float Win0A;
            public float Win0B;
            public float Win1A;
            public float Win1B;
            public bool HasWin0;
            public bool HasWin1;
        }

        private struct WallHit
        {
            public float T;
            public Vector2 HitBp;
            public Vector2 OutNormal;
            public bool IsOpening;
        }

        private enum InsideEvalResult
        {
            WaitLater = 0,
            Cleared = 1,
            NeedTrack = 2,
            BlockedNow = 3,
        }

        private sealed class TrackedBullet
        {
            public RvVehicleAttachment Rv;
            public Vector2 LastWorldPos;
            public bool FromInside;
            public bool PendingOwnerResolve;
            public bool NeedsInsideInitEval;
        }

        private const float InsideRayLen = 12f;
        private const int MaxPtrCacheCount = 512;

        private static readonly Dictionary<IntPtr, TrackedBullet> _tracked = new Dictionary<IntPtr, TrackedBullet>(64);
        private static readonly Dictionary<IntPtr, RvVehicleAttachment> _ownRvIgnoreMap = new Dictionary<IntPtr, RvVehicleAttachment>(64);
        private static readonly HashSet<IntPtr> _blockedPtrs = new HashSet<IntPtr>(64);
        private static readonly HashSet<IntPtr> _clearedPtrs = new HashSet<IntPtr>(64);
        private static readonly List<WallSeg> _wallScratch = new List<WallSeg>(14);
        private static readonly List<WallHit> _hitsScratch = new List<WallHit>(14);
        private static readonly List<RvVehicleAttachment> _rvScanScratch = new List<RvVehicleAttachment>(8);

        private static float _lastToastAt = -99f;
        private static float _lastSoundAt = -99f;

        private static GameObject _sparkGo;
        private static ParticleSystem _sparkPs;
        private static ParticleSystemRenderer _sparkPsr;
        private static Texture2D _sparkTex;
        private static Material _sparkMat;
        private static AudioClip _cachedRicochetClip;
        private static bool _searchedRicochetClip;

        internal static void Dispose()
        {
            _tracked.Clear();
            _ownRvIgnoreMap.Clear();
            _blockedPtrs.Clear();
            _clearedPtrs.Clear();
            try { if (_sparkGo != null) UnityEngine.Object.Destroy(_sparkGo); } catch { }
            _sparkGo = null;
            _sparkPs = null;
            _sparkPsr = null;
        }

        private static void RegisterOwnRvIgnore(IntPtr ptr, RvVehicleAttachment rv)
        {
            if (rv == null) return;
            if (_ownRvIgnoreMap.Count >= MaxPtrCacheCount) _ownRvIgnoreMap.Clear();
            _ownRvIgnoreMap[ptr] = rv;
        }

        private static void MarkBlocked(IntPtr ptr)
        {
            if (_blockedPtrs.Count >= MaxPtrCacheCount) _blockedPtrs.Clear();
            _clearedPtrs.Remove(ptr);
            _tracked.Remove(ptr);
            _ownRvIgnoreMap.Remove(ptr);
            _blockedPtrs.Add(ptr);
        }

        private static void MarkCleared(IntPtr ptr)
        {
            if (_clearedPtrs.Count >= MaxPtrCacheCount) _clearedPtrs.Clear();
            _blockedPtrs.Remove(ptr);
            _tracked.Remove(ptr);
            _clearedPtrs.Add(ptr);
        }

        private static void ForceStopDeadBullet(BasicBullet bb)
        {
            if (bb == null) return;
            try
            {
                bb.bulletDamage = 0f;
                bb.bulletSpeed = 0f;
                bb.bounceTime = 0;
                bb.penetrateTime = 0;
                bb.enabled = false;
                if (bb.gameObject != null && bb.gameObject.activeSelf)
                    bb.gameObject.SetActive(false);
            }
            catch { }
        }

        internal static void OnBulletInitPostfix(BasicBullet bb)
        {
            if (bb == null) return;
            IntPtr ptr = bb.Pointer;
            // 防止对象池复用同指针残留上一次生命周期记录
            _blockedPtrs.Remove(ptr);
            _clearedPtrs.Remove(ptr);
            _tracked.Remove(ptr);
            _ownRvIgnoreMap.Remove(ptr);

            try
            {
                var player = GameController.instance?.playerCharacter;
                var hostRv = ResolvePlayerHostRv(player, out bool isInsideCabin, out _);
                if (hostRv == null || hostRv.Vehicle == null || player == null) return;

                Vector2 curWorld = bb.transform.position;
                Vector2 pPos = player.transform.position;
                bool isLocalShooter = bb.fireCharacter != null && bb.fireCharacter.Pointer == player.Pointer;
                bool nearPendingShooter = bb.fireCharacter == null && (curWorld - pPos).sqrMagnitude <= 3.6f * 3.6f;

                // 视觉假子弹 / 机枪塔等己方设备子弹：同样保证不会在车顶/车身处触发自身跳弹，但不走生活舱实墙截断
                if (bb.netVisualOnly || bb.playerSideDeviceSource)
                {
                    if (isLocalShooter || nearPendingShooter)
                    {
                        AddOwnRvCollidersToBulletIgnore(bb, hostRv, player);
                        RegisterOwnRvIgnore(ptr, hostRv);
                    }
                    return;
                }

                // 车顶平台 / 车顶机枪塔 / 驾驶位等非车厢内部区域：360° 自由射击，必须免疫脚下房车车身与外框碰撞体
                if (!isInsideCabin)
                {
                    if (isLocalShooter || nearPendingShooter)
                    {
                        AddOwnRvCollidersToBulletIgnore(bb, hostRv, player);
                        RegisterOwnRvIgnore(ptr, hostRv);
                    }
                    return;
                }

                var ctrl = hostRv.CabinCtrl;
                if (ctrl == null) return;

                // 场景一：车厢内部玩家本人开枪射击
                if (isLocalShooter)
                {
                    InsideEvalResult res = EvaluateInsideShooterBullet(bb, hostRv, player, out Vector2 trackOrigin);
                    if (res == InsideEvalResult.WaitLater || res == InsideEvalResult.NeedTrack)
                    {
                        _tracked[ptr] = new TrackedBullet
                        {
                            Rv = hostRv,
                            LastWorldPos = res == InsideEvalResult.NeedTrack ? trackOrigin : curWorld,
                            FromInside = true,
                            PendingOwnerResolve = false,
                            NeedsInsideInitEval = (res == InsideEvalResult.WaitLater),
                        };
                    }
                    return;
                }

                // 延迟赋主保护：极少数武器可能在 Init() 后才赋值 fireCharacter
                if (bb.fireCharacter == null)
                {
                    if ((curWorld - pPos).sqrMagnitude <= 3.2f * 3.2f &&
                        (ctrl.IsWorldPointInsideCabin(curWorld) || (curWorld - pPos).sqrMagnitude <= 2.4f * 2.4f))
                    {
                        AddOwnRvCollidersToBulletIgnore(bb, hostRv, player);
                        RegisterOwnRvIgnore(ptr, hostRv);
                        _tracked[ptr] = new TrackedBullet
                        {
                            Rv = hostRv,
                            LastWorldPos = curWorld,
                            FromInside = true,
                            PendingOwnerResolve = true,
                            NeedsInsideInitEval = true,
                        };
                        return;
                    }
                }

                // 场景二：玩家在车厢内部隐蔽，外部敌人朝房车方向射击
                float distToRvSq = ((Vector2)hostRv.Vehicle.transform.position - curWorld).sqrMagnitude;
                if (distToRvSq <= 45f * 45f && !ctrl.IsWorldPointInsideCabin(curWorld))
                {
                    _tracked[ptr] = new TrackedBullet
                    {
                        Rv = hostRv,
                        LastWorldPos = curWorld,
                        FromInside = false,
                        PendingOwnerResolve = false,
                        NeedsInsideInitEval = false,
                    };
                }
            }
            catch { }
        }

        internal static void OnArrowInitPostfix(BasicArrow arrow)
        {
            if (arrow == null) return;
            try
            {
                var player = GameController.instance?.playerCharacter;
                var hostRv = ResolvePlayerHostRv(player, out _, out _);
                if (hostRv == null || hostRv.Vehicle == null || player == null) return;

                bool isLocalShooter = arrow.fireCharacter != null && arrow.fireCharacter.Pointer == player.Pointer;
                bool nearPending = arrow.fireCharacter == null &&
                    ((Vector2)arrow.transform.position - (Vector2)player.transform.position).sqrMagnitude <= 3.6f * 3.6f;
                if (isLocalShooter || nearPending)
                {
                    AddOwnRvCollidersToHitSet(arrow.m_hitTargetIdSet, hostRv, player);
                }
            }
            catch { }
        }

        internal static bool OnBulletFixedUpdatePrefix(BasicBullet bb)
        {
            if (bb == null) return true;
            IntPtr ptr = bb.Pointer;
            if (_blockedPtrs.Contains(ptr))
            {
                ForceStopDeadBullet(bb);
                return false;
            }

            if (_ownRvIgnoreMap.TryGetValue(ptr, out var ignoreRv) && ignoreRv != null && ignoreRv.Vehicle != null)
            {
                try
                {
                    var hitSet = bb.m_hitTargetIdSet;
                    if (hitSet != null)
                    {
                        if (hitSet.Count == 0)
                            AddOwnRvCollidersToHitSet(hitSet, ignoreRv, GameController.instance?.playerCharacter);
                        else
                            ignoreRv.AddExteriorCollidersToBulletIgnore(hitSet);
                    }
                }
                catch { }
            }

            if (_clearedPtrs.Contains(ptr)) return true;

            if (_tracked.TryGetValue(ptr, out var st) && st != null &&
                (st.PendingOwnerResolve || st.NeedsInsideInitEval))
            {
                if (!ResolveAndEvaluatePendingInside(bb, st))
                {
                    return false;
                }
            }
            return true;
        }

        internal static void OnBulletUpdateHitCheckPostfix(BasicBullet bb, ref RaycastHit2D vanillaResult)
        {
            if (bb == null) return;
            IntPtr ptr = bb.Pointer;
            if (_blockedPtrs.Contains(ptr))
            {
                vanillaResult = default;
                ForceStopDeadBullet(bb);
                return;
            }
            if (_clearedPtrs.Contains(ptr)) return;
            if (!_tracked.TryGetValue(ptr, out var st) || st == null) return;

            try
            {
                var rv = st.Rv;
                var ctrl = rv?.CabinCtrl;
                if (rv == null || ctrl == null || rv.Vehicle == null || !rv.Vehicle.gameObject.activeInHierarchy)
                {
                    _tracked.Remove(ptr);
                    return;
                }

                if (st.PendingOwnerResolve || st.NeedsInsideInitEval)
                {
                    if (!ResolveAndEvaluatePendingInside(bb, st))
                    {
                        vanillaResult = default;
                        return;
                    }
                    if (_clearedPtrs.Contains(ptr) || !_tracked.ContainsKey(ptr))
                        return;
                }

                Vector2 curWorld = bb.transform.position;
                Vector2 dir = ((Vector2)bb.transform.right).normalized;
                if (dir.sqrMagnitude < 1e-4f)
                    dir = (curWorld - st.LastWorldPos).sqrMagnitude > 1e-5f ? (curWorld - st.LastWorldPos).normalized : Vector2.right;

                float floorZ = ctrl.GetMeta().MainBounds.FloorZ;
                float stepLen = Mathf.Max(0.85f, bb.bulletSpeed * Time.fixedDeltaTime + 0.35f);
                Vector2 segA = st.LastWorldPos;
                Vector2 segB = curWorld + dir * stepLen;

                if (!ctrl.TryWorld2DToCabinBp(segA, floorZ, 0, out Vector3 bpA3) ||
                    !ctrl.TryWorld2DToCabinBp(segB, floorZ, 0, out Vector3 bpB3))
                {
                    st.LastWorldPos = curWorld;
                    return;
                }

                Vector2 bpA = new Vector2(bpA3.x, bpA3.y);
                Vector2 bpB = new Vector2(bpB3.x, bpB3.y);
                BuildWallsForRv(rv, _wallScratch);
                CollectSegHits(bpA, bpB, 0f, 1f, _wallScratch, _hitsScratch);

                if (TryFindFirstSolidHit(_hitsScratch, out WallHit solidHit, out _))
                {
                    Vector2 hitWorld = ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x, solidHit.HitBp.y, floorZ), 0);
                    float distFromCur = Vector2.Dot(hitWorld - curWorld, dir);
                    float vanillaDist = vanillaResult.collider != null ? vanillaResult.distance : float.MaxValue;
                    bool vanillaHitEnemy = false;
                    if (vanillaResult.collider != null)
                    {
                        var ch = vanillaResult.collider.GetComponentInParent<BasicCharacterController>();
                        if (ch != null && !ch.isPlayer && !ch.deadFlag && ch.IsTargetableByHumans)
                            vanillaHitEnemy = true;
                    }

                    // 若原版射线已经命中的敌人在撞墙之前（包含室内/贴墙），优先让子弹命中敌人，绝不提前销毁
                    if (!(vanillaHitEnemy && vanillaDist <= distFromCur + 0.08f) && distFromCur <= vanillaDist + 0.12f)
                    {
                        vanillaResult = default;
                        MarkBlocked(ptr);

                        Vector2 normWorld = (ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x + solidHit.OutNormal.x, solidHit.HitBp.y + solidHit.OutNormal.y, floorZ), 0) - hitWorld).normalized;
                        Vector2 bounceDir = st.FromInside ? -normWorld : normWorld;
                        if (bounceDir.sqrMagnitude < 1e-4f) bounceDir = -dir;
                        BlockBulletAtWall(bb, rv, hitWorld, bounceDir, showHint: st.FromInside);
                        return;
                    }
                }

                st.LastWorldPos = curWorld;
                if (((Vector2)rv.Vehicle.transform.position - curWorld).sqrMagnitude > 50f * 50f)
                {
                    _tracked.Remove(ptr);
                }
            }
            catch
            {
                _tracked.Remove(ptr);
            }
        }

        internal static bool OnBulletOnHitPrefix(BasicBullet bb, RaycastHit2D hit, ref bool result)
        {
            if (bb == null) return true;
            IntPtr ptr = bb.Pointer;
            if (_blockedPtrs.Contains(ptr))
            {
                result = false;
                ForceStopDeadBullet(bb);
                return false;
            }
            if (hit.collider != null && _ownRvIgnoreMap.TryGetValue(ptr, out var ignoreRv) && IsOwnRvCollider(ignoreRv, hit.collider))
            {
                try
                {
                    var hitSet = bb.m_hitTargetIdSet;
                    if (hitSet != null)
                    {
                        hitSet.Add(hit.collider.GetInstanceID());
                        AddOwnRvCollidersToHitSet(hitSet, ignoreRv, GameController.instance?.playerCharacter);
                    }
                }
                catch { }
                result = false;
                return false;
            }

            // 车外/外部视角向贴近或穿入房车的僵尸开枪时：若附近或弹道上有活体敌人，自动放行穿过房车壳体碰撞体，绝不吞子弹
            if (hit.collider != null)
            {
                var lp = GameController.instance?.playerCharacter;
                bool isLocalPlayerBullet = lp != null && (bb.fireCharacter == null || bb.fireCharacter.Pointer == lp.Pointer);
                if (isLocalPlayerBullet && TryFindRvOwningCollider(hit.collider, out var hitRv))
                {
                    Vector2 shotDir = ((Vector2)bb.transform.right).sqrMagnitude > 1e-4f
                        ? ((Vector2)bb.transform.right).normalized
                        : Vector2.right;
                    if (HasLiveEnemyNearRvAlongRay(hitRv, hit.point, shotDir))
                    {
                        try
                        {
                            var hitSet = bb.m_hitTargetIdSet;
                            if (hitSet != null)
                            {
                                hitSet.Add(hit.collider.GetInstanceID());
                                AddOwnRvCollidersToHitSet(hitSet, hitRv, lp);
                            }
                            RegisterOwnRvIgnore(ptr, hitRv);
                        }
                        catch { }
                        result = false;
                        return false;
                    }
                }
            }

            if (_clearedPtrs.Contains(ptr)) return true;
            if (!_tracked.TryGetValue(ptr, out var st) || st == null) return true;

            try
            {
                if (st.PendingOwnerResolve || st.NeedsInsideInitEval)
                {
                    if (!ResolveAndEvaluatePendingInside(bb, st))
                    {
                        result = false;
                        return false;
                    }
                    if (_clearedPtrs.Contains(ptr) || !_tracked.ContainsKey(ptr))
                        return true;
                }

                var rv = st.Rv;
                var ctrl = rv?.CabinCtrl;
                if (rv == null || ctrl == null || rv.Vehicle == null) return true;

                float floorZ = ctrl.GetMeta().MainBounds.FloorZ;
                Vector2 dir = ((Vector2)bb.transform.right).normalized;
                Vector2 hitPt = hit.collider != null ? hit.point : (Vector2)bb.transform.position;
                Vector2 segA = st.LastWorldPos;
                Vector2 segB = hitPt + dir * 0.08f;

                if (ctrl.TryWorld2DToCabinBp(segA, floorZ, 0, out Vector3 bpA3) &&
                    ctrl.TryWorld2DToCabinBp(segB, floorZ, 0, out Vector3 bpB3))
                {
                    BuildWallsForRv(rv, _wallScratch);
                    CollectSegHits(new Vector2(bpA3.x, bpA3.y), new Vector2(bpB3.x, bpB3.y), 0f, 1f, _wallScratch, _hitsScratch);
                    if (TryFindFirstSolidHit(_hitsScratch, out WallHit solidHit, out _))
                    {
                        Vector2 wallWorld = ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x, solidHit.HitBp.y, floorZ), 0);
                        float distWall = Vector2.Dot(wallWorld - segA, dir);
                        float distTarget = Vector2.Dot(hitPt - segA, dir);
                        bool targetIsEnemy = false;
                        if (hit.collider != null)
                        {
                            var ch = hit.collider.GetComponentInParent<BasicCharacterController>();
                            if (ch != null && !ch.isPlayer && !ch.deadFlag && ch.IsTargetableByHumans)
                                targetIsEnemy = true;
                        }
                        if (distWall < distTarget - (targetIsEnemy ? 0.04f : -0.12f))
                        {
                            result = false;
                            MarkBlocked(ptr);
                            Vector2 normWorld = (ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x + solidHit.OutNormal.x, solidHit.HitBp.y + solidHit.OutNormal.y, floorZ), 0) - wallWorld).normalized;
                            Vector2 bounceDir = st.FromInside ? -normWorld : normWorld;
                            if (bounceDir.sqrMagnitude < 1e-4f) bounceDir = -dir;
                            BlockBulletAtWall(bb, rv, wallWorld, bounceDir, showHint: st.FromInside);
                            return false;
                        }
                    }
                }
            }
            catch { }
            return true;
        }

        internal static void OnBulletDestroyPrefix(BasicBullet bb)
        {
            if (bb == null) return;
            IntPtr ptr = bb.Pointer;
            _tracked.Remove(ptr);
            _ownRvIgnoreMap.Remove(ptr);
            _blockedPtrs.Remove(ptr);
            _clearedPtrs.Remove(ptr);
        }

        private static bool ResolveAndEvaluatePendingInside(BasicBullet bb, TrackedBullet st)
        {
            var player = GameController.instance?.playerCharacter;
            var rv = st.Rv;
            var ctrl = rv?.CabinCtrl;
            if (rv == null || ctrl == null || player == null || !ctrl.IsLocalInsideCabin)
            {
                _tracked.Remove(bb.Pointer);
                return true;
            }

            if (st.PendingOwnerResolve)
            {
                st.PendingOwnerResolve = false;
                if (bb.fireCharacter != null && bb.fireCharacter.Pointer != player.Pointer)
                {
                    _ownRvIgnoreMap.Remove(bb.Pointer);
                    st.FromInside = false;
                    st.NeedsInsideInitEval = false;
                    if (ctrl.IsWorldPointInsideCabin(st.LastWorldPos))
                    {
                        _tracked.Remove(bb.Pointer);
                    }
                    return true;
                }
            }

            InsideEvalResult res = EvaluateInsideShooterBullet(bb, rv, player, out Vector2 trackOrigin);
            if (res == InsideEvalResult.BlockedNow)
                return false;

            if (res == InsideEvalResult.NeedTrack)
                st.LastWorldPos = trackOrigin;
            st.NeedsInsideInitEval = (res == InsideEvalResult.WaitLater);
            return true;
        }

        private static bool HasEnemyInCabinOrAlongLine(Vector2 startW, Vector2 dirW, float maxDist)
        {
            var list = GameController.instance?.characterList;
            if (list == null) return false;
            float maxD = Mathf.Max(0.4f, maxDist);
            for (int i = 0; i < list.Count; i++)
            {
                var ch = list[i];
                if (ch == null || ch.isPlayer || ch.deadFlag || ch.netDeadFlag || !ch.IsTargetableByHumans) continue;
                Vector2 d = (Vector2)ch.transform.position - startW;
                float proj = Vector2.Dot(d, dirW);
                if (proj < -0.35f || proj > maxD) continue;
                float perp = Mathf.Abs(d.x * dirW.y - d.y * dirW.x);
                if (perp <= 0.85f) return true;
            }
            return false;
        }

        private static bool TryFindRvOwningCollider(Collider2D col, out RvVehicleAttachment ownerRv)
        {
            ownerRv = null;
            if (col == null) return false;
            RvVehicleAttachment.PruneAndCollect(_rvScanScratch);
            for (int i = 0; i < _rvScanScratch.Count; i++)
            {
                var rv = _rvScanScratch[i];
                if (rv != null && IsOwnRvCollider(rv, col))
                {
                    ownerRv = rv;
                    return true;
                }
            }
            return false;
        }

        private static bool HasLiveEnemyNearRvAlongRay(RvVehicleAttachment rv, Vector2 hitPoint, Vector2 dirW)
        {
            var list = GameController.instance?.characterList;
            if (list == null || rv?.Vehicle == null) return false;
            Vector2 rvPos = rv.Vehicle.transform.position;
            float nearSq = 5.5f * 5.5f;
            for (int i = 0; i < list.Count; i++)
            {
                var ch = list[i];
                if (ch == null || ch.isPlayer || ch.deadFlag || ch.netDeadFlag || !ch.IsTargetableByHumans) continue;
                Vector2 ePos = ch.transform.position;
                if ((ePos - rvPos).sqrMagnitude <= nearSq) return true;
                Vector2 d = ePos - hitPoint;
                float proj = Vector2.Dot(d, dirW);
                if (proj >= -0.8f && proj <= 6.5f)
                {
                    float perp = Mathf.Abs(d.x * dirW.y - d.y * dirW.x);
                    if (perp <= 1.25f) return true;
                }
            }
            return false;
        }

        private static InsideEvalResult EvaluateInsideShooterBullet(BasicBullet bb, RvVehicleAttachment rv, HumanCharacterController player, out Vector2 trackOrigin)
        {
            trackOrigin = bb != null ? (Vector2)bb.transform.position : Vector2.zero;
            AddOwnRvCollidersToBulletIgnore(bb, rv, player);
            RegisterOwnRvIgnore(bb.Pointer, rv);
            var ctrl = rv.CabinCtrl;
            if (ctrl == null) return InsideEvalResult.WaitLater;

            Vector2 dir2D = (Vector2)bb.transform.right;
            if (dir2D.sqrMagnitude < 1e-5f)
                return InsideEvalResult.WaitLater;
            dir2D.Normalize();

            float floorZ = ctrl.GetMeta().MainBounds.FloorZ;
            Vector2 shooterBp = ctrl.LocalBpPos;

            // 在 FloorZ 平面做零视差差分方向映射，彻底消除枪口高度 / 48° 俯视投影偏移造成的车尾漏弹
            Vector2 refWorld = ctrl.CabinBpToWorld2D(new Vector3(shooterBp.x, shooterBp.y, floorZ), 0);
            trackOrigin = refWorld;
            if (!ctrl.TryWorld2DToCabinBp(refWorld + dir2D, floorZ, 0, out Vector3 tipBp3))
                return InsideEvalResult.WaitLater;

            Vector2 dirBp = new Vector2(tipBp3.x - shooterBp.x, tipBp3.y - shooterBp.y);
            float dirBpLen = dirBp.magnitude;
            if (dirBpLen < 1e-4f)
                return InsideEvalResult.WaitLater;
            dirBp /= dirBpLen;

            Vector2 rayEnd = shooterBp + dirBp * InsideRayLen;
            BuildWallsForRv(rv, _wallScratch);
            CollectSegHits(shooterBp, rayEnd, -0.15f / InsideRayLen, 1f, _wallScratch, _hitsScratch);

            if (!TryFindFirstSolidHit(_hitsScratch, out WallHit solidHit, out _))
            {
                MarkCleared(bb.Pointer);
                return InsideEvalResult.Cleared;
            }

            Vector2 hitWorld = ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x, solidHit.HitBp.y, floorZ), 0);
            float wallDistFromShooter = Vector2.Dot(hitWorld - refWorld, dir2D);
            float muzzleFromShooter = Vector2.Dot((Vector2)bb.transform.position - refWorld, dir2D);

            // 若枪管尚未伸出实墙之外，或玩家与墙面之间可能有近身僵尸：保留飞行并在碰墙时刻前放行击杀车内敌人
            if (muzzleFromShooter < wallDistFromShooter - 0.05f || HasEnemyInCabinOrAlongLine(refWorld, dir2D, wallDistFromShooter + 0.35f))
            {
                return InsideEvalResult.NeedTrack;
            }

            Vector2 normWorld = (ctrl.CabinBpToWorld2D(new Vector3(solidHit.HitBp.x + solidHit.OutNormal.x, solidHit.HitBp.y + solidHit.OutNormal.y, floorZ), 0) - hitWorld).normalized;
            Vector2 bounceDir = normWorld.sqrMagnitude > 1e-4f ? -normWorld : -dir2D;

            MarkBlocked(bb.Pointer);
            BlockBulletAtWall(bb, rv, hitWorld, bounceDir, showHint: true);
            return InsideEvalResult.BlockedNow;
        }

        private static RvVehicleAttachment ResolvePlayerHostRv(
            HumanCharacterController player,
            out bool isInsideCabin,
            out bool isOnRoofDeck)
        {
            isInsideCabin = false;
            isOnRoofDeck = false;
            if (player == null) return null;

            var cur = RvManager.LocalPlayerCurrentRv;
            if (cur != null && cur.CabinCtrl != null && cur.Vehicle != null &&
                (cur.CabinCtrl.IsLocalInsideCabin || cur.CabinCtrl.IsLocalOnRoofDeck))
            {
                isInsideCabin = cur.CabinCtrl.IsLocalInsideCabin;
                isOnRoofDeck = cur.CabinCtrl.IsLocalOnRoofDeck;
                return cur;
            }

            RvVehicleAttachment.PruneAndCollect(_rvScanScratch);
            for (int i = 0; i < _rvScanScratch.Count; i++)
            {
                var rv = _rvScanScratch[i];
                if (rv == null || rv.Vehicle == null) continue;
                if (rv.CabinCtrl != null && (rv.CabinCtrl.IsLocalInsideCabin || rv.CabinCtrl.IsLocalOnRoofDeck))
                {
                    isInsideCabin = rv.CabinCtrl.IsLocalInsideCabin;
                    isOnRoofDeck = rv.CabinCtrl.IsLocalOnRoofDeck;
                    return rv;
                }
                if (RvRoofTurretSystem.IsLocalInTurretOf(rv))
                {
                    isInsideCabin = false;
                    isOnRoofDeck = true;
                    return rv;
                }
                if (player.drivingVehicle != null && player.drivingVehicle.Pointer == rv.Vehicle.Pointer)
                {
                    isInsideCabin = false;
                    isOnRoofDeck = false;
                    return rv;
                }
            }
            return null;
        }

        private static bool IsOwnRvCollider(RvVehicleAttachment rv, Collider2D col)
        {
            if (rv == null || col == null) return false;
            if (rv.IsExteriorHullCollider(col)) return true;
            if (rv.Vehicle == null) return false;
            if (rv.Vehicle.vehicleCollider2D != null && rv.Vehicle.vehicleCollider2D.Pointer == col.Pointer) return true;
            Transform ct = col.transform;
            if (ct == null) return false;
            if (rv.Vehicle.transform != null && ct.IsChildOf(rv.Vehicle.transform)) return true;
            if (rv.Vehicle.vehicleCollisionHandler != null &&
                rv.Vehicle.vehicleCollisionHandler.transform != null &&
                ct.IsChildOf(rv.Vehicle.vehicleCollisionHandler.transform))
            {
                return true;
            }
            return false;
        }

        private static void AddOwnRvCollidersToBulletIgnore(BasicBullet bb, RvVehicleAttachment rv, HumanCharacterController shooter)
        {
            AddOwnRvCollidersToHitSet(bb?.m_hitTargetIdSet, rv, shooter);
        }

        internal static void AddOwnRvCollidersToHitSet(
            Il2CppSystem.Collections.Generic.HashSet<int> hitSet,
            RvVehicleAttachment rv,
            HumanCharacterController shooter)
        {
            try
            {
                if (hitSet == null || rv == null) return;
                rv.AddExteriorCollidersToBulletIgnore(hitSet);
                if (rv.Vehicle != null)
                {
                    hitSet.Add(rv.Vehicle.gameObject.GetInstanceID());
                    if (rv.Vehicle.vehicleCollider2D != null) hitSet.Add(rv.Vehicle.vehicleCollider2D.GetInstanceID());
                    var cols = rv.Vehicle.GetComponentsInChildren<Collider2D>(true);
                    if (cols != null)
                    {
                        for (int i = 0; i < cols.Length; i++)
                        {
                            if (cols[i] != null) hitSet.Add(cols[i].GetInstanceID());
                        }
                    }
                    if (rv.Vehicle.vehicleCollisionHandler != null)
                    {
                        hitSet.Add(rv.Vehicle.vehicleCollisionHandler.gameObject.GetInstanceID());
                        var hCols = rv.Vehicle.vehicleCollisionHandler.GetComponentsInChildren<Collider2D>(true);
                        if (hCols != null)
                        {
                            for (int i = 0; i < hCols.Length; i++)
                            {
                                if (hCols[i] != null) hitSet.Add(hCols[i].GetInstanceID());
                            }
                        }
                    }
                    if (rv.Vehicle.driverCharacterController != null)
                    {
                        var d = rv.Vehicle.driverCharacterController;
                        hitSet.Add(d.gameObject.GetInstanceID());
                        if (d.physicalCollider != null) hitSet.Add(d.physicalCollider.GetInstanceID());
                    }
                }
                if (shooter != null)
                {
                    hitSet.Add(shooter.gameObject.GetInstanceID());
                    if (shooter.physicalCollider != null) hitSet.Add(shooter.physicalCollider.GetInstanceID());
                }
            }
            catch { }
        }

        private static void BuildWallsForRv(RvVehicleAttachment rv, List<WallSeg> walls)
        {
            walls.Clear();
            var rec = rv.Record;
            var ctrl = rv.CabinCtrl;
            if (ctrl == null) return;

            bool shuttersClosed = rec != null && rec.HasWindowShutters && rec.ShuttersClosed;
            bool doorWideOpen = rec != null && rec.DoorOpen && ctrl.DoorCurrentDeg > 35f;

            void AddH(float y, float x0, float x1, float outY, bool h0 = false, float w0a = 0f, float w0b = 0f, bool h1 = false, float w1a = 0f, float w1b = 0f)
            {
                walls.Add(new WallSeg
                {
                    A = new Vector2(x0, y),
                    B = new Vector2(x1, y),
                    IsHorizontal = true,
                    OutNormal = new Vector2(0f, outY),
                    HasWin0 = h0, Win0A = w0a, Win0B = w0b,
                    HasWin1 = h1, Win1A = w1a, Win1B = w1b,
                });
            }

            void AddV(float x, float y0, float y1, float outX, bool h0 = false, float w0a = 0f, float w0b = 0f, bool h1 = false, float w1a = 0f, float w1b = 0f)
            {
                walls.Add(new WallSeg
                {
                    A = new Vector2(x, y0),
                    B = new Vector2(x, y1),
                    IsHorizontal = false,
                    OutNormal = new Vector2(outX, 0f),
                    HasWin0 = h0, Win0A = w0a, Win0B = w0b,
                    HasWin1 = h1, Win1A = w1a, Win1B = w1b,
                });
            }

            if (rv.Kind == RvKind.LightCamper)
            {
                // 前隔断：实墙（不开放穿透）
                AddH(-1.12f, -1.04f, +1.04f, -1f);
                // 后尾墙：尾窗 x in [-0.42..+0.42]
                AddH(+2.50f, -1.04f, +1.04f, +1f, h0: !shuttersClosed, w0a: -0.42f, w0b: +0.42f);
                // +X 左墙：卡座大窗 y in [-0.22..+0.58]
                AddV(+1.00f, -1.12f, +2.50f, +1f, h0: !shuttersClosed, w0a: -0.22f, w0b: +0.58f);
                // -X 右墙：敞开车门 y in [-0.98..-0.42] 或关门观察窗 y in [-0.84..-0.56]
                bool rOpen = doorWideOpen || !shuttersClosed;
                float rA = doorWideOpen ? -0.98f : -0.84f;
                float rB = doorWideOpen ? -0.42f : -0.56f;
                AddV(-1.00f, -1.12f, +2.50f, -1f, h0: rOpen, w0a: rA, w0b: rB);
                return;
            }

            // 重型重工拓展房车：前隔断与后隔断均为无窗实墙（车尾严禁穿射）
            AddH(-1.64f, -1.24f, +1.24f, -1f);
            AddH(+1.80f, -1.24f, +1.24f, +1f);

            bool rightOpen = doorWideOpen || !shuttersClosed;
            float rightA = doorWideOpen ? -1.38f : -1.185f;
            float rightB = doorWideOpen ? -0.74f : -0.935f;

            if (ctrl.SlideOutProgress >= 0.72f)
            {
                float dx = ctrl.GetMeta().SlideOutTravelX * ctrl.SlideOutProgress;
                float lxOuter = +1.24f + dx;
                float rxOuter = -1.24f - dx;

                // +X 左侧：左前墙(含左前窗 -1.34..-0.78) + 左后实墙 + 左拓展舱前后端实墙(压叠 1.5cm) & 拓展大窗(0.00..+0.84)
                AddV(+1.19f, -1.64f, -0.39f, +1f, h0: !shuttersClosed, w0a: -1.34f, w0b: -0.78f);
                AddV(+1.19f, +1.23f, +1.80f, +1f);
                AddH(-0.405f, +1.15f, lxOuter + 0.04f, -1f);
                AddH(+1.245f, +1.15f, lxOuter + 0.04f, +1f);
                AddV(lxOuter, -0.43f, +1.27f, +1f, h0: !shuttersClosed, w0a: 0.00f, w0b: +0.84f);

                // -X 右侧：右前墙(含门洞/门窗) + 右后实墙 + 右拓展舱前后端实墙(压叠 1.5cm) & 拓展大窗(0.00..+0.84)
                AddV(-1.19f, -1.64f, -0.39f, -1f, h0: rightOpen, w0a: rightA, w0b: rightB);
                AddV(-1.19f, +1.23f, +1.80f, -1f);
                AddH(-0.405f, rxOuter - 0.04f, -1.15f, -1f);
                AddH(+1.245f, rxOuter - 0.04f, -1.15f, +1f);
                AddV(rxOuter, -0.43f, +1.27f, -1f, h0: !shuttersClosed, w0a: 0.00f, w0b: +0.84f);
            }
            else
            {
                // 拓展舱收起状态：简化主围栏，保留左前窗、右门(窗)及左右收起态拓展窗
                AddV(+1.19f, -1.64f, +1.80f, +1f,
                    h0: !shuttersClosed, w0a: -1.34f, w0b: -0.78f,
                    h1: !shuttersClosed, w1a: 0.00f, w1b: +0.84f);
                AddV(-1.19f, -1.64f, +1.80f, -1f,
                    h0: rightOpen, w0a: rightA, w0b: rightB,
                    h1: !shuttersClosed, w1a: 0.00f, w1b: +0.84f);
            }
        }

        private static void CollectSegHits(
            Vector2 p0,
            Vector2 p1,
            float minT,
            float maxT,
            List<WallSeg> walls,
            List<WallHit> hits)
        {
            hits.Clear();
            Vector2 d = p1 - p0;
            for (int i = 0; i < walls.Count; i++)
            {
                WallSeg w = walls[i];
                if (w.IsHorizontal)
                {
                    if (Mathf.Abs(d.y) < 1e-5f) continue;
                    float t = (w.A.y - p0.y) / d.y;
                    if (t < minT || t > maxT) continue;
                    // 若 t < 0（贴墙角模型轻度贴入内皮时），仅匹配确实朝向该墙外法线穿出的射线，避免误触背后墙
                    if (t < 0f && Vector2.Dot(d, w.OutNormal) <= 0.1f) continue;

                    float hx = p0.x + d.x * t;
                    float minX = Mathf.Min(w.A.x, w.B.x) - 0.02f;
                    float maxX = Mathf.Max(w.A.x, w.B.x) + 0.02f;
                    if (hx < minX || hx > maxX) continue;

                    bool opening = (w.HasWin0 && hx >= w.Win0A && hx <= w.Win0B) ||
                                   (w.HasWin1 && hx >= w.Win1A && hx <= w.Win1B);
                    hits.Add(new WallHit
                    {
                        T = t,
                        HitBp = new Vector2(hx, w.A.y),
                        OutNormal = w.OutNormal,
                        IsOpening = opening,
                    });
                }
                else
                {
                    if (Mathf.Abs(d.x) < 1e-5f) continue;
                    float t = (w.A.x - p0.x) / d.x;
                    if (t < minT || t > maxT) continue;
                    if (t < 0f && Vector2.Dot(d, w.OutNormal) <= 0.1f) continue;

                    float hy = p0.y + d.y * t;
                    float minY = Mathf.Min(w.A.y, w.B.y) - 0.02f;
                    float maxY = Mathf.Max(w.A.y, w.B.y) + 0.02f;
                    if (hy < minY || hy > maxY) continue;

                    bool opening = (w.HasWin0 && hy >= w.Win0A && hy <= w.Win0B) ||
                                   (w.HasWin1 && hy >= w.Win1A && hy <= w.Win1B);
                    hits.Add(new WallHit
                    {
                        T = t,
                        HitBp = new Vector2(w.A.x, hy),
                        OutNormal = w.OutNormal,
                        IsOpening = opening,
                    });
                }
            }

            if (hits.Count > 1)
            {
                hits.Sort((a, b) =>
                {
                    if (Mathf.Abs(a.T - b.T) <= 1e-4f)
                    {
                        if (a.IsOpening == b.IsOpening) return 0;
                        return a.IsOpening ? 1 : -1;
                    }
                    return a.T.CompareTo(b.T);
                });
            }
        }

        private static bool TryFindFirstSolidHit(List<WallHit> hits, out WallHit firstSolid, out bool passedOpeningFirst)
        {
            firstSolid = default;
            passedOpeningFirst = false;
            for (int i = 0; i < hits.Count; i++)
            {
                WallHit h = hits[i];
                if (h.IsOpening)
                {
                    passedOpeningFirst = true;
                    continue;
                }
                firstSolid = h;
                return true;
            }
            return false;
        }

        private static void BlockBulletAtWall(BasicBullet bb, RvVehicleAttachment rv, Vector2 hitWorld, Vector2 bounceDir, bool showHint)
        {
            EmitWallRicochetSparks(rv, hitWorld, bounceDir);
            PlayRicochetAudio(hitWorld);

            if (showHint && Time.unscaledTime - _lastToastAt >= 2.2f)
            {
                _lastToastAt = Time.unscaledTime;
                bool shuttersClosed = rv?.Record != null && rv.Record.HasWindowShutters && rv.Record.ShuttersClosed;
                RvManager.ShowToast(shuttersClosed
                    ? RvL10n.L(
                        "防弹百叶已关闭，请先开启车窗或车门后再向外射击！",
                        "防彈百葉已關閉，請先開啟車窗或車門後再向外射擊！",
                        "Armored window shutters closed — open shutters or door to shoot out!")
                    : RvL10n.L(
                        "被车厢装甲墙挡下——请瞄准车窗（含拓展舱大窗）或敞开车门射击！",
                        "被車廂裝甲牆擋下——請瞄準車窗（含拓展艙大窗）或敞開車門射擊！",
                        "Blocked by armored cabin wall — aim through windows or open door!"), false);
            }

            try
            {
                bb.bulletDamage = 0f;
                bb.bulletSpeed = 0f;
                bb.bounceTime = 0;
                bb.penetrateTime = 0;
                bb.enabled = false;
                bb.DestroyBullet();
                if (bb != null && bb.gameObject != null && bb.gameObject.activeSelf)
                    bb.gameObject.SetActive(false);
            }
            catch { }
        }

        private static void EnsureSparkSystem(int uLayer, int sortLayerId)
        {
            if (_sparkPs != null)
            {
                if (_sparkPsr != null)
                {
                    _sparkPsr.gameObject.layer = uLayer;
                    _sparkPsr.sortingLayerID = sortLayerId;
                    _sparkPsr.sortingOrder = 35;
                }
                return;
            }

            if (_sparkTex == null)
            {
                const int sz = 12;
                _sparkTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _sparkTex.filterMode = FilterMode.Point;
                var cols = new Color[sz * sz];
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                        float a = Mathf.Clamp01(1f - d);
                        cols[y * sz + x] = new Color(1f, 0.90f, 0.58f, a * a);
                    }
                }
                _sparkTex.SetPixels((Il2CppStructArray<Color>)cols);
                _sparkTex.Apply(false, false);
            }

            if (_sparkMat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _sparkMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                    _sparkMat.mainTexture = _sparkTex;
                }
            }

            _sparkGo = new GameObject("ZedRV_CabinWallSparkFx");
            _sparkGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_sparkGo);
            _sparkGo.layer = uLayer;

            _sparkPs = _sparkGo.AddComponent<ParticleSystem>();
            _sparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _sparkPs.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 128;

            var em = _sparkPs.emission;
            em.enabled = false;

            _sparkPsr = _sparkGo.GetComponent<ParticleSystemRenderer>();
            if (_sparkPsr != null)
            {
                _sparkPsr.enabled = true;
                _sparkPsr.sortingLayerID = sortLayerId;
                _sparkPsr.sortingOrder = 35;
                if (_sparkMat != null) _sparkPsr.sharedMaterial = _sparkMat;
            }
        }

        private static void EmitWallRicochetSparks(RvVehicleAttachment rv, Vector2 hitWorld, Vector2 bounceDir)
        {
            try
            {
                var p = GameController.instance?.playerCharacter;
                int uLayer = p?.foot1SR != null ? p.foot1SR.gameObject.layer : 0;
                int sortId = p?.foot1SR != null ? p.foot1SR.sortingLayerID : 0;
                EnsureSparkSystem(uLayer, sortId);
                if (_sparkGo == null || _sparkPs == null) return;

                float wz = rv?.Vehicle != null ? rv.Vehicle.transform.position.z : 0f;
                Vector2 bDir = bounceDir.sqrMagnitude > 1e-4f ? bounceDir.normalized : Vector2.up;
                for (int i = 0; i < 6; i++)
                {
                    float rd = UnityEngine.Random.Range(-52f, 52f) * Mathf.Deg2Rad;
                    float cs = Mathf.Cos(rd);
                    float sn = Mathf.Sin(rd);
                    Vector2 rDir = new Vector2(bDir.x * cs - bDir.y * sn, bDir.x * sn + bDir.y * cs);
                    var ep = new ParticleSystem.EmitParams();
                    ep.applyShapeToPosition = false;
                    ep.position = new Vector3(hitWorld.x, hitWorld.y, wz);
                    ep.velocity = (Vector3)(rDir * UnityEngine.Random.Range(4.5f, 9.5f));
                    ep.startSize = UnityEngine.Random.Range(0.06f, 0.11f);
                    ep.startLifetime = UnityEngine.Random.Range(0.09f, 0.17f);
                    ep.startColor = new Color32(255, 212, 95, 255);
                    _sparkPs.Emit(ep, 1);
                }
            }
            catch { }
        }

        private static void PlayRicochetAudio(Vector2 pos)
        {
            if (Time.unscaledTime - _lastSoundAt < 0.08f) return;
            _lastSoundAt = Time.unscaledTime;
            try
            {
                var ac = AudioController.instance;
                if (ac == null) return;
                if (!_searchedRicochetClip)
                {
                    _searchedRicochetClip = true;
                    var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
                    if (clips != null)
                    {
                        for (int i = 0; i < clips.Length; i++)
                        {
                            var c = clips[i];
                            if (c == null || string.IsNullOrEmpty(c.name)) continue;
                            if (c.name.IndexOf("ricochet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                c.name.IndexOf("metal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                c.name.IndexOf("clang", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                c.name.IndexOf("hit_iron", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _cachedRicochetClip = c;
                                break;
                            }
                        }
                    }
                }
                if (_cachedRicochetClip != null)
                {
                    ac.PlayAt(_cachedRicochetClip, new Vector3(pos.x, pos.y, 0f), 0.48f, AudioSpatial.Medium, 0f, AudioCategory.Sfx);
                }
            }
            catch { }
        }
    }
}
