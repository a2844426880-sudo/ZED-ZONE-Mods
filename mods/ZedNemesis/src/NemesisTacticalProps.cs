using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace ZedNemesis
{
    internal static class NemesisTacticalProps
    {
        private sealed class PropRuntime
        {
            public IronCitadelSite Site;
            public TacticalPropAnchor Anchor;
            public GameObject Root;
            public SpriteRenderer Sr;
            public SpriteRenderer SouthCapSr;
            public SpriteRenderer ShadowSr;
            public NemesisWatchtowerRig3D Tower3D;
            public BoxCollider2D Collider;
            public int ColliderId;
            public float HitFlashTimer;
            public float BurnFxTimer;
            public float CurrentAlpha = 1f;

            // High 9m Watchtower Cabin Sniper (6.40m above ground anchor)
            public const float SniperCabinOffsetY = 6.40f;
            public bool SniperAlive;
            public float SniperHp;
            public float SniperMaxHp;
            public float SniperSweepPhase;
            public float SniperAimAngleDeg;
            public bool SniperAiming;
            public float SniperAimTimer;
            public float SniperLosBrokenTimer;
            public float SniperCooldownTimer;
            public float SniperHitFlashTimer;
            public bool SniperProvoked;
            public bool SniperLockToastShown;
            public float BaseAngleDeg = 270f;
            public GameObject SniperRoot;
            public SpriteRenderer SniperBodySr;
            public GameObject SniperRifleGo;
            public SpriteRenderer SniperRifleSr;
            public SpriteRenderer SniperGlintSr;
            public LineRenderer SniperLaserLr;
            public readonly HashSet<IntPtr> SniperHitBulletPtrs = new HashSet<IntPtr>();
        }

        private static readonly Dictionary<int, PropRuntime> ByColliderId = new Dictionary<int, PropRuntime>(128);
        private static readonly Dictionary<string, PropRuntime> ByKey = new Dictionary<string, PropRuntime>(128);
        private static readonly List<PropRuntime> ActiveList = new List<PropRuntime>(128);

        private static int _cachedObstacleLayer = -1;
        private static float _syncTimer;
        private static int _sortOrderTick;
        private static int _cachedPlayerSortOrder = 20;
        private static float _lastSortPlayerY = float.NaN;

        internal static void OnBulletLifecycleReset(IntPtr bulletPtr)
        {
            for (int i = 0; i < ActiveList.Count; i++)
            {
                ActiveList[i]?.SniperHitBulletPtrs.Remove(bulletPtr);
            }
        }

        internal static void ClearAll()
        {
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var p = ActiveList[i];
                if (p?.Tower3D != null)
                {
                    try { p.Tower3D.Dispose(); } catch { }
                    p.Tower3D = null;
                }
                p?.SniperHitBulletPtrs.Clear();
                if (p?.Root != null)
                {
                    try { UnityEngine.Object.Destroy(p.Root); } catch { }
                }
            }
            ActiveList.Clear();
            ByColliderId.Clear();
            ByKey.Clear();
            _cachedObstacleLayer = -1;
            _cachedPlayerSortOrder = 20;
            _lastSortPlayerY = float.NaN;
        }

        internal static bool TryGetWatchtowerRuntime(
            IronCitadelSite site,
            string propId,
            out NemesisWatchtowerRig3D rig,
            out bool hitFlashing)
        {
            rig = null;
            hitFlashing = false;
            if (site == null || string.IsNullOrEmpty(propId)) return false;
            if (ZedNemesisPlugin.CfgEnable3DSearchlightTower != null && !ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value)
                return false;

            string key = site.SiteId + "::" + propId;
            if (ByKey.TryGetValue(key, out var rt) && rt != null && rt.Tower3D != null)
            {
                rig = rt.Tower3D;
                hitFlashing = rt.HitFlashTimer > 0f;
                return true;
            }
            return false;
        }

        private static string MakeKey(IronCitadelSite site, TacticalPropAnchor anchor)
        {
            return (site != null ? site.SiteId : "") + "::" + (anchor != null ? anchor.Id : "");
        }

        private static int ResolveSolidObstacleLayer()
        {
            if (_cachedObstacleLayer >= 0) return _cachedObstacleLayer;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.defaultTerrainObjectPrefab != null)
                {
                    _cachedObstacleLayer = gc.defaultTerrainObjectPrefab.layer;
                    return _cachedObstacleLayer;
                }
                int mask = GameConfigs.terrainObjectLayerMask & GameConfigs.characterBlockLayerMask;
                if (mask == 0) mask = GameConfigs.terrainObjectLayerMask;
                for (int b = 0; b < 32; b++)
                {
                    if ((mask & (1 << b)) != 0)
                    {
                        _cachedObstacleLayer = b;
                        return _cachedObstacleLayer;
                    }
                }
            }
            catch { }
            _cachedObstacleLayer = 0;
            return _cachedObstacleLayer;
        }

        internal static void Tick(float dt, Vector2 playerPos)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return;

            // Update burning fuel barrels, watchtower occlusion fade, watchtower snipers & hit flashes
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            bool isNight = NemesisCitadelRuntime.IsNightOrDusk();
            float dmgScale = ZedNemesisPlugin.CfgGlobalDamageScale != null ? ZedNemesisPlugin.CfgGlobalDamageScale.Value : 1.0f;

            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Anchor == null) continue;
                var an = rt.Anchor;

                if (rt.Sr != null) NemesisAssets.ApplyLitMaterial(rt.Sr);
                if (rt.SouthCapSr != null) NemesisAssets.ApplyLitMaterial(rt.SouthCapSr);
                if (rt.SniperBodySr != null) NemesisAssets.ApplyLitMaterial(rt.SniperBodySr);
                if (rt.SniperRifleSr != null) NemesisAssets.ApplyLitMaterial(rt.SniperRifleSr);

                if (rt.HitFlashTimer > 0f)
                {
                    rt.HitFlashTimer -= dt;
                    if (rt.HitFlashTimer <= 0f) rt.HitFlashTimer = 0f;
                }
                if (rt.SniperHitFlashTimer > 0f)
                {
                    rt.SniperHitFlashTimer -= dt;
                    if (rt.SniperHitFlashTimer <= 0f) rt.SniperHitFlashTimer = 0f;
                }

                if (an.Kind == TacticalPropKind.Watchtower)
                {
                    bool occluding = !an.Destroyed &&
                                     playerPos.y > an.WorldPos.y + 0.15f &&
                                     playerPos.y < an.WorldPos.y + 9.20f &&
                                     Mathf.Abs(playerPos.x - an.WorldPos.x) < 2.35f;
                    float targetAlpha = occluding ? 0.35f : 1.0f;
                    rt.CurrentAlpha = Mathf.MoveTowards(rt.CurrentAlpha, targetAlpha, dt * 7.5f);

                    Color baseCol = rt.HitFlashTimer > 0f
                        ? new Color(1.0f, 0.78f, 0.55f, rt.CurrentAlpha)
                        : new Color(1f, 1f, 1f, rt.CurrentAlpha);
                    if (rt.Sr != null) rt.Sr.color = baseCol;
                    rt.Tower3D?.SetAlpha(rt.CurrentAlpha);

                    TickWatchtowerSniper(rt, dt, player, playerPos, isNight, dmgScale);
                }
                else if (rt.Sr != null && rt.HitFlashTimer <= 0f)
                {
                    if (rt.Sr.color != Color.white) rt.Sr.color = Color.white;
                    if (rt.SouthCapSr != null && rt.SouthCapSr.color != Color.white) rt.SouthCapSr.color = Color.white;
                }

                if (an.Kind == TacticalPropKind.FuelBarrel && !an.Destroyed && an.Burning)
                {
                    an.BurnTimer -= dt;
                    rt.BurnFxTimer -= dt;
                    if (rt.BurnFxTimer <= 0f)
                    {
                        rt.BurnFxTimer = 0.22f;
                        SpawnFireSparkBurst(an.WorldPos + new Vector2(0f, 0.55f), 2);
                    }
                    if (an.BurnTimer <= 0f)
                    {
                        DetonateFuelBarrel(rt, null);
                    }
                }
            }

            _syncTimer -= dt;
            if (_syncTimer <= 0f)
            {
                _syncTimer = 0.25f;
                SyncPropsNearPlayer(playerPos);
            }
            else if (!float.IsNaN(_lastSortPlayerY) && Mathf.Abs(playerPos.y - _lastSortPlayerY) >= 0.10f)
            {
                RefreshActiveSorting(playerPos.y);
            }
        }

        private static bool IsPerimeterWallKind(TacticalPropKind k)
        {
            return k == TacticalPropKind.WallHorizontal ||
                   k == TacticalPropKind.WallVertical ||
                   k == TacticalPropKind.WallCorner ||
                   k == TacticalPropKind.WallGatePillar;
        }

        private static float GetSortAnchorY(TacticalPropAnchor an)
        {
            if (an == null) return 0f;
            switch (an.Kind)
            {
                case TacticalPropKind.WallCorner:
                case TacticalPropKind.WallGatePillar:
                    return an.WorldPos.y - 0.12f;
                case TacticalPropKind.WallVertical:
                    return an.WorldPos.y + 0.12f;
                default:
                    return an.WorldPos.y;
            }
        }

        private static int ComputeWallSouthCapSortOrder(int baseWallOrder, float playerY, int playerSortOrder, TacticalPropAnchor an)
        {
            float southAnchorY = an.WorldPos.y + (an.SpanTiles == 1 ? 0f : -0.5f);
            int capDy = Mathf.Clamp(Mathf.RoundToInt((playerY - southAnchorY) * 6f), -220, 220);
            return Mathf.Max(baseWallOrder + 1, playerSortOrder + capDy);
        }

        private static void RefreshActiveSorting(float playerY)
        {
            _lastSortPlayerY = playerY;
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int renderLayer, out int sortLayerId, out _);
            bool use3d = ZedNemesisPlugin.CfgEnable3DSearchlightTower == null || ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Anchor == null || rt.Root == null || !rt.Root.activeSelf) continue;
                int dyOrder = Mathf.Clamp(Mathf.RoundToInt((playerY - GetSortAnchorY(rt.Anchor)) * 6f), -220, 220);
                int tallBias = (rt.Anchor.Kind == TacticalPropKind.Watchtower || rt.Anchor.Kind == TacticalPropKind.RadarTower) ? 1 : 0;
                int targetOrder = _cachedPlayerSortOrder + dyOrder + tallBias;
                if (rt.Sr != null) rt.Sr.sortingOrder = targetOrder;
                if (rt.SouthCapSr != null)
                {
                    rt.SouthCapSr.sortingOrder = ComputeWallSouthCapSortOrder(targetOrder, playerY, _cachedPlayerSortOrder, rt.Anchor);
                }
                if (rt.Anchor.Kind == TacticalPropKind.Watchtower)
                {
                    if (rt.SniperBodySr != null) rt.SniperBodySr.sortingOrder = targetOrder + 1;
                    if (rt.SniperRifleSr != null) rt.SniperRifleSr.sortingOrder = targetOrder + 2;
                    if (rt.SniperGlintSr != null) rt.SniperGlintSr.sortingOrder = targetOrder + 3;
                    if (rt.Tower3D != null && use3d && !rt.Anchor.Destroyed)
                        rt.Tower3D.SyncSorting(renderLayer, sortLayerId, targetOrder + 3);
                }
                else if (rt.Tower3D != null && use3d)
                {
                    rt.Tower3D.SyncSorting(renderLayer, sortLayerId, targetOrder);
                }
            }
        }

        private static void SyncPropsNearPlayer(Vector2 pPos)
        {
            if (!NemesisAssets.IsLoaded && !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory))
            {
                NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            }

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int renderLayer, out int sortLayerId, out _);
            var player = GameController.instance?.playerCharacter;
            int playerSortOrder = 20;
            float playerY = pPos.y;
            if (player != null)
            {
                try
                {
                    var pSrs = player.GetComponentsInChildren<SpriteRenderer>(true);
                    if (pSrs != null)
                    {
                        for (int i = 0; i < pSrs.Length; i++)
                        {
                            var psr = pSrs[i];
                            if (psr == null || psr == player.shadowSprite || psr == player.shadowMaskClone) continue;
                            if (psr.gameObject.layer == player.gameObject.layer) continue;
                            playerSortOrder = psr.sortingOrder;
                            break;
                        }
                    }
                    playerY = player.transform.position.y;
                }
                catch { }
            }

            _cachedPlayerSortOrder = playerSortOrder;
            _lastSortPlayerY = playerY;
            _sortOrderTick++;
            bool use3d = ZedNemesisPlugin.CfgEnable3DSearchlightTower == null || ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value;
            for (int sIdx = 0; sIdx < NemesisIronCitadel.CurrentSites.Count; sIdx++)
            {
                var site = NemesisIronCitadel.CurrentSites[sIdx];
                if (site == null || site.AbortedByPlayerBase) continue;

                float maxVisDist = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 140f : 96f;
                bool inRange = Vector2.Distance(pPos, site.GetWorldCenter()) <= maxVisDist;

                for (int i = 0; i < site.TacticalProps.Count; i++)
                {
                    var an = site.TacticalProps[i];
                    if (an == null) continue;
                    string key = MakeKey(site, an);

                    if (!inRange)
                    {
                        if (ByKey.TryGetValue(key, out var hidden) && hidden?.Root != null && hidden.Root.activeSelf)
                            hidden.Root.SetActive(false);
                        continue;
                    }

                    if (!ByKey.TryGetValue(key, out var rt) || rt == null || rt.Root == null)
                    {
                        rt = CreatePropVisual(site, an, renderLayer, sortLayerId, playerY, playerSortOrder);
                    }
                    if (rt == null || rt.Root == null) continue;

                    if (!rt.Root.activeSelf) rt.Root.SetActive(true);
                    RefreshPropAppearanceAndCollider(rt);

                    int dyOrder = Mathf.Clamp(Mathf.RoundToInt((playerY - GetSortAnchorY(an)) * 6f), -220, 220);
                    int tallBias = (an.Kind == TacticalPropKind.Watchtower || an.Kind == TacticalPropKind.RadarTower) ? 1 : 0;
                    int targetOrder = playerSortOrder + dyOrder + tallBias;

                    if (an.Kind == TacticalPropKind.Watchtower)
                    {
                        if (rt.Sr != null) rt.Sr.enabled = true;
                        if (rt.Tower3D != null)
                        {
                            bool showTop3D = use3d && !an.Destroyed;
                            rt.Tower3D.SetVisible(showTop3D);
                            if (showTop3D)
                            {
                                rt.Tower3D.SyncSorting(renderLayer, sortLayerId, targetOrder + 3);
                            }
                        }
                        if (rt.SniperBodySr != null) rt.SniperBodySr.sortingOrder = targetOrder + 1;
                        if (rt.SniperRifleSr != null) rt.SniperRifleSr.sortingOrder = targetOrder + 2;
                        if (rt.SniperGlintSr != null) rt.SniperGlintSr.sortingOrder = targetOrder + 3;
                    }
                    else if (rt.Tower3D != null)
                    {
                        bool use3dTower = ZedNemesisPlugin.CfgEnable3DSearchlightTower == null || ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value;
                        rt.Tower3D.SetVisible(use3dTower);
                        if (rt.Sr != null) rt.Sr.enabled = !use3dTower;
                        if (use3dTower)
                        {
                            rt.Tower3D.SyncSorting(renderLayer, sortLayerId, targetOrder);
                        }
                    }

                    if (rt.Sr != null)
                    {
                        rt.Sr.sortingOrder = targetOrder;
                    }
                    if (rt.SouthCapSr != null)
                    {
                        rt.SouthCapSr.sortingOrder = ComputeWallSouthCapSortOrder(targetOrder, playerY, playerSortOrder, an);
                    }
                }
            }
        }

        private static PropRuntime CreatePropVisual(
            IronCitadelSite site, TacticalPropAnchor an,
            int renderLayer, int sortLayerId, float playerY, int playerSortOrder)
        {
            int obstacleLayer = ResolveSolidObstacleLayer();
            var root = new GameObject("NemesisProp_" + site.SiteId + "_" + an.Id);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = obstacleLayer;
            root.transform.position = new Vector3(an.WorldPos.x, an.WorldPos.y, 0f);

            var col = root.AddComponent<BoxCollider2D>();
            col.isTrigger = false;
            ApplyColliderDimensions(col, an);

            // Ground soft shadow
            var shGo = new GameObject("Shadow");
            shGo.hideFlags = HideFlags.HideAndDontSave;
            shGo.layer = renderLayer;
            shGo.transform.SetParent(root.transform, false);
            var shSr = shGo.AddComponent<SpriteRenderer>();
            shSr.sprite = NemesisAssets.SoftShadowSprite;
            shSr.sortingLayerID = sortLayerId;
            shSr.sortingOrder = -2000;
            shGo.transform.localPosition = new Vector3(0f, -0.08f, 0f);
            shGo.transform.localScale = GetShadowScale(an);

            // Main pixel art renderer on character/world sorting layer
            var spGo = new GameObject("Sprite");
            spGo.hideFlags = HideFlags.HideAndDontSave;
            spGo.layer = renderLayer;
            spGo.transform.SetParent(root.transform, false);
            var sr = spGo.AddComponent<SpriteRenderer>();
            sr.sortingLayerID = sortLayerId;
            int initOrder = playerSortOrder + Mathf.Clamp(Mathf.RoundToInt((playerY - GetSortAnchorY(an)) * 6f), -220, 220);
            sr.sortingOrder = initOrder;
            NemesisAssets.ApplyLitMaterial(sr);

            SpriteRenderer southCapSr = null;
            if (an.Kind == TacticalPropKind.WallHorizontal && an.SpanTiles == 1)
            {
                spGo.transform.localScale = new Vector3(0.515f, 1f, 1f);
            }
            else if (an.Kind == TacticalPropKind.WallVertical)
            {
                ApplyWallVerticalSpriteTransform(sr, an);
                var capGo = new GameObject("SouthCap");
                capGo.hideFlags = HideFlags.HideAndDontSave;
                capGo.layer = renderLayer;
                capGo.transform.SetParent(root.transform, false);
                capGo.transform.localPosition = new Vector3(0f, an.SpanTiles == 1 ? 0f : -0.5f, 0f);
                southCapSr = capGo.AddComponent<SpriteRenderer>();
                southCapSr.sortingLayerID = sortLayerId;
                southCapSr.sortingOrder = ComputeWallSouthCapSortOrder(initOrder, playerY, playerSortOrder, an);
                NemesisAssets.ApplyLitMaterial(southCapSr);
                southCapSr.enabled = false;
            }

            NemesisWatchtowerRig3D tower3D = null;
            if (an.Kind == TacticalPropKind.Watchtower &&
                (ZedNemesisPlugin.CfgEnable3DSearchlightTower == null || ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value))
            {
                tower3D = NemesisWatchtowerRig3D.TryCreate(root.transform);
                if (tower3D != null)
                {
                    tower3D.SyncSorting(renderLayer, sortLayerId, initOrder + 3);
                    tower3D.SetVisible(!an.Destroyed);
                    if (!an.Destroyed)
                    {
                        tower3D.UpdateAndRender(
                            0f, 22f, WatchtowerLampMode.Off, WatchtowerBeaconMode.Off,
                            false, false, 1f, Time.time, forceRender: true);
                    }
                }
            }

            var rt = new PropRuntime
            {
                Site = site,
                Anchor = an,
                Root = root,
                Sr = sr,
                SouthCapSr = southCapSr,
                ShadowSr = shSr,
                Tower3D = tower3D,
                Collider = col,
                ColliderId = col.GetInstanceID(),
            };

            if (an.Kind == TacticalPropKind.Watchtower)
            {
                InitWatchtowerSniper(rt, renderLayer, sortLayerId, initOrder);
            }

            ByKey[MakeKey(site, an)] = rt;
            ByColliderId[rt.ColliderId] = rt;
            ActiveList.Add(rt);
            RefreshPropAppearanceAndCollider(rt);
            return rt;
        }

        private static void ApplyColliderDimensions(BoxCollider2D col, TacticalPropAnchor an)
        {
            if (col == null || an == null) return;
            switch (an.Kind)
            {
                case TacticalPropKind.Watchtower:
                    col.size = new Vector2(2.15f, 1.25f);
                    col.offset = new Vector2(0f, 0.38f);
                    break;
                case TacticalPropKind.RadarTower:
                    col.size = new Vector2(1.70f, 1.10f);
                    col.offset = new Vector2(0f, 0.42f);
                    break;
                case TacticalPropKind.Sandbag:
                    if (an.Horizontal)
                    {
                        col.size = new Vector2(1.88f, 0.60f);
                        col.offset = new Vector2(0f, 0.24f);
                    }
                    else
                    {
                        col.size = new Vector2(0.66f, 1.82f);
                        col.offset = new Vector2(0f, 0.68f);
                    }
                    break;
                case TacticalPropKind.FuelBarrel:
                    col.size = new Vector2(0.84f, 0.72f);
                    col.offset = new Vector2(0f, 0.28f);
                    break;
                case TacticalPropKind.Hedgehog:
                    col.size = new Vector2(1.24f, 0.88f);
                    col.offset = new Vector2(0f, 0.34f);
                    break;
                case TacticalPropKind.WallHorizontal:
                    col.size = new Vector2(an.SpanTiles == 1 ? 1.02f : 2.02f, 0.78f);
                    col.offset = new Vector2(0f, 0.22f);
                    break;
                case TacticalPropKind.WallVertical:
                    col.size = new Vector2(0.86f, an.SpanTiles == 1 ? 1.04f : 2.04f);
                    col.offset = new Vector2(0f, 0f);
                    break;
                case TacticalPropKind.WallCorner:
                    col.size = new Vector2(1.06f, 0.92f);
                    col.offset = new Vector2(0f, 0.18f);
                    break;
                case TacticalPropKind.WallGatePillar:
                    col.size = new Vector2(1.18f, 0.98f);
                    col.offset = new Vector2(0f, 0.18f);
                    break;
                default: // AmmoStack
                    col.size = new Vector2(1.56f, 0.90f);
                    col.offset = new Vector2(0f, 0.36f);
                    break;
            }
        }

        private static Vector3 GetShadowScale(TacticalPropAnchor an)
        {
            switch (an.Kind)
            {
                case TacticalPropKind.Watchtower: return new Vector3(2.80f, 1.85f, 1f);
                case TacticalPropKind.RadarTower: return new Vector3(2.1f, 1.5f, 1f);
                case TacticalPropKind.Sandbag: return an.Horizontal ? new Vector3(1.9f, 1.0f, 1f) : new Vector3(0.95f, 1.9f, 1f);
                case TacticalPropKind.FuelBarrel: return new Vector3(0.95f, 0.9f, 1f);
                case TacticalPropKind.Hedgehog: return new Vector3(1.4f, 1.1f, 1f);
                case TacticalPropKind.WallHorizontal:
                    return an.SpanTiles == 1 ? new Vector3(1.1f, 0.72f, 1f) : new Vector3(2.05f, 0.75f, 1f);
                case TacticalPropKind.WallVertical:
                    return an.SpanTiles == 1 ? new Vector3(0.95f, 1.15f, 1f) : new Vector3(0.95f, 2.05f, 1f);
                case TacticalPropKind.WallCorner:
                    return new Vector3(1.30f, 0.92f, 1f);
                case TacticalPropKind.WallGatePillar:
                    return new Vector3(1.42f, 0.96f, 1f);
                default: return new Vector3(1.7f, 1.15f, 1f);
            }
        }

        private static void ApplyWallVerticalSpriteTransform(SpriteRenderer sr, TacticalPropAnchor an, bool useDedicated1mSprite = false)
        {
            if (sr == null || an == null || an.Kind != TacticalPropKind.WallVertical) return;
            var tr = sr.transform;
            if (an.Destroyed)
            {
                tr.localPosition = new Vector3(0f, 0.15f, 0f);
                tr.localScale = an.SpanTiles == 1 ? new Vector3(1f, 0.55f, 1f) : Vector3.one;
            }
            else
            {
                // Lift 2.5D N-S blast wall spine +1.46m visually while collider & anchor remain on ground tile center
                tr.localPosition = new Vector3(0f, 1.46f, 0f);
                tr.localScale = (an.SpanTiles == 1 && !useDedicated1mSprite) ? new Vector3(1f, 0.615f, 1f) : Vector3.one;
            }
        }

        private static bool ShouldUseVerticalWallNorthEnd(IronCitadelSite site, TacticalPropAnchor an)
        {
            if (site == null || an == null || an.Destroyed || an.Kind != TacticalPropKind.WallVertical) return false;
            float myHalfH = an.SpanTiles == 1 ? 0.5f : 1.0f;
            for (int i = 0; i < site.TacticalProps.Count; i++)
            {
                var p = site.TacticalProps[i];
                if (p == null || p == an || p.Destroyed || p.Kind != TacticalPropKind.WallVertical) continue;
                float expectedDy = myHalfH + (p.SpanTiles == 1 ? 0.5f : 1.0f);
                if (Mathf.Abs(p.WorldPos.x - an.WorldPos.x) <= 0.48f &&
                    Mathf.Abs((p.WorldPos.y - an.WorldPos.y) - expectedDy) <= 0.48f)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ShouldShowVerticalWallSouthCap(IronCitadelSite site, TacticalPropAnchor an)
        {
            if (site == null || an == null || an.Destroyed || an.Kind != TacticalPropKind.WallVertical) return false;
            Vector2 southTilePos = an.WorldPos + new Vector2(0f, an.SpanTiles == 1 ? -1.0f : -1.5f);
            for (int i = 0; i < site.TacticalProps.Count; i++)
            {
                var p = site.TacticalProps[i];
                if (p == null || p == an || p.Destroyed || !IsPerimeterWallKind(p.Kind)) continue;
                float dx = Mathf.Abs(p.WorldPos.x - southTilePos.x);
                float dy = Mathf.Abs(p.WorldPos.y - southTilePos.y);
                if (p.Kind == TacticalPropKind.WallVertical)
                {
                    float tolY = p.SpanTiles == 1 ? 0.55f : 1.05f;
                    if (dx <= 0.48f && dy <= tolY) return false;
                }
                else if (p.Kind == TacticalPropKind.WallHorizontal)
                {
                    float tolX = p.SpanTiles > 1 ? 0.72f : 0.48f;
                    if (dx <= tolX && dy <= 0.48f) return false;
                }
                else
                {
                    if (dx <= 0.52f && dy <= 0.52f) return false;
                }
            }
            return true;
        }

        private static void RefreshNearbyVerticalWallSouthCaps(IronCitadelSite site, Vector2 centerPos)
        {
            if (site == null) return;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Site != site || rt.Anchor == null || rt.Anchor.Kind != TacticalPropKind.WallVertical) continue;
                if ((rt.Anchor.WorldPos - centerPos).sqrMagnitude <= 16.5f)
                {
                    RefreshPropAppearanceAndCollider(rt);
                }
            }
        }

        private static void RefreshPropAppearanceAndCollider(PropRuntime rt)
        {
            if (rt == null || rt.Anchor == null || rt.Sr == null) return;
            var an = rt.Anchor;

            if (rt.Collider != null)
            {
                bool allowBlock = !an.Destroyed;
                if (an.Kind == TacticalPropKind.AmmoStack) allowBlock = true;
                rt.Collider.enabled = allowBlock;
            }

            if (rt.ShadowSr != null)
            {
                rt.ShadowSr.color = an.Destroyed ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
            }

            switch (an.Kind)
            {
                case TacticalPropKind.Watchtower:
                    rt.Sr.enabled = true;
                    rt.Sr.sprite = an.Destroyed ? NemesisAssets.WatchtowerRuinedSprite : NemesisAssets.WatchtowerIntactSprite;
                    if (rt.Tower3D != null)
                    {
                        bool use3dWt = ZedNemesisPlugin.CfgEnable3DSearchlightTower == null || ZedNemesisPlugin.CfgEnable3DSearchlightTower.Value;
                        rt.Tower3D.SetVisible(use3dWt && !an.Destroyed);
                    }
                    if (an.Destroyed && rt.SniperAlive)
                    {
                        KillWatchtowerSniper(rt, fromTowerCollapse: true, attacker: null);
                    }
                    break;
                case TacticalPropKind.RadarTower:
                    rt.Sr.sprite = an.Destroyed ? NemesisAssets.RadarTowerRuinedSprite : NemesisAssets.RadarTowerSprite;
                    break;
                case TacticalPropKind.Hedgehog:
                    rt.Sr.sprite = an.Destroyed ? NemesisAssets.HedgehogRuinedSprite : NemesisAssets.HedgehogIntactSprite;
                    break;
                case TacticalPropKind.AmmoStack:
                    rt.Sr.sprite = NemesisAssets.AmmoBunkerCratesSprite;
                    break;
                case TacticalPropKind.FuelBarrel:
                    if (an.Destroyed) rt.Sr.sprite = NemesisAssets.FuelBarrelWreckSprite;
                    else if (an.Burning || an.Hp <= an.MaxHp * 0.5f) rt.Sr.sprite = NemesisAssets.FuelBarrelBurningSprite;
                    else rt.Sr.sprite = NemesisAssets.FuelBarrelIntactSprite;
                    break;
                case TacticalPropKind.Sandbag:
                    if (an.Destroyed)
                    {
                        rt.Sr.sprite = NemesisAssets.SandbagRubbleSprite;
                        break;
                    }
                    float pct = an.MaxHp > 0f ? an.Hp / an.MaxHp : 1f;
                    int stage = pct > 0.60f ? 0 : (pct > 0.25f ? 1 : 2);
                    var arr = an.Horizontal ? NemesisAssets.SandbagHSprites : NemesisAssets.SandbagVSprites;
                    if (arr != null && arr.Length >= 3) rt.Sr.sprite = arr[stage];
                    break;
                case TacticalPropKind.WallHorizontal:
                    if (an.Destroyed) rt.Sr.sprite = NemesisAssets.WallIronHRuinedSprite;
                    else if (an.MaxHp > 0f && an.Hp <= an.MaxHp * 0.50f) rt.Sr.sprite = NemesisAssets.WallIronHDamagedSprite;
                    else rt.Sr.sprite = NemesisAssets.WallIronHIntactSprite;
                    break;
                case TacticalPropKind.WallVertical:
                {
                    bool damaged = an.MaxHp > 0f && an.Hp <= an.MaxHp * 0.50f;
                    bool usingDedicated1m = false;
                    if (an.Destroyed)
                    {
                        rt.Sr.sprite = NemesisAssets.WallIronVRuinedSprite;
                    }
                    else
                    {
                        bool useNorthEnd = ShouldUseVerticalWallNorthEnd(rt.Site, an);
                        if (useNorthEnd)
                        {
                            if (an.SpanTiles == 1)
                            {
                                Sprite sp1m = damaged
                                    ? (NemesisAssets.WallIronV1mTopDamagedSprite ?? NemesisAssets.WallIronVDamagedSprite)
                                    : (NemesisAssets.WallIronV1mTopIntactSprite ?? NemesisAssets.WallIronVIntactSprite);
                                rt.Sr.sprite = sp1m;
                                usingDedicated1m = (sp1m == NemesisAssets.WallIronV1mTopIntactSprite || sp1m == NemesisAssets.WallIronV1mTopDamagedSprite);
                            }
                            else
                            {
                                rt.Sr.sprite = damaged
                                    ? (NemesisAssets.WallIronVTopDamagedSprite ?? NemesisAssets.WallIronVDamagedSprite)
                                    : (NemesisAssets.WallIronVTopIntactSprite ?? NemesisAssets.WallIronVIntactSprite);
                            }
                        }
                        else
                        {
                            rt.Sr.sprite = damaged ? NemesisAssets.WallIronVDamagedSprite : NemesisAssets.WallIronVIntactSprite;
                        }
                    }
                    ApplyWallVerticalSpriteTransform(rt.Sr, an, usingDedicated1m);
                    if (rt.SouthCapSr != null)
                    {
                        bool showCap = ShouldShowVerticalWallSouthCap(rt.Site, an);
                        if (showCap)
                        {
                            rt.SouthCapSr.sprite = (damaged && NemesisAssets.WallIronVSouthCapDamagedSprite != null)
                                ? NemesisAssets.WallIronVSouthCapDamagedSprite
                                : NemesisAssets.WallIronVSouthCapSprite;
                            rt.SouthCapSr.enabled = rt.SouthCapSr.sprite != null;
                        }
                        else
                        {
                            rt.SouthCapSr.enabled = false;
                        }
                    }
                    break;
                }
                case TacticalPropKind.WallCorner:
                    rt.Sr.sprite = an.Destroyed ? NemesisAssets.WallIronPillarRuinedSprite : NemesisAssets.WallIronCornerSprite;
                    break;
                case TacticalPropKind.WallGatePillar:
                    rt.Sr.sprite = an.Destroyed ? NemesisAssets.WallIronPillarRuinedSprite : NemesisAssets.WallIronGatePillarSprite;
                    break;
            }
        }

        // =========================================================================
        // Sandbag Tactical Ballistics: Close-hug Shoot-Through vs Distant Blocking
        // =========================================================================
        private const float CLOSE_SHOOT_THROUGH_DIST = 2.45f;

        internal static bool IsOurSandbagCollider(Collider2D col)
        {
            if (col == null) return false;
            return ByColliderId.TryGetValue(col.GetInstanceID(), out var rt) &&
                   rt != null && rt.Anchor != null &&
                   rt.Anchor.Kind == TacticalPropKind.Sandbag && !rt.Anchor.Destroyed;
        }

        private static Vector2 ResolveBulletShooterOrigin(BasicBullet b)
        {
            if (b == null) return Vector2.zero;
            if (b.fireCharacter != null)
            {
                try { return b.fireCharacter.transform.position; } catch { }
            }
            return new Vector2(b.startPos.x, b.startPos.y);
        }

        private static bool ShouldBulletPassSandbag(Vector2 shooterOrigin, PropRuntime sandbagRt)
        {
            if (sandbagRt == null || sandbagRt.Anchor == null) return false;
            if (ZedNemesisPlugin.CfgEnableTacticalSandbagCover != null && !ZedNemesisPlugin.CfgEnableTacticalSandbagCover.Value)
                return true;
            return Vector2.Distance(shooterOrigin, sandbagRt.Anchor.WorldPos) <= CLOSE_SHOOT_THROUGH_DIST;
        }

        private static bool ShouldBulletPassWatchtowerBaseForSniper(BasicBullet bullet, PropRuntime rt)
        {
            if (bullet == null || rt == null || rt.Anchor == null || rt.Anchor.Destroyed) return false;
            if (rt.Anchor.Kind != TacticalPropKind.Watchtower || !rt.SniperAlive) return false;
            Vector2 dir = ((Vector2)bullet.transform.right).normalized;
            if (dir.sqrMagnitude < 1e-4f || dir.y <= 0.12f) return false;

            Vector2 origin = bullet.transform.position;
            Vector2 cabinCenter = rt.Anchor.WorldPos + new Vector2(0f, PropRuntime.SniperCabinOffsetY);
            float sqrD = SqrDistPointToSegment2D(cabinCenter, origin, origin + dir * 10.5f, out _);
            return sqrD <= 1.15f * 1.15f;
        }

        internal static void FilterUpdateHitCheckResult(BasicBullet bullet, ref RaycastHit2D result)
        {
            if (bullet == null) return;
            var hitCol = result.collider;
            if (hitCol == null) return;
            bool passThroughAperture = NemesisVoxelFortressBuilder.ShouldBulletPassApertureCollider(hitCol.GetInstanceID());
            Vector2 shooterOrigin = Vector2.zero;
            if (!passThroughAperture)
            {
                if (!ByColliderId.TryGetValue(hitCol.GetInstanceID(), out var rt)) return;
                if (rt == null || rt.Anchor == null || rt.Anchor.Destroyed) return;

                if (rt.Anchor.Kind == TacticalPropKind.Watchtower)
                {
                    if (!ShouldBulletPassWatchtowerBaseForSniper(bullet, rt))
                        return;
                }
                else if (rt.Anchor.Kind == TacticalPropKind.Sandbag)
                {
                    shooterOrigin = ResolveBulletShooterOrigin(bullet);
                    if (!ShouldBulletPassSandbag(shooterOrigin, rt))
                    {
                        // Distant bullet: allow UpdateHitCheck to return this Sandbag so OnHit blocks & damages it cleanly.
                        return;
                    }
                }
                else
                {
                    return;
                }
            }
            else
            {
                shooterOrigin = ResolveBulletShooterOrigin(bullet);
            }

            // Shooter is hugging/mounted behind this sandbag, firing through open/broken window, or aiming up at cabin sniper: continue ray!
            Vector2 dir = ((Vector2)bullet.transform.right).normalized;
            if (dir.sqrMagnitude < 1e-4f)
            {
                result = default(RaycastHit2D);
                return;
            }
            Vector2 curPos = (Vector2)bullet.transform.position;
            float consumed = Vector2.Distance(curPos, result.point);
            float totalStep = Mathf.Max(0.95f, bullet.bulletSpeed * Time.fixedDeltaTime + 0.45f);
            float remainStep = Mathf.Max(0.45f, totalStep - consumed);
            Vector2 start = result.point + dir * 0.04f;
            try
            {
                var hits = Physics2D.RaycastAll(start, dir, remainStep);
                if (hits != null)
                {
                    IntPtr shooterPtr = bullet.fireCharacter != null ? bullet.fireCharacter.Pointer : IntPtr.Zero;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var cand = hits[i];
                        var c = cand.collider;
                        if (c == null || c.isTrigger) continue;

                        if (NemesisVoxelFortressBuilder.ShouldBulletPassApertureCollider(c.GetInstanceID()))
                            continue;

                        if (ByColliderId.TryGetValue(c.GetInstanceID(), out var candRt))
                        {
                            if (candRt.Anchor != null && candRt.Anchor.Kind == TacticalPropKind.Sandbag &&
                                ShouldBulletPassSandbag(shooterOrigin, candRt))
                            {
                                continue;
                            }
                            if (ShouldBulletPassWatchtowerBaseForSniper(bullet, candRt))
                            {
                                continue;
                            }
                        }
                        if (shooterPtr != IntPtr.Zero)
                        {
                            var ch = c.GetComponentInParent<BasicCharacterController>();
                            if (ch != null && ch.Pointer == shooterPtr) continue;
                        }
                        result = cand;
                        return;
                    }
                }
            }
            catch { }

            result = default(RaycastHit2D);
        }

        internal static void FinalizeBulletImpactVisuals(
            BasicBullet bullet,
            Vector2 exactHitPt,
            bool hasRaycastHit,
            RaycastHit2D hit)
        {
            if (bullet == null) return;
            try
            {
                Vector2 prev2 = (Vector2)bullet.positionTemp;
                Vector2 start2 = (Vector2)bullet.startPos;
                if (prev2.sqrMagnitude < 1e-6f)
                    prev2 = start2;

                var tr = bullet.transform;
                float oldZ = 0f;
                if (tr != null)
                {
                    Vector3 oldPos = tr.position;
                    oldZ = oldPos.z;
                    tr.position = new Vector3(exactHitPt.x, exactHitPt.y, oldZ);
                }

                float segSq = (exactHitPt - prev2).sqrMagnitude;
                if (segSq > 0.0004f && segSq < 900f)
                {
                    try { bullet.BulletTrailEffect(prev2, exactHitPt); } catch { }
                }

                if (!hasRaycastHit)
                {
                    // Non-collider 3D boss silhouettes (UGV / IronMech / Gunship) can be struck before
                    // native TrailRenderer accumulates 2+ vertices; emit a crisp visible tracer segment.
                    Vector2 originCand = prev2;
                    if (start2.sqrMagnitude > 1e-6f && (exactHitPt - start2).sqrMagnitude < 2500f &&
                        (exactHitPt - prev2).sqrMagnitude < 2.25f)
                    {
                        Vector2 fromStart = exactHitPt - start2;
                        float totalLen = fromStart.magnitude;
                        originCand = totalLen > 12.0f
                            ? (exactHitPt - (fromStart / totalLen) * 12.0f)
                            : start2;
                    }
                    if ((exactHitPt - originCand).sqrMagnitude < 0.36f && tr != null)
                    {
                        Vector2 fdir = ((Vector2)tr.right).sqrMagnitude > 1e-4f
                            ? ((Vector2)tr.right).normalized
                            : Vector2.right;
                        originCand = exactHitPt - fdir * 2.2f;
                    }
                    NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSortId, out _);
                    NemesisCombatEffects.SpawnTracer(
                        originCand,
                        exactHitPt,
                        new Color(1.0f, 0.92f, 0.48f, 0.92f),
                        new Color(1.0f, 0.44f, 0.14f, 0.14f),
                        0.055f,
                        0.105f,
                        fxLayer,
                        fxSortId);
                }

                if (hasRaycastHit)
                {
                    RaycastHit2D adjHit = hit;
                    adjHit.point = exactHitPt;
                    try { bullet.EmitHitParticles(adjHit); } catch { }
                }

                // Prevent BasicBullet.FixedUpdate from advancing/drawing past impact when vanillaResult was zeroed
                Vector3 stopPos = new Vector3(exactHitPt.x, exactHitPt.y, oldZ);
                try { bullet.SetBulletWorldPosition(stopPos); } catch { }
                bullet.positionTemp = stopPos;
                bullet.targetWorldPosition = stopPos;
                bullet.bulletTrailPositionTemp = stopPos;
                bullet.bulletSpeed = 0f;
                bullet.bulletDamage = 0f;
                bullet.bounceTime = 0;
                bullet.penetrateTime = 0;
                NemesisBossEntities.MarkBulletStopped(bullet.Pointer);
            }
            catch { }

            try { bullet.DestroyBullet(); } catch { }
        }

        internal static bool HandleBulletOnHit(BasicBullet bullet, RaycastHit2D hit, ref bool vanillaReturn)
        {
            // Return true = run vanilla OnHit; false = handled & skip vanilla OnHit
            if (bullet == null || hit.collider == null) return true;
            int colId = hit.collider.GetInstanceID();
            if (NemesisVoxelFortressBuilder.ShouldBulletPassApertureCollider(colId))
            {
                vanillaReturn = false;
                return false;
            }
            if (NemesisVoxelFortressBuilder.TryHandleBulletHit(bullet, colId, hit.point))
            {
                FinalizeBulletImpactVisuals(bullet, hit.point, true, hit);
                vanillaReturn = true;
                return false;
            }
            if (NemesisCitadelBuildings.IsBuildingWallCollider(colId))
            {
                SpawnFireSparkBurst(hit.point, 2);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hit.point, 0.22f);
                FinalizeBulletImpactVisuals(bullet, hit.point, true, hit);
                vanillaReturn = true;
                return false;
            }
            if (!ByColliderId.TryGetValue(colId, out var rt)) return true;
            if (rt == null || rt.Anchor == null || rt.Anchor.Destroyed) return true;

            if (rt.Anchor.Kind == TacticalPropKind.Sandbag)
            {
                Vector2 shooterOrigin = ResolveBulletShooterOrigin(bullet);
                if (ShouldBulletPassSandbag(shooterOrigin, rt))
                {
                    // Pass straight through without destroying bullet or damaging own cover
                    vanillaReturn = false;
                    return false;
                }
            }
            else if (ShouldBulletPassWatchtowerBaseForSniper(bullet, rt))
            {
                vanillaReturn = false;
                return false;
            }

            ApplyBulletDamageToProp(bullet, rt, hit.point);
            FinalizeBulletImpactVisuals(bullet, hit.point, true, hit);
            vanillaReturn = true;
            return false;
        }

        internal static bool TryInterceptEnemyFallbackRay(
            Vector2 origin,
            ref Vector2 endPt,
            BasicCharacterController shooter,
            float baseDamage,
            bool isHeavySniper)
        {
            // Returns true if the shot was blocked by a distant sandbag / obstacle prop (so player behind takes 0 damage)
            Vector2 diff = endPt - origin;
            float dist = diff.magnitude;
            if (dist < 0.4f) return false;
            Vector2 dir = diff / dist;

            try
            {
                var hits = Physics2D.RaycastAll(origin, dir, dist);
                if (hits == null || hits.Length == 0) return false;

                IntPtr shooterPtr = shooter != null ? shooter.Pointer : IntPtr.Zero;
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    var col = h.collider;
                    if (col == null || col.isTrigger) continue;
                    if (shooterPtr != IntPtr.Zero)
                    {
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch != null && ch.Pointer == shooterPtr) continue;
                    }
                    int colId = col.GetInstanceID();
                    if (NemesisCitadelBuildings.IsBuildingWallCollider(colId))
                    {
                        endPt = h.point;
                        SpawnFireSparkBurst(h.point, 2);
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, h.point, 0.20f);
                        return true;
                    }
                    if (!ByColliderId.TryGetValue(colId, out var rt)) continue;
                    if (rt == null || rt.Anchor == null || rt.Anchor.Destroyed) continue;

                    if (rt.Anchor.Kind == TacticalPropKind.Sandbag && ShouldBulletPassSandbag(origin, rt))
                    {
                        // Enemy hugging sandbag fires cleanly over it!
                        continue;
                    }

                    // Perimeter military blast walls are bullet-proof (explosives only)
                    if (IsPerimeterWallKind(rt.Anchor.Kind))
                    {
                        endPt = h.point;
                        SpawnFireSparkBurst(h.point, 2);
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, h.point, 0.20f);
                        return true;
                    }

                    // Blocked by cover / barrel / tower!
                    endPt = h.point;
                    float mult = isHeavySniper ? 1.50f : 1.00f;
                    float propDmg = Mathf.Max(2f, baseDamage * 0.22f * mult);
                    DamageProp(rt, propDmg, h.point, shooter, isExplosion: false);
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static float ComputeCaliberDamage(BasicBullet bullet, out string caliberTag)
        {
            float baseDmg = Mathf.Max(bullet.realDamage, bullet.bulletDamage);
            if (baseDmg <= 0.1f && bullet.fireWeapon != null)
            {
                try { baseDmg = Mathf.Max(14f, bullet.fireWeapon.damageFloat); } catch { baseDmg = 18f; }
            }
            if (baseDmg <= 0.1f) baseDmg = 18f;

            string wName = string.Empty;
            RangedWeaponType wType = RangedWeaponType.Rifle;
            float bForce = bullet.bulletForce;
            int pen = Mathf.Max(bullet.penetrateTime, bullet.fireWeapon != null ? bullet.fireWeapon.affixPenetrateInt : 0);

            try
            {
                var rw = bullet.fireWeapon;
                var attr = rw != null ? rw.weaponAttr : null;
                if (attr != null)
                {
                    wType = attr.weaponType;
                    bForce = Mathf.Max(bForce, attr.bulletForce);
                    wName += " " + (attr.name ?? "") + " " + (attr.bulletPrefabName ?? "");
                }
                if (rw != null && rw.weaponData != null && ItemManager.instance != null &&
                    ItemManager.instance.itemAttrDic != null &&
                    ItemManager.instance.itemAttrDic.TryGetValue(rw.weaponData.itemId, out var itemAttr) &&
                    itemAttr != null)
                {
                    wName += " " + (itemAttr.ItemName_EN ?? "") + " " + (itemAttr.ItemName ?? "") + " " + (itemAttr.itemName ?? "");
                }
                wName = wName.ToLowerInvariant();
            }
            catch { }

            // Tier 4: True Anti-materiel (.50 / 12.7mm / Mech Cannons)
            if (pen >= 4 || bForce >= 65f ||
                wName.Contains("m82") || wName.Contains("barrett") || wName.Contains("gm6") ||
                wName.Contains("anti") || wName.Contains("amr") || wName.Contains(".50") ||
                wName.Contains("12.7") || wName.Contains("20mm") || wName.Contains("30mm") ||
                wName.Contains("cannon") || wName.Contains("mech") || wName.Contains("gauss") || wName.Contains("反器材"))
            {
                caliberTag = "AM";
                return Mathf.Max(baseDmg, 110f);
            }

            // Tier 3: Large Caliber Sniper / Battle Rifle / Heavy MG (7.62x51, 7.62x54R, .338, .308)
            if (pen >= 2 || baseDmg >= 48f || bForce >= 34f ||
                wName.Contains("awm") || wName.Contains("svd") || wName.Contains("scar-h") ||
                wName.Contains("m240") || wName.Contains("pkm") || wName.Contains("m249") ||
                wName.Contains("7.62") || wName.Contains(".308") || wName.Contains(".338") ||
                wName.Contains("sniper") || wName.Contains("狙击") || wName.Contains("机枪"))
            {
                caliberTag = "Large";
                return Mathf.Max(baseDmg, 32f);
            }

            // Tier 2: Intermediate Rifle Caliber (5.56 / 5.45 / 7.62x39)
            if (wType == RangedWeaponType.Rifle || baseDmg >= 24f)
            {
                caliberTag = "Med";
                return Mathf.Max(baseDmg, 18f);
            }

            // Tier 1: Small Caliber Pistol / SMG / Shotgun pellet / Bow
            caliberTag = "Small";
            return Mathf.Max(baseDmg, 10f);
        }

        private static void ApplyBulletDamageToProp(BasicBullet bullet, PropRuntime rt, Vector2 hitPos)
        {
            if (rt == null || rt.Anchor == null) return;
            var an = rt.Anchor;
            float baseDmg = ComputeCaliberDamage(bullet, out string caliberTag);
            float mult = 1f;
            float maxCapFrac = 1f;

            if (IsPerimeterWallKind(an.Kind))
            {
                SpawnFireSparkBurst(hitPos, 2);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.22f);
                return;
            }
            else if (an.Kind == TacticalPropKind.Watchtower || an.Kind == TacticalPropKind.RadarTower || an.Kind == TacticalPropKind.Hedgehog)
            {
                if (caliberTag == "Small") mult = 0.10f;
                else if (caliberTag == "Med") mult = 0.18f;
                else if (caliberTag == "Large") mult = 0.26f;
                else if (caliberTag == "AM") mult = 0.65f;
                maxCapFrac = 0.07f;
            }
            else if (an.Kind == TacticalPropKind.Sandbag)
            {
                if (caliberTag == "Small") mult = 0.14f;
                else if (caliberTag == "Med") mult = 0.22f;
                else if (caliberTag == "Large") mult = 0.30f;
                else if (caliberTag == "AM") mult = 0.65f;
                maxCapFrac = 0.09f;
            }
            else if (an.Kind == TacticalPropKind.FuelBarrel)
            {
                if (caliberTag == "Small") mult = 0.45f;
                else if (caliberTag == "Med") mult = 0.65f;
                else if (caliberTag == "Large") mult = 0.90f;
                else if (caliberTag == "AM") mult = 1.20f;
                maxCapFrac = 1f;
            }

            float dmg = baseDmg * mult;
            if (an.MaxHp > 1f && maxCapFrac < 1f)
            {
                dmg = Mathf.Clamp(dmg, 1f, an.MaxHp * maxCapFrac);
            }
            DamageProp(rt, dmg, hitPos, bullet.fireCharacter, isExplosion: false);
        }

        internal static void ApplyExplosionDamage(Vector2 center, float radius, float explodeDamage, BasicCharacterController instigator)
        {
            if (ActiveList.Count == 0 && NemesisIronCitadel.CurrentSites.Count == 0) return;

            for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
            {
                var site = NemesisIronCitadel.CurrentSites[s];
                if (site == null || site.AbortedByPlayerBase) continue;

                for (int i = 0; i < site.TacticalProps.Count; i++)
                {
                    var an = site.TacticalProps[i];
                    if (an == null || an.Destroyed) continue;
                    float dist = Vector2.Distance(center, an.WorldPos);
                    if (dist > radius + 1.1f) continue;

                    string key = MakeKey(site, an);
                    ByKey.TryGetValue(key, out var rt);

                    if (an.Kind == TacticalPropKind.FuelBarrel)
                    {
                        if (ZedNemesisPlugin.CfgEnableExplosiveFuelBarrels != null && !ZedNemesisPlugin.CfgEnableExplosiveFuelBarrels.Value)
                            continue;
                        if (IsPlayerAttacker(instigator))
                        {
                            NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(1, 14, "爆破钢铁秩序燃料储备桶", an.WorldPos);
                        }
                        // Delay 0.14s to create dramatic safe chain reaction instead of same-frame recursion
                        if (!an.Burning)
                        {
                            an.Burning = true;
                            an.Hp = Mathf.Min(an.Hp, 10f);
                            an.BurnTimer = 0.14f + dist * 0.03f;
                            if (rt != null) RefreshPropAppearanceAndCollider(rt);
                        }
                        continue;
                    }

                    if (an.Kind == TacticalPropKind.Sandbag)
                    {
                        float sbDmg = Mathf.Clamp(explodeDamage * 2.00f, 180f, Math.Max(220f, an.MaxHp * 0.55f));
                        if (rt != null) DamageProp(rt, sbDmg, an.WorldPos, instigator, isExplosion: true);
                        else if (sbDmg >= an.Hp)
                        {
                            NemesisIronCitadel.MarkPropDestroyed(site, an);
                            if (IsPlayerAttacker(instigator))
                                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(1, 10, "炸毁钢铁秩序防御沙袋掩体", an.WorldPos);
                        }
                    }
                    else if (an.Kind == TacticalPropKind.Watchtower || an.Kind == TacticalPropKind.Hedgehog || an.Kind == TacticalPropKind.RadarTower)
                    {
                        float stDmg = Mathf.Clamp(explodeDamage * 1.50f, 160f, Math.Max(220f, an.MaxHp * 0.45f));
                        if (rt != null) DamageProp(rt, stDmg, an.WorldPos, instigator, isExplosion: true);
                        else
                        {
                            an.Hp -= stDmg;
                            if (IsPlayerAttacker(instigator) && (an.Kind == TacticalPropKind.Watchtower || an.Kind == TacticalPropKind.RadarTower))
                                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(2, 18, "破坏钢铁秩序哨塔/雷达设施", an.WorldPos);
                            if (an.Hp <= 0f)
                            {
                                NemesisIronCitadel.MarkPropDestroyed(site, an);
                                if (an.Kind == TacticalPropKind.Watchtower) site.DeadWatchtowerSniperIds.Add(an.Id);
                            }
                        }
                    }
                    else if (IsPerimeterWallKind(an.Kind))
                    {
                        float wDmg = Mathf.Clamp(explodeDamage * 1.35f, 180f, Math.Max(260f, an.MaxHp * 0.36f));
                        if (rt != null) DamageProp(rt, wDmg, an.WorldPos, instigator, isExplosion: true);
                        else
                        {
                            an.Hp -= wDmg;
                            if (an.Hp <= 0f)
                            {
                                NemesisIronCitadel.MarkPropDestroyed(site, an);
                                RefreshNearbyVerticalWallSouthCaps(site, an.WorldPos);
                                if (IsPlayerAttacker(instigator))
                                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(2, 16, "爆破/摧毁钢铁秩序基地防爆围墙", an.WorldPos);
                            }
                        }
                    }
                }
            }
        }

        private static bool IsPlayerAttacker(BasicCharacterController attacker)
        {
            if (attacker == null) return false;
            var p = GameController.instance?.playerCharacter;
            return p != null && attacker.Pointer == p.Pointer;
        }

        private static void DamageProp(PropRuntime rt, float dmg, Vector2 hitPos, BasicCharacterController attacker, bool isExplosion)
        {
            if (rt == null || rt.Anchor == null || rt.Anchor.Destroyed) return;
            var an = rt.Anchor;
            if (an.Kind == TacticalPropKind.AmmoStack) return;

            if (an.Kind == TacticalPropKind.FuelBarrel && ZedNemesisPlugin.CfgEnableExplosiveFuelBarrels != null && !ZedNemesisPlugin.CfgEnableExplosiveFuelBarrels.Value)
                return;

            an.Hp -= dmg;
            rt.HitFlashTimer = 0.09f;
            if (rt.Sr != null)
            {
                Color flashCol = an.Kind == TacticalPropKind.Sandbag
                    ? new Color(1.0f, 0.92f, 0.78f, 1f)
                    : new Color(1.0f, 0.78f, 0.55f, 1f);
                rt.Sr.color = flashCol;
                if (rt.SouthCapSr != null) rt.SouthCapSr.color = flashCol;
            }

            if (IsPlayerAttacker(attacker))
            {
                if (an.Kind == TacticalPropKind.Watchtower || an.Kind == TacticalPropKind.RadarTower)
                {
                    if (an.Kind == TacticalPropKind.Watchtower) rt.SniperProvoked = true;
                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(2, 18, "破坏钢铁秩序哨塔/雷达设施", an.WorldPos);
                }
                else if (an.Kind == TacticalPropKind.Sandbag && an.Hp <= 0f)
                {
                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(1, 10, "炸毁/拆毁钢铁秩序防御沙袋掩体", an.WorldPos);
                }
                else if (IsPerimeterWallKind(an.Kind) && an.Hp <= 0f)
                {
                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(2, 16, "爆破/摧毁钢铁秩序基地防爆围墙", an.WorldPos);
                }
            }

            if (isExplosion && an.Kind == TacticalPropKind.Watchtower && rt.SniperAlive && an.Hp > 0f && dmg >= 140f)
            {
                DamageWatchtowerSniper(rt, dmg * 0.45f, an.WorldPos + new Vector2(0f, PropRuntime.SniperCabinOffsetY), attacker, isShockwave: true);
            }

            if (!isExplosion)
            {
                if (an.Kind == TacticalPropKind.Sandbag)
                {
                    SpawnSandbagDustBurst(hitPos);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipAcidSpit, hitPos, 0.22f);
                }
                else
                {
                    SpawnFireSparkBurst(hitPos, 3);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPos, 0.26f);
                }
            }

            if (an.Kind == TacticalPropKind.FuelBarrel)
            {
                if (an.Hp <= 0f)
                {
                    DetonateFuelBarrel(rt, attacker);
                    return;
                }
                if (an.Hp <= an.MaxHp * 0.52f && !an.Burning)
                {
                    an.Burning = true;
                    an.BurnTimer = 1.15f;
                }
                RefreshPropAppearanceAndCollider(rt);
                return;
            }

            if (an.Hp <= 0f)
            {
                an.Hp = 0f;
                NemesisIronCitadel.MarkPropDestroyed(rt.Site, an);
                RefreshPropAppearanceAndCollider(rt);
                if (IsPerimeterWallKind(an.Kind))
                {
                    RefreshNearbyVerticalWallSouthCaps(rt.Site, an.WorldPos);
                }

                if (an.Kind == TacticalPropKind.Watchtower)
                {
                    if (rt.SniperAlive)
                    {
                        KillWatchtowerSniper(rt, fromTowerCollapse: true, attacker: attacker);
                    }
                    var sl = FindMatchingSearchlight(rt.Site, an.Id);
                    NemesisCitadelRuntime.OnWatchtowerPropDestroyed(rt.Site, sl, an.WorldPos);
                }
                else
                {
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, an.WorldPos, 0.50f);
                    SpawnFireSparkBurst(an.WorldPos + new Vector2(0f, 0.4f), 6);
                }
                return;
            }

            RefreshPropAppearanceAndCollider(rt);
        }

        private static SearchlightAnchor FindMatchingSearchlight(IronCitadelSite site, string propId)
        {
            if (site == null) return null;
            for (int i = 0; i < site.Searchlights.Count; i++)
            {
                if (site.Searchlights[i] != null && site.Searchlights[i].Id == propId)
                    return site.Searchlights[i];
            }
            return null;
        }

        private static void DetonateFuelBarrel(PropRuntime rt, BasicCharacterController attacker)
        {
            if (rt == null || rt.Anchor == null || rt.Anchor.Destroyed) return;
            var an = rt.Anchor;
            Vector2 pos = an.WorldPos;
            NemesisIronCitadel.MarkPropDestroyed(rt.Site, an);
            RefreshPropAppearanceAndCollider(rt);

            if (IsPlayerAttacker(attacker))
            {
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(1, 14, "引爆钢铁秩序基地军用油桶", pos);
            }

            const float blastRadius = 5.2f;
            const float centerDamage = 165f;

            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, pos, null, 0.92f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.16f, false);
                }
            }
            catch { }

            try { GameController.instance?.SonarWaveEffect(pos, blastRadius + 1.5f, 28f, 7f, 0.65f, 0.35f, true); } catch { }
            try { CameraControl.instance?.SetCameraShake(0.32f); } catch { }
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, pos, 0.88f);
            SpawnFireSparkBurst(pos + new Vector2(0f, 0.45f), 8);

            // Damage all nearby characters (both enemies & player if standing too close)
            var gc = GameController.instance;
            if (gc != null)
            {
                var player = gc.playerCharacter;
                if (player != null && !player.deadFlag)
                {
                    Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                        ? (Vector2)player.drivingVehicle.transform.position
                        : (Vector2)player.transform.position;
                    float pd = Vector2.Distance(pos, pPos);
                    if (pd <= blastRadius)
                    {
                        float falloff = Mathf.Clamp(1f - pd / (blastRadius + 0.9f), 0.30f, 1f);
                        Vector2 push = (pPos - pos).sqrMagnitude > 1e-4f ? (pPos - pos).normalized : Vector2.right;
                        NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(240f * falloff, 28f * falloff, pos, push * 220f, attacker, 4);
                    }
                }

                var chars = gc.characterList;
                if (chars != null)
                {
                    for (int i = 0; i < chars.Count; i++)
                    {
                        var ch = chars[i];
                        if (ch == null || ch.deadFlag || ch == player) continue;
                        Vector2 cPos = ch.transform.position;
                        float d = Vector2.Distance(pos, cPos);
                        if (d > blastRadius) continue;

                        float falloff = Mathf.Clamp(1f - d / (blastRadius + 0.9f), 0.35f, 1f);
                        Vector2 push = (cPos - pos).sqrMagnitude > 1e-4f ? (cPos - pos).normalized : Vector2.right;
                        NemesisCombatEffects.ApplyDamageToAnyCharacter(ch, centerDamage * 1.4f * falloff, centerDamage * falloff, pos, push * 240f, attacker, 4);
                    }
                }
            }

            // Cascade chain explosions to adjacent barrels (0.14s staggered), shatter sandbags, doors, windows & interior props
            ApplyExplosionDamage(pos, 4.8f, 95f, attacker);
            NemesisVoxelFortressBuilder.ApplyExplosionDamage(pos, 5.2f, 125f, attacker);
            NemesisInteriorDevices.ApplyExplosionDamage(pos, 5.2f, 125f, attacker);
            NemesisKamikazeDrone.ApplyExplosionDamage(pos, 5.2f, 140f, attacker);
        }

        private static void SpawnSandbagDustBurst(Vector2 pos)
        {
            try
            {
                NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
                for (int i = 0; i < 3; i++)
                {
                    float ang = UnityEngine.Random.Range(0f, 6.283f);
                    float r = UnityEngine.Random.Range(0.18f, 0.55f);
                    Vector2 end = pos + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r + 0.2f);
                    NemesisCombatEffects.SpawnTracer(
                        pos, end,
                        new Color(0.84f, 0.74f, 0.50f, 0.85f),
                        new Color(0.62f, 0.54f, 0.36f, 0.10f),
                        0.09f, 0.14f, layer, sortId);
                }
            }
            catch { }
        }

        internal static void SpawnFireSparkBurst(Vector2 pos, int count)
        {
            try
            {
                NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
                for (int i = 0; i < count; i++)
                {
                    float ang = UnityEngine.Random.Range(0f, 6.283f);
                    float r = UnityEngine.Random.Range(0.28f, 0.85f);
                    Vector2 end = pos + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r + 0.35f);
                    NemesisCombatEffects.SpawnTracer(
                        pos, end,
                        new Color(1.0f, 0.82f, 0.28f, 0.95f),
                        new Color(1.0f, 0.32f, 0.08f, 0.15f),
                        0.075f, 0.16f, layer, sortId);
                }
            }
            catch { }
        }

        // =========================================================================
        // High 9m Watchtower Cabin Sniper System (Visual + AI + Geometry Hit + Loot)
        // =========================================================================
        private static float SqrDistPointToSegment2D(Vector2 p, Vector2 a, Vector2 b, out Vector2 closest)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f)
            {
                closest = a;
                return (p - a).sqrMagnitude;
            }
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            closest = a + ab * t;
            return (p - closest).sqrMagnitude;
        }

        private static void InitWatchtowerSniper(PropRuntime rt, int renderLayer, int sortLayerId, int initOrder)
        {
            if (rt == null || rt.Root == null || rt.Anchor == null) return;
            var sl = FindMatchingSearchlight(rt.Site, rt.Anchor.Id);
            float baseAng = sl != null ? sl.BaseAngleDeg : 270f;
            float phase = sl != null ? sl.Phase * 1.3f : 0.7f;

            float hpScale = NemesisManager.ComputeEffectiveEnemyHpScale();

            rt.BaseAngleDeg = baseAng;
            rt.SniperSweepPhase = phase;
            rt.SniperAimAngleDeg = baseAng;
            rt.SniperMaxHp = Mathf.Max(160f, Mathf.Round(550f * hpScale));
            rt.SniperHp = rt.SniperMaxHp;

            bool deadRecorded = rt.Site != null && rt.Site.DeadWatchtowerSniperIds.Contains(rt.Anchor.Id);
            rt.SniperAlive = !rt.Anchor.Destroyed && !deadRecorded;

            var sRoot = new GameObject("CabinSniperRoot");
            sRoot.hideFlags = HideFlags.HideAndDontSave;
            sRoot.layer = renderLayer;
            sRoot.transform.SetParent(rt.Root.transform, false);
            sRoot.transform.localPosition = new Vector3(0f, PropRuntime.SniperCabinOffsetY, 0f);
            rt.SniperRoot = sRoot;

            var bodyGo = new GameObject("CabinSniperBody");
            bodyGo.hideFlags = HideFlags.HideAndDontSave;
            bodyGo.layer = renderLayer;
            bodyGo.transform.SetParent(sRoot.transform, false);
            var bodySr = bodyGo.AddComponent<SpriteRenderer>();
            bodySr.sprite = NemesisAssets.WatchtowerSniperBodySprite;
            bodySr.sortingLayerID = sortLayerId;
            bodySr.sortingOrder = initOrder + 1;
            NemesisAssets.ApplyLitMaterial(bodySr);
            rt.SniperBodySr = bodySr;

            var rifleGo = new GameObject("CabinSniperRifle");
            rifleGo.hideFlags = HideFlags.HideAndDontSave;
            rifleGo.layer = renderLayer;
            rifleGo.transform.SetParent(sRoot.transform, false);
            rifleGo.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            var rifleSr = rifleGo.AddComponent<SpriteRenderer>();
            rifleSr.sprite = NemesisAssets.WatchtowerSniperRifleSprite;
            rifleSr.sortingLayerID = sortLayerId;
            rifleSr.sortingOrder = initOrder + 2;
            NemesisAssets.ApplyLitMaterial(rifleSr);
            rt.SniperRifleGo = rifleGo;
            rt.SniperRifleSr = rifleSr;

            var glintGo = new GameObject("ScopeGlint");
            glintGo.hideFlags = HideFlags.HideAndDontSave;
            glintGo.layer = renderLayer;
            glintGo.transform.SetParent(rifleGo.transform, false);
            glintGo.transform.localPosition = new Vector3(0.22f, 0.14f, 0f);
            glintGo.transform.localScale = new Vector3(0.36f, 0.36f, 1f);
            var glintSr = glintGo.AddComponent<SpriteRenderer>();
            glintSr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            glintSr.color = new Color(1.0f, 0.25f, 0.18f, 0.90f);
            glintSr.sortingLayerID = sortLayerId;
            glintSr.sortingOrder = initOrder + 3;
            glintSr.enabled = false;
            rt.SniperGlintSr = glintSr;

            var lr = NemesisCombatEffects.CreateWorldLine(
                "WatchtowerSniperLaser_" + rt.Anchor.Id,
                new Color(1f, 0.12f, 0.12f, 0.92f),
                new Color(1f, 0.35f, 0.18f, 0.85f),
                0.045f,
                sortLayerId,
                renderLayer,
                455);
            if (lr != null)
            {
                lr.transform.SetParent(rt.Root.transform, false);
                lr.useWorldSpace = true;
                lr.enabled = false;
            }
            rt.SniperLaserLr = lr;

            SyncWatchtowerSniperTransformAndVisibility(rt, Color.white);
        }

        private static void SyncWatchtowerSniperTransformAndVisibility(PropRuntime rt, Color tintCol)
        {
            if (rt == null) return;
            bool show = rt.SniperAlive && rt.Anchor != null && !rt.Anchor.Destroyed;
            if (rt.SniperRoot != null && rt.SniperRoot.activeSelf != show)
            {
                rt.SniperRoot.SetActive(show);
            }
            if (!show)
            {
                if (rt.SniperLaserLr != null && rt.SniperLaserLr.enabled) rt.SniperLaserLr.enabled = false;
                if (rt.SniperGlintSr != null && rt.SniperGlintSr.enabled) rt.SniperGlintSr.enabled = false;
                return;
            }

            if (rt.SniperBodySr != null)
            {
                rt.SniperBodySr.color = tintCol;
                rt.SniperBodySr.flipX = Mathf.Abs(Mathf.DeltaAngle(0f, rt.SniperAimAngleDeg)) > 90f;
            }
            if (rt.SniperRifleGo != null && rt.SniperRifleSr != null)
            {
                bool flipY = Mathf.Abs(Mathf.DeltaAngle(0f, rt.SniperAimAngleDeg)) > 90f;
                rt.SniperRifleGo.transform.localRotation = Quaternion.Euler(0f, 0f, rt.SniperAimAngleDeg);
                rt.SniperRifleSr.flipY = flipY;
                rt.SniperRifleSr.color = tintCol;
                if (rt.SniperGlintSr != null)
                {
                    rt.SniperGlintSr.transform.localPosition = new Vector3(0.22f, flipY ? -0.14f : 0.14f, 0f);
                }
            }
        }

        private static bool HasElevatedLineOfSight(PropRuntime towerRt, Vector2 fromGround, Vector2 toGround, int targetStandVz)
        {
            if (NemesisCitadelBuildings.AreSeparatedByClosedBuilding(fromGround, toGround)) return false;
            if (NemesisVoxelFortressBuilder.AreSeparatedByVoxelBuildingWall(fromGround, toGround, 0, targetStandVz)) return false;

            Vector2 d = toGround - fromGround;
            float dist = d.magnitude;
            if (dist < 0.35f) return true;
            try
            {
                var hits = Physics2D.RaycastAll(fromGround, d / dist, Mathf.Max(0.05f, dist - 0.10f));
                if (hits != null)
                {
                    int ownColId = towerRt != null ? towerRt.ColliderId : 0;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var c = hits[i].collider;
                        if (c == null || c.isTrigger) continue;
                        int cid = c.GetInstanceID();
                        if (ownColId != 0 && cid == ownColId) continue;
                        if (ByColliderId.TryGetValue(cid, out var propHit) && propHit?.Anchor != null)
                        {
                            if (propHit.Anchor.Kind == TacticalPropKind.Watchtower || propHit.Anchor.Kind == TacticalPropKind.Sandbag)
                                continue;
                        }
                        if (NemesisCombatEffects.IsOpaqueWallOrDoorCollider(c))
                            return false;
                    }
                }
            }
            catch { }
            return true;
        }

        private static Vector2 ComputeWatchtowerSniperMuzzleWorld(PropRuntime rt)
        {
            Vector2 cabinWorld = rt.Anchor.WorldPos + new Vector2(0f, PropRuntime.SniperCabinOffsetY - 0.05f);
            float rad = rt.SniperAimAngleDeg * Mathf.Deg2Rad;
            return cabinWorld + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * 1.28f;
        }

        private static void TickWatchtowerSniper(
            PropRuntime rt,
            float dt,
            HumanCharacterController player,
            Vector2 playerPos,
            bool isNight,
            float dmgScale)
        {
            if (rt == null || rt.Anchor == null) return;
            if (rt.Anchor.Destroyed || !rt.SniperAlive)
            {
                SyncWatchtowerSniperTransformAndVisibility(rt, Color.white);
                return;
            }

            float distToTower = Vector2.Distance(rt.Anchor.WorldPos, playerPos);
            if (distToTower > 48f)
            {
                if (rt.SniperLaserLr != null && rt.SniperLaserLr.enabled) rt.SniperLaserLr.enabled = false;
                if (rt.SniperGlintSr != null && rt.SniperGlintSr.enabled) rt.SniperGlintSr.enabled = false;
                return;
            }

            if (rt.SniperCooldownTimer > 0f) rt.SniperCooldownTimer = Mathf.Max(0f, rt.SniperCooldownTimer - dt);

            bool hostile = NemesisFactionDiplomacy.WantedStars > 0
                        || (rt.Site != null && rt.Site.AlarmActive)
                        || rt.SniperProvoked;

            if (!hostile || player == null || player.deadFlag)
            {
                rt.SniperAiming = false;
                rt.SniperAimTimer = 0f;
                rt.SniperLosBrokenTimer = 0f;
                rt.SniperSweepPhase += dt * 0.90f;
                rt.SniperAimAngleDeg = rt.BaseAngleDeg + Mathf.Sin(rt.SniperSweepPhase) * 55f;
                if (rt.SniperLaserLr != null) rt.SniperLaserLr.enabled = false;
                if (rt.SniperGlintSr != null) rt.SniperGlintSr.enabled = false;
            }
            else
            {
                bool underRoof = NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(playerPos, player.standVz);
                bool canEngage = !underRoof
                              && distToTower >= 4.5f
                              && distToTower <= 32.0f
                              && HasElevatedLineOfSight(rt, rt.Anchor.WorldPos, playerPos, player.standVz);

                if (canEngage)
                {
                    rt.SniperLosBrokenTimer = 0f;
                    Vector2 cabinWorld = rt.Anchor.WorldPos + new Vector2(0f, PropRuntime.SniperCabinOffsetY - 0.05f);
                    Vector2 aimTarget = playerPos + new Vector2(0f, 0.48f);
                    Vector2 aimVec = aimTarget - cabinWorld;
                    if (aimVec.sqrMagnitude > 1e-4f)
                    {
                        float targetAng = Mathf.Atan2(aimVec.y, aimVec.x) * Mathf.Rad2Deg;
                        rt.SniperAimAngleDeg = Mathf.MoveTowardsAngle(rt.SniperAimAngleDeg, targetAng, dt * 165f);
                    }

                    if (!rt.SniperAiming && rt.SniperCooldownTimer <= 0f)
                    {
                        rt.SniperAiming = true;
                        rt.SniperAimTimer = 0f;
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, rt.Anchor.WorldPos, 0.72f);
                        if (!rt.SniperLockToastShown)
                        {
                            rt.SniperLockToastShown = true;
                            NemesisManager.Instance?.ShowBannerToast(
                                "【高塔狙击】哨塔瞭望屋内的钢铁狙击手已锁定你！快进建筑掩体或瞄准小屋窗口反击！", 4.5f);
                        }
                    }

                    if (rt.SniperAiming)
                    {
                        Vector2 muzzle = ComputeWatchtowerSniperMuzzleWorld(rt);
                        if (rt.SniperLaserLr != null)
                        {
                            rt.SniperLaserLr.enabled = true;
                            rt.SniperLaserLr.SetPosition(0, new Vector3(muzzle.x, muzzle.y, 0f));
                            rt.SniperLaserLr.SetPosition(1, new Vector3(aimTarget.x, aimTarget.y, 0f));
                        }
                        if (rt.SniperGlintSr != null)
                        {
                            rt.SniperGlintSr.enabled = true;
                            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 18f);
                            rt.SniperGlintSr.color = new Color(1.0f, 0.22f, 0.16f, pulse * rt.CurrentAlpha);
                        }

                        rt.SniperAimTimer += dt;
                        if (rt.SniperAimTimer >= 1.75f)
                        {
                            rt.SniperAiming = false;
                            rt.SniperAimTimer = 0f;
                            rt.SniperCooldownTimer = 4.6f;
                            if (rt.SniperLaserLr != null) rt.SniperLaserLr.enabled = false;
                            if (rt.SniperGlintSr != null) rt.SniperGlintSr.enabled = false;

                            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipBarrettBoom, rt.Anchor.WorldPos, 0.92f);
                            NemesisRenderHelper.ResolveFxLayerAndSorting(out int fxLayer, out int fxSort, out _);
                            NemesisCombatEffects.SpawnTracer(
                                muzzle, aimTarget,
                                new Color(1f, 0.92f, 0.45f, 0.98f),
                                new Color(1f, 0.25f, 0.12f, 0.95f),
                                0.12f, 0.24f, fxLayer, fxSort);

                            if (!NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(playerPos, player.standVz) &&
                                HasElevatedLineOfSight(rt, rt.Anchor.WorldPos, playerPos, player.standVz))
                            {
                                Vector2 push = (playerPos - rt.Anchor.WorldPos).sqrMagnitude > 1e-4f
                                    ? (playerPos - rt.Anchor.WorldPos).normalized
                                    : Vector2.right;
                                NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                                    195f * dmgScale, 155f * dmgScale, aimTarget, push * 260f, null, 4);
                            }
                        }
                    }
                }
                else
                {
                    if (rt.SniperAiming)
                    {
                        rt.SniperLosBrokenTimer += dt;
                        if (rt.SniperLosBrokenTimer >= 0.25f)
                        {
                            rt.SniperAiming = false;
                            rt.SniperAimTimer = 0f;
                            rt.SniperLosBrokenTimer = 0f;
                            if (rt.SniperLaserLr != null) rt.SniperLaserLr.enabled = false;
                            if (rt.SniperGlintSr != null) rt.SniperGlintSr.enabled = false;
                        }
                    }
                    else
                    {
                        if (rt.SniperLaserLr != null) rt.SniperLaserLr.enabled = false;
                        if (rt.SniperGlintSr != null) rt.SniperGlintSr.enabled = false;
                    }
                }
            }

            Color sTint = rt.SniperHitFlashTimer > 0f
                ? new Color(1.0f, 0.42f, 0.38f, rt.CurrentAlpha)
                : (isNight
                    ? new Color(0.70f, 0.75f, 0.85f, rt.CurrentAlpha)
                    : new Color(1f, 1f, 1f, rt.CurrentAlpha));
            SyncWatchtowerSniperTransformAndVisibility(rt, sTint);
        }

        internal static bool TryCheckWatchtowerSniperSpotPlayer(
            IronCitadelSite site,
            HumanCharacterController player,
            Vector2 pPos,
            out float spotRate,
            out Vector2 sniperPos)
        {
            spotRate = 0f;
            sniperPos = Vector2.zero;
            if (site == null || player == null || player.deadFlag) return false;
            if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(pPos, player.standVz)) return false;

            bool isNight = NemesisCitadelRuntime.IsNightOrDusk();

            float baseVis = isNight ? 13.5f : 24.0f;
            bool inVeh = player.isDriving && player.drivingVehicle != null;
            if (inVeh) baseVis *= 1.25f;
            else if (player.stealthFlag) baseVis *= 0.72f;

            float halfConeCos = Mathf.Cos(58f * Mathf.Deg2Rad);
            bool spotted = false;

            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Site != site || rt.Anchor == null) continue;
                if (rt.Anchor.Kind != TacticalPropKind.Watchtower || rt.Anchor.Destroyed || !rt.SniperAlive) continue;

                Vector2 basePos = rt.Anchor.WorldPos;
                Vector2 delta = pPos - basePos;
                float dist = delta.magnitude;
                if (dist < 4.2f || dist > baseVis) continue;

                float rad = rt.SniperAimAngleDeg * Mathf.Deg2Rad;
                Vector2 lookDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                if (Vector2.Dot(lookDir, delta / dist) < halfConeCos) continue;
                if (!HasElevatedLineOfSight(rt, basePos, pPos, player.standVz)) continue;

                float rate = inVeh ? 1.55f : (dist <= 14.0f ? 0.95f : 0.55f);
                if (rate > spotRate)
                {
                    spotRate = rate;
                    sniperPos = basePos;
                    spotted = true;
                }
            }
            return spotted;
        }

        internal static bool TryInterceptBulletHitWatchtowerSniper(BasicBullet bullet, ref RaycastHit2D vanillaResult)
        {
            if (ActiveList.Count == 0 || bullet == null || bullet.netVisualOnly) return false;

            BasicCharacterController shooter = bullet.fireCharacter;
            var player = GameController.instance?.playerCharacter;
            bool byPlayer = player != null && shooter != null && shooter.Pointer == player.Pointer;
            if (!byPlayer)
            {
                if (shooter == null) return false;
                try
                {
                    if (shooter.characterData != null && shooter.characterData.camp == NemesisCatalog.CampIronOrder)
                        return false;
                }
                catch { }
            }

            Vector2 dir = ((Vector2)bullet.transform.right).normalized;
            if (dir.sqrMagnitude < 1e-4f) return false;

            Vector2 curPos = bullet.transform.position;
            Vector2 segA = curPos - dir * 0.25f;
            float stepLen = Mathf.Max(1.15f, bullet.bulletSpeed * Time.fixedDeltaTime + 0.50f);
            if (vanillaResult.collider != null && !vanillaResult.collider.isTrigger)
            {
                stepLen = Mathf.Min(stepLen, vanillaResult.distance + 0.15f);
            }
            Vector2 segB = curPos + dir * stepLen;

            const float hitRadiusSqr = 0.95f * 0.95f;
            IntPtr bulletPtr = bullet.Pointer;

            PropRuntime bestRt = null;
            float bestT = float.MaxValue;
            Vector2 bestHitPt = curPos;

            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Anchor == null || rt.Root == null || !rt.Root.activeInHierarchy) continue;
                if (rt.Anchor.Kind != TacticalPropKind.Watchtower || rt.Anchor.Destroyed || !rt.SniperAlive) continue;
                if (rt.SniperHitBulletPtrs.Contains(bulletPtr)) continue;

                Vector2 cabinCenter = rt.Anchor.WorldPos + new Vector2(0f, PropRuntime.SniperCabinOffsetY);
                float sqrD = SqrDistPointToSegment2D(cabinCenter, segA, segB, out Vector2 closest);
                if (sqrD <= hitRadiusSqr)
                {
                    float projT = Vector2.Dot(closest - segA, dir);
                    if (projT < bestT)
                    {
                        bestT = projT;
                        bestRt = rt;
                        bestHitPt = closest;
                    }
                }
            }

            if (bestRt == null) return false;

            if (bestRt.SniperHitBulletPtrs.Count > 64) bestRt.SniperHitBulletPtrs.Clear();
            bestRt.SniperHitBulletPtrs.Add(bulletPtr);

            float dmg = Mathf.Max(bullet.realDamage, bullet.bulletDamage);
            if (dmg <= 0.1f && bullet.fireWeapon != null)
            {
                try { dmg = Mathf.Max(22f, bullet.fireWeapon.damageFloat); } catch { dmg = 24f; }
            }
            dmg = Mathf.Max(dmg, 22f);

            DamageWatchtowerSniper(bestRt, dmg, bestHitPt, shooter, isShockwave: false);

            bool canPenetrate = false;
            try
            {
                if (bullet.m_penetrateCounter < bullet.penetrateTime)
                {
                    bullet.m_penetrateCounter++;
                    canPenetrate = true;
                }
            }
            catch { }

            if (!canPenetrate)
            {
                FinalizeBulletImpactVisuals(bullet, bestHitPt, false, default(RaycastHit2D));
                vanillaResult = default(RaycastHit2D);
            }
            else
            {
                try
                {
                    Vector2 prev2 = (Vector2)bullet.positionTemp;
                    if (prev2.sqrMagnitude < 1e-6f) prev2 = (Vector2)bullet.startPos;
                    float segSq = (bestHitPt - prev2).sqrMagnitude;
                    if (segSq > 0.0009f && segSq < 900f)
                        bullet.BulletTrailEffect(prev2, bestHitPt);
                }
                catch { }
            }
            return true;
        }

        private static void DamageWatchtowerSniper(
            PropRuntime rt,
            float dmg,
            Vector2 hitPos,
            BasicCharacterController attacker,
            bool isShockwave)
        {
            if (rt == null || rt.Anchor == null || !rt.SniperAlive || dmg <= 0.1f) return;

            rt.SniperHp -= dmg;
            rt.SniperHitFlashTimer = 0.11f;
            if (!isShockwave && rt.SniperAiming)
            {
                rt.SniperAimTimer = Mathf.Max(0f, rt.SniperAimTimer - 0.55f);
            }

            try
            {
                NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
                for (int i = 0; i < 3; i++)
                {
                    float ang = UnityEngine.Random.Range(0f, 6.283f);
                    float r = UnityEngine.Random.Range(0.20f, 0.65f);
                    Vector2 end = hitPos + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r - 0.15f);
                    NemesisCombatEffects.SpawnTracer(
                        hitPos, end,
                        new Color(0.95f, 0.22f, 0.18f, 0.95f),
                        new Color(0.55f, 0.08f, 0.08f, 0.25f),
                        0.08f, 0.15f, layer, sortId);
                }
                if (!isShockwave) NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, rt.Anchor.WorldPos, 0.35f);
            }
            catch { }

            if (rt.SniperHp <= 0f)
            {
                KillWatchtowerSniper(rt, fromTowerCollapse: false, attacker: attacker);
                return;
            }

            if (IsPlayerAttacker(attacker) && !isShockwave)
            {
                rt.SniperProvoked = true;
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                    2, 20, "袭击钢铁高架哨塔狙击手", rt.Anchor.WorldPos, bypassDebounce: true);
                if (rt.Site != null)
                {
                    NemesisCitadelRuntime.TriggerSiteAlarm(rt.Site, rt.Anchor.WorldPos, allowWhenPowerCut: true, reportCrime: false);
                }
            }
        }

        private static void KillWatchtowerSniper(PropRuntime rt, bool fromTowerCollapse, BasicCharacterController attacker)
        {
            if (rt == null || rt.Anchor == null || !rt.SniperAlive) return;
            rt.SniperAlive = false;
            rt.SniperHp = 0f;
            rt.SniperAiming = false;
            rt.SniperAimTimer = 0f;
            rt.Site?.DeadWatchtowerSniperIds.Add(rt.Anchor.Id);

            SyncWatchtowerSniperTransformAndVisibility(rt, Color.white);
            DropWatchtowerSniperLoot(rt.Anchor.WorldPos + new Vector2(0f, -0.55f));

            if (IsPlayerAttacker(attacker) && !fromTowerCollapse)
            {
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                    2, 28, "击毙钢铁高架哨塔狙击手", rt.Anchor.WorldPos, bypassDebounce: true);
                if (rt.Site != null)
                {
                    NemesisCitadelRuntime.TriggerSiteAlarm(rt.Site, rt.Anchor.WorldPos, allowWhenPowerCut: true, reportCrime: false);
                }
            }

            NemesisManager.Instance?.ShowBannerToast(
                fromTowerCollapse
                    ? "高架探照灯哨塔坍塌，塔顶狙击手坠亡并掉落装备！"
                    : "精准击毙高架哨塔狙击手！战利品已从瞭望屋坠落至塔脚！",
                3.8f);
        }

        private static void DropWatchtowerSniperLoot(Vector2 dropOrigin)
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || im == null) return;

                SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                int droppedCount = 0;

                if (NemesisCatalog.ById.TryGetValue(NemesisCatalog.ID_IRON_SNIPER, out var sDef) && sDef?.LootTable != null)
                {
                    for (int i = 0; i < sDef.LootTable.Length; i++)
                    {
                        var spec = sDef.LootTable[i];
                        if (UnityEngine.Random.value > spec.Probability) continue;
                        int itemId = NemesisCatalog.ResolveLootItemId(spec, im);
                        if (itemId < 0) continue; // Iron Law 1: itemId == 0 is Wood Log; only < 0 invalid

                        var attr = im.FindItemAttrById(itemId);
                        if (attr == null) continue;
                        var itemData = im.GetRandomDataByAttr(attr, false, false);
                        if (itemData == null) continue;

                        int cnt = UnityEngine.Random.Range(spec.MinCount, spec.MaxCount + 1);
                        itemData.itemNumberFloat = attr.stackNumber > 1 ? Mathf.Clamp(cnt, 1, attr.stackNumber) : 1f;
                        Vector2 off = UnityEngine.Random.insideUnitCircle * 0.65f;
                        gc.DropItem(itemData, dropOrigin + off, off.x * 1.4f, off.y * 1.4f + 0.8f, false, 90f, zLevel, 0);
                        droppedCount++;
                    }
                }

                if (droppedCount == 0)
                {
                    var fallbackAttr = im.FindItemAttrById(106) ?? im.FindItemAttrById(59);
                    if (fallbackAttr != null)
                    {
                        var itemData = im.GetRandomDataByAttr(fallbackAttr, false, false);
                        if (itemData != null)
                        {
                            itemData.itemNumberFloat = fallbackAttr.stackNumber > 1 ? Mathf.Min(6, fallbackAttr.stackNumber) : 1f;
                            Vector2 off = UnityEngine.Random.insideUnitCircle * 0.55f;
                            gc.DropItem(itemData, dropOrigin + off, off.x * 1.4f, off.y * 1.4f + 0.8f, false, 90f, zLevel, 0);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] DropWatchtowerSniperLoot warning: " + ex.Message);
            }
        }

        internal static void RespawnWatchtowerSnipersForSite(IronCitadelSite site)
        {
            if (site == null) return;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Site != site || rt.Anchor == null) continue;
                if (rt.Anchor.Kind != TacticalPropKind.Watchtower || rt.Anchor.Destroyed) continue;
                rt.SniperAlive = true;
                rt.SniperHp = rt.SniperMaxHp > 1f ? rt.SniperMaxHp : 320f;
                rt.SniperProvoked = false;
                rt.SniperLockToastShown = false;
                rt.SniperAiming = false;
                rt.SniperAimTimer = 0f;
                rt.SniperCooldownTimer = 0f;
                SyncWatchtowerSniperTransformAndVisibility(rt, Color.white);
            }
        }

        internal static void ResetWatchtowerSnipersAggroState()
        {
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Anchor == null || rt.Anchor.Kind != TacticalPropKind.Watchtower) continue;
                rt.SniperProvoked = false;
                rt.SniperLockToastShown = false;
                rt.SniperAiming = false;
                rt.SniperAimTimer = 0f;
                rt.SniperLosBrokenTimer = 0f;
                if (rt.SniperLaserLr != null) rt.SniperLaserLr.enabled = false;
                if (rt.SniperGlintSr != null) rt.SniperGlintSr.enabled = false;
            }
        }

        internal static void TriggerSiteWatchtowerSnipersAlarm(IronCitadelSite site)
        {
            if (site == null) return;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Site != site || rt.Anchor == null) continue;
                if (rt.Anchor.Kind != TacticalPropKind.Watchtower || rt.Anchor.Destroyed || !rt.SniperAlive) continue;
                rt.SniperProvoked = true;
            }
        }
    }
}
