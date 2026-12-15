using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZedRV
{
    internal sealed class RvOccludedInteriorEntry
    {
        public TerrainObject Obj;
        public readonly List<Renderer> ExtraRenderers = new List<Renderer>(4);
        public readonly List<Light2D> ExtraLights = new List<Light2D>(2);
    }

    public sealed class RvParkedEnclosure : MonoBehaviour
    {
        private static readonly Dictionary<IntPtr, string> InteractAnchorTitles = new Dictionary<IntPtr, string>();

        private const float LIGHT_HORIZ_W = 192f;
        private const float LIGHT_HORIZ_H = 112f;
        private const float LIGHT_VERT_W = 112f;
        private const float LIGHT_VERT_H = 192f;
        private const float LIGHT_SCALE = 1.62f;

        private const float HEAVY_HORIZ_W = 256f;
        private const float HEAVY_HORIZ_H = 160f;
        private const float HEAVY_VERT_W = 160f;
        private const float HEAVY_VERT_H = 256f;
        private const float HEAVY_SCALE = 1.68f;

        private const float PPU = 32f;

        private RvVehicleAttachment _owner;
        private RvKind _kind;
        private RvFacing _facing;
        private RvPersistentRecord _record;
        private RvDirectionalSpriteSet _sprites;

        private SpriteRenderer _floorSr;
        private SpriteRenderer _frontWallSr;
        private SpriteRenderer _doorSr;
        private SpriteRenderer _roofSr;
        private SpriteRenderer _awningSr;
        private SpriteRenderer _roofSolarSr;
        private SpriteRenderer _roofRailBackSr;
        private SpriteRenderer _roofRailFrontSr;
        private RvCatalogAndAssets.RvParkedUpgradeOverlaySet _upgradeOverlays;
        private SpriteRenderer _bullbarSr;
        private SpriteRenderer _spikesSr;
        private SpriteRenderer _armorSr;
        private SpriteRenderer _shuttersSr;
        private SpriteRenderer _terminalSr;

        private SortingGroup _frontWallGroup;
        private SortingGroup _roofGroup;
        private SortingGroup _awningGroup;

        private BoxCollider2D _doorCollider;
        private GameObject _doorBarrierGo;
        private GameObject _shutterBlockGo;
        private GameObject _cabinLightGo;
        private Light2D _cabinLight;

        private GameObject _doorInteractGo;
        private InteractObjectData _doorInteractData;
        private InteractData _doorInteractEntry;
        private InteractData _doorPackEntry;
        private bool _doorInteractAdded;

        private GameObject _ladderInteractGo;
        private InteractObjectData _ladderInteractData;
        private InteractData _ladderInteractEntry;
        private bool _ladderInteractAdded;

        private GameObject _terminalInteractGo;
        private InteractObjectData _terminalInteractData;
        private InteractData _terminalInteractEntry;
        private bool _terminalInteractAdded;

        private readonly List<GameObject> _wallGos = new List<GameObject>(20);
        private readonly List<Collider2D> _allWallColliders = new List<Collider2D>(20);
        private readonly List<GameObject> _roofSolarColGos = new List<GameObject>(4);
        private readonly List<GameObject> _roofRailColGos = new List<GameObject>(8);

        private readonly List<TerrainObject> _knownInteriorCandidates = new List<TerrainObject>(16);
        private readonly Dictionary<IntPtr, RvOccludedInteriorEntry> _occludedInterior = new Dictionary<IntPtr, RvOccludedInteriorEntry>(16);
        private readonly List<IntPtr> _pruneKeys = new List<IntPtr>(8);
        private float _nextInteriorScanAt = -1f;
        private bool _lastInteriorShouldHide;

        private float _roofAlpha = 1f;
        private float _awningAlpha = 1f;
        private bool _usingCircleHoleMat;
        private bool _northHoleActive;
        private float _northFallbackAlpha = 1f;
        private bool _localPlayerInside;
        private bool _playerOnRoof;
        private float _spriteScale = LIGHT_SCALE;
        private float _texW = LIGHT_HORIZ_W;
        private float _texH = LIGHT_HORIZ_H;
        private float _frontWallYSortLocal;
        private float _solarYSortLocal;
        private float _awningYSortLocal;

        private int _savedPlayerSortingLayerId;
        private int _savedPlayerOrder;
        private bool _savedPlayerVisualState;
        private readonly List<Collider2D> _ignoredPlayerColliders = new List<Collider2D>(8);

        public bool IsLocalPlayerInside
        {
            [HideFromIl2Cpp]
            get => _localPlayerInside;
        }

        public bool IsPlayerOnRoof
        {
            [HideFromIl2Cpp]
            get => _playerOnRoof;
        }

        public RvFacing Facing
        {
            [HideFromIl2Cpp]
            get => _facing;
        }

        public RvParkedEnclosure(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static bool TryGetInteractTitle(GameObject go, out string title)
        {
            title = null;
            if (go == null) return false;
            return InteractAnchorTitles.TryGetValue(go.Pointer, out title);
        }

        private bool IsVertical
        {
            [HideFromIl2Cpp]
            get => _facing == RvFacing.North || _facing == RvFacing.South;
        }

        [HideFromIl2Cpp]
        private Vector2 PxToLocal(float px, float py)
        {
            float mx = (_facing == RvFacing.West) ? (_texW - px) : px;
            float pxToWorld = _spriteScale / PPU;
            return new Vector2((mx - _texW * 0.5f) * pxToWorld, (_texH * 0.5f - py) * pxToWorld);
        }

        [HideFromIl2Cpp]
        private Vector2 WorldToPx(Vector2 worldPos)
        {
            Vector2 loc = worldPos - (Vector2)transform.position;
            float pxToWorld = _spriteScale / PPU;
            float rawX = loc.x / pxToWorld + _texW * 0.5f;
            float rawY = _texH * 0.5f - loc.y / pxToWorld;
            float mx = (_facing == RvFacing.West) ? (_texW - rawX) : rawX;
            return new Vector2(mx, rawY);
        }

        [HideFromIl2Cpp]
        private void PxRectToBox(float x0, float y0, float x1, float y1, out Vector2 center, out Vector2 size)
        {
            Vector2 a = PxToLocal(x0, y0);
            Vector2 b = PxToLocal(x1, y1);
            center = new Vector2((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f);
            size = new Vector2(Mathf.Max(0.14f, Mathf.Abs(b.x - a.x)), Mathf.Max(0.14f, Mathf.Abs(b.y - a.y)));
        }

        [HideFromIl2Cpp]
        internal Vector2 GetCabinCenterWorld()
        {
            Vector2 px;
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) px = new Vector2(56f, 123f);
                else if (_facing == RvFacing.South) px = new Vector2(56f, 78f);
                else px = new Vector2(73f, 53.5f);
            }
            else
            {
                if (_facing == RvFacing.North || _facing == RvFacing.South) px = new Vector2(80f, 130f);
                else px = new Vector2(125f, 84f);
            }
            return (Vector2)transform.position + PxToLocal(px.x, px.y);
        }

        [HideFromIl2Cpp]
        internal void Setup(RvVehicleAttachment owner, RvKind kind, RvFacing facing, RvPersistentRecord record)
        {
            _owner = owner;
            _kind = kind;
            _facing = facing;
            _record = record;
            _sprites = _owner != null
                ? _owner.ResolveParkedSpriteSet(facing)
                : RvCatalogAndAssets.GetPaintedSpriteSet(kind, facing, record?.PaintId);
            _upgradeOverlays = RvCatalogAndAssets.GetParkedUpgradeOverlays(kind, facing);

            bool vert = IsVertical;
            if (_kind == RvKind.HeavyExpandable)
            {
                _texW = vert ? HEAVY_VERT_W : HEAVY_HORIZ_W;
                _texH = vert ? HEAVY_VERT_H : HEAVY_HORIZ_H;
                _spriteScale = HEAVY_SCALE;
            }
            else
            {
                _texW = vert ? LIGHT_VERT_W : LIGHT_HORIZ_W;
                _texH = vert ? LIGHT_VERT_H : LIGHT_HORIZ_H;
                _spriteScale = LIGHT_SCALE;
            }

            BuildSpritesAndLighting();
            BuildPerimeterColliders();
            BuildRooftopUpgradeColliders();
            BuildInteractAnchors();
            SyncVisualStateFromRecord();
            ScanExistingInteriorOnce();
            SyncInteriorFurnitureVisibility(forceRescan: true);
        }

        public void Update()
        {
            try
            {
                if (_owner == null || _record == null) return;
                var player = GameController.instance?.playerCharacter;
                if (player == null) return;

                if (_playerOnRoof)
                {
                    KeepPlayerOnRoofDeck(player);
                }

                Vector2 pPos = player.transform.position;
                bool inside = !_playerOnRoof && IsPointInsideCabin(pPos);
                if (inside != _localPlayerInside)
                {
                    _localPlayerInside = inside;
                }

                bool behindNorth = !_localPlayerInside && !_playerOnRoof && IsPlayerBehindNorthOcclusion(pPos);
                if (_usingCircleHoleMat)
                {
                    if (behindNorth != _northHoleActive)
                    {
                        _northHoleActive = behindNorth;
                        ApplyNorthOcclusionHole(behindNorth);
                    }
                    float targetAlpha = _localPlayerInside ? 0f : 1f;
                    if (!Mathf.Approximately(_roofAlpha, targetAlpha))
                    {
                        _roofAlpha = Mathf.MoveTowards(_roofAlpha, targetAlpha, Time.unscaledDeltaTime * 7.5f);
                        ApplyRoofGroupAlpha(_roofAlpha, 1f);
                    }
                }
                else
                {
                    float targetNorthAlpha = behindNorth ? 0.36f : 1f;
                    if (!Mathf.Approximately(_northFallbackAlpha, targetNorthAlpha))
                    {
                        _northFallbackAlpha = Mathf.MoveTowards(_northFallbackAlpha, targetNorthAlpha, Time.unscaledDeltaTime * 7.5f);
                    }
                    float targetRoofAlpha = _localPlayerInside ? 0f : 1f;
                    if (!Mathf.Approximately(_roofAlpha, targetRoofAlpha))
                    {
                        _roofAlpha = Mathf.MoveTowards(_roofAlpha, targetRoofAlpha, Time.unscaledDeltaTime * 7.5f);
                    }
                    float finalRoofAlpha = _localPlayerInside ? _roofAlpha : Mathf.Min(_roofAlpha, _northFallbackAlpha);
                    float finalBodyAlpha = _localPlayerInside ? 1f : _northFallbackAlpha;
                    ApplyRoofGroupAlpha(finalRoofAlpha, finalBodyAlpha);
                }

                // Smooth Light RV overhead awning fade
                if (_awningSr != null && _awningSr.enabled)
                {
                    bool underAwning = !_playerOnRoof && IsPointUnderAwning(pPos);
                    float targetAwningAlpha = underAwning ? 0.30f : 1f;
                    if (!Mathf.Approximately(_awningAlpha, targetAwningAlpha))
                    {
                        _awningAlpha = Mathf.MoveTowards(_awningAlpha, targetAwningAlpha, Time.unscaledDeltaTime * 7.5f);
                        var ac = _awningSr.color;
                        ac.a = _awningAlpha;
                        _awningSr.color = ac;
                    }
                }

                // Wall terminal only shows when player is physically inside cabin (never leak during north fade)
                if (_terminalSr != null)
                {
                    bool showTerm = _localPlayerInside;
                    if (_terminalSr.enabled != showTerm) _terminalSr.enabled = showTerm;
                }

                SyncSortingRelativeToPlayer(player);
                SyncInteriorFurnitureVisibility(forceRescan: false);
                UpdateProximityInteractPrompts(player);

                if (_cabinLightGo != null)
                {
                    bool wantLight = _record.CabinLightsOn && _record.BatteryWh > 0.5f;
                    if (_cabinLightGo.activeSelf != wantLight)
                        _cabinLightGo.SetActive(wantLight);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static Material ResolveCircleHoleMaterial()
        {
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    var fgMat = gc.foregroundTransparentMaterial;
                    if (fgMat != null && CircleTransparencyHole.IsHoleEnabled(fgMat))
                        return fgMat;

                    var defPrefab = gc.defaultTerrainObjectPrefab;
                    if (defPrefab != null)
                    {
                        var prefSr = defPrefab.GetComponent<SpriteRenderer>();
                        if (prefSr != null && prefSr.sharedMaterial != null &&
                            CircleTransparencyHole.IsHoleEnabled(prefSr.sharedMaterial))
                            return prefSr.sharedMaterial;
                    }
                }
            }
            catch { }
            return null;
        }

        [HideFromIl2Cpp]
        private static void SafeSetCircleHole(SpriteRenderer sr, bool on)
        {
            if (sr == null) return;
            try
            {
                if (CircleTransparencyHole.HasHoleMaterial(sr))
                    CircleTransparencyHole.SetHole(sr, on);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void ApplyNorthOcclusionHole(bool active)
        {
            if (!_usingCircleHoleMat) return;
            SafeSetCircleHole(_floorSr, active);
            SafeSetCircleHole(_frontWallSr, active);
            SafeSetCircleHole(_doorSr, active);
            SafeSetCircleHole(_armorSr, active);
            SafeSetCircleHole(_shuttersSr, active);
            SafeSetCircleHole(_bullbarSr, active);
            SafeSetCircleHole(_spikesSr, active);
            SafeSetCircleHole(_roofSr, active);
            SafeSetCircleHole(_roofSolarSr, active);
            SafeSetCircleHole(_roofRailBackSr, active);
            SafeSetCircleHole(_roofRailFrontSr, active);
            SafeSetCircleHole(_awningSr, active);
        }

        [HideFromIl2Cpp]
        private bool IsPlayerBehindNorthOcclusion(Vector2 worldPos)
        {
            Vector2 px = WorldToPx(worldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                    return px.x >= 10f && px.x <= 102f && px.y >= -2f && px.y <= 34f;
                if (_facing == RvFacing.South)
                    return px.x >= 10f && px.x <= 102f && px.y >= 4f && px.y <= 34f;
                return px.x >= 2f && px.x <= 190f && px.y >= -2f && px.y <= 36f;
            }

            if (_facing == RvFacing.North)
            {
                if (px.x >= 32f && px.x <= 128f && px.y >= -2f && px.y <= 36f) return true;
                if ((px.x >= 6f && px.x <= 48f) || (px.x >= 112f && px.x <= 154f))
                    return px.y >= 92f && px.y <= 122f;
                return false;
            }
            if (_facing == RvFacing.South)
            {
                if (px.x >= 32f && px.x <= 128f && px.y >= 4f && px.y <= 42f) return true;
                if ((px.x >= 6f && px.x <= 48f) || (px.x >= 112f && px.x <= 154f))
                    return px.y >= 74f && px.y <= 104f;
                return false;
            }

            if (px.x >= 2f && px.x <= 254f && px.y >= 22f && px.y <= 62f) return true;
            if (px.x >= 68f && px.x <= 148f && px.y >= 2f && px.y <= 40f) return true;
            return false;
        }

        [HideFromIl2Cpp]
        private void ApplyRoofGroupAlpha(float roofAlpha, float bodyAlpha)
        {
            if (_roofSr != null) { var c = _roofSr.color; c.a = roofAlpha; _roofSr.color = c; }
            if (_roofSolarSr != null) { var c = _roofSolarSr.color; c.a = roofAlpha; _roofSolarSr.color = c; }
            if (_roofRailBackSr != null) { var c = _roofRailBackSr.color; c.a = roofAlpha; _roofRailBackSr.color = c; }
            if (_roofRailFrontSr != null) { var c = _roofRailFrontSr.color; c.a = roofAlpha; _roofRailFrontSr.color = c; }
            if (_floorSr != null) { var c = _floorSr.color; c.a = bodyAlpha; _floorSr.color = c; }
            if (_armorSr != null) { var c = _armorSr.color; c.a = bodyAlpha; _armorSr.color = c; }
            if (_shuttersSr != null) { var c = _shuttersSr.color; c.a = bodyAlpha; _shuttersSr.color = c; }
            if (_bullbarSr != null) { var c = _bullbarSr.color; c.a = bodyAlpha; _bullbarSr.color = c; }
            if (_spikesSr != null) { var c = _spikesSr.color; c.a = bodyAlpha; _spikesSr.color = c; }
        }

        public void OnDestroy()
        {
            try
            {
                if (_usingCircleHoleMat)
                {
                    _northHoleActive = false;
                    ApplyNorthOcclusionHole(false);
                }
                RestoreAllOccludedInteriorObjects();
                ClearInteractRegistrations();
                var player = GameController.instance?.playerCharacter;
                if (_playerOnRoof && player != null)
                {
                    RestorePlayerFromRoof(player, GetRearLadderExitWorldPos());
                }
                else if (player != null)
                {
                    SetIgnorePlayerWallCollisions(player, false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private SpriteRenderer MakeLayerSr(string name, Sprite sp, int layer, int sortLayerId, int sortOrder, bool allowFlipX)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(_spriteScale, _spriteScale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = sortOrder;
            if (allowFlipX && _facing == RvFacing.West) sr.flipX = true;
            return sr;
        }

        [HideFromIl2Cpp]
        private SortingGroup MakeAnchoredGroup(string name, float anchorLocalY, int layer, int sortLayerId, int sortOrder)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, anchorLocalY, 0f);
            go.transform.localScale = Vector3.one;
            var sg = go.AddComponent<SortingGroup>();
            sg.sortingLayerID = sortLayerId;
            sg.sortingOrder = sortOrder;
            sg.enabled = true;
            return sg;
        }

        [HideFromIl2Cpp]
        private SpriteRenderer MakeGroupedLayerSr(string name, Transform groupParent, float anchorLocalY, Sprite sp, int layer, int sortLayerId, int sortOrder, bool allowFlipX)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(groupParent, false);
            go.transform.localPosition = new Vector3(0f, -anchorLocalY, 0f);
            go.transform.localScale = new Vector3(_spriteScale, _spriteScale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = sortOrder;
            if (allowFlipX && _facing == RvFacing.West) sr.flipX = true;
            return sr;
        }

        [HideFromIl2Cpp]
        private void BuildSpritesAndLighting()
        {
            var player = GameController.instance?.playerCharacter;
            int worldLayer = 0;
            int sortLayerId = 0;
            if (player?.foot1SR != null)
            {
                worldLayer = player.foot1SR.gameObject.layer;
                sortLayerId = player.foot1SR.sortingLayerID;
            }
            else if (GameController.instance?.defaultTerrainObjectPrefab != null)
            {
                worldLayer = GameController.instance.defaultTerrainObjectPrefab.layer;
            }

            // Compute south front-wall / awning / solar Y foot-lines BEFORE creating anchored SortingGroups
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    _frontWallYSortLocal = PxToLocal(0f, 175f).y;
                    _solarYSortLocal = PxToLocal(0f, 121f).y;
                    _awningYSortLocal = PxToLocal(0f, 173f).y;
                }
                else if (_facing == RvFacing.South)
                {
                    _frontWallYSortLocal = PxToLocal(0f, 130f).y;
                    _solarYSortLocal = PxToLocal(0f, 79f).y;
                    _awningYSortLocal = PxToLocal(0f, 99f).y;
                }
                else
                {
                    _frontWallYSortLocal = PxToLocal(0f, 81f).y;
                    _solarYSortLocal = PxToLocal(0f, 51f).y;
                    _awningYSortLocal = PxToLocal(0f, 104f).y;
                }
            }
            else
            {
                if (_facing == RvFacing.North)
                {
                    _frontWallYSortLocal = PxToLocal(0f, 192f).y;
                    _solarYSortLocal = PxToLocal(0f, 144f).y;
                    _awningYSortLocal = PxToLocal(0f, 108f).y;
                }
                else if (_facing == RvFacing.South)
                {
                    _frontWallYSortLocal = PxToLocal(0f, 192f).y;
                    _solarYSortLocal = PxToLocal(0f, 144f).y;
                    _awningYSortLocal = PxToLocal(0f, 192f).y;
                }
                else
                {
                    _frontWallYSortLocal = PxToLocal(0f, 114f).y;
                    _solarYSortLocal = PxToLocal(0f, 77f).y;
                    _awningYSortLocal = PxToLocal(0f, 152f).y;
                }
            }

            bool mirrorX = _facing == RvFacing.West;
            _floorSr = MakeLayerSr("RV_ParkedBase", _sprites?.Base, worldLayer, sortLayerId, -20, mirrorX);

            // Anchored Y-sorted groups: natural depth sorting alongside mechs, players, zombies and 3D vehicles
            _frontWallGroup = MakeAnchoredGroup("RV_FrontWallGroup", _frontWallYSortLocal, worldLayer, sortLayerId, 0);
            _frontWallSr = MakeGroupedLayerSr("RV_FrontWall", _frontWallGroup.transform, _frontWallYSortLocal, _sprites?.FrontWall, worldLayer, sortLayerId, 0, mirrorX);
            _doorSr = MakeGroupedLayerSr("RV_DoorLeaf", _frontWallGroup.transform, _frontWallYSortLocal, _sprites?.DoorClosed, worldLayer, sortLayerId, 1, mirrorX);
            if (_upgradeOverlays?.CompositeArmor != null)
                _armorSr = MakeGroupedLayerSr("RV_CompositeArmor", _frontWallGroup.transform, _frontWallYSortLocal, _upgradeOverlays.CompositeArmor, worldLayer, sortLayerId, 2, mirrorX);
            if (_upgradeOverlays?.ShuttersOpen != null || _upgradeOverlays?.ShuttersClosed != null)
                _shuttersSr = MakeGroupedLayerSr("RV_WindowShutters", _frontWallGroup.transform, _frontWallYSortLocal, _upgradeOverlays.ShuttersOpen ?? _upgradeOverlays.ShuttersClosed, worldLayer, sortLayerId, 3, mirrorX);
            if (_upgradeOverlays?.Bullbar != null)
            {
                _bullbarSr = _facing == RvFacing.North
                    ? MakeLayerSr("RV_Bullbar", _upgradeOverlays.Bullbar, worldLayer, sortLayerId, -18, mirrorX)
                    : MakeGroupedLayerSr("RV_Bullbar", _frontWallGroup.transform, _frontWallYSortLocal, _upgradeOverlays.Bullbar, worldLayer, sortLayerId, 4, mirrorX);
            }
            if (_upgradeOverlays?.FrontSpikes != null)
            {
                _spikesSr = _facing == RvFacing.North
                    ? MakeLayerSr("RV_FrontSpikes", _upgradeOverlays.FrontSpikes, worldLayer, sortLayerId, -17, mirrorX)
                    : MakeGroupedLayerSr("RV_FrontSpikes", _frontWallGroup.transform, _frontWallYSortLocal, _upgradeOverlays.FrontSpikes, worldLayer, sortLayerId, 5, mirrorX);
            }

            float roofAnchorY = _frontWallYSortLocal - 0.02f;
            _roofGroup = MakeAnchoredGroup("RV_RoofGroup", roofAnchorY, worldLayer, sortLayerId, 0);
            _roofSr = MakeGroupedLayerSr("RV_RoofOverlay", _roofGroup.transform, roofAnchorY, _sprites?.Roof, worldLayer, sortLayerId, 2, mirrorX);
            if (_sprites?.RoofRailBack != null)
                _roofRailBackSr = MakeGroupedLayerSr("RV_RoofRailBack", _roofGroup.transform, roofAnchorY, _sprites.RoofRailBack, worldLayer, sortLayerId, 3, mirrorX);
            if (_sprites?.RoofSolar != null)
                _roofSolarSr = MakeGroupedLayerSr("RV_RoofSolar", _roofGroup.transform, roofAnchorY, _sprites.RoofSolar, worldLayer, sortLayerId, 4, mirrorX);
            if (_sprites?.RoofRailFront != null)
                _roofRailFrontSr = MakeGroupedLayerSr("RV_RoofRailFront", _roofGroup.transform, roofAnchorY, _sprites.RoofRailFront, worldLayer, sortLayerId, 5, mirrorX);

            Sprite awningSp = _kind == RvKind.HeavyExpandable ? _upgradeOverlays?.HeavyAwning : _sprites?.Awning;
            if (awningSp != null)
            {
                _awningGroup = MakeAnchoredGroup("RV_AwningGroup", _awningYSortLocal, worldLayer, sortLayerId, 0);
                _awningSr = MakeGroupedLayerSr("RV_AwningCanopy", _awningGroup.transform, _awningYSortLocal, awningSp, worldLayer, sortLayerId, 0, mirrorX);
            }

            Material holeMat = ResolveCircleHoleMaterial();
            _usingCircleHoleMat = holeMat != null;
            if (_usingCircleHoleMat)
            {
                if (_floorSr != null) _floorSr.sharedMaterial = holeMat;
                if (_frontWallSr != null) _frontWallSr.sharedMaterial = holeMat;
                if (_doorSr != null) _doorSr.sharedMaterial = holeMat;
                if (_armorSr != null) _armorSr.sharedMaterial = holeMat;
                if (_shuttersSr != null) _shuttersSr.sharedMaterial = holeMat;
                if (_bullbarSr != null) _bullbarSr.sharedMaterial = holeMat;
                if (_spikesSr != null) _spikesSr.sharedMaterial = holeMat;
                if (_roofSr != null) _roofSr.sharedMaterial = holeMat;
                if (_roofRailBackSr != null) _roofRailBackSr.sharedMaterial = holeMat;
                if (_roofSolarSr != null) _roofSolarSr.sharedMaterial = holeMat;
                if (_roofRailFrontSr != null) _roofRailFrontSr.sharedMaterial = holeMat;
                if (_awningSr != null) _awningSr.sharedMaterial = holeMat;
                ApplyNorthOcclusionHole(false);
            }

            // Fixed Interior Wall Terminal
            if (RvCatalogAndAssets.WallTerminalSprite != null)
            {
                var termGo = new GameObject("RV_WallTerminal");
                termGo.hideFlags = HideFlags.HideAndDontSave;
                termGo.layer = worldLayer;
                termGo.transform.SetParent(transform, false);
                Vector2 tPx = GetTerminalPixelPos();
                Vector2 tLoc = PxToLocal(tPx.x, tPx.y);
                termGo.transform.localPosition = new Vector3(tLoc.x, tLoc.y, 0f);
                termGo.transform.localScale = new Vector3(0.75f, 0.75f, 1f);
                _terminalSr = termGo.AddComponent<SpriteRenderer>();
                _terminalSr.sprite = RvCatalogAndAssets.WallTerminalSprite;
                _terminalSr.sortingLayerID = sortLayerId;
                _terminalSr.sortingOrder = -15;
                _terminalSr.enabled = false;
            }

            // Warm interior Light2D at cabin center (moderated radius avoids illuminating neighboring 3D quad margins)
            try
            {
                _cabinLightGo = new GameObject("RV_CabinWarmLight");
                _cabinLightGo.hideFlags = HideFlags.HideAndDontSave;
                _cabinLightGo.transform.SetParent(transform, false);
                Vector2 lc = GetCabinCenterWorld() - (Vector2)transform.position;
                _cabinLightGo.transform.localPosition = new Vector3(lc.x, lc.y, 0f);
                _cabinLight = _cabinLightGo.AddComponent<Light2D>();
                _cabinLight.lightType = Light2D.LightType.Point;
                _cabinLight.pointLightInnerRadius = _kind == RvKind.HeavyExpandable ? 2.2f : 1.5f;
                _cabinLight.pointLightOuterRadius = _kind == RvKind.HeavyExpandable ? 5.2f : 4.0f;
                _cabinLight.falloffIntensity = 0.55f;
                _cabinLight.intensity = 0.56f;
                _cabinLight.color = new Color(0.98f, 0.76f, 0.45f, 1f);

                var refLight = player?.handFlashLight;
                if (refLight != null)
                {
                    try { _cabinLight.blendStyleIndex = refLight.blendStyleIndex; } catch { }
                    try { _cabinLight.lightOrder = refLight.lightOrder; } catch { }
                    try { if (refLight.m_ApplyToSortingLayers != null) _cabinLight.m_ApplyToSortingLayers = refLight.m_ApplyToSortingLayers; } catch { }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private Vector2 GetTerminalPixelPos()
        {
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new Vector2(76f, 68f);
                if (_facing == RvFacing.South) return new Vector2(36f, 24f);
                return new Vector2(119f, 24f);
            }
            if (_facing == RvFacing.North) return new Vector2(96f, 66f);
            if (_facing == RvFacing.South) return new Vector2(62f, 66f);
            return new Vector2(172f, 50f);
        }

        [HideFromIl2Cpp]
        private int ResolveObstacleLayer()
        {
            int mask = GameConfigs.characterBlockLayerMask & GameConfigs.terrainObjectLayerMask;
            if (mask == 0) mask = GameConfigs.characterBlockLayerMask;
            if (mask == 0) mask = GameConfigs.terrainObjectLayerMask;
            for (int b = 0; b < 32; b++)
            {
                if ((mask & (1 << b)) != 0) return b;
            }
            if (GameController.instance?.defaultTerrainObjectPrefab != null)
                return GameController.instance.defaultTerrainObjectPrefab.layer;
            return 0;
        }

        [HideFromIl2Cpp]
        private int ResolveSightBlockLayer()
        {
            int mask = GameConfigs.aiCharacterSightBlockLayerMask & GameConfigs.characterBlockLayerMask;
            if (mask == 0) mask = GameConfigs.aiCharacterSightBlockLayerMask;
            for (int b = 0; b < 32; b++)
            {
                if ((mask & (1 << b)) != 0) return b;
            }
            return ResolveObstacleLayer();
        }

        [HideFromIl2Cpp]
        private void AddPxWall(string name, float x0, float y0, float x1, float y1, int layer)
        {
            PxRectToBox(x0, y0, x1, y1, out Vector2 center, out Vector2 size);
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(center.x, center.y, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = false;
            _wallGos.Add(go);
            _allWallColliders.Add(col);
        }

        [HideFromIl2Cpp]
        private GameObject AddRoofUpgradeColliderPx(string name, float x0, float y0, float x1, float y1, int layer)
        {
            PxRectToBox(x0, y0, x1, y1, out Vector2 center, out Vector2 size);
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(center.x, center.y, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = false;
            go.SetActive(false); // Strictly inactive except while standing ON roof with upgrade installed
            return go;
        }

        [HideFromIl2Cpp]
        private void BuildPerimeterColliders()
        {
            int wallLayer = ResolveObstacleLayer();
            int sightLayer = ResolveSightBlockLayer();

            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    AddPxWall("Wall_NorthCab", 18f, 22f, 94f, 75f, wallLayer);
                    AddPxWall("Wall_West", 16f, 58f, 22f, 180f, wallLayer);
                    AddPxWall("Wall_South", 18f, 171f, 94f, 180f, wallLayer);
                    AddPxWall("Wall_EastTop", 90f, 58f, 96f, 80f, wallLayer);
                    AddPxWall("Wall_EastBot", 90f, 98f, 96f, 180f, wallLayer);
                    CreateDoorColliderPx(90f, 80f, 96f, 98f, wallLayer);
                    CreateShutterBlockerPx(22f, 74f, 90f, 172f, sightLayer);
                }
                else if (_facing == RvFacing.South)
                {
                    AddPxWall("Wall_North", 18f, 25f, 94f, 32f, wallLayer);
                    AddPxWall("Wall_East", 90f, 25f, 96f, 136f, wallLayer);
                    AddPxWall("Wall_SouthCab", 18f, 126f, 94f, 184f, wallLayer);
                    AddPxWall("Wall_WestTop", 16f, 25f, 22f, 100f, wallLayer);
                    AddPxWall("Wall_WestBot", 16f, 118f, 22f, 136f, wallLayer);
                    CreateDoorColliderPx(16f, 100f, 22f, 118f, wallLayer);
                    CreateShutterBlockerPx(22f, 30f, 90f, 128f, sightLayer);
                }
                else
                {
                    AddPxWall("Wall_North", 8f, 24f, 136f, 32f, wallLayer);
                    AddPxWall("Wall_West", 6f, 24f, 14f, 85f, wallLayer);
                    AddPxWall("Wall_EastCab", 132f, 28f, 186f, 85f, wallLayer);
                    AddPxWall("Wall_SouthLeft", 10f, 76f, 102f, 85f, wallLayer);
                    AddPxWall("Wall_SouthRight", 118f, 76f, 135f, 85f, wallLayer);
                    CreateDoorColliderPx(102f, 76f, 118f, 85f, wallLayer);
                    CreateShutterBlockerPx(14f, 30f, 132f, 84f, sightLayer);
                }
            }
            else
            {
                if (_facing == RvFacing.North)
                {
                    AddPxWall("Wall_NorthCab", 40f, 24f, 120f, 73f, wallLayer);
                    AddPxWall("Wall_SouthRear", 42f, 187f, 118f, 240f, wallLayer);
                    AddPxWall("Wall_WestTop", 40f, 58f, 46f, 104f, wallLayer);
                    AddPxWall("Wall_WestPodTop", 14f, 110f, 46f, 118f, wallLayer);
                    AddPxWall("Wall_WestPodOut", 13f, 110f, 18f, 174f, wallLayer);
                    AddPxWall("Wall_WestPodBot", 14f, 166f, 46f, 174f, wallLayer);
                    AddPxWall("Wall_WestBot", 40f, 172f, 46f, 198f, wallLayer);
                    AddPxWall("Wall_EastTopA", 114f, 58f, 120f, 78f, wallLayer);
                    AddPxWall("Wall_EastTopB", 114f, 98f, 120f, 106f, wallLayer);
                    AddPxWall("Wall_EastPodTop", 114f, 110f, 146f, 118f, wallLayer);
                    AddPxWall("Wall_EastPodOut", 142f, 110f, 147f, 174f, wallLayer);
                    AddPxWall("Wall_EastPodBot", 114f, 166f, 146f, 174f, wallLayer);
                    AddPxWall("Wall_EastBot", 114f, 172f, 120f, 198f, wallLayer);
                    CreateDoorColliderPx(114f, 78f, 120f, 98f, wallLayer);
                    CreateShutterBlockerPx(44f, 72f, 116f, 188f, sightLayer);
                }
                else if (_facing == RvFacing.South)
                {
                    AddPxWall("Wall_NorthRear", 42f, 30f, 118f, 73f, wallLayer);
                    AddPxWall("Wall_SouthCab", 40f, 187f, 120f, 250f, wallLayer);
                    AddPxWall("Wall_EastTop", 114f, 58f, 120f, 88f, wallLayer);
                    AddPxWall("Wall_EastPodTop", 114f, 92f, 146f, 100f, wallLayer);
                    AddPxWall("Wall_EastPodOut", 142f, 92f, 147f, 156f, wallLayer);
                    AddPxWall("Wall_EastPodBot", 114f, 148f, 146f, 156f, wallLayer);
                    AddPxWall("Wall_EastBot", 114f, 154f, 120f, 198f, wallLayer);
                    AddPxWall("Wall_WestTop", 40f, 58f, 46f, 88f, wallLayer);
                    AddPxWall("Wall_WestPodTop", 14f, 92f, 46f, 100f, wallLayer);
                    AddPxWall("Wall_WestPodOut", 13f, 92f, 18f, 156f, wallLayer);
                    AddPxWall("Wall_WestPodBot", 14f, 148f, 46f, 156f, wallLayer);
                    AddPxWall("Wall_WestBotA", 40f, 154f, 46f, 158f, wallLayer);
                    AddPxWall("Wall_WestBotB", 40f, 178f, 46f, 198f, wallLayer);
                    CreateDoorColliderPx(40f, 158f, 46f, 178f, wallLayer);
                    CreateShutterBlockerPx(44f, 72f, 116f, 188f, sightLayer);
                }
                else
                {
                    AddPxWall("Wall_WestRear", 6f, 52f, 59f, 116f, wallLayer);
                    AddPxWall("Wall_EastCab", 191f, 52f, 250f, 124f, wallLayer);
                    AddPxWall("Wall_NorthLeft", 56f, 52f, 79f, 62f, wallLayer);
                    AddPxWall("Wall_NorthPodTop", 76f, 28f, 140f, 37f, wallLayer);
                    AddPxWall("Wall_NorthPodL", 75f, 28f, 81f, 62f, wallLayer);
                    AddPxWall("Wall_NorthPodR", 134f, 28f, 141f, 62f, wallLayer);
                    AddPxWall("Wall_NorthRight", 137f, 52f, 193f, 62f, wallLayer);
                    AddPxWall("Wall_SouthLeft", 56f, 107f, 75f, 116f, wallLayer);
                    AddPxWall("Wall_SouthPodL", 72f, 107f, 78f, 126f, wallLayer);
                    AddPxWall("Wall_SouthPodBot", 72f, 117f, 137f, 126f, wallLayer);
                    AddPxWall("Wall_SouthPodR", 131f, 107f, 138f, 126f, wallLayer);
                    AddPxWall("Wall_SouthMid", 135f, 107f, 150f, 116f, wallLayer);
                    AddPxWall("Wall_SouthRight", 168f, 107f, 193f, 116f, wallLayer);
                    CreateDoorColliderPx(150f, 107f, 168f, 116f, wallLayer);
                    CreateShutterBlockerPx(58f, 35f, 192f, 115f, sightLayer);
                }
            }
        }

        [HideFromIl2Cpp]
        private void BuildRooftopUpgradeColliders()
        {
            int layer = ResolveObstacleLayer();
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 30f, 102f, 82f, 140f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailT", 21f, 61f, 91f, 64f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailB", 21f, 167f, 91f, 170f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailL", 21f, 61f, 24f, 106f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailR", 88f, 61f, 91f, 106f, layer));
                }
                else if (_facing == RvFacing.South)
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 30f, 60f, 82f, 98f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailT", 21f, 19f, 91f, 22f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailB", 21f, 121f, 91f, 124f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailL", 21f, 19f, 24f, 62f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailR", 88f, 19f, 91f, 62f, layer));
                }
                else
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 56f, 16f, 106f, 51f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailN", 12f, 10f, 132f, 13f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailS", 12f, 51f, 132f, 54f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailE", 129f, 10f, 132f, 54f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailWU", 12f, 10f, 15f, 30f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailWL", 12f, 46f, 15f, 54f, layer));
                }
            }
            else
            {
                if (_facing == RvFacing.North)
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 50f, 92f, 110f, 144f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailT", 44f, 62f, 116f, 65f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailB", 44f, 232f, 116f, 236f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailLU", 44f, 62f, 47f, 150f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailRU", 113f, 62f, 116f, 150f, layer));
                }
                else if (_facing == RvFacing.South)
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 50f, 92f, 110f, 144f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailT", 44f, 16f, 116f, 20f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailB", 44f, 182f, 116f, 186f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailLU", 44f, 16f, 47f, 108f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailRU", 113f, 16f, 116f, 108f, layer));
                }
                else
                {
                    _roofSolarColGos.Add(AddRoofUpgradeColliderPx("Roof_Solar", 82f, 41f, 148f, 77f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailN", 16f, 36f, 188f, 39f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailS", 16f, 75f, 188f, 79f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailE", 185f, 36f, 188f, 78f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailWU", 16f, 36f, 19f, 51f, layer));
                    _roofRailColGos.Add(AddRoofUpgradeColliderPx("Roof_RailWL", 16f, 66f, 19f, 79f, layer));
                }
            }
        }

        [HideFromIl2Cpp]
        private void SyncRooftopUpgradeCollidersActive()
        {
            bool solarColOn = _playerOnRoof && _record != null && _record.HasSolarArray;
            for (int i = 0; i < _roofSolarColGos.Count; i++)
            {
                if (_roofSolarColGos[i] != null && _roofSolarColGos[i].activeSelf != solarColOn)
                    _roofSolarColGos[i].SetActive(solarColOn);
            }
            bool railColOn = _playerOnRoof && _record != null && _record.HasRoofRailings;
            for (int i = 0; i < _roofRailColGos.Count; i++)
            {
                if (_roofRailColGos[i] != null && _roofRailColGos[i].activeSelf != railColOn)
                    _roofRailColGos[i].SetActive(railColOn);
            }
        }

        [HideFromIl2Cpp]
        private void CreateDoorColliderPx(float x0, float y0, float x1, float y1, int layer)
        {
            PxRectToBox(x0, y0, x1, y1, out Vector2 center, out Vector2 size);
            _doorBarrierGo = new GameObject("RV_DoorBarrier");
            _doorBarrierGo.hideFlags = HideFlags.HideAndDontSave;
            _doorBarrierGo.layer = layer;
            _doorBarrierGo.transform.SetParent(transform, false);
            _doorBarrierGo.transform.localPosition = new Vector3(center.x, center.y, 0f);
            _doorCollider = _doorBarrierGo.AddComponent<BoxCollider2D>();
            _doorCollider.size = size;
            _doorCollider.isTrigger = false;
            _allWallColliders.Add(_doorCollider);
        }

        [HideFromIl2Cpp]
        private void CreateShutterBlockerPx(float x0, float y0, float x1, float y1, int sightLayer)
        {
            PxRectToBox(x0, y0, x1, y1, out Vector2 center, out Vector2 size);
            _shutterBlockGo = new GameObject("RV_SightShutter");
            _shutterBlockGo.hideFlags = HideFlags.HideAndDontSave;
            _shutterBlockGo.layer = sightLayer;
            _shutterBlockGo.transform.SetParent(transform, false);
            _shutterBlockGo.transform.localPosition = new Vector3(center.x, center.y, 0f);
            var col = _shutterBlockGo.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = true;
            _shutterBlockGo.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void OnDoorInteractAction(Il2CppSystem.Object _) => ToggleDoor();

        [HideFromIl2Cpp]
        private void OnPackUpInteractAction(Il2CppSystem.Object _) => RvManager.TryToggleDeployPackWithCooldown(_owner);

        [HideFromIl2Cpp]
        private void OnLadderInteractAction(Il2CppSystem.Object _) => ToggleRoofClimb();

        [HideFromIl2Cpp]
        private void OnTerminalInteractAction(Il2CppSystem.Object _)
        {
            if (_owner == null) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(_owner, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }
            RvHudAndUpgradeUI.OpenUpgradePanel(_owner);
        }

        [HideFromIl2Cpp]
        private Vector2 GetDoorAnchorPx()
        {
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new Vector2(92f, 89f);
                if (_facing == RvFacing.South) return new Vector2(20f, 109f);
                return new Vector2(110f, 76f);
            }
            if (_facing == RvFacing.North) return new Vector2(117f, 88f);
            if (_facing == RvFacing.South) return new Vector2(43f, 168f);
            return new Vector2(159f, 106f);
        }

        [HideFromIl2Cpp]
        private Vector2 GetLadderAnchorPx()
        {
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new Vector2(38f, 186f);
                if (_facing == RvFacing.South) return new Vector2(38f, 19f);
                return new Vector2(1.5f, 60f);
            }
            if (_facing == RvFacing.North) return new Vector2(54f, 246f);
            if (_facing == RvFacing.South) return new Vector2(54f, 24f);
            return new Vector2(1.0f, 84f);
        }

        [HideFromIl2Cpp]
        private Vector2 GetTerminalInteractPx()
        {
            // Place interactive anchor in open floor air inside the north wall (5px clear of Wall_North*)
            // so InteractManager's SolidCast2D.Raycast is never blocked by sibling wall BoxCollider2Ds.
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new Vector2(76f, 80f);
                if (_facing == RvFacing.South) return new Vector2(36f, 37f);
                return new Vector2(119f, 37f);
            }
            if (_facing == RvFacing.North) return new Vector2(96f, 78f);
            if (_facing == RvFacing.South) return new Vector2(62f, 78f);
            return new Vector2(172f, 67f);
        }

        [HideFromIl2Cpp]
        private Vector2 GetDynamicDoorInteractPx(Vector2 playerWorldPos)
        {
            Vector2 pPx = WorldToPx(playerWorldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new Vector2(pPx.x >= 93f ? 100f : 85f, 89f);
                if (_facing == RvFacing.South) return new Vector2(pPx.x <= 19f ? 11f : 27f, 109f);
                return new Vector2(110f, pPx.y >= 80.5f ? 90f : 71f);
            }
            if (_facing == RvFacing.North) return new Vector2(pPx.x >= 117f ? 125f : 109f, 88f);
            if (_facing == RvFacing.South) return new Vector2(pPx.x <= 43f ? 35f : 51f, 168f);
            return new Vector2(159f, pPx.y >= 111.5f ? 121f : 102f);
        }

        [HideFromIl2Cpp]
        private Vector2 GetDynamicLadderInteractPx(Vector2 playerWorldPos)
        {
            Vector2 pPx = WorldToPx(playerWorldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    if (pPx.x < 21f && pPx.y > 140f) return new Vector2(11f, Mathf.Clamp(pPx.y, 145f, 185f));
                    if (pPx.x > 91f && pPx.y > 140f) return new Vector2(101f, Mathf.Clamp(pPx.y, 145f, 185f));
                    return new Vector2(Mathf.Clamp(pPx.x, 20f, 92f), 186f);
                }
                if (_facing == RvFacing.South)
                {
                    if (pPx.x < 21f && pPx.y < 60f) return new Vector2(11f, Mathf.Clamp(pPx.y, 19f, 55f));
                    if (pPx.x > 91f && pPx.y < 60f) return new Vector2(101f, Mathf.Clamp(pPx.y, 19f, 55f));
                    return new Vector2(Mathf.Clamp(pPx.x, 20f, 92f), 19f);
                }
                if (pPx.y < 25f && pPx.x < 42f) return new Vector2(Mathf.Clamp(pPx.x, 4f, 38f), 19f);
                if (pPx.y > 84f && pPx.x < 42f) return new Vector2(Mathf.Clamp(pPx.x, 4f, 38f), 90f);
                return new Vector2(1.5f, Mathf.Clamp(pPx.y, 26f, 83f));
            }
            if (_facing == RvFacing.North)
            {
                if (pPx.x < 43f && pPx.y > 180f) return new Vector2(36f, Mathf.Clamp(pPx.y, 188f, 244f));
                if (pPx.x > 117f && pPx.y > 180f) return new Vector2(124f, Mathf.Clamp(pPx.y, 188f, 244f));
                return new Vector2(Mathf.Clamp(pPx.x, 44f, 116f), 246f);
            }
            if (_facing == RvFacing.South)
            {
                if (pPx.x < 43f && pPx.y < 80f) return new Vector2(36f, Mathf.Clamp(pPx.y, 24f, 72f));
                if (pPx.x > 117f && pPx.y < 80f) return new Vector2(124f, Mathf.Clamp(pPx.y, 24f, 72f));
                return new Vector2(Mathf.Clamp(pPx.x, 44f, 116f), 24f);
            }
            if (pPx.y < 53f && pPx.x < 68f) return new Vector2(Mathf.Clamp(pPx.x, 4f, 54f), 46f);
            if (pPx.y > 115f && pPx.x < 68f) return new Vector2(Mathf.Clamp(pPx.x, 4f, 54f), 122f);
            return new Vector2(1.0f, Mathf.Clamp(pPx.y, 54f, 114f));
        }

        [HideFromIl2Cpp]
        private void BuildInteractAnchors()
        {
            string btnName = RvManager.GetInteractButtonName();

            Vector2 doorLocal = PxToLocal(GetDoorAnchorPx().x, GetDoorAnchorPx().y);
            _doorInteractGo = new GameObject("RV_DoorInteract");
            _doorInteractGo.hideFlags = HideFlags.HideAndDontSave;
            _doorInteractGo.transform.SetParent(transform, false);
            _doorInteractGo.transform.localPosition = new Vector3(doorLocal.x, doorLocal.y, 0f);
            InteractAnchorTitles[_doorInteractGo.Pointer] = RvL10n.L("房车舱门", "房車艙門", "RV Cabin Door");

            _doorInteractEntry = new InteractData();
            _doorInteractEntry.interactStr = RvL10n.L("打开房车门", "打開房車門", "Open RV Door");
            _doorInteractEntry.interactButtonName = btnName;
            _doorInteractEntry.holdingTime = 0f;
            _doorInteractEntry.interactObjectTemp = _doorInteractGo;
            _doorInteractEntry.interactAction = (Action<Il2CppSystem.Object>)OnDoorInteractAction;

            _doorPackEntry = new InteractData();
            _doorPackEntry.interactStr = RvL10n.L("收车打包出发", "收車打包出發", "Pack Up RV & Drive");
            _doorPackEntry.interactButtonName = RvManager.RV_DEPLOY_BUTTON_NAME;
            _doorPackEntry.holdingTime = 0f;
            _doorPackEntry.interactObjectTemp = _doorInteractGo;
            _doorPackEntry.interactAction = (Action<Il2CppSystem.Object>)OnPackUpInteractAction;

            _doorInteractData = new InteractObjectData();
            _doorInteractData.interactObject = _doorInteractGo;
            _doorInteractData.interactType = InteractType.TerrainObject;
            _doorInteractData.interactRange = 2.6f;
            _doorInteractData.mouseInteractRange = 2.6f;
            _doorInteractData.maxPlayerInteractRange = 2.8f;
            _doorInteractData.inSightInteractFlag = false;
            _doorInteractData.beatsCorpse = true;
            _doorInteractData.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
            _doorInteractData.interactDataList.Add(_doorInteractEntry);
            _doorInteractData.interactDataList.Add(_doorPackEntry);

            Vector2 ladLocal = PxToLocal(GetLadderAnchorPx().x, GetLadderAnchorPx().y);
            _ladderInteractGo = new GameObject("RV_LadderInteract");
            _ladderInteractGo.hideFlags = HideFlags.HideAndDontSave;
            _ladderInteractGo.transform.SetParent(transform, false);
            _ladderInteractGo.transform.localPosition = new Vector3(ladLocal.x, ladLocal.y, 0f);
            InteractAnchorTitles[_ladderInteractGo.Pointer] = RvL10n.L("房车尾梯", "房車尾梯", "RV Rear Ladder");

            _ladderInteractEntry = new InteractData();
            _ladderInteractEntry.interactStr = RvL10n.L("爬上房车车顶", "爬上房車車頂", "Climb Onto RV Roof");
            _ladderInteractEntry.interactButtonName = btnName;
            _ladderInteractEntry.holdingTime = 0f;
            _ladderInteractEntry.interactObjectTemp = _ladderInteractGo;
            _ladderInteractEntry.interactAction = (Action<Il2CppSystem.Object>)OnLadderInteractAction;

            _ladderInteractData = new InteractObjectData();
            _ladderInteractData.interactObject = _ladderInteractGo;
            _ladderInteractData.interactType = InteractType.TerrainObject;
            _ladderInteractData.interactRange = 3.2f;
            _ladderInteractData.mouseInteractRange = 3.2f;
            _ladderInteractData.maxPlayerInteractRange = 3.4f;
            _ladderInteractData.inSightInteractFlag = false;
            _ladderInteractData.beatsCorpse = true;
            _ladderInteractData.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
            _ladderInteractData.interactDataList.Add(_ladderInteractEntry);

            Vector2 termPx = GetTerminalInteractPx();
            Vector2 termLocal = PxToLocal(termPx.x, termPx.y);
            _terminalInteractGo = new GameObject("RV_TerminalInteract");
            _terminalInteractGo.hideFlags = HideFlags.HideAndDontSave;
            _terminalInteractGo.transform.SetParent(transform, false);
            _terminalInteractGo.transform.localPosition = new Vector3(termLocal.x, termLocal.y, 0f);
            InteractAnchorTitles[_terminalInteractGo.Pointer] = RvL10n.L("房车车载中控终端", "房車車載中控終端", "RV Wall Control Terminal");

            _terminalInteractEntry = new InteractData();
            _terminalInteractEntry.interactStr = RvL10n.L("打开房车中控与改装台", "打開房車中控與改裝台", "Open RV Terminal & Upgrades");
            _terminalInteractEntry.interactButtonName = btnName;
            _terminalInteractEntry.holdingTime = 0f;
            _terminalInteractEntry.interactObjectTemp = _terminalInteractGo;
            _terminalInteractEntry.interactAction = (Action<Il2CppSystem.Object>)OnTerminalInteractAction;

            _terminalInteractData = new InteractObjectData();
            _terminalInteractData.interactObject = _terminalInteractGo;
            _terminalInteractData.interactType = InteractType.TerrainObject;
            _terminalInteractData.interactRange = 2.6f;
            _terminalInteractData.mouseInteractRange = 2.6f;
            _terminalInteractData.maxPlayerInteractRange = 2.8f;
            _terminalInteractData.inSightInteractFlag = false;
            _terminalInteractData.beatsCorpse = true;
            _terminalInteractData.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
            _terminalInteractData.interactDataList.Add(_terminalInteractEntry);
            RefreshInteractTitles();
        }

        [HideFromIl2Cpp]
        internal void RefreshInteractTitles()
        {
            string prefix = (_owner != null && _owner.HasCustomName) ? (_owner.GetDisplayTitle() + " · ") : "";
            if (_doorInteractGo != null)
                InteractAnchorTitles[_doorInteractGo.Pointer] = string.IsNullOrEmpty(prefix)
                    ? RvL10n.L("房车舱门", "房車艙門", "RV Cabin Door")
                    : prefix + RvL10n.L("舱门", "艙門", "Cabin Door");
            if (_ladderInteractGo != null)
                InteractAnchorTitles[_ladderInteractGo.Pointer] = string.IsNullOrEmpty(prefix)
                    ? RvL10n.L("房车尾梯", "房車尾梯", "RV Rear Ladder")
                    : prefix + RvL10n.L("尾梯", "尾梯", "Ladder");
            if (_terminalInteractGo != null)
                InteractAnchorTitles[_terminalInteractGo.Pointer] = string.IsNullOrEmpty(prefix)
                    ? RvL10n.L("房车车载中控终端", "房車車載中控終端", "RV Wall Control Terminal")
                    : prefix + RvL10n.L("中控终端", "中控終端", "Terminal");
            if (_doorPackEntry != null)
                _doorPackEntry.interactStr = RvL10n.L("收车打包出发", "收車打包出發", "Pack Up RV & Drive");
            if (_terminalInteractEntry != null)
                _terminalInteractEntry.interactStr = RvL10n.L("打开房车中控与改装台", "打開房車中控與改裝台", "Open RV Terminal & Upgrades");
        }

        [HideFromIl2Cpp]
        internal void RefreshPaintFromRecord()
        {
            _sprites = _owner != null
                ? _owner.ResolveParkedSpriteSet(_facing)
                : RvCatalogAndAssets.GetPaintedSpriteSet(_kind, _facing, _record?.PaintId);
            if (_sprites == null) return;
            if (_floorSr != null && _sprites.Base != null) _floorSr.sprite = _sprites.Base;
            if (_frontWallSr != null && _sprites.FrontWall != null) _frontWallSr.sprite = _sprites.FrontWall;
            if (_roofSr != null && _sprites.Roof != null) _roofSr.sprite = _sprites.Roof;
            if (_awningSr != null) _awningSr.sprite = _kind == RvKind.HeavyExpandable ? _upgradeOverlays?.HeavyAwning : _sprites.Awning;
            SyncVisualStateFromRecord();
        }

        [HideFromIl2Cpp]
        private void UpdateProximityInteractPrompts(HumanCharacterController player)
        {
            var im = InteractManager.instance;
            if (im == null || player == null) return;
            Vector2 pPos = player.transform.position;
            string btnName = RvManager.GetInteractButtonName();

            if (_doorInteractGo != null)
            {
                Vector2 doorPx = GetDynamicDoorInteractPx(pPos);
                Vector2 doorLocal = PxToLocal(doorPx.x, doorPx.y);
                _doorInteractGo.transform.localPosition = new Vector3(doorLocal.x, doorLocal.y, 0f);
                float dDoor = Vector2.Distance(pPos, _doorInteractGo.transform.position);
                bool wantDoor = !_playerOnRoof && dDoor <= 2.35f;
                bool canAccess = _owner == null || RvSecuritySystem.CanLocalPlayerAccess(_owner, out _);
                string wantLabel = !canAccess
                    ? RvL10n.L("房车已上锁 (仅车主/白名单)", "房車已上鎖 (僅車主/白名單)", "RV Locked (Owner/Whitelist)")
                    : (_record.DoorOpen ? RvL10n.L("关闭房车门", "關閉房車門", "Close RV Door") : RvL10n.L("打开房车门", "打開房車門", "Open RV Door"));
                if (wantDoor)
                {
                    if (!_doorInteractAdded ||
                        !string.Equals(_doorInteractEntry.interactStr, wantLabel, StringComparison.Ordinal) ||
                        !string.Equals(_doorInteractEntry.interactButtonName, btnName, StringComparison.Ordinal))
                    {
                        _doorInteractEntry.interactStr = wantLabel;
                        _doorInteractEntry.interactButtonName = btnName;
                        try { im.RemoveInteract(_doorInteractGo); } catch { }
                        try { im.AddInteractObjectData(_doorInteractData); } catch { }
                        _doorInteractAdded = true;
                    }
                }
                else if (_doorInteractAdded)
                {
                    try { im.RemoveInteract(_doorInteractGo); } catch { }
                    _doorInteractAdded = false;
                }
            }

            if (_ladderInteractGo != null)
            {
                if (_playerOnRoof)
                {
                    _ladderInteractGo.transform.position = new Vector3(pPos.x, pPos.y, _ladderInteractGo.transform.position.z);
                }
                else
                {
                    Vector2 ladPx = GetDynamicLadderInteractPx(pPos);
                    Vector2 baseLocal = PxToLocal(ladPx.x, ladPx.y);
                    _ladderInteractGo.transform.localPosition = new Vector3(baseLocal.x, baseLocal.y, 0f);
                }

                float dLad = Vector2.Distance(pPos, _ladderInteractGo.transform.position);
                bool wantLad = _playerOnRoof || (!_localPlayerInside && dLad <= 2.6f);
                string wantLadLabel = _playerOnRoof
                    ? RvL10n.L("沿尾梯下车", "沿尾梯下車", "Climb Down Ladder")
                    : RvL10n.L("爬上房车车顶", "爬上房車車頂", "Climb Onto RV Roof");
                if (wantLad)
                {
                    if (!_ladderInteractAdded ||
                        !string.Equals(_ladderInteractEntry.interactStr, wantLadLabel, StringComparison.Ordinal) ||
                        !string.Equals(_ladderInteractEntry.interactButtonName, btnName, StringComparison.Ordinal))
                    {
                        _ladderInteractEntry.interactStr = wantLadLabel;
                        _ladderInteractEntry.interactButtonName = btnName;
                        try { im.RemoveInteract(_ladderInteractGo); } catch { }
                        try { im.AddInteractObjectData(_ladderInteractData); } catch { }
                        _ladderInteractAdded = true;
                    }
                }
                else if (_ladderInteractAdded)
                {
                    try { im.RemoveInteract(_ladderInteractGo); } catch { }
                    _ladderInteractAdded = false;
                }
            }

            if (_terminalInteractGo != null)
            {
                float dTerm = Vector2.Distance(pPos, _terminalInteractGo.transform.position);
                bool wantTerm = !_playerOnRoof && _localPlayerInside && dTerm <= 2.4f;
                if (wantTerm)
                {
                    if (!_terminalInteractAdded || !string.Equals(_terminalInteractEntry.interactButtonName, btnName, StringComparison.Ordinal))
                    {
                        _terminalInteractEntry.interactButtonName = btnName;
                        try { im.RemoveInteract(_terminalInteractGo); } catch { }
                        try { im.AddInteractObjectData(_terminalInteractData); } catch { }
                        _terminalInteractAdded = true;
                    }
                }
                else if (_terminalInteractAdded)
                {
                    try { im.RemoveInteract(_terminalInteractGo); } catch { }
                    _terminalInteractAdded = false;
                }
            }
        }

        [HideFromIl2Cpp]
        private void ClearInteractRegistrations()
        {
            var im = InteractManager.instance;
            if (_doorInteractGo != null)
            {
                InteractAnchorTitles.Remove(_doorInteractGo.Pointer);
                if (im != null && _doorInteractAdded) { try { im.RemoveInteract(_doorInteractGo); } catch { } }
                _doorInteractAdded = false;
            }
            if (_ladderInteractGo != null)
            {
                InteractAnchorTitles.Remove(_ladderInteractGo.Pointer);
                if (im != null && _ladderInteractAdded) { try { im.RemoveInteract(_ladderInteractGo); } catch { } }
                _ladderInteractAdded = false;
            }
            if (_terminalInteractGo != null)
            {
                InteractAnchorTitles.Remove(_terminalInteractGo.Pointer);
                if (im != null && _terminalInteractAdded) { try { im.RemoveInteract(_terminalInteractGo); } catch { } }
                _terminalInteractAdded = false;
            }
        }

        [HideFromIl2Cpp]
        internal void SyncVisualStateFromRecord()
        {
            if (_record == null) return;
            if (_doorBarrierGo != null)
                _doorBarrierGo.SetActive(!_record.DoorOpen);

            if (_doorSr != null && _sprites != null)
            {
                _doorSr.sprite = _record.DoorOpen ? _sprites.DoorOpen : _sprites.DoorClosed;
                _doorSr.enabled = _doorSr.sprite != null;
            }
            if (_shutterBlockGo != null)
                _shutterBlockGo.SetActive(_record.HasWindowShutters && _record.ShuttersClosed);

            if (_bullbarSr != null)
                _bullbarSr.enabled = _record.HasBullbar && _bullbarSr.sprite != null;
            if (_spikesSr != null)
                _spikesSr.enabled = _record.HasFrontSpikes && _spikesSr.sprite != null;
            if (_armorSr != null)
                _armorSr.enabled = _record.HasCompositeArmor && _armorSr.sprite != null;
            if (_shuttersSr != null)
            {
                _shuttersSr.sprite = _record.ShuttersClosed ? _upgradeOverlays?.ShuttersClosed : _upgradeOverlays?.ShuttersOpen;
                _shuttersSr.enabled = _record.HasWindowShutters && _shuttersSr.sprite != null;
            }

            if (_awningSr != null)
                _awningSr.enabled = _record.HasAwningKit && _awningSr.sprite != null;

            bool showSolar = _record.HasSolarArray && _roofSolarSr != null && _roofSolarSr.sprite != null;
            if (_roofSolarSr != null) _roofSolarSr.enabled = showSolar;

            bool showRails = _record.HasRoofRailings;
            if (_roofRailBackSr != null) _roofRailBackSr.enabled = showRails && _roofRailBackSr.sprite != null;
            if (_roofRailFrontSr != null) _roofRailFrontSr.enabled = showRails && _roofRailFrontSr.sprite != null;

            SyncRooftopUpgradeCollidersActive();
        }

        [HideFromIl2Cpp]
        internal void ForceCloseDoor()
        {
            if (_record == null || !_record.DoorOpen) return;
            _record.DoorOpen = false;
            SyncVisualStateFromRecord();
            RvStatePersistence.SaveCurrentWorld();
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.closeDoorClip != null) ac.Play(ac.closeDoorClip);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void ToggleDoor()
        {
            if (_record == null) return;
            if (_owner != null && !RvSecuritySystem.CanLocalPlayerAccess(_owner, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }
            _record.DoorOpen = !_record.DoorOpen;
            SyncVisualStateFromRecord();
            RvStatePersistence.SaveCurrentWorld();
            if (_owner != null) RvSecuritySystem.BroadcastSecurityState(_owner);
            try
            {
                var ac = AudioController.instance;
                if (ac != null)
                {
                    var clip = _record.DoorOpen ? ac.openDoorClip : ac.closeDoorClip;
                    if (clip != null) ac.Play(clip);
                }
            }
            catch { }
            RvManager.ShowToast(_record.DoorOpen
                ? RvL10n.L("房车舱门已打开", "房車艙門已打開", "RV cabin door opened")
                : RvL10n.L("房车舱门已关闭", "房車艙門已關閉", "RV cabin door closed"));
        }

        [HideFromIl2Cpp]
        internal void ToggleShutters()
        {
            if (_record == null) return;
            if (!_record.HasWindowShutters)
            {
                RvManager.ShowToast(RvL10n.L(
                    "请先在车内壁挂终端加装【车窗装甲百叶护板】！",
                    "請先在車內壁掛終端加裝【車窗裝甲百葉護板】！",
                    "Install [Armored Window Shutters] at the wall terminal first!"), true);
                return;
            }
            _record.ShuttersClosed = !_record.ShuttersClosed;
            SyncVisualStateFromRecord();
            RvStatePersistence.SaveCurrentWorld();
            RvManager.ShowToast(_record.ShuttersClosed
                ? RvL10n.L("装甲百叶窗已闭合（隔绝外部丧尸视线）", "裝甲百葉窗已閉合（隔絕外部喪屍視線）", "Armored shutters closed (blocks zombie line-of-sight)")
                : RvL10n.L("装甲百叶窗已打开", "裝甲百葉窗已打開", "Armored shutters opened"), true);
        }

        [HideFromIl2Cpp]
        internal void ToggleCabinLights()
        {
            if (_record == null) return;
            _record.CabinLightsOn = !_record.CabinLightsOn;
            RvStatePersistence.SaveCurrentWorld();
            RvManager.ShowToast(_record.CabinLightsOn
                ? RvL10n.L("车内暖光照明已开启", "車內暖光照明已開啟", "Warm cabin lights ON")
                : RvL10n.L("车内暖光照明已關閉", "車內暖光照明已關閉", "Warm cabin lights OFF"));
        }

        [HideFromIl2Cpp]
        internal bool IsPointInsideCabin(Vector2 worldPos)
        {
            Vector2 px = WorldToPx(worldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    if (px.x >= 22f && px.x <= 90f && px.y >= 73f && px.y <= 171f) return true;
                    if (_record != null && _record.DoorOpen && px.x >= 84f && px.x <= 96f && px.y >= 80f && px.y <= 98f) return true;
                    return false;
                }
                if (_facing == RvFacing.South)
                {
                    if (px.x >= 22f && px.x <= 90f && px.y >= 30f && px.y <= 126f) return true;
                    if (_record != null && _record.DoorOpen && px.x >= 16f && px.x <= 28f && px.y >= 100f && px.y <= 118f) return true;
                    return false;
                }
                if (px.x >= 14f && px.x <= 132f && px.y >= 30f && px.y <= 77f) return true;
                if (_record != null && _record.DoorOpen && px.x >= 101f && px.x <= 118f && px.y >= 70f && px.y <= 86f) return true;
                return false;
            }

            if (_facing == RvFacing.North)
            {
                if (px.x >= 44f && px.x <= 116f && px.y >= 72f && px.y <= 187f) return true;
                if (px.x >= 16f && px.x <= 144f && px.y >= 116f && px.y <= 167f) return true;
                if (_record != null && _record.DoorOpen && px.x >= 108f && px.x <= 120f && px.y >= 78f && px.y <= 98f) return true;
                return false;
            }
            if (_facing == RvFacing.South)
            {
                if (px.x >= 44f && px.x <= 116f && px.y >= 72f && px.y <= 187f) return true;
                if (px.x >= 16f && px.x <= 144f && px.y >= 98f && px.y <= 149f) return true;
                if (_record != null && _record.DoorOpen && px.x >= 40f && px.x <= 52f && px.y >= 158f && px.y <= 178f) return true;
                return false;
            }

            if (px.x >= 59f && px.x <= 191f && px.y >= 60f && px.y <= 108f) return true;
            if (px.x >= 80f && px.x <= 135f && px.y >= 35f && px.y <= 64f) return true;
            if (px.x >= 77f && px.x <= 132f && px.y >= 82f && px.y <= 118f) return true;
            if (_record != null && _record.DoorOpen && px.x >= 149f && px.x <= 168f && px.y >= 100f && px.y <= 118f) return true;
            return false;
        }

        [HideFromIl2Cpp]
        internal bool IsPointUnderAwning(Vector2 worldPos)
        {
            if (_record == null || !_record.HasAwningKit) return false;
            Vector2 px = WorldToPx(worldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return px.x >= 91f && px.x <= 111f && px.y >= 101f && px.y <= 173f;
                if (_facing == RvFacing.South) return px.x >= 1f && px.x <= 21f && px.y >= 27f && px.y <= 99f;
                return px.x >= 13f && px.x <= 100f && px.y >= 78f && px.y <= 105f;
            }
            if (_facing == RvFacing.North) return px.x >= 118f && px.x <= 155f && px.y >= 60f && px.y <= 110f;
            if (_facing == RvFacing.South) return px.x >= 5f && px.x <= 42f && px.y >= 150f && px.y <= 194f;
            return px.x >= 134f && px.x <= 204f && px.y >= 106f && px.y <= 154f;
        }

        [HideFromIl2Cpp]
        internal bool IsPointShelteredFromSky(Vector2 worldPos)
        {
            return IsPointInsideCabin(worldPos) || IsPointUnderAwning(worldPos);
        }

        [HideFromIl2Cpp]
        internal bool IsPointInsideRvBody(Vector2 worldPos)
        {
            Vector2 px = WorldToPx(worldPos);
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return px.x >= 16f && px.x <= 96f && px.y >= 6f && px.y <= 184f;
                if (_facing == RvFacing.South) return px.x >= 16f && px.x <= 96f && px.y >= 12f && px.y <= 186f;
                return px.x >= 6f && px.x <= 186f && px.y >= 8f && px.y <= 86f;
            }
            if (_facing == RvFacing.North || _facing == RvFacing.South)
            {
                if (px.x >= 40f && px.x <= 120f && px.y >= 8f && px.y <= 248f) return true;
                if (px.x >= 13f && px.x <= 147f && px.y >= 82f && px.y <= 176f) return true;
                return false;
            }
            if (px.x >= 6f && px.x <= 250f && px.y >= 34f && px.y <= 120f) return true;
            if (px.x >= 76f && px.x <= 140f && px.y >= 12f && px.y <= 40f) return true;
            if (px.x >= 72f && px.x <= 138f && px.y >= 82f && px.y <= 126f) return true;
            return false;
        }

        [HideFromIl2Cpp]
        internal bool IsRectOverlappingRvBody(Vector2 worldCenter, Vector2 halfExtents)
        {
            Vector2 a = WorldToPx(new Vector2(worldCenter.x - halfExtents.x, worldCenter.y + halfExtents.y));
            Vector2 b = WorldToPx(new Vector2(worldCenter.x + halfExtents.x, worldCenter.y - halfExtents.y));
            float rx0 = Mathf.Min(a.x, b.x);
            float rx1 = Mathf.Max(a.x, b.x);
            float ry0 = Mathf.Min(a.y, b.y);
            float ry1 = Mathf.Max(a.y, b.y);

            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return rx1 >= 16f && rx0 <= 96f && ry1 >= 6f && ry0 <= 184f;
                if (_facing == RvFacing.South) return rx1 >= 16f && rx0 <= 96f && ry1 >= 12f && ry0 <= 186f;
                return rx1 >= 6f && rx0 <= 186f && ry1 >= 8f && ry0 <= 86f;
            }
            if (_facing == RvFacing.North || _facing == RvFacing.South)
            {
                if (rx1 >= 40f && rx0 <= 120f && ry1 >= 8f && ry0 <= 248f) return true;
                if (rx1 >= 13f && rx0 <= 147f && ry1 >= 82f && ry0 <= 176f) return true;
                return false;
            }
            if (rx1 >= 6f && rx0 <= 250f && ry1 >= 34f && ry0 <= 120f) return true;
            if (rx1 >= 76f && rx0 <= 140f && ry1 >= 12f && ry0 <= 40f) return true;
            if (rx1 >= 72f && rx0 <= 138f && ry1 >= 82f && ry0 <= 126f) return true;
            return false;
        }

        [HideFromIl2Cpp]
        private bool IsPxInBuildableFloor(Vector2 px)
        {
            Vector2 term = GetTerminalPixelPos();
            if (Mathf.Abs(px.x - term.x) <= 7f && Mathf.Abs(px.y - (term.y + 10f)) <= 6f)
                return false;

            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                {
                    bool room = px.x >= 23f && px.x <= 89f && px.y >= 77f && px.y <= 169f;
                    bool doorClr = px.x >= 77f && px.x <= 94f && px.y >= 77f && px.y <= 101f;
                    return room && !doorClr;
                }
                if (_facing == RvFacing.South)
                {
                    bool room = px.x >= 23f && px.x <= 89f && px.y >= 33f && px.y <= 123f;
                    bool doorClr = px.x >= 18f && px.x <= 35f && px.y >= 97f && px.y <= 121f;
                    return room && !doorClr;
                }
                bool hRoom = px.x >= 15f && px.x <= 131f && px.y >= 32f && px.y <= 75f;
                bool hDoorClr = px.x >= 100f && px.x <= 120f && px.y >= 64f && px.y <= 86f;
                return hRoom && !hDoorClr;
            }

            if (_facing == RvFacing.North)
            {
                bool main = px.x >= 47f && px.x <= 113f && px.y >= 75f && px.y <= 185f;
                bool pods = px.x >= 19f && px.x <= 141f && px.y >= 119f && px.y <= 165f;
                bool dClr = px.x >= 102f && px.x <= 120f && px.y >= 75f && px.y <= 101f;
                return (main || pods) && !dClr;
            }
            if (_facing == RvFacing.South)
            {
                bool main = px.x >= 47f && px.x <= 113f && px.y >= 75f && px.y <= 185f;
                bool pods = px.x >= 19f && px.x <= 141f && px.y >= 101f && px.y <= 147f;
                bool dClr = px.x >= 40f && px.x <= 58f && px.y >= 155f && px.y <= 181f;
                return (main || pods) && !dClr;
            }

            bool inMain = px.x >= 60f && px.x <= 190f && px.y >= 62f && px.y <= 106f;
            bool inNorthPod = px.x >= 81f && px.x <= 134f && px.y >= 37f && px.y <= 64f;
            bool inSouthPod = px.x >= 78f && px.x <= 131f && px.y >= 84f && px.y <= 116f;
            bool inHeavyDoorClear = px.x >= 148f && px.x <= 170f && px.y >= 95f && px.y <= 118f;
            return (inMain || inNorthPod || inSouthPod) && !inHeavyDoorClear;
        }

        private struct FloorZoneRect
        {
            public float X0, Y0, X1, Y1;
            public FloorZoneRect(float x0, float y0, float x1, float y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        }

        [HideFromIl2Cpp]
        private FloorZoneRect GetZonePixelRect(int zone)
        {
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) return new FloorZoneRect(23f, 77f, 89f, 169f);
                if (_facing == RvFacing.South) return new FloorZoneRect(23f, 33f, 89f, 123f);
                return new FloorZoneRect(15f, 32f, 131f, 75f);
            }

            if (zone == 1) // Door-opposite expansion pod (North pod in E/W, West pod in N, East pod in S)
            {
                if (_facing == RvFacing.North) return new FloorZoneRect(19f, 119f, 47f, 165f);
                if (_facing == RvFacing.South) return new FloorZoneRect(113f, 101f, 141f, 147f);
                return new FloorZoneRect(81f, 37f, 134f, 62f);
            }
            if (zone == 2) // Door-side expansion pod (South pod in E/W, East pod in N, West pod in S)
            {
                if (_facing == RvFacing.North) return new FloorZoneRect(113f, 119f, 141f, 165f);
                if (_facing == RvFacing.South) return new FloorZoneRect(19f, 101f, 47f, 147f);
                return new FloorZoneRect(78f, 96f, 131f, 116f);
            }
            if (zone == 3) // Heavy rear rooftop deck
            {
                if (_facing == RvFacing.North) return new FloorZoneRect(46f, 188f, 114f, 232f);
                if (_facing == RvFacing.South) return new FloorZoneRect(46f, 20f, 114f, 66f);
                return new FloorZoneRect(16f, 36f, 56f, 76f);
            }

            // Zone 0: Heavy central corridor
            if (_facing == RvFacing.North || _facing == RvFacing.South)
                return new FloorZoneRect(47f, 75f, 113f, 185f);
            return new FloorZoneRect(60f, 62f, 190f, 106f);
        }

        [HideFromIl2Cpp]
        private int ClassifyZoneByPx(Vector2 px)
        {
            if (_kind == RvKind.LightCamper) return 0;
            if (_facing == RvFacing.North)
            {
                if (px.y > 185f) return 3;
                if (px.x < 47f) return 1;
                if (px.x > 113f) return 2;
                return 0;
            }
            if (_facing == RvFacing.South)
            {
                if (px.y < 75f) return 3;
                if (px.x > 113f) return 1;
                if (px.x < 47f) return 2;
                return 0;
            }
            if (px.x < 59f) return 3;
            if (px.y < 62f) return 1;
            if (px.y > 106f) return 2;
            return 0;
        }

        [HideFromIl2Cpp]
        private void ComputeInsetZoneRect(FloorZoneRect r, Vector2 halfExtents, out float ix0, out float iy0, out float ix1, out float iy1)
        {
            float pxToWorld = Mathf.Max(0.001f, _spriteScale / PPU);
            float rawPadX = Mathf.Max(1.0f, (halfExtents.x * 0.85f) / pxToWorld);
            float rawPadY = Mathf.Max(1.0f, (halfExtents.y * 0.85f) / pxToWorld);
            float maxPadX = Mathf.Max(0f, (r.X1 - r.X0) * 0.42f);
            float maxPadY = Mathf.Max(0f, (r.Y1 - r.Y0) * 0.42f);
            float padX = Mathf.Min(rawPadX, maxPadX);
            float padY = Mathf.Min(rawPadY, maxPadY);
            ix0 = r.X0 + padX;
            ix1 = r.X1 - padX;
            iy0 = r.Y0 + padY;
            iy1 = r.Y1 - padY;
            if (ix1 < ix0) ix0 = ix1 = (r.X0 + r.X1) * 0.5f;
            if (iy1 < iy0) iy0 = iy1 = (r.Y0 + r.Y1) * 0.5f;
        }

        [HideFromIl2Cpp]
        internal void WorldPosToNormalizedCabin(Vector2 worldPos, Vector2 halfExtents, out int zone, out float u, out float v)
        {
            Vector2 px = WorldToPx(worldPos);
            zone = ClassifyZoneByPx(px);
            FloorZoneRect r = GetZonePixelRect(zone);
            ComputeInsetZoneRect(r, halfExtents, out float ix0, out float iy0, out float ix1, out float iy1);

            float dx = Mathf.Max(1f, ix1 - ix0);
            float dy = Mathf.Max(1f, iy1 - iy0);
            if (_facing == RvFacing.North)
            {
                u = 1f - 2f * ((px.y - iy0) / dy);
                v = 2f * ((px.x - ix0) / dx) - 1f;
            }
            else if (_facing == RvFacing.South)
            {
                u = 2f * ((px.y - iy0) / dy) - 1f;
                v = 1f - 2f * ((px.x - ix0) / dx);
            }
            else
            {
                u = 2f * ((px.x - ix0) / dx) - 1f;
                v = 2f * ((px.y - iy0) / dy) - 1f;
            }
            u = Mathf.Clamp(u, -1f, 1f);
            v = Mathf.Clamp(v, -1f, 1f);
        }

        [HideFromIl2Cpp]
        private static bool DoesRectOverlapPlaced(Vector2 center, Vector2 halfExtents, List<Rect> placedRects)
        {
            if (placedRects == null || placedRects.Count == 0) return false;
            float sx = Mathf.Max(0.10f, halfExtents.x * 0.82f);
            float sy = Mathf.Max(0.10f, halfExtents.y * 0.82f);
            var cand = new Rect(center.x - sx, center.y - sy, sx * 2f, sy * 2f);
            for (int i = 0; i < placedRects.Count; i++)
            {
                if (cand.Overlaps(placedRects[i])) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private bool IsWorldFootprintValidForRestore(Vector2 center, Vector2 halfExtents, int zone, List<Rect> placedRects, bool requireAllCorners)
        {
            if (DoesRectOverlapPlaced(center, halfExtents, placedRects)) return false;

            if (zone == 3)
            {
                if (!IsPointInsideCabinOrRoof(center) || IsPointInsideCabin(center)) return false;
                if (!requireAllCorners) return true;
                float rx = Mathf.Max(0.06f, halfExtents.x * 0.72f);
                float ry = Mathf.Max(0.06f, halfExtents.y * 0.72f);
                return IsPointInsideCabinOrRoof(new Vector2(center.x - rx, center.y - ry)) &&
                       IsPointInsideCabinOrRoof(new Vector2(center.x + rx, center.y - ry)) &&
                       IsPointInsideCabinOrRoof(new Vector2(center.x - rx, center.y + ry)) &&
                       IsPointInsideCabinOrRoof(new Vector2(center.x + rx, center.y + ry));
            }

            if (!IsPxInBuildableFloor(WorldToPx(center))) return false;
            if (!requireAllCorners) return true;

            float sx = Mathf.Max(0.06f, halfExtents.x * 0.78f);
            float sy = Mathf.Max(0.06f, halfExtents.y * 0.78f);
            return IsPxInBuildableFloor(WorldToPx(new Vector2(center.x - sx, center.y - sy))) &&
                   IsPxInBuildableFloor(WorldToPx(new Vector2(center.x + sx, center.y - sy))) &&
                   IsPxInBuildableFloor(WorldToPx(new Vector2(center.x - sx, center.y + sy))) &&
                   IsPxInBuildableFloor(WorldToPx(new Vector2(center.x + sx, center.y + sy)));
        }

        [HideFromIl2Cpp]
        private Vector2 FindNearestValidRestorePos(Vector2 anchorWorld, Vector2 halfExtents, int targetZone, List<Rect> placedRects)
        {
            // Pass 1: Strict four-corner fit + no overlap inside targetZone (or any interior zone if zone != 3)
            for (int pass = 0; pass < 3; pass++)
            {
                bool strictCorners = (pass == 0);
                bool allowOverlap = (pass == 2);
                List<Rect> checkPlaced = allowOverlap ? null : placedRects;
                int searchZone = (pass >= 1 && targetZone != 3) ? -1 : targetZone;

                for (float r = 0f; r <= 4.2f; r += 0.18f)
                {
                    int steps = (r < 0.05f) ? 1 : 16;
                    for (int s = 0; s < steps; s++)
                    {
                        float ang = (s / (float)steps) * Mathf.PI * 2f;
                        Vector2 cand = new Vector2(anchorWorld.x + Mathf.Cos(ang) * r, anchorWorld.y + Mathf.Sin(ang) * r);
                        if (searchZone >= 0 && searchZone != 3)
                        {
                            // First half of radius loop prefers keeping inside same zone (e.g. Left Pod stays in Left Pod)
                            if (r <= 1.5f && ClassifyZoneByPx(WorldToPx(cand)) != searchZone) continue;
                        }
                        if (IsWorldFootprintValidForRestore(cand, halfExtents, targetZone == 3 ? 3 : 0, checkPlaced, strictCorners))
                            return cand;
                    }
                }
            }

            Vector2 fallback = (targetZone == 3)
                ? anchorWorld
                : GetCabinCenterWorld();
            return fallback;
        }

        [HideFromIl2Cpp]
        internal Vector2 NormalizedCabinToWorldPos(int zone, float u, float v, Vector2 halfExtents, List<Rect> placedRects = null)
        {
            if (_kind != RvKind.HeavyExpandable) zone = 0;
            else zone = Mathf.Clamp(zone, 0, 3);

            FloorZoneRect r = GetZonePixelRect(zone);
            ComputeInsetZoneRect(r, halfExtents, out float ix0, out float iy0, out float ix1, out float iy1);

            float cu = Mathf.Clamp(u, -1f, 1f);
            float cv = Mathf.Clamp(v, -1f, 1f);
            float tx, ty;
            if (_facing == RvFacing.North)
            {
                tx = Mathf.Lerp(ix0, ix1, (cv + 1f) * 0.5f);
                ty = Mathf.Lerp(iy0, iy1, (1f - cu) * 0.5f);
            }
            else if (_facing == RvFacing.South)
            {
                tx = Mathf.Lerp(ix0, ix1, (1f - cv) * 0.5f);
                ty = Mathf.Lerp(iy0, iy1, (cu + 1f) * 0.5f);
            }
            else
            {
                tx = Mathf.Lerp(ix0, ix1, (cu + 1f) * 0.5f);
                ty = Mathf.Lerp(iy0, iy1, (cv + 1f) * 0.5f);
            }

            Vector2 targetWorld = (Vector2)transform.position + PxToLocal(tx, ty);
            if (IsWorldFootprintValidForRestore(targetWorld, halfExtents, zone, placedRects, requireAllCorners: true))
                return targetWorld;

            return FindNearestValidRestorePos(targetWorld, halfExtents, zone, placedRects);
        }

        [HideFromIl2Cpp]
        internal Vector2 ClampWorldPosToBuildableFloor(Vector2 candidateWorld, Vector2 halfExtents, List<Rect> placedRects = null)
        {
            int zone = ClassifyZoneByPx(WorldToPx(candidateWorld));
            if (IsWorldFootprintValidForRestore(candidateWorld, halfExtents, zone, placedRects, requireAllCorners: true))
                return candidateWorld;

            FloorZoneRect r = GetZonePixelRect(zone);
            ComputeInsetZoneRect(r, halfExtents, out float ix0, out float iy0, out float ix1, out float iy1);
            Vector2 candPx = WorldToPx(candidateWorld);
            float clampedPx = Mathf.Clamp(candPx.x, ix0, ix1);
            float clampedPy = Mathf.Clamp(candPx.y, iy0, iy1);
            Vector2 anchored = (Vector2)transform.position + PxToLocal(clampedPx, clampedPy);
            if (IsWorldFootprintValidForRestore(anchored, halfExtents, zone, placedRects, requireAllCorners: true))
                return anchored;

            return FindNearestValidRestorePos(anchored, halfExtents, zone, placedRects);
        }

        [HideFromIl2Cpp]
        internal static Vector2 GetTerrainObjectHalfExtents(TerrainObject to)
        {
            if (to != null)
            {
                try
                {
                    to.GetPlaceCheckBox(out Vector2 boxSize, out float angle);
                    if (boxSize.x > 0.05f && boxSize.y > 0.05f)
                    {
                        float rad = angle * Mathf.Deg2Rad;
                        float c = Mathf.Abs(Mathf.Cos(rad));
                        float s = Mathf.Abs(Mathf.Sin(rad));
                        return new Vector2(
                            Mathf.Max(0.18f, 0.5f * (boxSize.x * c + boxSize.y * s)),
                            Mathf.Max(0.18f, 0.5f * (boxSize.x * s + boxSize.y * c)));
                    }
                }
                catch { }
            }
            return new Vector2(0.35f, 0.35f);
        }

        [HideFromIl2Cpp]
        internal bool IsPlacementAllowedInsideCabin(TerrainObject to)
        {
            if (to == null || to.objectData == null) return false;
            if (to.objectData.objectAttrId == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID) return false;

            Vector2 center = to.transform.position;
            Vector2 he = GetTerrainObjectHalfExtents(to);
            float sx = Mathf.Max(0.08f, he.x * 0.85f);
            float sy = Mathf.Max(0.08f, he.y * 0.85f);

            if (!IsPxInBuildableFloor(WorldToPx(center))) return false;
            if (!IsPxInBuildableFloor(WorldToPx(new Vector2(center.x - sx, center.y - sy)))) return false;
            if (!IsPxInBuildableFloor(WorldToPx(new Vector2(center.x + sx, center.y - sy)))) return false;
            if (!IsPxInBuildableFloor(WorldToPx(new Vector2(center.x - sx, center.y + sy)))) return false;
            if (!IsPxInBuildableFloor(WorldToPx(new Vector2(center.x + sx, center.y + sy)))) return false;

            // Clamp visual top below outer north roof silhouette so tall cabinets never poke out over exterior roof!
            try
            {
                var sr = to.spriteRenderer;
                if (sr != null && sr.enabled && sr.sprite != null && sr.bounds.size.y > 0.05f)
                {
                    Vector2 cPx = WorldToPx(center);
                    float northRimPx;
                    if (_kind == RvKind.LightCamper)
                    {
                        northRimPx = _facing == RvFacing.North ? 58f : (_facing == RvFacing.South ? 16f : 8f);
                    }
                    else
                    {
                        if (_facing == RvFacing.North || _facing == RvFacing.South)
                            northRimPx = 58f;
                        else
                            northRimPx = (cPx.x >= 76f && cPx.x <= 140f) ? 12f : 34f;
                    }
                    float northRimWorldY = transform.position.y + PxToLocal(0f, northRimPx).y;
                    if (sr.bounds.max.y > northRimWorldY + 0.12f)
                        return false;
                }
            }
            catch { }

            return true;
        }

        [HideFromIl2Cpp]
        private void TrackCandidate(TerrainObject to)
        {
            if (to == null || to.objectData == null) return;
            if (to.objectData.objectAttrId == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID) return;
            for (int i = 0; i < _knownInteriorCandidates.Count; i++)
            {
                var k = _knownInteriorCandidates[i];
                if (k != null && k.Pointer == to.Pointer) return;
            }
            _knownInteriorCandidates.Add(to);
        }

        [HideFromIl2Cpp]
        internal void NotifyTerrainObjectNearby(TerrainObject to)
        {
            if (to == null || to.objectData == null) return;
            if (to.objectData.objectAttrId == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID) return;
            if (Vector2.Distance(transform.position, to.transform.position) > 10.5f) return;
            TrackCandidate(to);
            SyncInteriorFurnitureVisibility(forceRescan: false);
        }

        [HideFromIl2Cpp]
        internal void NotifyTerrainObjectRemoved(TerrainObject to)
        {
            if (to == null) return;
            IntPtr ptr = to.Pointer;
            if (_occludedInterior.TryGetValue(ptr, out var entry))
            {
                RestoreEntry(entry);
                _occludedInterior.Remove(ptr);
            }
            for (int i = _knownInteriorCandidates.Count - 1; i >= 0; i--)
            {
                var k = _knownInteriorCandidates[i];
                if (k == null || k.Pointer == ptr) _knownInteriorCandidates.RemoveAt(i);
            }
        }

        [HideFromIl2Cpp]
        private void ScanExistingInteriorOnce()
        {
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                if (all == null) return;
                Vector2 c = transform.position;
                for (int i = 0; i < all.Length; i++)
                {
                    var to = all[i];
                    if (to == null || to.objectData == null || !to.gameObject.activeInHierarchy || !to.isInUse) continue;
                    if (Vector2.Distance(c, to.transform.position) <= 10.5f)
                        TrackCandidate(to);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void RestoreEntry(RvOccludedInteriorEntry entry)
        {
            if (entry == null || entry.Obj == null) return;
            for (int i = 0; i < entry.ExtraRenderers.Count; i++)
            {
                var r = entry.ExtraRenderers[i];
                if (r != null) r.enabled = true;
            }
            for (int i = 0; i < entry.ExtraLights.Count; i++)
            {
                var l = entry.ExtraLights[i];
                if (l != null) l.enabled = true;
            }
            try { entry.Obj.SetStandHidden(false); } catch { }
        }

        [HideFromIl2Cpp]
        private void HideInteriorObject(TerrainObject to)
        {
            if (to == null || !to.gameObject.activeInHierarchy || !to.isInUse) return;
            if (to.isDestroyed || to.destroyedFlag || to.isLifted || to.IsLifted) return;
            if (_record != null && to.objectData != null && to.objectData.zLayer != (sbyte)_record.ParkedZLevel) return;
            if (to.objectData != null && to.objectData.objectAttrId == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID) return;
            if (!IsPointInsideCabin(to.transform.position)) return;

            IntPtr ptr = to.Pointer;
            if (!_occludedInterior.TryGetValue(ptr, out var entry))
            {
                try { to.SetStandHidden(true); } catch { }
                entry = new RvOccludedInteriorEntry { Obj = to };
                _occludedInterior[ptr] = entry;
            }

            try
            {
                var rs = to.GetComponentsInChildren<Renderer>(true);
                if (rs != null)
                {
                    for (int i = 0; i < rs.Length; i++)
                    {
                        var r = rs[i];
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                            if (!entry.ExtraRenderers.Contains(r)) entry.ExtraRenderers.Add(r);
                        }
                    }
                }
            }
            catch { }

            try
            {
                var ls = to.GetComponentsInChildren<Light2D>(true);
                if (ls != null)
                {
                    for (int i = 0; i < ls.Length; i++)
                    {
                        var l = ls[i];
                        if (l != null && l.enabled)
                        {
                            l.enabled = false;
                            if (!entry.ExtraLights.Contains(l)) entry.ExtraLights.Add(l);
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void RestoreAllOccludedInteriorObjects()
        {
            if (_occludedInterior.Count == 0) return;
            foreach (var kv in _occludedInterior)
            {
                RestoreEntry(kv.Value);
            }
            _occludedInterior.Clear();
        }

        [HideFromIl2Cpp]
        internal void SyncInteriorFurnitureVisibility(bool forceRescan)
        {
            bool shouldHide = !_localPlayerInside;
            if (!shouldHide)
            {
                _lastInteriorShouldHide = false;
                if (_occludedInterior.Count > 0) RestoreAllOccludedInteriorObjects();
                return;
            }

            bool transitionedToHide = !_lastInteriorShouldHide;
            _lastInteriorShouldHide = true;

            if (forceRescan || transitionedToHide || Time.unscaledTime >= _nextInteriorScanAt)
            {
                _nextInteriorScanAt = Time.unscaledTime + 0.35f;
                try
                {
                    float pxToWorld = _spriteScale / PPU;
                    Vector2 boxCenter = GetCabinCenterWorld();
                    Vector2 boxSize = IsVertical
                        ? (_kind == RvKind.HeavyExpandable ? new Vector2(130f * pxToWorld, 150f * pxToWorld) : new Vector2(82f * pxToWorld, 120f * pxToWorld))
                        : (_kind == RvKind.HeavyExpandable ? new Vector2(140f * pxToWorld, 112f * pxToWorld) : new Vector2(124f * pxToWorld, 68f * pxToWorld));

                    var cols = Physics2D.OverlapBoxAll(boxCenter, boxSize, 0f);
                    if (cols != null)
                    {
                        for (int i = 0; i < cols.Length; i++)
                        {
                            var col = cols[i];
                            if (col == null) continue;
                            var to = col.GetComponent<TerrainObject>() ?? col.GetComponentInParent<TerrainObject>();
                            if (to != null) TrackCandidate(to);
                        }
                    }
                }
                catch { }

                for (int i = _knownInteriorCandidates.Count - 1; i >= 0; i--)
                {
                    var cand = _knownInteriorCandidates[i];
                    if (cand == null || !cand.gameObject.activeInHierarchy || !cand.isInUse)
                    {
                        _knownInteriorCandidates.RemoveAt(i);
                        continue;
                    }
                    if (IsPointInsideCabin(cand.transform.position))
                        HideInteriorObject(cand);
                }
            }

            if (_occludedInterior.Count > 0)
            {
                _pruneKeys.Clear();
                foreach (var kv in _occludedInterior)
                {
                    var entry = kv.Value;
                    var to = entry.Obj;
                    if (to == null || !to.gameObject.activeInHierarchy || !to.isInUse ||
                        to.isDestroyed || to.destroyedFlag || to.isLifted || to.IsLifted ||
                        !IsPointInsideCabin(to.transform.position))
                    {
                        RestoreEntry(entry);
                        _pruneKeys.Add(kv.Key);
                        continue;
                    }
                    for (int i = 0; i < entry.ExtraRenderers.Count; i++)
                    {
                        var r = entry.ExtraRenderers[i];
                        if (r != null && r.enabled) r.enabled = false;
                    }
                    for (int i = 0; i < entry.ExtraLights.Count; i++)
                    {
                        var l = entry.ExtraLights[i];
                        if (l != null && l.enabled) l.enabled = false;
                    }
                }
                for (int i = 0; i < _pruneKeys.Count; i++)
                    _occludedInterior.Remove(_pruneKeys[i]);
            }
        }

        [HideFromIl2Cpp]
        internal bool IsPointInsideCabinOrRoof(Vector2 worldPos)
        {
            if (IsPointInsideCabin(worldPos)) return true;
            Vector2 px = WorldToPx(worldPos);
            if (_kind == RvKind.HeavyExpandable)
            {
                if (_facing == RvFacing.North) return px.x >= 44f && px.x <= 116f && px.y >= 184f && px.y <= 240f;
                if (_facing == RvFacing.South) return px.x >= 44f && px.x <= 116f && px.y >= 14f && px.y <= 70f;
                return px.x >= 10f && px.x <= 59f && px.y >= 32f && px.y <= 78f;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal bool IsPointInsideCabinOrRoofExpanded(Vector2 worldPos, float marginWorld)
        {
            if (IsPointInsideCabinOrRoof(worldPos)) return true;
            float pxToWorld = Mathf.Max(0.001f, _spriteScale / PPU);
            float m = Mathf.Max(0f, marginWorld) / pxToWorld;
            Vector2 px = WorldToPx(worldPos);

            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North)
                    return px.x >= 22f - m && px.x <= 90f + m && px.y >= 73f - m && px.y <= 171f + m;
                if (_facing == RvFacing.South)
                    return px.x >= 22f - m && px.x <= 90f + m && px.y >= 30f - m && px.y <= 126f + m;
                return px.x >= 14f - m && px.x <= 132f + m && px.y >= 30f - m && px.y <= 77f + m;
            }

            if (_facing == RvFacing.North)
            {
                if (px.x >= 44f - m && px.x <= 116f + m && px.y >= 72f - m && px.y <= 240f + m) return true;
                if (px.x >= 16f - m && px.x <= 144f + m && px.y >= 116f - m && px.y <= 167f + m) return true;
                return false;
            }
            if (_facing == RvFacing.South)
            {
                if (px.x >= 44f - m && px.x <= 116f + m && px.y >= 14f - m && px.y <= 187f + m) return true;
                if (px.x >= 16f - m && px.x <= 144f + m && px.y >= 98f - m && px.y <= 149f + m) return true;
                return false;
            }
            if (px.x >= 59f - m && px.x <= 191f + m && px.y >= 60f - m && px.y <= 108f + m) return true;
            if (px.x >= 80f - m && px.x <= 135f + m && px.y >= 35f - m && px.y <= 64f + m) return true;
            if (px.x >= 77f - m && px.x <= 132f + m && px.y >= 82f - m && px.y <= 118f + m) return true;
            if (px.x >= 10f - m && px.x <= 59f + m && px.y >= 32f - m && px.y <= 78f + m) return true;
            return false;
        }

        [HideFromIl2Cpp]
        internal Vector2 GetDoorOutsideWorldPos()
        {
            Vector2 px;
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) px = new Vector2(104f, 89f);
                else if (_facing == RvFacing.South) px = new Vector2(8f, 109f);
                else px = new Vector2(110f, 99f);
            }
            else
            {
                if (_facing == RvFacing.North) px = new Vector2(129f, 88f);
                else if (_facing == RvFacing.South) px = new Vector2(31f, 168f);
                else px = new Vector2(159f, 134f);
            }
            return (Vector2)transform.position + PxToLocal(px.x, px.y);
        }

        [HideFromIl2Cpp]
        internal Vector2 GetRearLadderExitWorldPos()
        {
            Vector2 px;
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) px = new Vector2(38f, 189f);
                else if (_facing == RvFacing.South) px = new Vector2(38f, 8f);
                else px = new Vector2(14f, 94f);
            }
            else
            {
                if (_facing == RvFacing.North) px = new Vector2(54f, 250f);
                else if (_facing == RvFacing.South) px = new Vector2(54f, 8f);
                else px = new Vector2(24f, 126f);
            }
            return (Vector2)transform.position + PxToLocal(px.x, px.y);
        }

        [HideFromIl2Cpp]
        internal bool IsPlayerNearAnyPart(Vector2 playerPos, float radius)
        {
            if (IsPointInsideCabinOrRoof(playerPos)) return true;
            Vector2 loc = playerPos - (Vector2)transform.position;
            float rx = (_texW * 0.5f * (_spriteScale / PPU)) + radius;
            float ry = (_texH * 0.5f * (_spriteScale / PPU)) + radius;
            return Mathf.Abs(loc.x) <= rx && Mathf.Abs(loc.y) <= ry;
        }

        [HideFromIl2Cpp]
        internal void ToggleRoofClimb()
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null) return;

            if (_playerOnRoof)
            {
                RestorePlayerFromRoof(player, GetRearLadderExitWorldPos());
                RvManager.ShowToast(RvL10n.L("已沿尾梯下至车旁地面", "已沿尾梯下至車旁地面", "Climbed down ladder to ground"));
                return;
            }

            if (_owner != null && !RvSecuritySystem.CanLocalPlayerAccess(_owner, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }

            if (player.liftingTerrainObject != null || player.isBuildingObject)
            {
                RvManager.ShowToast(RvL10n.L(
                    "请先放下或取消手中的家具建造，再爬上房车车顶！",
                    "請先放下或取消手中的家具建造，再爬上房車車頂！",
                    "Put down or cancel furniture placement before climbing onto the roof!"), true);
                return;
            }
            try
            {
                if (VoxelBuildTool._instance != null && VoxelBuildTool._instance.m_active)
                    VoxelBuildTool.Deactivate(true);
            }
            catch { }

            Vector2 px;
            if (_kind == RvKind.HeavyExpandable)
            {
                if (_facing == RvFacing.North) px = new Vector2(80f, 206f);
                else if (_facing == RvFacing.South) px = new Vector2(80f, 44f);
                else px = new Vector2(44f, 56f);
            }
            else
            {
                if (_facing == RvFacing.North) px = new Vector2(56f, 84f);
                else if (_facing == RvFacing.South) px = new Vector2(56f, 40f);
                else px = new Vector2(34f, 35f);
            }
            Vector2 deckEntry = (Vector2)transform.position + PxToLocal(px.x, px.y);
            EnterRoofDeck(player, deckEntry);
            string fKey = RvManager.GetInteractButtonName();
            RvManager.ShowToast(_kind == RvKind.HeavyExpandable
                ? RvL10n.L(
                    $"已登上重工领航者车顶狙击平台！（按 [{fKey}] 下梯，装了车顶太阳能或护栏会成为实体屏障）",
                    $"已登上重工領航者車頂狙擊平台！（按 [{fKey}] 下梯，裝了車頂太陽能或護欄會成為實體屏障）",
                    $"On Heavy Navigator Roof Deck! (Press [{fKey}] to climb down; solar/guardrail acts as solid cover)")
                : RvL10n.L(
                    $"已登上露营车顶观察位！（按 [{fKey}] 下梯）",
                    $"已登上露營車頂觀察位！（按 [{fKey}] 下梯）",
                    $"On Camper Roof Lookout! (Press [{fKey}] to climb down)"), true);
        }

        [HideFromIl2Cpp]
        private void SetIgnorePlayerWallCollisions(HumanCharacterController player, bool ignore)
        {
            if (player == null) return;
            try
            {
                if (ignore)
                {
                    _ignoredPlayerColliders.Clear();
                    var pCols = player.GetComponentsInChildren<Collider2D>(true);
                    if (pCols != null)
                    {
                        for (int i = 0; i < pCols.Length; i++)
                        {
                            if (pCols[i] != null) _ignoredPlayerColliders.Add(pCols[i]);
                        }
                    }
                }
                for (int i = 0; i < _ignoredPlayerColliders.Count; i++)
                {
                    var pc = _ignoredPlayerColliders[i];
                    if (pc == null) continue;
                    for (int j = 0; j < _allWallColliders.Count; j++)
                    {
                        var wc = _allWallColliders[j];
                        if (wc != null) Physics2D.IgnoreCollision(pc, wc, ignore);
                    }
                }
                if (!ignore) _ignoredPlayerColliders.Clear();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void EnterRoofDeck(HumanCharacterController player, Vector2 deckPos)
        {
            if (!_savedPlayerVisualState && player.behindFillSortingGroup != null)
            {
                _savedPlayerSortingLayerId = player.behindFillSortingGroup.sortingLayerID;
                _savedPlayerOrder = player.behindFillSortingGroup.sortingOrder;
                _savedPlayerVisualState = true;
            }

            SetIgnorePlayerWallCollisions(player, true);
            player.transform.position = new Vector3(deckPos.x, deckPos.y, player.transform.position.z);
            _playerOnRoof = true;
            _localPlayerInside = false;
            SyncRooftopUpgradeCollidersActive();
            ApplyRoofSorting(player, true);
        }

        [HideFromIl2Cpp]
        internal void RestorePlayerFromRoof(HumanCharacterController player, Vector2 groundPos)
        {
            _playerOnRoof = false;
            SyncRooftopUpgradeCollidersActive();
            if (player != null)
            {
                ApplyRoofSorting(player, false);
                SetIgnorePlayerWallCollisions(player, false);
                player.transform.position = new Vector3(groundPos.x, groundPos.y, player.transform.position.z);
            }
        }

        [HideFromIl2Cpp]
        private void KeepPlayerOnRoofDeck(HumanCharacterController player)
        {
            Vector2 a, b;
            if (_kind == RvKind.HeavyExpandable)
            {
                if (_facing == RvFacing.North) { a = PxToLocal(48f, 228f); b = PxToLocal(112f, 66f); }
                else if (_facing == RvFacing.South) { a = PxToLocal(48f, 178f); b = PxToLocal(112f, 22f); }
                else { a = PxToLocal(18f, 74f); b = PxToLocal(184f, 40f); }
            }
            else
            {
                if (_facing == RvFacing.North) { a = PxToLocal(25f, 165f); b = PxToLocal(87f, 66f); }
                else if (_facing == RvFacing.South) { a = PxToLocal(25f, 119f); b = PxToLocal(87f, 23f); }
                else { a = PxToLocal(16f, 51f); b = PxToLocal(128f, 14f); }
            }
            Vector2 minLoc = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            Vector2 maxLoc = new Vector2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

            Vector2 c = transform.position;
            Vector2 loc = (Vector2)player.transform.position - c;
            float cx = Mathf.Clamp(loc.x, minLoc.x, maxLoc.x);
            float cy = Mathf.Clamp(loc.y, minLoc.y, maxLoc.y);
            if (!Mathf.Approximately(cx, loc.x) || !Mathf.Approximately(cy, loc.y))
            {
                player.transform.position = new Vector3(c.x + cx, c.y + cy, player.transform.position.z);
            }
            ApplyRoofSorting(player, true);
        }

        [HideFromIl2Cpp]
        private void GetBodyOuterBoundsWorld(out float wMinX, out float wMaxX, out float wMinY, out float wMaxY)
        {
            float px0, px1, py0, py1;
            if (_kind == RvKind.LightCamper)
            {
                if (_facing == RvFacing.North) { px0 = 16f; px1 = 96f; py0 = 6f; py1 = 184f; }
                else if (_facing == RvFacing.South) { px0 = 16f; px1 = 96f; py0 = 12f; py1 = 186f; }
                else { px0 = 6f; px1 = 186f; py0 = 8f; py1 = 86f; }
            }
            else
            {
                if (_facing == RvFacing.North || _facing == RvFacing.South) { px0 = 13f; px1 = 147f; py0 = 8f; py1 = 250f; }
                else { px0 = 6f; px1 = 250f; py0 = 12f; py1 = 126f; }
            }
            Vector2 wCenter = transform.position;
            Vector2 a = wCenter + PxToLocal(px0, py0);
            Vector2 b = wCenter + PxToLocal(px1, py1);
            wMinX = Mathf.Min(a.x, b.x);
            wMaxX = Mathf.Max(a.x, b.x);
            wMinY = Mathf.Min(a.y, b.y);
            wMaxY = Mathf.Max(a.y, b.y);
        }

        [HideFromIl2Cpp]
        private bool IsCandidateSpotClearForCharacter(Vector2 cand, BasicCharacterController self)
        {
            if (IsRectOverlappingRvBody(cand, new Vector2(0.38f, 0.38f))) return false;
            try
            {
                var hits = Physics2D.OverlapCircleAll(cand, 0.32f, GameConfigs.characterBlockLayerMask);
                if (hits != null)
                {
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var c = hits[i];
                        if (c == null || c.isTrigger) continue;
                        if (self != null && (c.transform == self.transform || c.transform.IsChildOf(self.transform)))
                            continue;
                        return false;
                    }
                }
            }
            catch { }
            return true;
        }

        [HideFromIl2Cpp]
        internal bool PushCharacterOutOfFootprint(BasicCharacterController ch, bool preferDoorPos = false)
        {
            if (ch == null || ch.deadFlag) return false;
            var hc = ch.TryCast<HumanCharacterController>();
            if (hc != null && hc.isDriving) return false;

            Vector2 pos = ch.transform.position;
            bool insideOrOverlapping = IsPointInsideCabinOrRoof(pos) || IsRectOverlappingRvBody(pos, new Vector2(0.42f, 0.42f));
            if (!insideOrOverlapping && !preferDoorPos) return false;

            GetBodyOuterBoundsWorld(out float wMinX, out float wMaxX, out float wMinY, out float wMaxY);
            float margin = 0.78f;
            float farMargin = 1.60f;
            Vector2 doorPos = GetDoorOutsideWorldPos();
            Vector2 rearPos = GetRearLadderExitWorldPos();

            Vector2[] edgeNear =
            {
                new Vector2(wMinX - margin, Mathf.Clamp(pos.y, wMinY - 0.35f, wMaxY + 0.35f)),
                new Vector2(wMaxX + margin, Mathf.Clamp(pos.y, wMinY - 0.35f, wMaxY + 0.35f)),
                new Vector2(Mathf.Clamp(pos.x, wMinX - 0.35f, wMaxX + 0.35f), wMaxY + margin),
                new Vector2(Mathf.Clamp(pos.x, wMinX - 0.35f, wMaxX + 0.35f), wMinY - margin),
            };
            Array.Sort(edgeNear, (u, v) => Vector2.SqrMagnitude(u - pos).CompareTo(Vector2.SqrMagnitude(v - pos)));

            Vector2[] edgeFar =
            {
                new Vector2(wMinX - farMargin, Mathf.Clamp(pos.y, wMinY - 0.35f, wMaxY + 0.35f)),
                new Vector2(wMaxX + farMargin, Mathf.Clamp(pos.y, wMinY - 0.35f, wMaxY + 0.35f)),
                new Vector2(Mathf.Clamp(pos.x, wMinX - 0.35f, wMaxX + 0.35f), wMaxY + farMargin),
                new Vector2(Mathf.Clamp(pos.x, wMinX - 0.35f, wMaxX + 0.35f), wMinY - farMargin),
            };
            Array.Sort(edgeFar, (u, v) => Vector2.SqrMagnitude(u - pos).CompareTo(Vector2.SqrMagnitude(v - pos)));

            var cands = new List<Vector2>(10);
            if (preferDoorPos)
            {
                cands.Add(doorPos);
                for (int i = 0; i < edgeNear.Length; i++) cands.Add(edgeNear[i]);
            }
            else
            {
                for (int i = 0; i < edgeNear.Length; i++) cands.Add(edgeNear[i]);
                cands.Add(doorPos);
            }
            cands.Add(rearPos);
            for (int i = 0; i < edgeFar.Length; i++) cands.Add(edgeFar[i]);

            Vector2 chosen = doorPos;
            bool foundClear = false;
            for (int i = 0; i < cands.Count; i++)
            {
                if (IsCandidateSpotClearForCharacter(cands[i], ch))
                {
                    chosen = cands[i];
                    foundClear = true;
                    break;
                }
            }

            if (!foundClear && IsRectOverlappingRvBody(chosen, new Vector2(0.32f, 0.32f)))
            {
                chosen = edgeFar[0];
            }

            ch.transform.position = new Vector3(chosen.x, chosen.y, ch.transform.position.z);
            if (ch.m_rigidbody != null)
            {
                ch.m_rigidbody.velocity = Vector2.zero;
                ch.m_rigidbody.angularVelocity = 0f;
            }

            if (!foundClear && hc != null && hc.isPlayer)
            {
                try { PlayerUnstuck.Relocate(hc, 0.5f, false); } catch { }
                Vector2 afterReloc = hc.transform.position;
                if (IsPointInsideCabinOrRoof(afterReloc) || IsRectOverlappingRvBody(afterReloc, new Vector2(0.36f, 0.36f)))
                {
                    hc.transform.position = new Vector3(doorPos.x, doorPos.y, hc.transform.position.z);
                }
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal bool PushAllNearbyCharactersOut(HumanCharacterController localPlayer, bool localWasDriver)
        {
            bool localMoved = false;
            var seenPtrs = new HashSet<IntPtr>();

            if (localPlayer != null)
            {
                seenPtrs.Add(localPlayer.Pointer);
                localMoved = PushCharacterOutOfFootprint(localPlayer, localWasDriver);
            }

            try
            {
                var cols = Physics2D.OverlapBoxAll(transform.position, new Vector2(14f, 14f), 0f);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var c = cols[i];
                        if (c == null) continue;
                        var bc = c.GetComponentInParent<BasicCharacterController>();
                        if (bc == null || !seenPtrs.Add(bc.Pointer)) continue;
                        PushCharacterOutOfFootprint(bc, false);
                    }
                }
            }
            catch { }

            return localMoved;
        }

        [HideFromIl2Cpp]
        private void ApplyRoofSorting(HumanCharacterController player, bool onRoof)
        {
            if (player == null) return;
            try
            {
                if (player.behindFillSortingGroup != null && _savedPlayerVisualState)
                {
                    if (!onRoof) player.behindFillSortingGroup.sortingLayerID = _savedPlayerSortingLayerId;
                    player.behindFillSortingGroup.sortingOrder = onRoof ? 20 : _savedPlayerOrder;
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void SyncSgLayer(SortingGroup sg, int layer, int sortLayerId, int order, bool enabled)
        {
            if (sg == null) return;
            if (sg.gameObject.layer != layer) sg.gameObject.layer = layer;
            if (sg.enabled != enabled) sg.enabled = enabled;
            if (sg.sortingLayerID != sortLayerId) sg.sortingLayerID = sortLayerId;
            if (sg.sortingOrder != order) sg.sortingOrder = order;
        }

        [HideFromIl2Cpp]
        private static void SyncSrLayer(SpriteRenderer sr, int layer, int sortLayerId, int order)
        {
            if (sr == null) return;
            if (sr.gameObject.layer != layer) sr.gameObject.layer = layer;
            if (sr.sortingLayerID != sortLayerId) sr.sortingLayerID = sortLayerId;
            if (sr.sortingOrder != order) sr.sortingOrder = order;
        }

        [HideFromIl2Cpp]
        private void SyncSortingRelativeToPlayer(HumanCharacterController player)
        {
            if (_floorSr == null || _roofSr == null || player?.foot1SR == null) return;
            int pLayer = player.foot1SR.gameObject.layer;
            int pSortLayer = player.foot1SR.sortingLayerID;

            SyncSrLayer(_floorSr, pLayer, pSortLayer, -20);
            if (_terminalSr != null)
                SyncSrLayer(_terminalSr, pLayer, pSortLayer, -15);

            // Anchored FrontWall & Door group stays at world-space south wall footline Y with sortingOrder = 0
            // so mechs, players, zombies, and driving 3D vehicles naturally sort in front/behind by world Y.
            SyncSgLayer(_frontWallGroup, pLayer, pSortLayer, 0, true);
            SyncSrLayer(_frontWallSr, pLayer, pSortLayer, 0);
            SyncSrLayer(_doorSr, pLayer, pSortLayer, 1);
            SyncSrLayer(_armorSr, pLayer, pSortLayer, 2);
            SyncSrLayer(_shuttersSr, pLayer, pSortLayer, 3);
            if (_bullbarSr != null)
                SyncSrLayer(_bullbarSr, pLayer, pSortLayer, _facing == RvFacing.North ? -18 : 4);
            if (_spikesSr != null)
                SyncSrLayer(_spikesSr, pLayer, pSortLayer, _facing == RvFacing.North ? -17 : 5);

            if (_awningGroup != null)
            {
                SyncSgLayer(_awningGroup, pLayer, pSortLayer, 0, true);
                SyncSrLayer(_awningSr, pLayer, pSortLayer, 0);
            }

            if (_playerOnRoof)
            {
                // On rooftop: disable _roofGroup isolation so player (order 20) sorts directly between roof & railings/solar
                float pRelY = player.transform.position.y - transform.position.y;
                SyncSgLayer(_roofGroup, pLayer, pSortLayer, 0, false);
                SyncSrLayer(_roofSr, pLayer, pSortLayer, 10);
                SyncSrLayer(_roofRailBackSr, pLayer, pSortLayer, 14);
                SyncSrLayer(_roofSolarSr, pLayer, pSortLayer, (pRelY > _solarYSortLocal) ? 24 : 16);
                SyncSrLayer(_roofRailFrontSr, pLayer, pSortLayer, 28);
            }
            else
            {
                // Grounded: keep entire roof stack inside anchored _roofGroup at sortingOrder = 0
                SyncSgLayer(_roofGroup, pLayer, pSortLayer, 0, true);
                SyncSrLayer(_roofSr, pLayer, pSortLayer, 2);
                SyncSrLayer(_roofRailBackSr, pLayer, pSortLayer, 3);
                SyncSrLayer(_roofSolarSr, pLayer, pSortLayer, 4);
                SyncSrLayer(_roofRailFrontSr, pLayer, pSortLayer, 5);
            }
        }
    }
}
