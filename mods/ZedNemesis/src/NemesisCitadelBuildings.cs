using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    internal static class NemesisCitadelBuildings
    {
        private sealed class BuildingRuntime
        {
            public IronCitadelSite Site;
            public PlacedBuildingSpec Spec;
            public string Key;
            public Vector2 WorldCenter;
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;
            public float DoorWorldX;
            public float DoorWorldY;
            public float DoorHalfW;

            public GameObject Root;
            public SpriteRenderer FloorSr;
            public SortingGroup FrontWallGroup;
            public SpriteRenderer FrontWallSr;
            public SpriteRenderer DoorSr;
            public SortingGroup RoofGroup;
            public SpriteRenderer RoofSr;
            public GameObject InteriorLightGo;
            public Light2D InteriorLight;
            public NemesisAssets.CitadelBuildingSpriteSet Sprites;

            public BoxCollider2D DoorCollider;
            public int DoorColliderId;
            public BoxCollider2D DoorOccCollider;
            public int DoorOccColliderId;
            public readonly List<int> StaticWallColliderIds = new List<int>(32);
            public readonly List<SortingGroup> PartitionGroups = new List<SortingGroup>(16);
            public readonly List<SpriteRenderer> PartitionSrs = new List<SpriteRenderer>(48);
            public readonly List<SpriteRenderer> PartitionCapSrs = new List<SpriteRenderer>(16);
            public readonly List<SpriteRenderer> PartitionFloorSrs = new List<SpriteRenderer>(16);

            public GameObject DoorInteractGo;
            public InteractObjectData DoorInteractData;
            public InteractData DoorInteractEntry;
            public InteractManager.InteractDelegate DoorDelegate;
            public bool DoorInteractAdded;

            public bool DoorOpen;
            public bool PlayerOpenedDoor;
            public float AutoOpenTimer;
            public float RoofAlpha = 1f;
            public float FrontWallAlpha = 1f;
            public float NorthFallbackAlpha = 1f;
            public bool UsingHoleMat;
            public bool HoleActive;
            public bool PlayerInside;
        }

        private static readonly Dictionary<string, BuildingRuntime> ByKey = new Dictionary<string, BuildingRuntime>(64);
        private static readonly Dictionary<int, BuildingRuntime> ByColliderId = new Dictionary<int, BuildingRuntime>(768);
        private static readonly List<BuildingRuntime> ActiveList = new List<BuildingRuntime>(64);

        private static int _cachedWallLayer = -1;
        private static int _cachedOccLayer = -1;
        private static int _cachedDoorLayer = -1;
        private static int _cachedSurfaceObjectLayer = -1;
        private static Material _cachedHoleMat;
        private static bool _holeMatSearched;
        private static float _syncTimer;
        private static float _aiDoorTimer;

        internal static bool IsBuildingWallCollider(Collider2D col)
        {
            return col != null && IsBuildingWallCollider(col.GetInstanceID());
        }

        internal static bool IsBuildingWallCollider(int colliderInstanceId)
        {
            if (colliderInstanceId == 0) return false;
            if (NemesisVoxelFortressBuilder.IsVoxelApertureCollider(colliderInstanceId)) return true;
            if (!ByColliderId.TryGetValue(colliderInstanceId, out var rt) || rt == null) return false;
            if (colliderInstanceId == rt.DoorColliderId || colliderInstanceId == rt.DoorOccColliderId)
            {
                return !rt.DoorOpen && rt.DoorCollider != null && rt.DoorCollider.enabled;
            }
            return rt.Root != null && rt.Root.activeSelf;
        }

        private static BuildingRuntime FindBuildingContainingPoint(Vector2 worldPos)
        {
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Root == null || !rt.Root.activeSelf) continue;
                if (worldPos.x >= rt.MinX + 0.12f && worldPos.x <= rt.MaxX - 0.12f &&
                    worldPos.y >= rt.MinY + 0.10f && worldPos.y <= rt.MaxY - 0.15f)
                {
                    return rt;
                }
            }
            return null;
        }

        internal static bool IsPointInsideAnyClosedBuilding(Vector2 worldPos)
        {
            var rt = FindBuildingContainingPoint(worldPos);
            return rt != null && !rt.DoorOpen;
        }

        internal static bool AreSeparatedByClosedBuilding(Vector2 a, Vector2 b)
        {
            var bA = FindBuildingContainingPoint(a);
            var bB = FindBuildingContainingPoint(b);
            if (bA == null && bB == null) return false;
            if (bA == bB) return false;
            if ((bA != null && !bA.DoorOpen) || (bB != null && !bB.DoorOpen)) return true;
            return !NemesisCombatEffects.HasLineOfSight(a, b);
        }

        internal static void ClearAll()
        {
            NemesisVoxelFortressBuilder.ClearAll();
            NemesisInteriorDevices.ClearAll();
            var im = InteractManager.instance;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null) continue;
                try
                {
                    if (rt.UsingHoleMat && rt.HoleActive)
                    {
                        ApplyNorthHole(rt, false);
                    }
                    if (im != null && rt.DoorInteractAdded && rt.DoorInteractGo != null)
                    {
                        try { im.RemoveInteract(rt.DoorInteractGo); } catch { }
                    }
                    rt.DoorInteractAdded = false;
                    if (rt.Root != null)
                    {
                        UnityEngine.Object.Destroy(rt.Root);
                    }
                }
                catch { }
            }
            ActiveList.Clear();
            ByKey.Clear();
            ByColliderId.Clear();
            _cachedWallLayer = -1;
            _cachedOccLayer = -1;
            _cachedDoorLayer = -1;
            _cachedSurfaceObjectLayer = -1;
            _cachedHoleMat = null;
            _holeMatSearched = false;
            _syncTimer = 0f;
            _aiDoorTimer = 0f;
        }

        internal static void HideAll()
        {
            var im = InteractManager.instance;
            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null) continue;
                if (im != null && rt.DoorInteractAdded && rt.DoorInteractGo != null)
                {
                    try { im.RemoveInteract(rt.DoorInteractGo); } catch { }
                    rt.DoorInteractAdded = false;
                }
                if (rt.Root != null && rt.Root.activeSelf)
                {
                    rt.Root.SetActive(false);
                }
                if (rt.Spec != null && rt.Spec.IsVoxelFortress)
                {
                    NemesisVoxelFortressBuilder.SetBuildingVisible(rt.Key, false);
                }
                NemesisInteriorDevices.SetBuildingVisible(rt.Key, false);
            }
        }

        internal static void Tick(float dt, Vector2 playerPos)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
            {
                HideAll();
                return;
            }

            _syncTimer -= dt;
            if (_syncTimer <= 0f)
            {
                _syncTimer = 0.25f;
                SyncBuildingsNearPlayer(playerPos);
            }

            _aiDoorTimer -= dt;
            bool checkAiDoors = _aiDoorTimer <= 0f;
            if (checkAiDoors) _aiDoorTimer = 0.35f;

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var im = InteractManager.instance;
            float udt = Time.unscaledDeltaTime > 0f ? Time.unscaledDeltaTime : dt;

            for (int i = 0; i < ActiveList.Count; i++)
            {
                var rt = ActiveList[i];
                if (rt == null || rt.Root == null || !rt.Root.activeSelf) continue;
                if (rt.Spec != null && rt.Spec.IsVoxelFortress)
                {
                    if (rt.InteriorLightGo != null)
                    {
                        bool wantVoxelLight = rt.Site != null && !rt.Site.PowerCut &&
                            playerPos.x >= rt.MinX && playerPos.x <= rt.MaxX &&
                            playerPos.y >= rt.MinY && playerPos.y <= rt.MaxY &&
                            (player == null || player.standVz < 11);
                        if (rt.InteriorLightGo.activeSelf != wantVoxelLight)
                        {
                            rt.InteriorLightGo.SetActive(wantVoxelLight);
                            if (wantVoxelLight) NemesisCitadelRuntime.RebuildLight2DGeometry(rt.InteriorLight);
                        }
                    }
                    continue;
                }

                UpdateBuildingVisuals(rt, udt, playerPos, player);
                UpdateDoorInteraction(rt, playerPos, im);
                if (checkAiDoors) UpdateAiAutoDoor(rt, 0.35f);
            }

            NemesisInteriorDevices.Tick(dt, playerPos, gc, player, im);
        }

        private static void SyncBuildingsNearPlayer(Vector2 pPos)
        {
            if (!NemesisAssets.IsLoaded && !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory))
            {
                NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            }

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var im = InteractManager.instance;

            var player = GameController.instance?.playerCharacter;
            int renderLayer = 0;
            int sortLayerId = 0;
            if (player?.foot1SR != null)
            {
                renderLayer = player.foot1SR.gameObject.layer;
                sortLayerId = player.foot1SR.sortingLayerID;
            }
            else
            {
                NemesisRenderHelper.ResolveFxLayerAndSorting(out renderLayer, out sortLayerId, out _);
            }

            for (int sIdx = 0; sIdx < NemesisIronCitadel.CurrentSites.Count; sIdx++)
            {
                var site = NemesisIronCitadel.CurrentSites[sIdx];
                if (site == null || site.AbortedByPlayerBase) continue;

                float maxDist = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 140f : 96f;
                bool inRange = Vector2.Distance(pPos, site.GetWorldCenter()) <= maxDist;
                var layout = site.EnsureLayout(cw, ch);
                if (layout == null || layout.Buildings == null) continue;

                Vector2 oMin = site.GetOriginWorldMin(cw, ch);
                for (int bIdx = 0; bIdx < layout.Buildings.Count; bIdx++)
                {
                    var spec = layout.Buildings[bIdx];
                    if (spec == null) continue;
                    string key = site.SiteId + "::" + (string.IsNullOrEmpty(spec.BuildingId) ? ("b_" + bIdx) : spec.BuildingId);

                    if (!inRange)
                    {
                        if (ByKey.TryGetValue(key, out var hidden) && hidden != null)
                        {
                            if (im != null && hidden.DoorInteractAdded && hidden.DoorInteractGo != null)
                            {
                                try { im.RemoveInteract(hidden.DoorInteractGo); } catch { }
                                hidden.DoorInteractAdded = false;
                            }
                            if (hidden.HoleActive && hidden.UsingHoleMat)
                            {
                                hidden.HoleActive = false;
                                ApplyNorthHole(hidden, false);
                            }
                            if (hidden.Root != null && hidden.Root.activeSelf)
                                hidden.Root.SetActive(false);
                            if (hidden.Spec != null && hidden.Spec.IsVoxelFortress)
                                NemesisVoxelFortressBuilder.SetBuildingVisible(hidden.Key, false);
                            NemesisInteriorDevices.SetBuildingVisible(hidden.Key, false);
                        }
                        continue;
                    }

                    if (!ByKey.TryGetValue(key, out var rt) || rt == null || rt.Root == null)
                    {
                        rt = CreateBuildingRuntime(site, spec, key, oMin, renderLayer, sortLayerId, player);
                    }
                    if (rt == null || rt.Root == null) continue;

                    if (!rt.Root.activeSelf) rt.Root.SetActive(true);
                    if (rt.Spec != null && rt.Spec.IsVoxelFortress)
                        NemesisVoxelFortressBuilder.SetBuildingVisible(rt.Key, true);
                    else
                        SyncRendererLayers(rt, renderLayer, sortLayerId);
                    NemesisInteriorDevices.SetBuildingVisible(rt.Key, true);
                    NemesisInteriorDevices.SyncLayers(rt.Key, renderLayer, sortLayerId);
                }
            }
        }

        private static BuildingRuntime CreateBuildingRuntime(
            IronCitadelSite site, PlacedBuildingSpec spec, string key, Vector2 oMin,
            int renderLayer, int sortLayerId, HumanCharacterController player)
        {
            if (spec.IsVoxelFortress)
            {
                float vMinX = oMin.x + spec.X;
                float vMinY = oMin.y + spec.Y;
                float vCx = vMinX + spec.W * 0.5f;
                float vCy = vMinY + spec.H * 0.5f;

                var vRoot = new GameObject("NemesisVoxelBldg_" + site.SiteId + "_" + spec.VoxelBlueprintTag + "_" + spec.X + "_" + spec.Y);
                vRoot.hideFlags = HideFlags.HideAndDontSave;
                vRoot.transform.position = new Vector3(vCx, vCy, 0f);

                var vrt = new BuildingRuntime
                {
                    Site = site,
                    Spec = spec,
                    Key = key,
                    WorldCenter = new Vector2(vCx, vCy),
                    MinX = vMinX,
                    MaxX = vMinX + spec.W,
                    MinY = vMinY,
                    MaxY = vMinY + spec.H,
                    DoorWorldX = vMinX + (spec.DoorAnchor.X - spec.X),
                    DoorWorldY = vMinY,
                    DoorHalfW = Math.Max(1, spec.DoorWidthTiles) * 0.5f,
                    Root = vRoot,
                };

                BuildInteriorLight(vrt, spec, player);
                NemesisVoxelFortressBuilder.EnsureRuntimeForBuilding(vrt.Key, site, spec, vrt.Root.transform, renderLayer, sortLayerId);
                NemesisInteriorDevices.AttachToBuilding(
                    vrt.Key, site, spec, vrt.Root.transform, vrt.WorldCenter, renderLayer, sortLayerId, ResolveSurfaceObjectLayer());

                ByKey[key] = vrt;
                ActiveList.Add(vrt);
                return vrt;
            }

            var sprites = NemesisAssets.GetOrBuildModularBuildingSprites(spec);
            if (sprites == null)
                return null;

            float minX = oMin.x + spec.X;
            float maxX = minX + spec.W;
            float minY = oMin.y + spec.Y;
            float maxY = minY + spec.H;
            float cx = minX + spec.W * 0.5f;
            float cy = minY + spec.H * 0.5f;
            int doorTiles = Math.Max(2, spec.DoorWidthTiles);

            var root = new GameObject("NemesisBuilding_" + site.SiteId + "_" + spec.RoleTag + "_" + spec.X + "_" + spec.Y);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.transform.position = new Vector3(cx, cy, 0f);

            var rt = new BuildingRuntime
            {
                Site = site,
                Spec = spec,
                Key = key,
                WorldCenter = new Vector2(cx, cy),
                MinX = minX,
                MaxX = maxX,
                MinY = minY,
                MaxY = maxY,
                DoorWorldX = cx,
                DoorWorldY = minY + 0.28f,
                DoorHalfW = doorTiles * 0.5f,
                Root = root,
                Sprites = sprites,
            };

            // Layer 1: Interior floor & back/side walls below characters & vanilla interior furniture
            rt.FloorSr = MakeChildSr("Floor", root.transform, Vector3.zero, sprites.Interior, renderLayer, sortLayerId, -20);

            // Layer 2: South front wall + door leaf inside SortingGroup anchored at south wall footline
            float frontAnchorLocalY = -spec.H * 0.5f + 0.14f;
            rt.FrontWallGroup = MakeAnchoredGroup("FrontWallGroup", root.transform, frontAnchorLocalY, renderLayer, sortLayerId, 0);
            rt.FrontWallSr = MakeChildSr("FrontWall", rt.FrontWallGroup.transform, new Vector3(0f, -frontAnchorLocalY, 0f), sprites.FrontWall, renderLayer, sortLayerId, 0);
            rt.DoorSr = MakeChildSr("DoorLeaf", rt.FrontWallGroup.transform, new Vector3(0f, -frontAnchorLocalY, 0f), sprites.DoorClosed, renderLayer, sortLayerId, 1);

            // Layer 3: Roof deck inside SortingGroup anchored just south of FrontWall
            float roofAnchorLocalY = frontAnchorLocalY - 0.04f;
            rt.RoofGroup = MakeAnchoredGroup("RoofGroup", root.transform, roofAnchorLocalY, renderLayer, sortLayerId, 0);
            rt.RoofSr = MakeChildSr("Roof", rt.RoofGroup.transform, new Vector3(0f, -roofAnchorLocalY, 0f), sprites.Roof, renderLayer, sortLayerId, 2);

            // CircleTransparencyHole material so players walking north of roof are clearly visible
            Material holeMat = ResolveHoleMaterial();
            if (holeMat != null)
            {
                rt.UsingHoleMat = true;
                if (rt.FrontWallSr != null) rt.FrontWallSr.sharedMaterial = holeMat;
                if (rt.DoorSr != null) rt.DoorSr.sharedMaterial = holeMat;
                if (rt.RoofSr != null) rt.RoofSr.sharedMaterial = holeMat;
                ApplyNorthHole(rt, false);
            }

            // Build solid perimeter wall & toggleable door colliders
            BuildColliders(rt, spec, doorTiles);

            // Build interior partition walls with doorways (2.5D SortingGroup + live bullet/sight/zombie colliders)
            BuildInteriorPartitions(rt, spec, renderLayer, sortLayerId);

            // Build interior tactical Light2D
            BuildInteriorLight(rt, spec, player);

            // Build air-offset [F] door interaction anchor
            BuildDoorInteract(rt);

            // Attach furnished interior props, laser tripwires & 9 interactive tactical devices
            NemesisInteriorDevices.AttachToBuilding(
                rt.Key, site, spec, rt.Root.transform, rt.WorldCenter, renderLayer, sortLayerId, ResolveSurfaceObjectLayer());

            ByKey[key] = rt;
            ActiveList.Add(rt);
            return rt;
        }

        private static void BuildInteriorPartitions(
            BuildingRuntime rt, PlacedBuildingSpec spec, int renderLayer, int sortLayerId)
        {
            if (rt == null || spec == null || spec.InteriorWalls == null || spec.InteriorWalls.Count == 0)
                return;

            int wallLayer = ResolveBuildingWallLayer();
            int occLayer = ResolveBuildingOccLayer(wallLayer);
            float hw = spec.W * 0.5f;
            float hh = spec.H * 0.5f;

            void AddPartCollider(string name, float lx, float ly, float sx, float sy)
            {
                void SpawnBox(string goName, int layer)
                {
                    var cGo = new GameObject(goName);
                    cGo.hideFlags = HideFlags.HideAndDontSave;
                    cGo.layer = layer;
                    cGo.transform.SetParent(rt.Root.transform, false);
                    cGo.transform.localPosition = new Vector3(lx, ly, 0f);
                    var col = cGo.AddComponent<BoxCollider2D>();
                    col.size = new Vector2(sx, sy);
                    col.isTrigger = false;
                    int id = col.GetInstanceID();
                    rt.StaticWallColliderIds.Add(id);
                    ByColliderId[id] = rt;
                }
                SpawnBox(name, wallLayer);
                if (occLayer >= 0 && occLayer != wallLayer)
                    SpawnBox(name + "_Occ", occLayer);
            }

            bool EndsAtHorizontalWall(int vx, int endTileY)
            {
                for (int hIdx = 0; hIdx < spec.InteriorWalls.Count; hIdx++)
                {
                    var hwWall = spec.InteriorWalls[hIdx];
                    if (hwWall != null && hwWall.Horizontal && hwWall.StartY == endTileY &&
                        vx >= hwWall.StartX && vx < hwWall.StartX + hwWall.SpanTiles)
                    {
                        return true;
                    }
                }
                return false;
            }

            for (int i = 0; i < spec.InteriorWalls.Count; i++)
            {
                var iw = spec.InteriorWalls[i];
                if (iw == null || iw.SpanTiles <= 0) continue;

                if (iw.Horizontal)
                {
                    float footY = iw.StartY - hh;
                    var sg = MakeAnchoredGroup($"PartH_{i}", rt.Root.transform, footY, renderLayer, sortLayerId, 0);
                    rt.PartitionGroups.Add(sg);

                    int segStart = -1;
                    int x = 0;
                    while (x < iw.SpanTiles)
                    {
                        if (x == iw.DoorAtOffset)
                        {
                            if (segStart >= 0)
                            {
                                int len = x - segStart;
                                float cx = (iw.StartX + segStart + len * 0.5f) - hw;
                                AddPartCollider($"Col_PartH_{i}_{segStart}", cx, footY + 0.18f, len, 0.36f);
                                segStart = -1;
                            }
                            if (NemesisAssets.InnerDoorHSprite != null)
                            {
                                float dxPos = (iw.StartX + x + 1.0f) - hw;
                                var dSr = MakeChildSr($"PartDoorH_{i}_{x}", sg.transform, new Vector3(dxPos, 0f, 0f),
                                    NemesisAssets.InnerDoorHSprite, renderLayer, sortLayerId, 0);
                                rt.PartitionSrs.Add(dSr);
                            }
                            x += 2;
                        }
                        else
                        {
                            if (segStart < 0) segStart = x;
                            if (NemesisAssets.InnerWallHSprite != null)
                            {
                                float wxPos = (iw.StartX + x + 0.5f) - hw;
                                var wSr = MakeChildSr($"PartSegH_{i}_{x}", sg.transform, new Vector3(wxPos, 0f, 0f),
                                    NemesisAssets.InnerWallHSprite, renderLayer, sortLayerId, 0);
                                rt.PartitionSrs.Add(wSr);
                            }
                            x++;
                        }
                    }
                    if (segStart >= 0)
                    {
                        int len = iw.SpanTiles - segStart;
                        float cx = (iw.StartX + segStart + len * 0.5f) - hw;
                        AddPartCollider($"Col_PartH_{i}_{segStart}", cx, footY + 0.18f, len, 0.36f);
                    }
                }
                else
                {
                    float colX = iw.StartX - hw + 0.5f;
                    var segs = new List<(int startY, int endY)>(4);
                    int segStartOff = -1;
                    int y = 0;
                    while (y < iw.SpanTiles)
                    {
                        if (y == iw.DoorAtOffset)
                        {
                            if (segStartOff >= 0)
                            {
                                segs.Add((iw.StartY + segStartOff, iw.StartY + y));
                                segStartOff = -1;
                            }
                            if (NemesisAssets.InnerDoorVSprite != null)
                            {
                                float floorDoorY = iw.StartY + y - hh;
                                var dSr = MakeChildSr($"PartDoorV_{i}_{y}", rt.Root.transform, new Vector3(colX, floorDoorY, 0f),
                                    NemesisAssets.InnerDoorVSprite, renderLayer, sortLayerId, -15);
                                rt.PartitionFloorSrs.Add(dSr);
                            }
                            y += 2;
                        }
                        else
                        {
                            if (segStartOff < 0) segStartOff = y;
                            y++;
                        }
                    }
                    if (segStartOff >= 0)
                    {
                        segs.Add((iw.StartY + segStartOff, iw.StartY + iw.SpanTiles));
                    }

                    for (int sIdx = 0; sIdx < segs.Count; sIdx++)
                    {
                        int segStart = segs[sIdx].startY;
                        int segEnd = segs[sIdx].endY;
                        int colLen = segEnd - segStart;
                        float colCy = (segStart + colLen * 0.5f) - hh;
                        AddPartCollider($"Col_PartV_{i}_{segStart}", colX, colCy, 0.30f, colLen);

                        int visTop = segEnd;
                        if (visTop >= spec.H - 2)
                        {
                            visTop = spec.H;
                        }
                        else if (EndsAtHorizontalWall(iw.StartX, segEnd))
                        {
                            visTop = Math.Min(spec.H, segEnd + 2);
                        }

                        bool southExposed = segStart > 1 && (visTop - segStart) >= 2 && NemesisAssets.InnerWallVCapSprite != null;
                        int spineStart = segStart;
                        if (southExposed)
                        {
                            float capFootY = segStart - hh;
                            var cSg = MakeAnchoredGroup($"PartVCapSG_{i}_{segStart}", rt.Root.transform, capFootY, renderLayer, sortLayerId, 0);
                            rt.PartitionGroups.Add(cSg);
                            var cSr = MakeChildSr($"PartVCap_{i}_{segStart}", cSg.transform, new Vector3(colX, 0f, 0f),
                                NemesisAssets.InnerWallVCapSprite, renderLayer, sortLayerId, 1);
                            rt.PartitionCapSrs.Add(cSr);
                            spineStart = segStart + 2;
                        }

                        if (NemesisAssets.InnerWallVSprite != null)
                        {
                            for (int ty = spineStart; ty < visTop; ty++)
                            {
                                float footSegY = ty - hh;
                                var vSg = MakeAnchoredGroup($"PartVSG_{i}_{ty}", rt.Root.transform, footSegY, renderLayer, sortLayerId, 0);
                                rt.PartitionGroups.Add(vSg);
                                var vSr = MakeChildSr($"PartSegV_{i}_{ty}", vSg.transform, new Vector3(colX, 0f, 0f),
                                    NemesisAssets.InnerWallVSprite, renderLayer, sortLayerId, 0);
                                rt.PartitionSrs.Add(vSr);
                            }
                        }
                    }
                }
            }
        }

        private static void BuildColliders(BuildingRuntime rt, PlacedBuildingSpec spec, int doorTiles)
        {
            int wallLayer = ResolveBuildingWallLayer();
            int occLayer = ResolveBuildingOccLayer(wallLayer);
            int doorLayer = ResolveDoorLayer(wallLayer);
            float hw = spec.W * 0.5f;
            float hh = spec.H * 0.5f;

            void AddWallBoxPair(string name, float localX, float localY, float sizeX, float sizeY)
            {
                void SpawnBox(string goName, int layer)
                {
                    var go = new GameObject(goName);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.layer = layer;
                    go.transform.SetParent(rt.Root.transform, false);
                    go.transform.localPosition = new Vector3(localX, localY, 0f);
                    var col = go.AddComponent<BoxCollider2D>();
                    col.size = new Vector2(sizeX, sizeY);
                    col.isTrigger = false;
                    int id = col.GetInstanceID();
                    rt.StaticWallColliderIds.Add(id);
                    ByColliderId[id] = rt;
                }
                SpawnBox(name, wallLayer);
                if (occLayer >= 0 && occLayer != wallLayer)
                    SpawnBox(name + "_Occ", occLayer);
            }

            // North wall (0.95m thick matching full-height 64px interior back wall)
            AddWallBoxPair("Col_North", 0f, hh - 0.475f, spec.W, 0.95f);
            // West & East walls (0.46m thick matching wall caps)
            AddWallBoxPair("Col_West", -hw + 0.23f, 0f, 0.46f, spec.H);
            AddWallBoxPair("Col_East", hw - 0.23f, 0f, 0.46f, spec.H);

            // South wall split around center portal opening (with tiny clearance so character fits smoothly)
            float doorHalf = Mathf.Max(0.75f, doorTiles * 0.5f - 0.14f);
            float southSegW = Mathf.Max(0.4f, hw - doorHalf);
            float southY = -hh + 0.28f;
            AddWallBoxPair("Col_SouthLeft", -hw + southSegW * 0.5f, southY, southSegW, 0.56f);
            AddWallBoxPair("Col_SouthRight", hw - southSegW * 0.5f, southY, southSegW, 0.56f);

            // Toggleable Door collider in center opening (+ shadow BuildingOcc collider synced with DoorOpen)
            var doorGo = new GameObject("Col_Door");
            doorGo.hideFlags = HideFlags.HideAndDontSave;
            doorGo.layer = doorLayer;
            doorGo.transform.SetParent(rt.Root.transform, false);
            doorGo.transform.localPosition = new Vector3(0f, southY, 0f);
            var dCol = doorGo.AddComponent<BoxCollider2D>();
            dCol.size = new Vector2(doorHalf * 2f + 0.12f, 0.50f);
            dCol.isTrigger = false;
            dCol.enabled = !rt.DoorOpen;
            rt.DoorCollider = dCol;
            rt.DoorColliderId = dCol.GetInstanceID();
            ByColliderId[rt.DoorColliderId] = rt;

            if (occLayer >= 0 && occLayer != doorLayer)
            {
                var dOccGo = new GameObject("Col_Door_Occ");
                dOccGo.hideFlags = HideFlags.HideAndDontSave;
                dOccGo.layer = occLayer;
                dOccGo.transform.SetParent(rt.Root.transform, false);
                dOccGo.transform.localPosition = new Vector3(0f, southY, 0f);
                var dOcc = dOccGo.AddComponent<BoxCollider2D>();
                dOcc.size = new Vector2(doorHalf * 2f + 0.12f, 0.50f);
                dOcc.isTrigger = false;
                dOcc.enabled = !rt.DoorOpen;
                rt.DoorOccCollider = dOcc;
                rt.DoorOccColliderId = dOcc.GetInstanceID();
                ByColliderId[rt.DoorOccColliderId] = rt;
            }
        }

        private static void BuildInteriorLight(BuildingRuntime rt, PlacedBuildingSpec spec, HumanCharacterController player)
        {
            try
            {
                var (lGo, lt) = NemesisCitadelRuntime.CreateSafeClonedPointLight2D(rt.Root.transform, "InteriorLight");
                if (lGo == null || lt == null) return;
                lGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                lt.lightType = Light2D.LightType.Point;
                lt.pointLightInnerRadius = 1.6f;
                lt.pointLightOuterRadius = spec.IsVoxelFortress
                    ? Mathf.Clamp(Mathf.Min(spec.W, spec.H) * 0.42f, 3.8f, 6.2f)
                    : Mathf.Clamp(Mathf.Max(spec.W, spec.H) * 0.58f, 4.5f, 9.5f);
                lt.falloffIntensity = spec.IsVoxelFortress ? 0.68f : 0.55f;
                lt.intensity = spec.IsVoxelFortress ? 0.52f : 0.62f;
                lt.color = spec.RoleTag == "MedPost"
                    ? new Color(0.90f, 0.96f, 1.0f, 1f)
                    : spec.RoleTag == "IntelCenter"
                        ? new Color(0.78f, 0.94f, 1.0f, 1f)
                        : spec.RoleTag == "ArmoryVault"
                            ? new Color(1.0f, 0.84f, 0.62f, 1f)
                            : new Color(0.96f, 0.88f, 0.72f, 1f);
                lt.enabled = true;
                NemesisCitadelRuntime.RebuildLight2DGeometry(lt);

                lGo.SetActive(false);
                rt.InteriorLightGo = lGo;
                rt.InteriorLight = lt;
            }
            catch { }
        }

        private static void BuildDoorInteract(BuildingRuntime rt)
        {
            var go = new GameObject("DoorInteractAnchor");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(rt.Root.transform, false);
            go.transform.position = new Vector3(rt.DoorWorldX, rt.DoorWorldY - 0.65f, 0f);
            rt.DoorInteractGo = go;

            string btnName = NemesisFactionDiplomacy.GetInteractButtonName();
            rt.DoorDelegate = (Action<Il2CppSystem.Object>)(_ => OnDoorInteract(rt));

            var entry = new InteractData();
            entry.interactStr = $"打开 {rt.Spec.LabelCn} 大门";
            entry.interactButtonName = btnName;
            entry.holdingTime = 0f;
            entry.interactObjectTemp = go;
            entry.interactAction = rt.DoorDelegate;
            rt.DoorInteractEntry = entry;

            var iod = new InteractObjectData();
            iod.interactObject = go;
            iod.interactType = InteractType.TerrainObject;
            iod.interactRange = 2.6f;
            iod.mouseInteractRange = 2.6f;
            iod.maxPlayerInteractRange = 2.8f;
            iod.inSightInteractFlag = false;
            iod.beatsCorpse = true;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
            iod.interactDataList.Add(entry);
            rt.DoorInteractData = iod;
        }

        private static void OnDoorInteract(BuildingRuntime rt)
        {
            if (rt == null || rt.Root == null) return;
            SetDoorState(rt, !rt.DoorOpen, byPlayer: true, playAudio: true);
        }

        private static void SetDoorState(BuildingRuntime rt, bool open, bool byPlayer, bool playAudio)
        {
            if (rt == null) return;
            rt.DoorOpen = open;
            if (byPlayer)
            {
                rt.PlayerOpenedDoor = open;
                rt.AutoOpenTimer = 0f;
            }
            if (rt.DoorCollider != null) rt.DoorCollider.enabled = !open;
            if (rt.DoorOccCollider != null) rt.DoorOccCollider.enabled = !open;
            if (rt.DoorSr != null && rt.Sprites != null)
            {
                rt.DoorSr.sprite = open ? rt.Sprites.DoorOpen : rt.Sprites.DoorClosed;
            }
            if (playAudio)
            {
                NemesisAudioSynth.PlayAt(
                    NemesisAudioSynth.ClipShieldRicochet,
                    new Vector2(rt.DoorWorldX, rt.DoorWorldY),
                    0.28f);
            }
        }

        private static void UpdateBuildingVisuals(
            BuildingRuntime rt, float dt, Vector2 pPos, HumanCharacterController player)
        {
            bool onRoof = false;
            bool inside = !onRoof &&
                pPos.x >= rt.MinX + 0.42f && pPos.x <= rt.MaxX - 0.42f &&
                pPos.y >= rt.MinY + 0.14f && pPos.y <= rt.MaxY - 0.34f;
            rt.PlayerInside = inside;

            int northExtra = Mathf.Max(2, rt.Spec.RoofNorthExtra);
            bool behindNorth = !inside &&
                pPos.x >= rt.MinX - 0.60f && pPos.x <= rt.MaxX + 0.60f &&
                pPos.y >= rt.MaxY - 0.25f && pPos.y <= rt.MaxY + northExtra + 0.90f;

            if (rt.UsingHoleMat)
            {
                if (behindNorth != rt.HoleActive)
                {
                    rt.HoleActive = behindNorth;
                    ApplyNorthHole(rt, behindNorth);
                }
                float targetAlpha = inside ? 0f : 1f;
                if (!Mathf.Approximately(rt.RoofAlpha, targetAlpha))
                {
                    rt.RoofAlpha = Mathf.MoveTowards(rt.RoofAlpha, targetAlpha, dt * 8.5f);
                    if (rt.RoofSr != null)
                    {
                        var c = rt.RoofSr.color;
                        c.a = rt.RoofAlpha;
                        rt.RoofSr.color = c;
                    }
                }
            }
            else
            {
                float targetNorth = behindNorth ? 0.38f : 1f;
                if (!Mathf.Approximately(rt.NorthFallbackAlpha, targetNorth))
                    rt.NorthFallbackAlpha = Mathf.MoveTowards(rt.NorthFallbackAlpha, targetNorth, dt * 8.5f);

                float targetRoof = inside ? 0f : 1f;
                if (!Mathf.Approximately(rt.RoofAlpha, targetRoof))
                    rt.RoofAlpha = Mathf.MoveTowards(rt.RoofAlpha, targetRoof, dt * 8.5f);

                float finalRoofAlpha = inside ? rt.RoofAlpha : Mathf.Min(rt.RoofAlpha, rt.NorthFallbackAlpha);
                if (rt.RoofSr != null)
                {
                    var c = rt.RoofSr.color;
                    c.a = finalRoofAlpha;
                    rt.RoofSr.color = c;
                }
            }

            float targetFrontAlpha = inside ? 0.26f : 1.0f;
            if (!Mathf.Approximately(rt.FrontWallAlpha, targetFrontAlpha))
            {
                rt.FrontWallAlpha = Mathf.MoveTowards(rt.FrontWallAlpha, targetFrontAlpha, dt * 8.5f);
                if (rt.FrontWallSr != null)
                {
                    var fc = rt.FrontWallSr.color;
                    fc.a = rt.FrontWallAlpha;
                    rt.FrontWallSr.color = fc;
                }
                if (rt.DoorSr != null)
                {
                    var dc = rt.DoorSr.color;
                    dc.a = rt.FrontWallAlpha;
                    rt.DoorSr.color = dc;
                }
            }

            if (rt.InteriorLightGo != null)
            {
                float d2 = (pPos - rt.WorldCenter).sqrMagnitude;
                bool wantLight = rt.Site != null && !rt.Site.PowerCut && d2 <= 28f * 28f;
                if (rt.InteriorLightGo.activeSelf != wantLight)
                {
                    rt.InteriorLightGo.SetActive(wantLight);
                    if (wantLight) NemesisCitadelRuntime.RebuildLight2DGeometry(rt.InteriorLight);
                }
            }
        }

        private static void UpdateDoorInteraction(BuildingRuntime rt, Vector2 pPos, InteractManager im)
        {
            if (im == null || rt.DoorInteractGo == null) return;

            // Place interact anchor in pure unobstructed air on whichever side of the doorway the player stands
            // (Pitfall #15.56: SolidCast2D.Raycast otherwise gets blocked by DoorCollider itself).
            float airY = pPos.y < rt.DoorWorldY ? (rt.DoorWorldY - 0.62f) : (rt.DoorWorldY + 0.62f);
            rt.DoorInteractGo.transform.position = new Vector3(rt.DoorWorldX, airY, 0f);

            float dx = Mathf.Abs(pPos.x - rt.DoorWorldX);
            float dy = Mathf.Abs(pPos.y - rt.DoorWorldY);
            bool inDoorZone = dx <= rt.DoorHalfW + 1.45f && dy <= 2.35f;

            if (inDoorZone)
            {
                string verb = rt.DoorOpen ? "关闭" : "打开";
                string wantStr = $"{verb} {rt.Spec.LabelCn} 大门";
                string btnName = NemesisFactionDiplomacy.GetInteractButtonName();

                if (!rt.DoorInteractAdded ||
                    !string.Equals(rt.DoorInteractEntry.interactStr, wantStr, StringComparison.Ordinal) ||
                    !string.Equals(rt.DoorInteractEntry.interactButtonName, btnName, StringComparison.Ordinal))
                {
                    rt.DoorInteractEntry.interactStr = wantStr;
                    rt.DoorInteractEntry.interactButtonName = btnName;
                    try { if (im.HasInteractData(rt.DoorInteractGo)) im.RemoveInteract(rt.DoorInteractGo); } catch { }
                    try { im.AddInteractObjectData(rt.DoorInteractData); } catch { }
                    rt.DoorInteractAdded = true;
                }
            }
            else if (rt.DoorInteractAdded)
            {
                try { im.RemoveInteract(rt.DoorInteractGo); } catch { }
                rt.DoorInteractAdded = false;
            }
        }

        private static void UpdateAiAutoDoor(BuildingRuntime rt, float stepDt)
        {
            if (rt == null || rt.Site == null) return;
            Vector2 doorPos = new Vector2(rt.DoorWorldX, rt.DoorWorldY);
            bool anyFriendlyNearDoor = false;

            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction != NemesisFaction.IronOrder) continue;
                Vector2 hp = hu.Host.transform.position;
                if ((hp - doorPos).sqrMagnitude <= 1.95f * 1.95f)
                {
                    anyFriendlyNearDoor = true;
                    break;
                }
            }

            if (!anyFriendlyNearDoor)
            {
                for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
                {
                    var u = NemesisUnitController.LiveUnits[i];
                    if (u == null || u.IsDeadOrDying()) continue;
                    var def = u.GetDef();
                    if (def == null || def.Faction != NemesisFaction.IronOrder) continue;
                    Vector2 up = u.transform.position;
                    if ((up - doorPos).sqrMagnitude <= 1.95f * 1.95f)
                    {
                        anyFriendlyNearDoor = true;
                        break;
                    }
                }
            }

            if (anyFriendlyNearDoor)
            {
                if (!rt.DoorOpen)
                {
                    SetDoorState(rt, true, byPlayer: false, playAudio: false);
                }
                rt.AutoOpenTimer = 3.5f;
            }
            else if (rt.DoorOpen && !rt.PlayerOpenedDoor && rt.AutoOpenTimer > 0f)
            {
                rt.AutoOpenTimer -= stepDt;
                if (rt.AutoOpenTimer <= 0f)
                {
                    rt.AutoOpenTimer = 0f;
                    SetDoorState(rt, false, byPlayer: false, playAudio: false);
                }
            }
        }

        private static SpriteRenderer MakeChildSr(
            string name, Transform parent, Vector3 localPos, Sprite sp,
            int layer, int sortLayerId, int order)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = order;
            return sr;
        }

        private static SortingGroup MakeAnchoredGroup(
            string name, Transform parent, float localY,
            int layer, int sortLayerId, int order)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, localY, 0f);
            var sg = go.AddComponent<SortingGroup>();
            sg.sortingLayerID = sortLayerId;
            sg.sortingOrder = order;
            sg.enabled = true;
            return sg;
        }

        private static void SyncRendererLayers(BuildingRuntime rt, int renderLayer, int sortLayerId)
        {
            void SyncSr(SpriteRenderer sr, int ord)
            {
                if (sr == null) return;
                if (sr.gameObject.layer != renderLayer) sr.gameObject.layer = renderLayer;
                if (sr.sortingLayerID != sortLayerId) sr.sortingLayerID = sortLayerId;
                if (sr.sortingOrder != ord) sr.sortingOrder = ord;
            }
            void SyncSg(SortingGroup sg, int ord)
            {
                if (sg == null) return;
                if (sg.gameObject.layer != renderLayer) sg.gameObject.layer = renderLayer;
                if (sg.sortingLayerID != sortLayerId) sg.sortingLayerID = sortLayerId;
                if (sg.sortingOrder != ord) sg.sortingOrder = ord;
            }

            SyncSr(rt.FloorSr, -20);
            SyncSg(rt.FrontWallGroup, 0);
            SyncSr(rt.FrontWallSr, 0);
            SyncSr(rt.DoorSr, 1);
            SyncSg(rt.RoofGroup, 0);
            SyncSr(rt.RoofSr, 2);
            for (int i = 0; i < rt.PartitionGroups.Count; i++) SyncSg(rt.PartitionGroups[i], 0);
            for (int i = 0; i < rt.PartitionSrs.Count; i++) SyncSr(rt.PartitionSrs[i], 0);
            for (int i = 0; i < rt.PartitionCapSrs.Count; i++) SyncSr(rt.PartitionCapSrs[i], 1);
            for (int i = 0; i < rt.PartitionFloorSrs.Count; i++) SyncSr(rt.PartitionFloorSrs[i], -15);
        }

        private static Material ResolveHoleMaterial()
        {
            if (_holeMatSearched) return _cachedHoleMat;
            _holeMatSearched = true;
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    var fgMat = gc.foregroundTransparentMaterial;
                    if (fgMat != null && CircleTransparencyHole.IsHoleEnabled(fgMat))
                    {
                        _cachedHoleMat = fgMat;
                        return _cachedHoleMat;
                    }
                    var defPrefab = gc.defaultTerrainObjectPrefab;
                    if (defPrefab != null)
                    {
                        var sr = defPrefab.GetComponent<SpriteRenderer>();
                        if (sr != null && sr.sharedMaterial != null && CircleTransparencyHole.IsHoleEnabled(sr.sharedMaterial))
                        {
                            _cachedHoleMat = sr.sharedMaterial;
                            return _cachedHoleMat;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static void SafeSetHole(SpriteRenderer sr, bool on)
        {
            if (sr == null) return;
            try
            {
                if (CircleTransparencyHole.HasHoleMaterial(sr))
                    CircleTransparencyHole.SetHole(sr, on);
            }
            catch { }
        }

        private static void ApplyNorthHole(BuildingRuntime rt, bool active)
        {
            if (rt == null || !rt.UsingHoleMat) return;
            SafeSetHole(rt.FrontWallSr, active);
            SafeSetHole(rt.DoorSr, active);
            SafeSetHole(rt.RoofSr, active);
        }

        internal static int ResolveBuildingWallLayer()
        {
            if (_cachedWallLayer >= 0) return _cachedWallLayer;
            try
            {
                int bLayer = LayerMask.NameToLayer("Building");
                if (bLayer >= 0) { _cachedWallLayer = bLayer; return _cachedWallLayer; }

                int mask = GameConfigs.aiCharacterSightBlockLayerMask & GameConfigs.characterBlockLayerMask;
                if (mask == 0) mask = GameConfigs.aiCharacterSightBlockLayerMask;
                if (mask == 0) mask = GameConfigs.characterBlockLayerMask;
                for (int b = 0; b < 32; b++)
                {
                    if ((mask & (1 << b)) != 0)
                    {
                        _cachedWallLayer = b;
                        return _cachedWallLayer;
                    }
                }
                if (GameController.instance != null && GameController.instance.defaultTerrainObjectPrefab != null)
                {
                    _cachedWallLayer = GameController.instance.defaultTerrainObjectPrefab.layer;
                    return _cachedWallLayer;
                }
            }
            catch { }
            _cachedWallLayer = 0;
            return _cachedWallLayer;
        }

        internal static int ResolveBuildingOccLayer(int fallbackWallLayer)
        {
            if (_cachedOccLayer >= 0) return _cachedOccLayer;
            try
            {
                int oLayer = LayerMask.NameToLayer("BuildingOcc");
                if (oLayer >= 0) { _cachedOccLayer = oLayer; return _cachedOccLayer; }
            }
            catch { }
            _cachedOccLayer = 27;
            return _cachedOccLayer >= 0 ? _cachedOccLayer : fallbackWallLayer;
        }

        internal static int ResolveDoorLayer(int fallbackWallLayer)
        {
            if (_cachedDoorLayer >= 0) return _cachedDoorLayer;
            try
            {
                int dLayer = LayerMask.NameToLayer("Doors");
                if (dLayer >= 0) { _cachedDoorLayer = dLayer; return _cachedDoorLayer; }
            }
            catch { }
            _cachedDoorLayer = fallbackWallLayer;
            return _cachedDoorLayer;
        }

        internal static int ResolveSurfaceObjectLayer()
        {
            if (_cachedSurfaceObjectLayer >= 0) return _cachedSurfaceObjectLayer;
            try
            {
                int sLayer = LayerMask.NameToLayer("SurfaceObject");
                if (sLayer >= 0) { _cachedSurfaceObjectLayer = sLayer; return _cachedSurfaceObjectLayer; }
                if (GameController.instance != null && GameController.instance.defaultTerrainObjectPrefab != null)
                {
                    int prefLayer = GameController.instance.defaultTerrainObjectPrefab.layer;
                    if (prefLayer >= 0) { _cachedSurfaceObjectLayer = prefLayer; return _cachedSurfaceObjectLayer; }
                }
            }
            catch { }
            _cachedSurfaceObjectLayer = 15;
            return _cachedSurfaceObjectLayer;
        }

        internal static int ResolveUpperLevelSolidLayer()
        {
            // Unity Layer 0 (Default) collides with CharacterCollider (10) & Pet (30) and is NOT excluded by BasicCharacterController.SetVoxelStandExclusion (0x80758000) on 2F+
            return 0;
        }
    }
}
