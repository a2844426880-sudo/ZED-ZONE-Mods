using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedNemesis
{
    internal static class NemesisInteriorDevices
    {
        private sealed class PropRuntime
        {
            public BuildingDeviceBundle Bundle;
            public InteriorPropSpec Spec;
            public int PropIndex;
            public string ContainerKey;
            public int StandVz;
            public Vector2 GroundFootPos;
            public int CurrentDirection; // 0=South, 1=North, 2=East, 3=West
            public GameObject Go;
            public GameObject VisualNode;
            public GameObject ColGo;
            public SpriteRenderer Sr;
            public SortingGroup Sg;
            public BoxCollider2D Collider;
            public int ColliderId;
            public Vector2 WorldPos;
            public float Hp = 100f;
            public float MaxHp = 100f;
            public bool IsDestroyed;
            public float HitFlashTimer;

            public GameObject InteractGo;
            public InteractObjectData InteractData;
            public InteractData PrimaryInteractEntry;
            public InteractData RotateInteractEntry;
            public InteractManager.InteractDelegate PrimaryDelegate;
            public InteractManager.InteractDelegate RotateDelegate;
            public bool InteractAdded;
            public float NextReadyTime;

            public InventoryData Inventory;
            public ulong LastInvFingerprint;
            public float NextVisualPollTime;
            public readonly List<SpriteRenderer> RackItemSrs = new List<SpriteRenderer>(6);
        }

        private sealed class BuildingDeviceBundle
        {
            public string BuildingKey;
            public IronCitadelSite Site;
            public PlacedBuildingSpec Spec;
            public Transform BuildingRoot;
            public Vector2 WorldCenter;
            public bool Visible = true;
            public readonly List<PropRuntime> Props = new List<PropRuntime>(12);

            // Armory Infrared Laser Tripwire
            public bool IsVoxelFortress;
            public int LaserStandVz;
            public bool HasLaser;
            public Vector2 LaserP0;
            public Vector2 LaserP1;
            public LineRenderer LaserLr;
            public LineRenderer LaserGlowLr;
            public float LastLaserTriggerTime = -99f;
        }

        private static readonly Dictionary<string, BuildingDeviceBundle> Bundles =
            new Dictionary<string, BuildingDeviceBundle>(64);
        private static readonly List<BuildingDeviceBundle> BundleList =
            new List<BuildingDeviceBundle>(64);
        private static readonly Dictionary<int, PropRuntime> ByColliderId =
            new Dictionary<int, PropRuntime>(256);

        private static bool _titanRefSearched;
        private static MethodInfo _titanGetAllActiveMechs;
        private static MethodInfo _titanTopUpVitalStats;
        private static FieldInfo _titanVehicleField;

        internal static bool IsInteriorPropCollider(int colliderId)
        {
            if (colliderId == 0) return false;
            return ByColliderId.TryGetValue(colliderId, out var pr) &&
                   pr != null && pr.Bundle != null && pr.Bundle.Visible &&
                   pr.Collider != null && pr.Collider.enabled;
        }

        internal static void ClearAll()
        {
            var im = InteractManager.instance;
            for (int i = 0; i < BundleList.Count; i++)
            {
                CleanupBundle(BundleList[i], im);
            }
            BundleList.Clear();
            Bundles.Clear();
            ByColliderId.Clear();
        }

        internal static void DetachFromBuilding(string buildingKey)
        {
            if (string.IsNullOrEmpty(buildingKey)) return;
            if (!Bundles.TryGetValue(buildingKey, out var b) || b == null) return;
            CleanupBundle(b, InteractManager.instance);
            Bundles.Remove(buildingKey);
            BundleList.Remove(b);
        }

        private static void CleanupBundle(BuildingDeviceBundle b, InteractManager im)
        {
            if (b == null) return;
            for (int i = 0; i < b.Props.Count; i++)
            {
                var p = b.Props[i];
                if (p == null) continue;
                if (p.ColliderId != 0) ByColliderId.Remove(p.ColliderId);
                if (im != null && p.InteractAdded && p.InteractGo != null)
                {
                    try { im.RemoveInteract(p.InteractGo); } catch { }
                    p.InteractAdded = false;
                }
            }
            if (b.LaserLr != null && b.LaserLr.gameObject != null)
            {
                try { UnityEngine.Object.Destroy(b.LaserLr.gameObject); } catch { }
            }
            if (b.LaserGlowLr != null && b.LaserGlowLr.gameObject != null)
            {
                try { UnityEngine.Object.Destroy(b.LaserGlowLr.gameObject); } catch { }
            }
            b.Props.Clear();
        }

        internal static void SetBuildingVisible(string buildingKey, bool visible)
        {
            if (string.IsNullOrEmpty(buildingKey)) return;
            if (!Bundles.TryGetValue(buildingKey, out var b) || b == null) return;
            b.Visible = visible;
            if (!visible)
            {
                var im = InteractManager.instance;
                for (int i = 0; i < b.Props.Count; i++)
                {
                    var p = b.Props[i];
                    if (p != null && p.InteractAdded && im != null && p.InteractGo != null)
                    {
                        try { im.RemoveInteract(p.InteractGo); } catch { }
                        p.InteractAdded = false;
                    }
                }
                if (b.LaserLr != null) b.LaserLr.enabled = false;
                if (b.LaserGlowLr != null) b.LaserGlowLr.enabled = false;
            }
        }

        private static int ResolveRoofSortLayerId(int fallbackSortLayerId)
        {
            int id = SortingLayer.NameToID(VoxelSurfaceAnchor.roofSortingLayerName);
            return id != 0 ? id : fallbackSortLayerId;
        }

        internal static void SyncLayers(string buildingKey, int renderLayer, int sortLayerId)
        {
            if (!Bundles.TryGetValue(buildingKey, out var b) || b == null) return;
            int roofSortLayerId = ResolveRoofSortLayerId(sortLayerId);
            for (int i = 0; i < b.Props.Count; i++)
            {
                var p = b.Props[i];
                if (p == null) continue;
                int wantSort = VoxelSurfaceAnchor.UseRoofSorting(p.StandVz) ? roofSortLayerId : sortLayerId;
                if (p.Sg != null)
                {
                    if (p.Sg.gameObject.layer != renderLayer) p.Sg.gameObject.layer = renderLayer;
                    if (p.Sg.sortingLayerID != wantSort) p.Sg.sortingLayerID = wantSort;
                }
                if (p.VisualNode != null && p.VisualNode.layer != renderLayer)
                {
                    p.VisualNode.layer = renderLayer;
                }
                if (p.Sr != null)
                {
                    if (p.Sr.gameObject.layer != renderLayer) p.Sr.gameObject.layer = renderLayer;
                    if (p.Sr.sortingLayerID != wantSort) p.Sr.sortingLayerID = wantSort;
                }
                for (int rIdx = 0; rIdx < p.RackItemSrs.Count; rIdx++)
                {
                    var rSr = p.RackItemSrs[rIdx];
                    if (rSr == null) continue;
                    if (rSr.gameObject.layer != renderLayer) rSr.gameObject.layer = renderLayer;
                    if (rSr.sortingLayerID != wantSort) rSr.sortingLayerID = wantSort;
                }
            }
            int laserSort = VoxelSurfaceAnchor.UseRoofSorting(b.LaserStandVz) ? roofSortLayerId : sortLayerId;
            if (b.LaserLr != null)
            {
                if (b.LaserLr.gameObject.layer != renderLayer) b.LaserLr.gameObject.layer = renderLayer;
                if (b.LaserLr.sortingLayerID != laserSort) b.LaserLr.sortingLayerID = laserSort;
            }
            if (b.LaserGlowLr != null)
            {
                if (b.LaserGlowLr.gameObject.layer != renderLayer) b.LaserGlowLr.gameObject.layer = renderLayer;
                if (b.LaserGlowLr.sortingLayerID != laserSort) b.LaserGlowLr.sortingLayerID = laserSort;
            }
        }

        internal static void AttachToBuilding(
            string buildingKey,
            IronCitadelSite site,
            PlacedBuildingSpec spec,
            Transform buildingRoot,
            Vector2 worldCenter,
            int renderLayer,
            int sortLayerId,
            int obstacleLayer)
        {
            if (string.IsNullOrEmpty(buildingKey) || site == null || spec == null || buildingRoot == null) return;
            DetachFromBuilding(buildingKey);

            var bundle = new BuildingDeviceBundle
            {
                BuildingKey = buildingKey,
                Site = site,
                Spec = spec,
                BuildingRoot = buildingRoot,
                WorldCenter = worldCenter,
                Visible = true,
                IsVoxelFortress = spec.IsVoxelFortress,
                LaserStandVz = 0,
            };

            float hw = spec.W * 0.5f;
            float hh = spec.H * 0.5f;
            int roofSortLayerId = ResolveRoofSortLayerId(sortLayerId);
            bool laserEmitterDestroyed = false;

            if (spec.InteriorProps != null)
            {
                for (int i = 0; i < spec.InteriorProps.Count; i++)
                {
                    var ps = spec.InteriorProps[i];
                    if (ps == null || string.IsNullOrEmpty(ps.PropId)) continue;

                    string cKey = $"{site.SiteId}::{spec.BuildingId}::{ps.PropId}_{i}";
                    if (NemesisInteriorContainers.IsPropDestroyed(cKey))
                    {
                        if (string.Equals(ps.PropId, "prop_laser_emitter", StringComparison.Ordinal))
                            laserEmitterDestroyed = true;
                        continue;
                    }
                    int startDir = ps.IsFloorLayer
                        ? ((ps.Direction % 4) + 4) % 4
                        : NemesisInteriorContainers.GetSavedDirection(cKey, ps.Direction);

                    string spriteKey = (ps.InteractKind == InteriorInteractKind.PowerBreakerSwitch && site.PowerCut)
                        ? "prop_breaker_off"
                        : ps.PropId;

                    var sp = NemesisAssets.GetInteriorPropSprite(spriteKey, startDir)
                             ?? NemesisAssets.GetInteriorPropSprite(ps.PropId, startDir);
                    if (sp == null) continue;

                    float lx = ps.LocalX - hw;
                    float ly = ps.LocalY - hh;
                    Vector2 wPos = new Vector2(worldCenter.x + lx, worldCenter.y + ly);
                    float liftY = VoxelSurfaceAnchor.HeightToWorld(ps.StandVz);
                    bool useRoofSort = VoxelSurfaceAnchor.UseRoofSorting(ps.StandVz);
                    int propSortLayerId = useRoofSort ? roofSortLayerId : sortLayerId;
                    int propOrderOffset = useRoofSort ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0;
                    float initHp = GetPropMaxBlastHp(ps);

                    var pr = new PropRuntime
                    {
                        Bundle = bundle,
                        Spec = ps,
                        PropIndex = i,
                        ContainerKey = cKey,
                        StandVz = ps.StandVz,
                        GroundFootPos = wPos,
                        CurrentDirection = startDir,
                        WorldPos = wPos,
                        Hp = initHp,
                        MaxHp = initHp,
                    };

                    if (ps.IsFloorLayer)
                    {
                        var go = new GameObject("FloorProp_" + ps.PropId + "_" + i);
                        go.hideFlags = HideFlags.HideAndDontSave;
                        go.layer = renderLayer;
                        go.transform.SetParent(buildingRoot, false);
                        go.transform.localPosition = new Vector3(lx, ly + liftY, 0f);
                        var sr = go.AddComponent<SpriteRenderer>();
                        sr.sprite = sp;
                        sr.sortingLayerID = propSortLayerId;
                        sr.sortingOrder = (useRoofSort ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0) - 6;
                        NemesisAssets.ApplyLitMaterial(sr);
                        pr.Go = go;
                        pr.Sr = sr;
                    }
                    else
                    {
                        // Ground footprint root keeps SortingGroup, Collider2D & [F] anchor strictly at 2D world ground (x,y);
                        // Visual child lifts vertically by +HeightToWorld(standVz) so Y-sort aligns identically with 1F/2F characters.
                        var rootGo = new GameObject("PropRoot_" + ps.PropId + "_" + i);
                        rootGo.hideFlags = HideFlags.HideAndDontSave;
                        rootGo.layer = renderLayer;
                        rootGo.transform.SetParent(buildingRoot, false);
                        rootGo.transform.localPosition = new Vector3(lx, ly, 0f);
                        var sg = rootGo.AddComponent<SortingGroup>();
                        sg.sortingLayerID = propSortLayerId;
                        sg.sortingOrder = propOrderOffset;
                        sg.enabled = true;

                        var visGo = new GameObject("Visual");
                        visGo.hideFlags = HideFlags.HideAndDontSave;
                        visGo.layer = renderLayer;
                        visGo.transform.SetParent(rootGo.transform, false);
                        visGo.transform.localPosition = new Vector3(0f, liftY, 0f);
                        float vScale = GetPropVisualScale(ps.PropId);
                        if (Mathf.Abs(vScale - 1f) > 0.001f)
                            visGo.transform.localScale = new Vector3(vScale, vScale, 1f);

                        var srGo = new GameObject("Sprite");
                        srGo.hideFlags = HideFlags.HideAndDontSave;
                        srGo.layer = renderLayer;
                        srGo.transform.SetParent(visGo.transform, false);
                        srGo.transform.localPosition = Vector3.zero;
                        var sr = srGo.AddComponent<SpriteRenderer>();
                        sr.sprite = sp;
                        sr.sortingLayerID = propSortLayerId;
                        sr.sortingOrder = 0;
                        NemesisAssets.ApplyLitMaterial(sr);

                        pr.Go = rootGo;
                        pr.VisualNode = visGo;
                        pr.Sg = sg;
                        pr.Sr = sr;

                        if (ps.HasCollision)
                        {
                            var colGo = new GameObject("Col");
                            colGo.hideFlags = HideFlags.HideAndDontSave;
                            colGo.layer = (ps.StandVz >= 4)
                                ? NemesisCitadelBuildings.ResolveUpperLevelSolidLayer()
                                : obstacleLayer;
                            colGo.transform.SetParent(rootGo.transform, false);
                            var box = colGo.AddComponent<BoxCollider2D>();
                            box.isTrigger = false;
                            box.enabled = (ps.StandVz == 0);
                            pr.ColGo = colGo;
                            pr.Collider = box;
                            pr.ColliderId = box.GetInstanceID();
                            ByColliderId[pr.ColliderId] = pr;
                            UpdatePropColliderBounds(pr);
                        }

                        if (ps.IsDisplayRack)
                        {
                            var inv = NemesisInteriorContainers.GetOrCreateInventory(cKey, site, ps);
                            pr.Inventory = inv;
                            pr.LastInvFingerprint = NemesisInteriorContainers.ComputeInventoryFingerprint(inv);
                            EnsureRackSlotRenderers(pr, renderLayer, propSortLayerId);
                            RefreshRackDisplay(pr);
                        }

                        if (ps.InteractKind != InteriorInteractKind.None &&
                            !string.Equals(ps.PropId, "prop_laser_emitter", StringComparison.Ordinal))
                        {
                            SetupPropInteract(pr);
                        }
                    }

                    bundle.Props.Add(pr);
                }
            }

            if (spec.HasLaserTripwire && !laserEmitterDestroyed)
            {
                float beamLift = VoxelSurfaceAnchor.HeightToWorld(bundle.LaserStandVz);
                bundle.HasLaser = true;
                bundle.LaserP0 = new Vector2(worldCenter.x + (spec.LaserLocalX0 - hw), worldCenter.y + (spec.LaserLocalY - hh) + 0.30f + beamLift);
                bundle.LaserP1 = new Vector2(worldCenter.x + (spec.LaserLocalX1 - hw), worldCenter.y + (spec.LaserLocalY - hh) + 0.30f + beamLift);
                int beamSort = VoxelSurfaceAnchor.UseRoofSorting(bundle.LaserStandVz) ? roofSortLayerId : sortLayerId;
                BuildLaserRenderers(bundle, renderLayer, beamSort);
            }

            Bundles[buildingKey] = bundle;
            BundleList.Add(bundle);
        }

        private static void BuildLaserRenderers(BuildingDeviceBundle b, int renderLayer, int sortLayerId)
        {
            Material mat = NemesisAssets.GetOrCreateLineMaterial();
            LineRenderer MakeBeam(string name, float width, Color col, int order)
            {
                var go = new GameObject(name);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = renderLayer;
                go.transform.SetParent(b.BuildingRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.SetPosition(0, new Vector3(b.LaserP0.x, b.LaserP0.y, 0f));
                lr.SetPosition(1, new Vector3(b.LaserP1.x, b.LaserP1.y, 0f));
                lr.startWidth = width;
                lr.endWidth = width;
                if (mat != null) lr.sharedMaterial = mat;
                lr.startColor = col;
                lr.endColor = col;
                lr.sortingLayerID = sortLayerId;
                lr.sortingOrder = order;
                lr.numCapVertices = 2;
                return lr;
            }

            b.LaserGlowLr = MakeBeam("VaultLaserGlow", 0.14f, new Color(1.0f, 0.14f, 0.10f, 0.28f), 14);
            b.LaserLr = MakeBeam("VaultLaserCore", 0.042f, new Color(1.0f, 0.28f, 0.22f, 0.92f), 15);
        }

        private static float GetPropVisualScale(string propId)
        {
            if (string.IsNullOrEmpty(propId)) return 1.0f;
            switch (propId)
            {
                case "prop_med_iv_cart":     return 0.56f;
                case "prop_fire_safety":     return 0.62f;
                case "prop_welder_cart":     return 0.62f;
                case "prop_coffee_corner":   return 0.65f;
                case "prop_water_ration":    return 0.82f;
                case "prop_armor_stand":     return 0.85f;
                case "prop_ammo_pallet":     return 0.85f;
                case "prop_rec_desk":        return 0.86f;
                case "prop_gear_cubby":      return 0.88f;
                case "prop_med_triage":      return 0.88f;
                case "prop_med_cot":         return 0.90f;
                case "prop_med_surgical":    return 0.90f;
                case "prop_sec_console":     return 0.90f;
                case "prop_charger_station": return 0.90f;
                case "prop_bunk_bed":        return 0.92f;
                case "prop_hangar_diag":     return 0.92f;
                case "prop_weapon_bench":    return 0.92f;
                case "prop_drone_bench":     return 0.92f;
                case "prop_mess_table":      return 0.92f;
                case "prop_conf_table":      return 0.92f;
                case "prop_officer_desk":    return 0.92f;
                case "prop_sand_table":      return 0.95f;
                case "prop_hv_switchgear":   return 1.05f;
                case "prop_transformer":     return 1.10f;
                case "prop_diesel_gen":      return 1.18f;
                default:                     return 1.0f;
            }
        }

        private static void UpdatePropColliderBounds(PropRuntime pr)
        {
            if (pr == null || pr.Spec == null || pr.Collider == null || pr.ColGo == null) return;
            bool sideways = pr.CurrentDirection == 2 || pr.CurrentDirection == 3;
            float vScale = GetPropVisualScale(pr.Spec.PropId);
            float baseW = (sideways ? pr.Spec.FootprintH : pr.Spec.FootprintW) * vScale;
            float baseH = (sideways ? pr.Spec.FootprintW : pr.Spec.FootprintH) * vScale;
            float cw = Mathf.Clamp(baseW * 0.84f, 0.48f, 2.25f);
            float ch = Mathf.Clamp(baseH * 0.70f, 0.40f, 1.65f);
            pr.ColGo.transform.localPosition = new Vector3(0f, ch * 0.5f + 0.05f, 0f);
            pr.Collider.size = new Vector2(cw, ch);
            SyncPropInteractRanges(pr);
        }

        private static void SyncPropInteractRanges(PropRuntime pr)
        {
            if (pr == null || pr.InteractData == null) return;
            float halfW = (pr.Collider != null ? pr.Collider.size.x : 1.0f) * 0.5f;
            float halfH = (pr.Collider != null ? pr.Collider.size.y : 0.8f) * 0.5f;
            float maxHalf = Mathf.Max(halfW, halfH);
            float range = Mathf.Clamp(3.0f + Mathf.Max(0f, maxHalf - 0.5f), 3.0f, 3.6f);
            pr.InteractData.interactRange = range;
            pr.InteractData.mouseInteractRange = Mathf.Clamp(maxHalf * 1.45f, 1.25f, 2.0f);
            pr.InteractData.maxPlayerInteractRange = range + 0.6f;
            pr.InteractData.cursorClaimHalfExtent = new Vector2(
                Mathf.Clamp(halfW + 0.25f, 0.65f, 1.5f),
                Mathf.Clamp(halfH + 0.35f, 0.70f, 1.4f));
        }

        private static bool IsPropInspected(PropRuntime pr)
        {
            if (pr?.Spec == null) return true;
            if (pr.Spec.InteractKind != InteriorInteractKind.LootContainer) return true;
            if (pr.Inventory != null) return pr.Inventory.inspected;
            return NemesisInteriorContainers.IsContainerInspected(pr.ContainerKey, pr.Spec.LootKind);
        }

        private static float GetPropHoldTime(PropRuntime pr)
        {
            if (pr?.Spec == null || pr.Bundle?.Site == null) return 0f;
            var site = pr.Bundle.Site;
            bool cooling = Time.time < pr.NextReadyTime;
            switch (pr.Spec.InteractKind)
            {
                case InteriorInteractKind.LootContainer:
                    return IsPropInspected(pr) ? 0f : NemesisInteriorContainers.GetFirstSearchHoldTime(pr.Spec.LootKind);
                case InteriorInteractKind.CommandSecurityHack:
                    return (!site.PowerCut && !cooling && !site.IsSecuritySuppressed()) ? 1.2f : 0f;
                case InteriorInteractKind.PowerBreakerSwitch:
                    return !site.PowerCut ? 0.8f : 0f;
                case InteriorInteractKind.MedSurgicalHeal:
                    return (!site.PowerCut && !cooling) ? 1.0f : 0f;
                case InteriorInteractKind.ArmoryWeaponBench:
                    return !cooling ? 0.8f : 0f;
                case InteriorInteractKind.HangarVehicleMechBay:
                    return (!site.PowerCut && !cooling) ? 0.8f : 0f;
                default:
                    return 0f;
            }
        }

        private static int NextClockwiseDir(int cur)
        {
            switch (((cur % 4) + 4) % 4)
            {
                case 0: return 3; // S -> W
                case 3: return 1; // W -> N
                case 1: return 2; // N -> E
                default: return 0; // E -> S
            }
        }

        private static string DirCn(int d)
        {
            switch (((d % 4) + 4) % 4)
            {
                case 1: return "朝北";
                case 2: return "朝东";
                case 3: return "朝西";
                default: return "朝南";
            }
        }

        private static string GetRotateButtonName()
        {
            try
            {
                if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey2))
                    return GameConfigs.terrainObjectInteractKey2;
            }
            catch { }
            return "R";
        }

        private static string BuildRotateLabel(PropRuntime pr)
        {
            return $"旋转 {pr.Spec.LabelCn} ({DirCn(pr.CurrentDirection)}→{DirCn(NextClockwiseDir(pr.CurrentDirection))})";
        }

        private static void SetupPropInteract(PropRuntime pr)
        {
            if (pr == null || pr.Go == null) return;
            pr.InteractGo = pr.Go;

            var iod = new InteractObjectData();
            iod.interactObject = pr.Go;
            iod.interactType = InteractType.TerrainObject;
            iod.standVz = pr.StandVz;
            iod.anchorIncludesStandHeight = false;
            iod.footprintAnchor = pr.ColGo != null ? pr.ColGo.transform : pr.Go.transform;
            iod.inSightInteractFlag = false;
            iod.beatsCorpse = true;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

            if (pr.Spec.InteractKind != InteriorInteractKind.None)
            {
                string btnName = NemesisFactionDiplomacy.GetInteractButtonName();
                pr.PrimaryDelegate = (Action<Il2CppSystem.Object>)(_ => OnPropInteract(pr));

                var entry = new InteractData();
                entry.interactStr = BuildInteractLabel(pr);
                entry.interactButtonName = btnName;
                entry.holdingTime = GetPropHoldTime(pr);
                entry.interactObjectTemp = pr.Go;
                entry.interactAction = pr.PrimaryDelegate;
                pr.PrimaryInteractEntry = entry;
                iod.interactDataList.Add(entry);
            }

            if (!pr.Spec.IsFloorLayer && !string.Equals(pr.Spec.PropId, "prop_laser_emitter", StringComparison.Ordinal))
            {
                string rotBtn = GetRotateButtonName();
                pr.RotateDelegate = (Action<Il2CppSystem.Object>)(_ => OnRotateProp(pr));

                var rotEntry = new InteractData();
                rotEntry.interactStr = BuildRotateLabel(pr);
                rotEntry.interactButtonName = rotBtn;
                rotEntry.holdingTime = 0f;
                rotEntry.yieldToReload = true;
                rotEntry.yieldOnSharedKeycode = true;
                rotEntry.lowPriority = true;
                rotEntry.interactObjectTemp = pr.Go;
                rotEntry.interactAction = pr.RotateDelegate;
                pr.RotateInteractEntry = rotEntry;
                iod.interactDataList.Add(rotEntry);
            }

            pr.InteractData = iod;
            SyncPropInteractRanges(pr);
        }

        private static string BuildInteractLabel(PropRuntime pr)
        {
            var site = pr.Bundle.Site;
            float rem = pr.NextReadyTime - Time.time;
            switch (pr.Spec.InteractKind)
            {
                case InteriorInteractKind.CommandSecurityHack:
                    if (site.PowerCut) return "安防总控终端 (基地已断电)";
                    if (site.IsSecuritySuppressed()) return $"安防总控终端 (已压制 {Mathf.CeilToInt(site.SecuritySuppressedUntil - Time.time)}s)";
                    return rem > 0f ? $"安防总控终端 (冷却 {Mathf.CeilToInt(rem)}s)" : "骇入安防总控终端";

                case InteriorInteractKind.CommandTacticalMap:
                    return rem > 0f ? $"战术情报沙盘 (冷却 {Mathf.CeilToInt(rem)}s)" : "查阅战术情报沙盘";

                case InteriorInteractKind.ArmoryWeaponBench:
                    return rem > 0f ? $"枪械维护台 (冷却 {Mathf.CeilToInt(rem)}s)" : "使用军用枪械维护台 (保养武器)";

                case InteriorInteractKind.BarracksRestBed:
                    return rem > 0f ? $"军用行军床 (休整冷却 {Mathf.CeilToInt(rem)}s)" : "在行军床上短暂休整";

                case InteriorInteractKind.BarracksFoodWater:
                    return rem > 0f ? $"军用保温餐箱 (冷却 {Mathf.CeilToInt(rem)}s)" : "领取军用饮水与热食补给";

                case InteriorInteractKind.PowerBreakerSwitch:
                    return site.PowerCut ? "主配电拉闸开关 (已断电)" : "静默拉断基地主配电总闸";

                case InteriorInteractKind.PowerBatteryCharger:
                    if (site.PowerCut) return "大功率充电桩 (已断电)";
                    return rem > 0f ? $"大功率充电桩 (冷却 {Mathf.CeilToInt(rem)}s)" : "使用大功率充电桩充能";

                case InteriorInteractKind.MedSurgicalHeal:
                    if (site.PowerCut) return "野战急救台 (已断电)";
                    return rem > 0f ? $"野战急救台 (冷却 {Mathf.CeilToInt(rem)}s)" : "使用野战急救台处理伤势";

                case InteriorInteractKind.HangarVehicleMechBay:
                    if (site.PowerCut) return "检修泊位终端 (已断电)";
                    return rem > 0f ? $"检修泊位终端 (冷却 {Mathf.CeilToInt(rem)}s)" : "启动泊位检修载具与重装泰坦";

                case InteriorInteractKind.LootContainer:
                    if (GetPropHoldTime(pr) > 0.01f)
                        return $"搜索 {pr.Spec.LabelCn}";
                    if (pr.Inventory != null && (pr.Inventory.itemList == null || pr.Inventory.itemList.Count == 0))
                        return $"打开 {pr.Spec.LabelCn} (空)";
                    if (NemesisInteriorContainers.GetFirstSearchHoldTime(pr.Spec.LootKind) <= 0.01f)
                        return $"查看 {pr.Spec.LabelCn}";
                    return $"打开 {pr.Spec.LabelCn} (已搜索)";

                default:
                    return pr.Spec.LabelCn;
            }
        }

        internal static bool IsVoxelInteriorOccluded(
            Vector2 footPos, int itemStandVz, int playerStandVz, Vector2 buildingCenter)
        {
            if (itemStandVz >= 6 && VoxelSurfaceAnchor.IsHiddenByRoofFade(footPos, itemStandVz))
                return true;

            if (VoxelController.instance == null) return false;

            Vector2 samplePos = footPos;
            if (VoxelController.TryGetMaterialWorld(samplePos.x, samplePos.y, itemStandVz + 1, out _))
            {
                Vector2 inward = buildingCenter - footPos;
                if (inward.sqrMagnitude > 0.01f)
                    samplePos = footPos + inward.normalized * 0.55f;
                else
                    samplePos = footPos + new Vector2(0f, -0.55f);
            }

            if (VoxelController.TryGetSolidCoverAboveWorld(samplePos.x, samplePos.y, itemStandVz + 2, out int coverZMin))
            {
                if (playerStandVz >= coverZMin)
                    return true;

                bool roofCutOpen = false;
                if (VoxelIndoorDetector.roofFadeStrength > 0.20f &&
                    VoxelIndoorDetector.TryGetRoofCutAt(samplePos, out float cutHeight))
                {
                    if (cutHeight <= coverZMin * 0.5f + 0.20f)
                        roofCutOpen = true;
                }

                if (!roofCutOpen)
                    return true;
            }

            return false;
        }

        internal static void Tick(
            float dt,
            Vector2 playerPos,
            GameController gc,
            HumanCharacterController player,
            InteractManager im)
        {
            NemesisInteriorContainers.TickAutoSave(dt);
            if (BundleList.Count == 0) return;

            InventoryData openInv = null;
            try { openInv = LootInventoryPanel.CurrentOpenInventoryData; } catch { }
            int playerStandVz = player != null ? player.standVz : 0;

            for (int bIdx = 0; bIdx < BundleList.Count; bIdx++)
            {
                var b = BundleList[bIdx];
                if (b == null || !b.Visible || b.BuildingRoot == null || !b.BuildingRoot.gameObject.activeInHierarchy)
                    continue;

                UpdateLaser(b, playerPos, playerStandVz);

                for (int pIdx = 0; pIdx < b.Props.Count; pIdx++)
                {
                    var pr = b.Props[pIdx];
                    if (pr == null || pr.IsDestroyed) continue;

                    if (pr.HitFlashTimer > 0f)
                    {
                        pr.HitFlashTimer -= dt;
                        if (pr.HitFlashTimer <= 0f)
                        {
                            pr.HitFlashTimer = 0f;
                            if (pr.Sr != null) pr.Sr.color = Color.white;
                        }
                    }

                    if (pr.Sr != null)
                        NemesisAssets.ApplyLitMaterial(pr.Sr);

                    bool sameLevel = VoxelSurfaceAnchor.IsSameLevel(playerStandVz, pr.StandVz);
                    if (pr.Collider != null)
                    {
                        bool wantCol = b.Visible && sameLevel;
                        if (pr.Collider.enabled != wantCol) pr.Collider.enabled = wantCol;
                    }

                    bool occluded = b.IsVoxelFortress
                        ? IsVoxelInteriorOccluded(pr.GroundFootPos, pr.StandVz, playerStandVz, b.WorldCenter)
                        : (pr.StandVz >= 6 && VoxelSurfaceAnchor.IsHiddenByRoofFade(pr.GroundFootPos, pr.StandVz));

                    if (pr.VisualNode != null)
                    {
                        if (pr.VisualNode.activeSelf == occluded)
                            pr.VisualNode.SetActive(!occluded);
                    }
                    else if (pr.Sr != null)
                    {
                        if (pr.Sr.enabled == occluded)
                            pr.Sr.enabled = !occluded;
                    }

                    if (!occluded && b.IsVoxelFortress && pr.StandVz == 0 && !pr.Spec.IsFloorLayer && pr.Sg != null)
                    {
                        bool behindSouthWall =
                            VoxelController.TryGetMaterialWorld(pr.GroundFootPos.x, pr.GroundFootPos.y - 1.0f, 2, out _) ||
                            VoxelController.TryGetMaterialWorld(pr.GroundFootPos.x, pr.GroundFootPos.y - 1.9f, 2, out _);
                        int wantOrder = behindSouthWall ? -2 : 0;
                        if (pr.Sg.sortingOrder != wantOrder)
                            pr.Sg.sortingOrder = wantOrder;
                    }

                    // Live sprite flip for Power Breaker Switch (preserving current direction)
                    if (pr.Spec.InteractKind == InteriorInteractKind.PowerBreakerSwitch && pr.Sr != null)
                    {
                        string wantName = b.Site.PowerCut ? "prop_breaker_off" : "prop_breaker_on";
                        var wantSp = NemesisAssets.GetInteriorPropSprite(wantName, pr.CurrentDirection);
                        if (wantSp != null && pr.Sr.sprite != wantSp)
                        {
                            pr.Sr.sprite = wantSp;
                        }
                    }

                    // Live inventory fingerprint poll for containers & display racks
                    if (pr.Inventory != null)
                    {
                        bool isOpenNow = openInv != null && pr.Inventory.Pointer == openInv.Pointer;
                        if (isOpenNow || Time.time >= pr.NextVisualPollTime)
                        {
                            pr.NextVisualPollTime = Time.time + (isOpenNow ? 0.05f : 0.35f);
                            ulong fp = NemesisInteriorContainers.ComputeInventoryFingerprint(pr.Inventory);
                            if (fp != pr.LastInvFingerprint)
                            {
                                pr.LastInvFingerprint = fp;
                                NemesisInteriorContainers.MarkDirty();
                                if (pr.Spec.IsDisplayRack) RefreshRackDisplay(pr);
                            }
                        }
                    }

                    if (pr.InteractGo != null && im != null)
                    {
                        UpdatePropInteract(pr, playerPos, sameLevel && !occluded, im);
                    }
                }
            }
        }

        private static void UpdateLaser(BuildingDeviceBundle b, Vector2 playerPos, int playerStandVz)
        {
            if (!b.HasLaser || b.LaserLr == null || b.LaserGlowLr == null) return;
            bool laserActive = b.Site != null && !b.Site.PowerCut && !b.Site.IsSecuritySuppressed();

            bool laserOccluded = false;
            if (laserActive && b.IsVoxelFortress)
            {
                Vector2 laserMid = (b.LaserP0 + b.LaserP1) * 0.5f - new Vector2(0f, VoxelSurfaceAnchor.HeightToWorld(b.LaserStandVz));
                laserOccluded = IsVoxelInteriorOccluded(laserMid, b.LaserStandVz, playerStandVz, b.WorldCenter);
            }
            bool showBeam = laserActive && !laserOccluded;

            if (b.LaserLr.enabled != showBeam) b.LaserLr.enabled = showBeam;
            if (b.LaserGlowLr.enabled != showBeam) b.LaserGlowLr.enabled = showBeam;
            if (!laserActive) return;

            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 10f);
            b.LaserLr.startColor = new Color(1.0f, 0.25f * pulse, 0.20f, 0.92f);
            b.LaserLr.endColor = b.LaserLr.startColor;
            b.LaserGlowLr.startColor = new Color(1.0f, 0.10f, 0.08f, 0.22f * pulse);
            b.LaserGlowLr.endColor = b.LaserGlowLr.startColor;

            if (!VoxelSurfaceAnchor.IsSameLevel(playerStandVz, b.LaserStandVz)) return;

            // Check distance from player center to horizontal laser tripwire segment
            float minX = Mathf.Min(b.LaserP0.x, b.LaserP1.x) - 0.15f;
            float maxX = Mathf.Max(b.LaserP0.x, b.LaserP1.x) + 0.15f;
            float yDist = Mathf.Abs(playerPos.y - (b.LaserP0.y - VoxelSurfaceAnchor.HeightToWorld(b.LaserStandVz)));
            if (playerPos.x >= minX && playerPos.x <= maxX && yDist <= 0.34f && Time.time - b.LastLaserTriggerTime >= 10f)
            {
                b.LastLaserTriggerTime = Time.time;
                b.Site.AlarmActive = true;
                b.Site.AlarmExpireTime = Time.time + 75f;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, playerPos, 0.85f);
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                    2, 32, $"触碰 {b.Site.DisplayName} 军火金库红外防盗激光", playerPos, bypassDebounce: true);
                NemesisManager.Instance?.ShowBannerToast(
                    "【红外警报】触碰军火库激光防盗网！全区铁幕守军已进入交战，切断配电总闸或骇入指挥总控可解除激光。", 5.5f);
            }
        }

        private static void UpdatePropInteract(PropRuntime pr, Vector2 playerPos, bool canInteract, InteractManager im)
        {
            float minDistSq = (playerPos - pr.GroundFootPos).sqrMagnitude;
            if (pr.ColGo != null)
            {
                Vector2 colCenter = pr.ColGo.transform.position;
                float cDistSq = (playerPos - colCenter).sqrMagnitude;
                if (cDistSq < minDistSq) minDistSq = cDistSq;
            }
            float regRange = (pr.InteractData != null ? pr.InteractData.maxPlayerInteractRange : 3.6f) + 1.2f;
            bool inZone = canInteract && minDistSq <= regRange * regRange;

            if (inZone)
            {
                bool changed = !pr.InteractAdded;

                if (pr.PrimaryInteractEntry != null)
                {
                    string wantStr = BuildInteractLabel(pr);
                    string btnName = NemesisFactionDiplomacy.GetInteractButtonName();
                    float wantHold = GetPropHoldTime(pr);
                    if (!string.Equals(pr.PrimaryInteractEntry.interactStr, wantStr, StringComparison.Ordinal) ||
                        !string.Equals(pr.PrimaryInteractEntry.interactButtonName, btnName, StringComparison.Ordinal) ||
                        Mathf.Abs(pr.PrimaryInteractEntry.holdingTime - wantHold) > 0.01f)
                    {
                        pr.PrimaryInteractEntry.interactStr = wantStr;
                        pr.PrimaryInteractEntry.interactButtonName = btnName;
                        pr.PrimaryInteractEntry.holdingTime = wantHold;
                        changed = true;
                    }
                }

                if (pr.RotateInteractEntry != null)
                {
                    string wantRotStr = BuildRotateLabel(pr);
                    string rotBtn = GetRotateButtonName();
                    if (!string.Equals(pr.RotateInteractEntry.interactStr, wantRotStr, StringComparison.Ordinal) ||
                        !string.Equals(pr.RotateInteractEntry.interactButtonName, rotBtn, StringComparison.Ordinal))
                    {
                        pr.RotateInteractEntry.interactStr = wantRotStr;
                        pr.RotateInteractEntry.interactButtonName = rotBtn;
                        changed = true;
                    }
                }

                if (changed)
                {
                    try { if (im.HasInteractData(pr.InteractGo)) im.RemoveInteract(pr.InteractGo); } catch { }
                    try { im.AddInteractObjectData(pr.InteractData); } catch { }
                    pr.InteractAdded = true;
                }
            }
            else if (pr.InteractAdded)
            {
                try { im.RemoveInteract(pr.InteractGo); } catch { }
                pr.InteractAdded = false;
            }
        }

        private static void OnRotateProp(PropRuntime pr)
        {
            if (pr == null || pr.Spec == null || pr.Bundle == null) return;
            var pRot = GameController.instance?.playerCharacter;
            if (pRot != null && !VoxelSurfaceAnchor.IsSameLevel(pRot.standVz, pr.StandVz)) return;
            pr.CurrentDirection = NextClockwiseDir(pr.CurrentDirection);

            string spriteKey = (pr.Spec.InteractKind == InteriorInteractKind.PowerBreakerSwitch && pr.Bundle.Site != null && pr.Bundle.Site.PowerCut)
                ? "prop_breaker_off"
                : pr.Spec.PropId;
            var newSp = NemesisAssets.GetInteriorPropSprite(spriteKey, pr.CurrentDirection)
                        ?? NemesisAssets.GetInteriorPropSprite(pr.Spec.PropId, pr.CurrentDirection);
            if (pr.Sr != null && newSp != null)
            {
                pr.Sr.sprite = newSp;
            }

            UpdatePropColliderBounds(pr);
            NemesisInteriorContainers.SetSavedDirection(pr.ContainerKey, pr.CurrentDirection);
            if (pr.Spec.IsDisplayRack) RefreshRackDisplay(pr);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pr.WorldPos, 0.28f);
        }

        private static void OnPropInteract(PropRuntime pr)
        {
            if (pr == null || pr.Bundle == null || pr.Bundle.Site == null) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return;
            if (!VoxelSurfaceAnchor.IsSameLevel(player.standVz, pr.StandVz)) return;

            var site = pr.Bundle.Site;
            var toast = NemesisManager.Instance;
            if (pr.Spec.InteractKind != InteriorInteractKind.LootContainer &&
                pr.Spec.InteractKind != InteriorInteractKind.PowerBreakerSwitch &&
                Time.time < pr.NextReadyTime)
            {
                toast?.ShowBannerToast($"{pr.Spec.LabelCn} 仍在冷却中（还剩 {Mathf.CeilToInt(pr.NextReadyTime - Time.time)} 秒）。", 2.8f);
                return;
            }

            switch (pr.Spec.InteractKind)
            {
                case InteriorInteractKind.LootContainer:
                    HandleLootContainer(pr);
                    break;
                case InteriorInteractKind.CommandSecurityHack:
                    HandleSecurityHack(pr, site, toast);
                    break;
                case InteriorInteractKind.CommandTacticalMap:
                    HandleTacticalMap(pr, site, player, toast);
                    break;
                case InteriorInteractKind.ArmoryWeaponBench:
                    HandleWeaponBench(pr, player, toast);
                    break;
                case InteriorInteractKind.BarracksRestBed:
                    HandleRestBed(pr, site, player, toast);
                    break;
                case InteriorInteractKind.BarracksFoodWater:
                    HandleFoodWater(pr, player, toast);
                    break;
                case InteriorInteractKind.PowerBreakerSwitch:
                    HandleBreakerSwitch(pr, site, toast);
                    break;
                case InteriorInteractKind.PowerBatteryCharger:
                    HandleBatteryCharger(pr, site, player, toast);
                    break;
                case InteriorInteractKind.MedSurgicalHeal:
                    HandleSurgicalHeal(pr, site, player, toast);
                    break;
                case InteriorInteractKind.HangarVehicleMechBay:
                    HandleHangarBayRepair(pr, site, player, toast);
                    break;
            }
        }

        private static InventoryData EnsurePropInventory(PropRuntime pr)
        {
            if (pr == null || pr.Spec == null || pr.Bundle == null) return null;
            if (pr.Inventory != null) return pr.Inventory;
            var inv = NemesisInteriorContainers.GetOrCreateInventory(pr.ContainerKey, pr.Bundle.Site, pr.Spec);
            pr.Inventory = inv;
            if (inv != null) pr.LastInvFingerprint = NemesisInteriorContainers.ComputeInventoryFingerprint(inv);
            return inv;
        }

        private static void HandleLootContainer(PropRuntime pr)
        {
            var inv = EnsurePropInventory(pr);
            if (inv == null) return;
            bool wasUninspected = !inv.inspected;
            inv.inspected = true;
            if (wasUninspected)
            {
                NemesisInteriorContainers.MarkDirty();
                pr.InteractAdded = false;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pr.GroundFootPos, 0.22f);
            }
            string title = !string.IsNullOrEmpty(pr.Spec.LabelCn) ? pr.Spec.LabelCn : "军用储物";
            inv.inventoryTitleName = title;
            try
            {
                var pp = PlayerPanel.instance;
                if (pp != null) pp.OpenPanel();
                var panel = LootInventoryPanel.instance;
                if (panel != null) panel.OpenPanel(inv, title, null);
                if (pr.Spec.IsDisplayRack) RefreshRackDisplay(pr);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 打开室内家具容器失败: " + ex.Message);
            }
        }

        private enum RackSlotPrefer
        {
            Any = 0,
            Weapon = 1,
            Head = 2,
            Torso = 3,
            Backpack = 4,
            Boots = 5,
        }

        private readonly struct RackSlotDef
        {
            public readonly float LocalX;
            public readonly float LocalY;
            public readonly float MaxW;
            public readonly float MaxH;
            public readonly float MaxScale;
            public readonly bool AutoRotateVertical;
            public readonly bool Hidden;
            public readonly RackSlotPrefer Prefer;

            public RackSlotDef(float px, float py, int sprW, int sprH, float maxWpx, float maxHpx,
                RackSlotPrefer prefer = RackSlotPrefer.Any, bool autoRotVert = false, bool hidden = false, float maxScale = 1.35f)
            {
                LocalX = (px - sprW * 0.5f) / 32f;
                LocalY = (sprH - py) / 32f;
                MaxW = maxWpx / 32f;
                MaxH = maxHpx / 32f;
                MaxScale = maxScale;
                AutoRotateVertical = autoRotVert;
                Hidden = hidden;
                Prefer = prefer;
            }
        }

        private static RackSlotDef[] GetRackSlots(InteriorLootKind kind, int dir)
        {
            int d = ((dir % 4) + 4) % 4;
            switch (kind)
            {
                case InteriorLootKind.GunRack:
                    if (d == 1) // North closed X-braced backplate: hide items cleanly behind backplate
                    {
                        return new[]
                        {
                            new RackSlotDef(13.5f, 28f, 44, 56, 9f, 30f, RackSlotPrefer.Weapon, true, hidden: true),
                            new RackSlotDef(22.0f, 28f, 44, 56, 9f, 30f, RackSlotPrefer.Weapon, true, hidden: true),
                            new RackSlotDef(30.5f, 28f, 44, 56, 9f, 30f, RackSlotPrefer.Weapon, true, hidden: true),
                        };
                    }
                    if (d == 2) // East side open rack profile (28x56)
                    {
                        return new[]
                        {
                            new RackSlotDef(15.5f, 28f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                            new RackSlotDef(18.5f, 29f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                            new RackSlotDef(21.5f, 30f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                        };
                    }
                    if (d == 3) // West side mirrored (28x56)
                    {
                        return new[]
                        {
                            new RackSlotDef(12.5f, 28f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                            new RackSlotDef(9.5f, 29f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                            new RackSlotDef(6.5f, 30f, 28, 56, 7f, 30f, RackSlotPrefer.Weapon, true),
                        };
                    }
                    return new[] // South (44x56)
                    {
                        new RackSlotDef(13.5f, 29f, 44, 56, 9f, 32f, RackSlotPrefer.Weapon, true),
                        new RackSlotDef(22.0f, 29f, 44, 56, 9f, 32f, RackSlotPrefer.Weapon, true),
                        new RackSlotDef(30.5f, 29f, 44, 56, 9f, 32f, RackSlotPrefer.Weapon, true),
                    };

                case InteriorLootKind.ArmorStand:
                    if (d == 2 || d == 3) // East/West (24x54)
                    {
                        return new[]
                        {
                            new RackSlotDef(12f, 9.5f, 24, 54, 12f, 12f, RackSlotPrefer.Head),
                            new RackSlotDef(12f, 26.5f, 24, 54, 14f, 22f, RackSlotPrefer.Torso),
                        };
                    }
                    return new[] // South/North (34x54)
                    {
                        new RackSlotDef(17f, 9.5f, 34, 54, 13f, 12f, RackSlotPrefer.Head),
                        new RackSlotDef(17f, 26.5f, 34, 54, 19f, 22f, RackSlotPrefer.Torso),
                    };

                case InteriorLootKind.GearCubby:
                    if (d == 1) // North (60x44): top shelf visible, rear cubbies occluded by solid back panel
                    {
                        return new[]
                        {
                            new RackSlotDef(20f, 12f, 60, 44, 14f, 12f, RackSlotPrefer.Backpack),
                            new RackSlotDef(40f, 12f, 60, 44, 14f, 12f, RackSlotPrefer.Backpack),
                            new RackSlotDef(14.5f, 31f, 60, 44, 10f, 10f, RackSlotPrefer.Boots, hidden: true),
                            new RackSlotDef(30f, 31f, 60, 44, 10f, 10f, RackSlotPrefer.Boots, hidden: true),
                            new RackSlotDef(45.5f, 31f, 60, 44, 10f, 10f, RackSlotPrefer.Boots, hidden: true),
                        };
                    }
                    if (d == 2) // East (36x52)
                    {
                        return new[]
                        {
                            new RackSlotDef(15f, 10f, 36, 52, 13f, 13f, RackSlotPrefer.Backpack),
                            new RackSlotDef(22f, 11f, 36, 52, 13f, 13f, RackSlotPrefer.Backpack),
                            new RackSlotDef(24f, 31f, 36, 52, 10f, 12f, RackSlotPrefer.Boots),
                            new RackSlotDef(24f, 38f, 36, 52, 10f, 11f, RackSlotPrefer.Boots),
                            new RackSlotDef(24f, 24f, 36, 52, 10f, 11f, RackSlotPrefer.Boots, hidden: true),
                        };
                    }
                    if (d == 3) // West (36x52)
                    {
                        return new[]
                        {
                            new RackSlotDef(21f, 10f, 36, 52, 13f, 13f, RackSlotPrefer.Backpack),
                            new RackSlotDef(14f, 11f, 36, 52, 13f, 13f, RackSlotPrefer.Backpack),
                            new RackSlotDef(12f, 31f, 36, 52, 10f, 12f, RackSlotPrefer.Boots),
                            new RackSlotDef(12f, 38f, 36, 52, 10f, 11f, RackSlotPrefer.Boots),
                            new RackSlotDef(12f, 24f, 36, 52, 10f, 11f, RackSlotPrefer.Boots, hidden: true),
                        };
                    }
                    return new[] // South (60x44)
                    {
                        new RackSlotDef(20f, 10.5f, 60, 44, 16f, 14f, RackSlotPrefer.Backpack),
                        new RackSlotDef(40f, 10.5f, 60, 44, 16f, 14f, RackSlotPrefer.Backpack),
                        new RackSlotDef(14.5f, 31f, 60, 44, 12f, 12f, RackSlotPrefer.Boots),
                        new RackSlotDef(30f, 31f, 60, 44, 12f, 12f, RackSlotPrefer.Boots),
                        new RackSlotDef(45.5f, 31f, 60, 44, 12f, 12f, RackSlotPrefer.Boots),
                    };

                case InteriorLootKind.MechPartsRack:
                    if (d == 2) // East (32x56)
                    {
                        return new[]
                        {
                            new RackSlotDef(12f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(16.5f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(21f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(12f, 36.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(16.5f, 36.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(21f, 36.5f, 32, 56, 8.5f, 11f),
                        };
                    }
                    if (d == 3) // West (32x56)
                    {
                        return new[]
                        {
                            new RackSlotDef(20f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(15.5f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(11f, 17.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(20f, 36.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(15.5f, 36.5f, 32, 56, 8.5f, 11f),
                            new RackSlotDef(11f, 36.5f, 32, 56, 8.5f, 11f),
                        };
                    }
                    return new[] // South/North (56x54)
                    {
                        new RackSlotDef(15.5f, 24f, 56, 54, 11f, 12f),
                        new RackSlotDef(28.0f, 24f, 56, 54, 11f, 12f),
                        new RackSlotDef(40.5f, 24f, 56, 54, 11f, 12f),
                        new RackSlotDef(15.5f, 42.5f, 56, 54, 11f, 12f),
                        new RackSlotDef(28.0f, 42.5f, 56, 54, 11f, 12f),
                        new RackSlotDef(40.5f, 42.5f, 56, 54, 11f, 12f),
                    };

                default:
                    return Array.Empty<RackSlotDef>();
            }
        }

        private static void EnsureRackSlotRenderers(PropRuntime pr, int renderLayer, int sortLayerId)
        {
            if (pr == null || (pr.VisualNode == null && pr.Sg == null) || pr.RackItemSrs.Count > 0) return;
            Transform rackParent = pr.VisualNode != null ? pr.VisualNode.transform : pr.Sg.transform;
            var slots = GetRackSlots(pr.Spec.LootKind, 0);
            for (int i = 0; i < slots.Length; i++)
            {
                var go = new GameObject("RackItem_" + i);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = renderLayer;
                go.transform.SetParent(rackParent, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingLayerID = sortLayerId;
                sr.sortingOrder = 1 + i;
                sr.color = new Color(0.95f, 0.95f, 0.95f, 1f);
                NemesisAssets.ApplyLitMaterial(sr);
                sr.enabled = false;
                pr.RackItemSrs.Add(sr);
            }
        }

        private static RackSlotPrefer ClassifyDisplayCategory(ItemManager im, ItemData item)
        {
            if (item == null || im == null) return RackSlotPrefer.Any;
            try
            {
                var attr = im.FindItemAttrById(item.itemId);
                if (attr == null) return RackSlotPrefer.Any;
                if (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.MeleeWeapon)
                    return RackSlotPrefer.Weapon;
                if (attr.itemType == ItemType.Backpack)
                    return RackSlotPrefer.Backpack;
                if (attr.itemType == ItemType.FaceMask || attr.IsHeadDecoration)
                    return RackSlotPrefer.Head;
                if (attr.itemType == ItemType.Cloak)
                    return RackSlotPrefer.Torso;
                if (attr.itemType == ItemType.Clothing)
                {
                    int mod = item.itemId % 10;
                    string en = (attr.ItemName_EN ?? string.Empty).ToLowerInvariant();
                    string cn = attr.ItemName ?? string.Empty;
                    if (mod == 0 || en.Contains("helmet") || en.Contains("hat") || en.Contains("cap") || cn.Contains("盔") || cn.Contains("帽"))
                        return RackSlotPrefer.Head;
                    if (mod == 3 || en.Contains("boot") || en.Contains("shoe") || cn.Contains("靴") || cn.Contains("鞋"))
                        return RackSlotPrefer.Boots;
                    return RackSlotPrefer.Torso;
                }
            }
            catch { }
            return RackSlotPrefer.Any;
        }

        private static void RefreshRackDisplay(PropRuntime pr)
        {
            if (pr == null || pr.Spec == null || !pr.Spec.IsDisplayRack || pr.RackItemSrs.Count == 0)
                return;

            var slots = GetRackSlots(pr.Spec.LootKind, pr.CurrentDirection);
            for (int i = 0; i < pr.RackItemSrs.Count; i++)
            {
                var sr = pr.RackItemSrs[i];
                if (sr == null) continue;
                sr.sprite = null;
                sr.enabled = false;
            }

            if (pr.Inventory == null || pr.Inventory.itemList == null || pr.Inventory.itemList.Count == 0 || slots.Length == 0)
                return;

            var im = ItemManager.instance;
            if (im == null) return;

            var items = pr.Inventory.itemList;
            int itemCount = items.Count;
            var assigned = new ItemData[slots.Length];
            var usedItem = new bool[itemCount];

            // Pass 1: Match preferred category per slot (e.g. Helmet on top peg, Vest on chest bar, Boots in cubbies)
            for (int s = 0; s < slots.Length; s++)
            {
                if (slots[s].Prefer == RackSlotPrefer.Any) continue;
                for (int k = 0; k < itemCount; k++)
                {
                    if (usedItem[k]) continue;
                    var it = items[k];
                    if (it == null || it.itemId < 0) continue;
                    if (ClassifyDisplayCategory(im, it) == slots[s].Prefer)
                    {
                        assigned[s] = it;
                        usedItem[k] = true;
                        break;
                    }
                }
            }

            // Pass 2: Fill any remaining slots with whatever else player placed inside
            for (int s = 0; s < slots.Length; s++)
            {
                if (assigned[s] != null) continue;
                for (int k = 0; k < itemCount; k++)
                {
                    if (usedItem[k]) continue;
                    var it = items[k];
                    if (it == null || it.itemId < 0) continue;
                    assigned[s] = it;
                    usedItem[k] = true;
                    break;
                }
            }

            // Apply sprites, rotation & accurate content centering
            for (int s = 0; s < slots.Length && s < pr.RackItemSrs.Count; s++)
            {
                var sr = pr.RackItemSrs[s];
                var slot = slots[s];
                var it = assigned[s];
                if (sr == null || it == null || slot.Hidden) continue;

                Sprite sp = null;
                try { sp = im.GetItemSprite(it); } catch { }
                if (sp == null)
                {
                    try { sp = im.GetItemSprite(it.itemId); } catch { }
                }
                if (sp == null) continue;

                float ppu = sp.pixelsPerUnit > 0f ? sp.pixelsPerUnit : 32f;
                Rect r = sp.rect;
                Rect cr = r;
                try { cr = im.GetSpriteContentRect(sp); } catch { cr = r; }
                if (cr.width <= 1f || cr.height <= 1f) cr = r;

                float effW = Mathf.Max(0.12f, cr.width / ppu);
                float effH = Mathf.Max(0.12f, cr.height / ppu);
                bool rot90 = slot.AutoRotateVertical && effW > effH * 1.15f;

                float fitW = rot90 ? effH : effW;
                float fitH = rot90 ? effW : effH;
                float scale = Mathf.Clamp(Mathf.Min(slot.MaxW / fitW, slot.MaxH / fitH), 0.14f, slot.MaxScale);

                // Compute offset of content center relative to sprite pivot in local sprite coords
                float dxPx = (cr.x - r.x + cr.width * 0.5f) - sp.pivot.x;
                float dyPx = (cr.y - r.y + cr.height * 0.5f) - sp.pivot.y;
                float offX = (dxPx / ppu) * scale;
                float offY = (dyPx / ppu) * scale;
                if (rot90)
                {
                    // Rotate +90 deg CCW around Z: (offX, offY) -> (-offY, offX)
                    float tmp = offX;
                    offX = -offY;
                    offY = tmp;
                }

                sr.sprite = sp;
                sr.sortingOrder = 1 + s;
                sr.transform.localScale = new Vector3(scale, scale, 1f);
                sr.transform.localRotation = rot90 ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
                sr.transform.localPosition = new Vector3(slot.LocalX - offX, slot.LocalY - offY, 0f);
                sr.enabled = true;
            }
        }

        private static void HandleSecurityHack(PropRuntime pr, IronCitadelSite site, NemesisManager toast)
        {
            if (site.PowerCut)
            {
                toast?.ShowBannerToast("指挥终端处于断电状态，无法接入基地安防网络。", 3.2f);
                return;
            }
            pr.NextReadyTime = Time.time + 120f;
            site.SecuritySuppressedUntil = Time.time + 90f;
            site.AlarmActive = false;
            site.AlarmExpireTime = 0f;
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, pr.WorldPos, 0.72f);

            if (NemesisFactionDiplomacy.WantedStars > 0 && NemesisFactionDiplomacy.WantedStars <= 2)
            {
                NemesisFactionDiplomacy.ClearWantedStars(silent: false);
                toast?.ShowBannerToast(
                    $"【安防骇入】已接入 {site.DisplayName} 总控！探照灯与防盗激光离线 90 秒，低星铁幕警戒已清除！", 5.5f);
            }
            else
            {
                toast?.ShowBannerToast(
                    $"【安防骇入】已压制 {site.DisplayName} 探照灯与金库激光防线 90 秒！", 5.0f);
            }
        }

        private static void HandleTacticalMap(
            PropRuntime pr, IronCitadelSite curSite, HumanCharacterController player, NemesisManager toast)
        {
            pr.NextReadyTime = Time.time + 15f;
            Vector2 pPos = player.transform.position;
            var sb = new StringBuilder(192);
            sb.Append($"【战术沙盘 · {curSite.DisplayName}】周边铁幕据点态势：");

            int shown = 0;
            for (int i = 0; i < NemesisIronCitadel.CurrentSites.Count && shown < 5; i++)
            {
                var s = NemesisIronCitadel.CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                Vector2 delta = s.GetWorldCenter() - pPos;
                float dist = delta.magnitude;
                string dir = DirectionCn(delta);
                string kindStr = s.Kind == CitadelSiteKind.CitadelHq2x2 ? "司令部" : "前哨";
                string pwrStr = s.PowerCut ? "断电" : "正常";
                if (shown > 0) sb.Append(" | ");
                sb.Append($"{s.DisplayName}({kindStr},{pwrStr}) {dir}约{Mathf.RoundToInt(dist)}m");
                shown++;
            }
            if (shown == 0) sb.Append("暂无其他已登记据点");
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pr.WorldPos, 0.35f);
            toast?.ShowBannerToast(sb.ToString(), 7.5f);
        }

        private static string DirectionCn(Vector2 d)
        {
            if (d.sqrMagnitude < 225f) return "本区";
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            if (ang < 0f) ang += 360f;
            if (ang >= 337.5f || ang < 22.5f) return "正东";
            if (ang < 67.5f) return "东北";
            if (ang < 112.5f) return "正北";
            if (ang < 157.5f) return "西北";
            if (ang < 202.5f) return "正西";
            if (ang < 247.5f) return "西南";
            if (ang < 292.5f) return "正南";
            return "东南";
        }

        private static void HandleWeaponBench(PropRuntime pr, HumanCharacterController player, NemesisManager toast)
        {
            var cd = player.characterData;
            var eq = cd != null ? cd.characterEquipmentData : null;
            if (eq == null)
            {
                toast?.ShowBannerToast("未检测到可保养的随身武器装备。", 2.8f);
                return;
            }

            float maxDur = InventoryData.MAX_ITEM_DURABILITY > 1f ? InventoryData.MAX_ITEM_DURABILITY : 100f;
            var targets = new List<ItemData>(4);
            if (eq.weaponItemDataAry != null)
            {
                for (int i = 0; i < eq.weaponItemDataAry.Length; i++)
                {
                    var w = eq.weaponItemDataAry[i];
                    if (w != null && !targets.Contains(w)) targets.Add(w);
                }
            }
            if (eq.currentWeaponItemData != null && !targets.Contains(eq.currentWeaponItemData))
            {
                targets.Add(eq.currentWeaponItemData);
            }

            int repaired = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var w = targets[i];
                if (w.durability < maxDur - 0.1f)
                {
                    w.durability = Mathf.Min(maxDur, w.durability + maxDur * 0.35f);
                    repaired++;
                }
            }

            if (repaired == 0)
            {
                toast?.ShowBannerToast("装备栏中的所有武器都处于完好满耐久状态，无需保养。", 3.2f);
                return;
            }

            try { player.RefreshAllEquippedItemVisuals(); } catch { }
            pr.NextReadyTime = Time.time + 60f;
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pr.WorldPos, 0.55f);
            toast?.ShowBannerToast($"【军械维护台】已清理上油并维护 {repaired} 把随身武器，耐久回复 +35%！", 4.2f);
        }

        private static void HandleRestBed(
            PropRuntime pr, IronCitadelSite site, HumanCharacterController player, NemesisManager toast)
        {
            if (site.AlarmActive || NemesisFactionDiplomacy.WantedStars > 0)
            {
                toast?.ShowBannerToast("当前基地正处于警戒交战状态，无法安心躺在床上休整！", 3.5f);
                return;
            }
            var cd = player.characterData;
            var st = cd != null ? cd.characterStatusData : null;
            if (st == null) return;

            pr.NextReadyTime = Time.time + 90f;
            st.energy = st.maxEnergy;
            st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + st.maxFatigue * 0.45f);
            st.hp = Mathf.Min(st.maxhp, st.hp + st.maxhp * 0.15f);
            player.hp = st.hp;
            try { cd.RefreshStatus(); } catch { }

            toast?.ShowBannerToast("【兵营休整】在军用行军床上小憩片刻，体力回满、精神恢复 +45%、生命 +15%！", 4.5f);
        }

        private static void HandleFoodWater(PropRuntime pr, HumanCharacterController player, NemesisManager toast)
        {
            var cd = player.characterData;
            var st = cd != null ? cd.characterStatusData : null;
            if (st == null) return;

            pr.NextReadyTime = Time.time + 120f;
            st.thirst = Mathf.Min(st.maxThirst, st.thirst + st.maxThirst * 0.45f);
            st.hunger = Mathf.Min(st.maxHunger, st.hunger + st.maxHunger * 0.35f);
            try { cd.RefreshStatus(); } catch { }

            toast?.ShowBannerToast("【兵营热食补给】已从保温餐箱补水 +45% 并补充热食饱腹 +35%！", 4.2f);
        }

        private static void HandleBreakerSwitch(PropRuntime pr, IronCitadelSite site, NemesisManager toast)
        {
            if (site.PowerCut)
            {
                toast?.ShowBannerToast("主配电总闸已被拉断，全区处于断电状态。", 3.0f);
                return;
            }
            var rt = NemesisCitadelRuntime.Instance;
            if (rt != null)
            {
                rt.TriggerSiteBlackout(site, pr.WorldPos, silentSwitch: true);
            }
            else
            {
                site.PowerCut = true;
                site.AlarmActive = false;
                NemesisIronCitadel.UnlockSiteVaults(site);
                NemesisIronCitadel.SaveWorldPlan();
                toast?.ShowBannerToast($"【静默拉闸】已切断 {site.DisplayName} 配电总闸！", 4.5f);
            }
            var offSp = NemesisAssets.GetInteriorPropSprite("prop_breaker_off", pr.CurrentDirection);
            if (pr.Sr != null && offSp != null)
            {
                pr.Sr.sprite = offSp;
            }
        }

        private static void HandleBatteryCharger(
            PropRuntime pr, IronCitadelSite site, HumanCharacterController player, NemesisManager toast)
        {
            if (site.PowerCut)
            {
                toast?.ShowBannerToast("基地已断电，大功率充电桩无法供电输出。", 3.2f);
                return;
            }
            var cd = player.characterData;
            var st = cd != null ? cd.characterStatusData : null;
            var im = ItemManager.instance;
            if (cd == null) return;

            int chargedCount = 0;
            try
            {
                var items = cd.GetAllCarriedItemDataList();
                if (items != null && im != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null) continue;
                        var attr = im.FindItemAttrById(it.itemId);
                        if (attr == null) continue;
                        var feat = attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery);
                        var bat = feat != null ? feat.TryCast<ItemFeature_Battery>() : null;
                        if (bat != null && ItemFeature_Battery.GetChargeFraction(it) < 0.995f)
                        {
                            float wh = Mathf.Max(500f, bat.batteryCapacityFloat * 2.5f);
                            if (ItemFeature_Battery.ChargeBattery(it, wh)) chargedCount++;
                        }
                    }
                }
            }
            catch { }

            bool casTopped = false;
            if (st != null && st.casEnergy < 99.5f)
            {
                st.casEnergy = 100f;
                casTopped = true;
                try { cd.RefreshStatus(); } catch { }
            }

            if (chargedCount == 0 && !casTopped)
            {
                toast?.ShowBannerToast("随身电池与外骨骼辅助电源均已满电，无需充电。", 3.2f);
                return;
            }

            pr.NextReadyTime = Time.time + 45f;
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipVoltZap, pr.WorldPos, 0.55f);
            toast?.ShowBannerToast(
                $"【高压充电桩】已为 {chargedCount} 件随身电池设备" + (casTopped ? "及随身电子/外骨骼能源" : "") + "充满电能！", 4.5f);
        }

        private static void HandleSurgicalHeal(
            PropRuntime pr, IronCitadelSite site, HumanCharacterController player, NemesisManager toast)
        {
            if (site.PowerCut)
            {
                toast?.ShowBannerToast("医务哨所已断电，外科急救台无法运行。", 3.2f);
                return;
            }
            var cd = player.characterData;
            var st = cd != null ? cd.characterStatusData : null;
            if (cd == null || st == null) return;

            pr.NextReadyTime = Time.time + 90f;
            try { player.StopAllBleeding(); } catch { }
            try { player.HealAllBodyPartInjuries(); } catch { }

            if (cd.bodypartsData != null && cd.bodypartsData.bodypartDataAry != null)
            {
                var parts = cd.bodypartsData.bodypartDataAry;
                for (int i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    if (part == null) continue;
                    part.hp = part.maxHP;
                    part.bandageData = null;
                    part.bleedingStopTime = -1f;
                    part.bandageExpireTime = -1f;
                }
                try { cd.bodypartsData.OnSleepTimeUpdate(0f, 1f); } catch { }
            }
            try { cd.RefreshBodyPartsStatus(); } catch { }

            st.hp = Mathf.Min(st.maxhp, st.hp + st.maxhp * 0.50f);
            player.hp = st.hp;
            st.bloodVolume = Mathf.Max(st.bloodVolume, CharacterStatusData.maxBloodVolume);
            try { cd.RefreshStatus(); } catch { }

            toast?.ShowBannerToast("【野战急救台】已完成全部位止血清创处理，生命恢复 +50%、血容量回满！", 4.8f);
        }

        private static void HandleHangarBayRepair(
            PropRuntime pr, IronCitadelSite site, HumanCharacterController player, NemesisManager toast)
        {
            if (site.PowerCut)
            {
                toast?.ShowBannerToast("机库处于断电状态，检修泊位无法启动维护臂。", 3.2f);
                return;
            }

            Vector2 bayCenter = pr.Bundle.WorldCenter;
            int fixedVehicles = 0;
            try
            {
                var liveVehs = BasicVehicle.s_liveVehicles;
                if (liveVehs != null)
                {
                    for (int i = 0; i < liveVehs.Count; i++)
                    {
                        var v = liveVehs[i];
                        if (v == null) continue;
                        Vector2 vp = v.transform.position;
                        if (Vector2.Distance(vp, bayCenter) > 15.5f && Vector2.Distance(vp, pr.WorldPos) > 14f)
                            continue;

                        float maxBody = Mathf.Max(100f, v.vehicleBodyWorkHP);
                        if (v.bodyworkData != null)
                        {
                            maxBody = Mathf.Max(100f, v.bodyworkData.maxhp);
                            v.bodyworkData.hp = maxBody;
                        }
                        v.vehicleBodyWorkHP = maxBody;
                        v.inVehicleCharacterDamageTakenFloat = 0f;

                        if (v.vehicleData != null && v.vehicleData.vehiclePartDatas != null)
                        {
                            var plist = v.vehicleData.vehiclePartDatas;
                            for (int p = 0; p < plist.Count; p++)
                            {
                                var vpd = plist[p];
                                if (vpd == null) continue;
                                if (vpd.maxhp > 0f) vpd.hp = vpd.maxhp;
                                vpd.durability = 100f;
                            }
                        }

                        if (v.fuelTankData != null)
                        {
                            v.fuelTankData.fuel = Mathf.Max(v.fuelTankData.fuel, v.vehicleFuelTankSize > 1f ? v.vehicleFuelTankSize : 80f);
                        }
                        if (v.batteryData != null)
                        {
                            v.batteryData.hp = v.batteryData.maxhp;
                            if (v.batteryData.IsBatteryPowerManaged())
                                v.batteryData.SetBatteryPower(v.batteryData.GetBatteryCapacity());
                        }
                        try { v.RefreshVehicleDisplay(); } catch { }
                        fixedVehicles++;
                    }
                }
            }
            catch { }

            int fixedMechs = TryTopUpNearbyTitanMechs(bayCenter, 17f);

            if (fixedVehicles == 0 && fixedMechs == 0)
            {
                toast?.ShowBannerToast("机库检修泊位及门口附近 15m 内未停放载具或重装泰坦机甲。", 3.8f);
                return;
            }

            pr.NextReadyTime = Time.time + 60f;
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pr.WorldPos, 0.75f);
            string msg = fixedMechs > 0
                ? $"【机甲泊位大修】已维护 {fixedVehicles} 台载具（其中 {fixedMechs} 台重装泰坦装甲与核心能量已全部补满）！"
                : $"【机库泊位检修】已为附近 {fixedVehicles} 辆载具修复全部损伤并加满油电！";
            toast?.ShowBannerToast(msg, 5.2f);
        }

        private static int TryTopUpNearbyTitanMechs(Vector2 center, float radius)
        {
            if (!_titanRefSearched)
            {
                _titanRefSearched = true;
                try
                {
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var a = asms[i];
                        if (a == null) continue;
                        var t = a.GetType("ZedTitanMech.TitanMechAttachment", throwOnError: false);
                        if (t != null)
                        {
                            _titanGetAllActiveMechs = t.GetMethod("GetAllActiveMechs", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                            _titanTopUpVitalStats = t.GetMethod("TopUpVitalStats", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                            _titanVehicleField = t.GetField("_vehicle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                            break;
                        }
                    }
                }
                catch { }
            }

            if (_titanGetAllActiveMechs == null || _titanTopUpVitalStats == null) return 0;

            int count = 0;
            try
            {
                var listObj = _titanGetAllActiveMechs.Invoke(null, null) as System.Collections.IList;
                if (listObj == null) return 0;
                for (int i = 0; i < listObj.Count; i++)
                {
                    var mech = listObj[i];
                    if (mech == null) continue;
                    BasicVehicle veh = _titanVehicleField != null ? (_titanVehicleField.GetValue(mech) as BasicVehicle) : null;
                    if (veh != null && Vector2.Distance((Vector2)veh.transform.position, center) > radius)
                        continue;
                    _titanTopUpVitalStats.Invoke(mech, null);
                    count++;
                }
            }
            catch { }
            return count;
        }

        private static float GetPropMaxBlastHp(InteriorPropSpec spec)
        {
            if (spec == null) return 100f;
            if (spec.IsFloorLayer) return 65f;
            switch (spec.PropId)
            {
                case "prop_diesel_gen":
                case "prop_transformer":
                case "prop_hv_switchgear":
                case "prop_ammo_pallet":
                case "prop_server_rack":
                case "prop_med_surgical":
                case "prop_weapon_bench":
                case "prop_hangar_diag":
                case "prop_charger_station":
                    return 150f;
                case "prop_med_iv_cart":
                case "prop_fire_safety":
                case "prop_welder_cart":
                case "prop_coffee_corner":
                case "prop_water_ration":
                case "prop_laser_emitter":
                    return 65f;
                default:
                    return 100f;
            }
        }

        internal static void ApplyExplosionDamage(
            Vector2 center, float radius, float explodeDamage, BasicCharacterController instigator)
        {
            if (BundleList.Count == 0) return;
            int blastVz = instigator != null ? instigator.standVz : -1;

            for (int bIdx = 0; bIdx < BundleList.Count; bIdx++)
            {
                var b = BundleList[bIdx];
                if (b == null || !b.Visible) continue;

                for (int pIdx = 0; pIdx < b.Props.Count; pIdx++)
                {
                    var pr = b.Props[pIdx];
                    if (pr == null || pr.IsDestroyed) continue;

                    float dist = Vector2.Distance(center, pr.GroundFootPos);
                    if (dist > radius + 1.05f) continue;

                    float levelMult = (blastVz < 0 || VoxelSurfaceAnchor.IsSameLevel(blastVz, pr.StandVz)) ? 1.0f : 0.35f;
                    float falloff = Mathf.Clamp(1f - dist / (radius + 1.6f), 0.30f, 1f);
                    float dmg = Mathf.Max(55f, explodeDamage * 1.40f) * falloff * levelMult;

                    pr.Hp -= dmg;
                    if (pr.Hp <= 0f)
                    {
                        DestroyPropRuntime(pr, instigator);
                    }
                    else
                    {
                        pr.HitFlashTimer = 0.10f;
                        if (pr.Sr != null) pr.Sr.color = new Color(1.0f, 0.72f, 0.45f, 1f);
                    }
                }
            }
        }

        private static void DestroyPropRuntime(PropRuntime pr, BasicCharacterController instigator)
        {
            if (pr == null || pr.IsDestroyed) return;
            pr.IsDestroyed = true;
            pr.Hp = 0f;

            if (pr.Spec != null &&
                (pr.Spec.InteractKind == InteriorInteractKind.LootContainer || pr.Spec.IsDisplayRack))
            {
                try
                {
                    var inv = EnsurePropInventory(pr);
                    if (inv != null)
                    {
                        try
                        {
                            var openInv = LootInventoryPanel.CurrentOpenInventoryData;
                            if (openInv != null && openInv.Pointer == inv.Pointer)
                            {
                                LootInventoryPanel.instance?.ClosePanel();
                            }
                        }
                        catch { }

                        if (inv.itemList != null && inv.itemList.Count > 0)
                        {
                            var dropCopy = new List<ItemData>(inv.itemList.Count);
                            for (int i = 0; i < inv.itemList.Count; i++)
                            {
                                var it = inv.itemList[i];
                                if (it == null || it.itemId < 0) continue; // Wood ID=0 is valid!
                                dropCopy.Add(it);
                            }
                            inv.itemList.Clear();
                            for (int i = 0; i < dropCopy.Count; i++)
                            {
                                float ox = UnityEngine.Random.Range(-0.45f, 0.45f);
                                float oy = UnityEngine.Random.Range(-0.45f, 0.45f);
                                Vector3 dropPos = new Vector3(pr.GroundFootPos.x + ox, pr.GroundFootPos.y + oy, 0f);
                                try { VoxelDamageSystem.DropLootItemData(dropCopy[i], dropPos, pr.StandVz); } catch { }
                            }
                        }
                    }
                }
                catch { }
            }

            if (pr.Spec != null && pr.Bundle != null && pr.Bundle.Site != null)
            {
                if (pr.Spec.InteractKind == InteriorInteractKind.PowerBreakerSwitch && !pr.Bundle.Site.PowerCut)
                {
                    var rtMgr = NemesisCitadelRuntime.Instance;
                    if (rtMgr != null)
                    {
                        rtMgr.TriggerSiteBlackout(pr.Bundle.Site, pr.GroundFootPos, silentSwitch: false);
                    }
                    else
                    {
                        pr.Bundle.Site.PowerCut = true;
                        pr.Bundle.Site.AlarmActive = false;
                        NemesisIronCitadel.UnlockSiteVaults(pr.Bundle.Site);
                        NemesisIronCitadel.SaveWorldPlan();
                        NemesisManager.Instance?.ShowBannerToast($"【总闸损毁】{pr.Bundle.Site.DisplayName} 主配电总闸已被炸毁，全区断电！", 4.5f);
                    }
                }
                if (string.Equals(pr.Spec.PropId, "prop_laser_emitter", StringComparison.Ordinal))
                {
                    pr.Bundle.HasLaser = false;
                    if (pr.Bundle.LaserLr != null) pr.Bundle.LaserLr.enabled = false;
                    if (pr.Bundle.LaserGlowLr != null) pr.Bundle.LaserGlowLr.enabled = false;
                }
            }

            NemesisInteriorContainers.MarkPropDestroyed(pr.ContainerKey);

            if (pr.ColliderId != 0)
            {
                ByColliderId.Remove(pr.ColliderId);
                pr.ColliderId = 0;
            }
            if (pr.Collider != null) pr.Collider.enabled = false;

            if (pr.InteractAdded && pr.InteractGo != null)
            {
                try { InteractManager.instance?.RemoveInteract(pr.InteractGo); } catch { }
                pr.InteractAdded = false;
            }

            pr.RackItemSrs.Clear();
            if (pr.Go != null)
            {
                UnityEngine.Object.Destroy(pr.Go);
                pr.Go = null;
                pr.VisualNode = null;
                pr.ColGo = null;
                pr.Sr = null;
            }

            NemesisTacticalProps.SpawnFireSparkBurst(pr.GroundFootPos, 5);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pr.GroundFootPos, 0.42f);

            var player = GameController.instance?.playerCharacter;
            if (instigator != null && player != null && instigator.Pointer == player.Pointer)
            {
                string label = pr.Spec != null && !string.IsNullOrEmpty(pr.Spec.LabelCn) ? pr.Spec.LabelCn : "室内设施";
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                    1, 10, $"炸毁钢铁秩序基地{label}", pr.GroundFootPos);
            }
        }
    }
}
