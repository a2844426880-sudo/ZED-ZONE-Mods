using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedNemesis
{
    internal sealed class VoxelRect4
    {
        public float X0;
        public float Y0;
        public float X1;
        public float Y1;
    }

    internal sealed class VoxelDoorDef
    {
        public int X;
        public int Y;
        public int W;
        public int HVoxels;
        public string Kind;
        public string Side;
        public int Floor;
    }

    internal sealed class VoxelWindowDef
    {
        public int X;
        public int Y;
        public string Side;
        public int Floor;
        public bool VanillaWindow;
    }

    internal sealed class VoxelGlassPanelDef
    {
        public int X0;
        public int Y0;
        public int X1;
        public int Y1;
        public int Vz0;
        public int Vz1;
        public int Floor;
    }

    internal sealed class VoxelStairDef
    {
        public float X;
        public float Y;
        public float W;
        public float Len;
        public int FromVz;
        public int ToVz;
        public string Dir;
    }

    internal sealed class VoxelInsideWallDef
    {
        public bool Horizontal;
        public int X;
        public int Y;
        public int Span;
        public int DoorOffset;
        public bool AlignLeft;
        public bool AlignRight;
        public int Floor;
    }

    internal sealed class VoxelLaserDef
    {
        public float X0;
        public float X1;
        public float Y;
        public int Floor;
    }

    internal sealed class VoxelPropDef
    {
        public string PropId;
        public string LabelCn;
        public float Lx;
        public float Ly;
        public int Dir;
        public bool IsFloorLayer;
    }

    internal sealed class VoxelRooftopPropDef
    {
        public string Sprite;
        public float Gx;
        public float Gy;
        public int Lift;
    }

    internal sealed class VoxelUpperPassageDef
    {
        public bool Horizontal;
        public int TileX;
        public int TileY;
        public bool RightEdge;
        public bool TopEdge;
        public int Start;
        public int Count;
    }

    internal sealed class VoxelBlueprintDef
    {
        public string RoleTag;
        public string LabelCn;
        public int BboxW;
        public int BboxH;
        public int MaxFloor;
        public float WallHeightM;
        public float ClearHeightM;
        public string PrimaryStyle;
        public string SecondaryStyle;
        public string RoofBadge;

        public bool[,] FloorCells;
        public bool[,] WestHighBayCells;
        public bool[,] EastTwoStoryCells;
        public bool[,] Catwalk2FCells;
        public bool[,] Upper2FCells;
        public bool[,] UpperClosed2FCells;
        public bool[,] Terrace2FCells;

        public bool HasWestHighBay;
        public bool HasEastTwoStory;
        public bool HasCatwalk2F;
        public bool HasUpper2F;
        public bool HasUpperClosed2F;
        public bool HasTerrace2F;

        public readonly List<VoxelRect4> ClearNoPropZones1F = new List<VoxelRect4>(4);
        public readonly List<VoxelDoorDef> Doors = new List<VoxelDoorDef>(4);
        public readonly List<VoxelWindowDef> Windows = new List<VoxelWindowDef>(16);
        public readonly List<VoxelGlassPanelDef> VoxelGlassPanels = new List<VoxelGlassPanelDef>(4);
        public readonly List<VoxelStairDef> Stairs = new List<VoxelStairDef>(2);
        public readonly List<VoxelInsideWallDef> InsideWalls = new List<VoxelInsideWallDef>(6);
        public readonly List<VoxelLaserDef> Lasers = new List<VoxelLaserDef>(2);
        public readonly List<VoxelPropDef> Props1F = new List<VoxelPropDef>(20);
        public readonly List<VoxelPropDef> Props2F = new List<VoxelPropDef>(12);
        public readonly List<LocalPoint2D> TerraceSandbags = new List<LocalPoint2D>(8);
        public readonly List<VoxelRooftopPropDef> RooftopProps = new List<VoxelRooftopPropDef>(6);
        public readonly List<VoxelUpperPassageDef> UpperDoorPassages = new List<VoxelUpperPassageDef>(4);

        public bool HasCell(bool[,] mask, int x, int y)
        {
            if (mask == null || (uint)x >= (uint)BboxW || (uint)y >= (uint)BboxH) return false;
            return mask[x, y];
        }
    }

    internal static class VoxelBlueprintCatalog
    {
        private static bool _loaded;
        private static readonly Dictionary<string, VoxelBlueprintDef> ByTag =
            new Dictionary<string, VoxelBlueprintDef>(StringComparer.OrdinalIgnoreCase);

        private static string _overrideBlueprintPath;

        internal static void SetBlueprintPathForTest(string path)
        {
            _overrideBlueprintPath = path;
            _loaded = false;
        }

        internal static bool EnsureLoaded(string modDir = null)
        {
            if (_loaded && ByTag.Count > 0) return true;
            _loaded = true;
            ByTag.Clear();

            string path = _overrideBlueprintPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                string root = !string.IsNullOrEmpty(modDir)
                    ? modDir
                    : (!string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".");
                path = Path.Combine(root, "assets", "voxel_styles", "iron_voxel_blueprints.json");
            }
            if (!File.Exists(path))
            {
                if (string.IsNullOrEmpty(_overrideBlueprintPath))
                    ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到体素建筑蓝图: " + path);
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                    var def = ParseBlueprint(prop.Name, prop.Value);
                    if (def != null) ByTag[def.RoleTag] = def;
                }
                if (string.IsNullOrEmpty(_overrideBlueprintPath))
                    ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 已加载定制体素建筑蓝图 {ByTag.Count} 栋。");
                return ByTag.Count > 0;
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(_overrideBlueprintPath))
                    ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 解析体素建筑蓝图失败: " + ex.Message);
                return false;
            }
        }

        internal static VoxelBlueprintDef GetBlueprint(string tag)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(tag)) return null;
            return ByTag.TryGetValue(tag, out var d) ? d : null;
        }

        internal static bool IsCellInsideBlueprint(string tag, int lx, int ly)
        {
            var bp = GetBlueprint(tag);
            if (bp == null) return false;
            return bp.HasCell(bp.FloorCells, lx, ly);
        }

        private static bool[,] ParseCellArray(JsonElement obj, string key, int w, int h, out bool any)
        {
            any = false;
            var mask = new bool[w, h];
            if (!obj.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array)
                return mask;
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2) continue;
                int x = item[0].GetInt32();
                int y = item[1].GetInt32();
                if ((uint)x < (uint)w && (uint)y < (uint)h)
                {
                    mask[x, y] = true;
                    any = true;
                }
            }
            return mask;
        }

        private static string GetStr(JsonElement obj, string key, string fallback = "")
        {
            return obj.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.String
                ? (el.GetString() ?? fallback)
                : fallback;
        }

        private static int GetInt(JsonElement obj, string key, int fallback = 0)
        {
            return obj.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number
                ? el.GetInt32()
                : fallback;
        }

        private static float GetFloat(JsonElement obj, string key, float fallback = 0f)
        {
            return obj.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number
                ? (float)el.GetDouble()
                : fallback;
        }

        private static bool GetBool(JsonElement obj, string key, bool fallback = false)
        {
            if (!obj.TryGetProperty(key, out var el)) return fallback;
            if (el.ValueKind == JsonValueKind.True) return true;
            if (el.ValueKind == JsonValueKind.False) return false;
            return fallback;
        }

        private static VoxelBlueprintDef ParseBlueprint(string fallbackKey, JsonElement el)
        {
            int w = Math.Max(4, GetInt(el, "bboxW", 16));
            int h = Math.Max(4, GetInt(el, "bboxH", 16));

            var bp = new VoxelBlueprintDef
            {
                RoleTag = GetStr(el, "roleTag", fallbackKey),
                LabelCn = GetStr(el, "labelCn", fallbackKey),
                BboxW = w,
                BboxH = h,
                MaxFloor = Math.Max(1, GetInt(el, "maxFloor", 1)),
                WallHeightM = GetFloat(el, "wallHeightM", 6.0f),
                ClearHeightM = GetFloat(el, "clearHeightM", 3.0f),
                PrimaryStyle = GetStr(el, "primaryStyle", "iron_cmd_armor"),
                SecondaryStyle = GetStr(el, "secondaryStyle", "iron_cmd_armor"),
                RoofBadge = GetStr(el, "roofBadge", ""),
            };

            bp.FloorCells = ParseCellArray(el, "floorCells", w, h, out _);
            bp.WestHighBayCells = ParseCellArray(el, "westHighBayCells", w, h, out bp.HasWestHighBay);
            bp.EastTwoStoryCells = ParseCellArray(el, "eastTwoStoryCells", w, h, out bp.HasEastTwoStory);
            bp.Catwalk2FCells = ParseCellArray(el, "catwalk2FCells", w, h, out bp.HasCatwalk2F);
            bp.Upper2FCells = ParseCellArray(el, "upper2FCells", w, h, out bp.HasUpper2F);
            bp.UpperClosed2FCells = ParseCellArray(el, "upperClosed2FCells", w, h, out bp.HasUpperClosed2F);
            bp.Terrace2FCells = ParseCellArray(el, "terrace2FCells", w, h, out bp.HasTerrace2F);

            if (el.TryGetProperty("clearNoPropZones1F", out var nzEl) && nzEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var z in nzEl.EnumerateArray())
                {
                    if (z.ValueKind != JsonValueKind.Array || z.GetArrayLength() < 4) continue;
                    bp.ClearNoPropZones1F.Add(new VoxelRect4
                    {
                        X0 = (float)z[0].GetDouble(),
                        Y0 = (float)z[1].GetDouble(),
                        X1 = (float)z[2].GetDouble(),
                        Y1 = (float)z[3].GetDouble(),
                    });
                }
            }

            if (el.TryGetProperty("doors", out var doorsEl) && doorsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in doorsEl.EnumerateArray())
                {
                    bp.Doors.Add(new VoxelDoorDef
                    {
                        X = GetInt(d, "x"),
                        Y = GetInt(d, "y"),
                        W = Math.Max(1, GetInt(d, "w", 1)),
                        HVoxels = Math.Max(4, GetInt(d, "hVoxels", 6)),
                        Kind = GetStr(d, "kind", "blast_single"),
                        Side = GetStr(d, "side", "south"),
                        Floor = Math.Max(1, GetInt(d, "floor", 1)),
                    });
                }
            }

            if (el.TryGetProperty("windows", out var winEl) && winEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var wObj in winEl.EnumerateArray())
                {
                    bp.Windows.Add(new VoxelWindowDef
                    {
                        X = GetInt(wObj, "x"),
                        Y = GetInt(wObj, "y"),
                        Side = GetStr(wObj, "side", "south"),
                        Floor = Math.Max(1, GetInt(wObj, "floor", 1)),
                        VanillaWindow = GetBool(wObj, "vanillaWindow", true),
                    });
                }
            }

            if (el.TryGetProperty("voxelGlassPanels", out var gpEl) && gpEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var gp in gpEl.EnumerateArray())
                {
                    bp.VoxelGlassPanels.Add(new VoxelGlassPanelDef
                    {
                        X0 = GetInt(gp, "x0"),
                        Y0 = GetInt(gp, "y0"),
                        X1 = GetInt(gp, "x1"),
                        Y1 = GetInt(gp, "y1"),
                        Vz0 = GetInt(gp, "vz0", 7),
                        Vz1 = GetInt(gp, "vz1", 11),
                        Floor = Math.Max(1, GetInt(gp, "floor", 2)),
                    });
                }
            }

            if (el.TryGetProperty("stairs", out var stEl) && stEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var st in stEl.EnumerateArray())
                {
                    bp.Stairs.Add(new VoxelStairDef
                    {
                        X = GetFloat(st, "x"),
                        Y = GetFloat(st, "y"),
                        W = GetFloat(st, "w", 2.0f),
                        Len = GetFloat(st, "len", 2.5f),
                        FromVz = GetInt(st, "fromVz", 0),
                        ToVz = GetInt(st, "toVz", 6),
                        Dir = GetStr(st, "dir", "north"),
                    });
                }
            }

            if (el.TryGetProperty("insideWalls", out var iwEl) && iwEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var iw in iwEl.EnumerateArray())
                {
                    bp.InsideWalls.Add(new VoxelInsideWallDef
                    {
                        Horizontal = GetBool(iw, "horizontal", false),
                        X = GetInt(iw, "x"),
                        Y = GetInt(iw, "y"),
                        Span = Math.Max(1, GetInt(iw, "span", 4)),
                        DoorOffset = GetInt(iw, "doorOffset", -1),
                        AlignLeft = GetBool(iw, "alignLeft", false),
                        AlignRight = GetBool(iw, "alignRight", false),
                        Floor = Math.Max(1, GetInt(iw, "floor", 1)),
                    });
                }
            }

            if (el.TryGetProperty("lasers", out var lzEl) && lzEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var lz in lzEl.EnumerateArray())
                {
                    bp.Lasers.Add(new VoxelLaserDef
                    {
                        X0 = GetFloat(lz, "x0"),
                        X1 = GetFloat(lz, "x1"),
                        Y = GetFloat(lz, "y"),
                        Floor = Math.Max(1, GetInt(lz, "floor", 1)),
                    });
                }
            }

            void ParseProps(string key, List<VoxelPropDef> dst)
            {
                if (!el.TryGetProperty(key, out var pEl) || pEl.ValueKind != JsonValueKind.Array) return;
                foreach (var p in pEl.EnumerateArray())
                {
                    dst.Add(new VoxelPropDef
                    {
                        PropId = GetStr(p, "propId"),
                        LabelCn = GetStr(p, "labelCn"),
                        Lx = GetFloat(p, "lx"),
                        Ly = GetFloat(p, "ly"),
                        Dir = GetInt(p, "dir", 0),
                        IsFloorLayer = GetBool(p, "floor", false),
                    });
                }
            }
            ParseProps("props1F", bp.Props1F);
            ParseProps("props2F", bp.Props2F);

            if (el.TryGetProperty("terraceSandbags", out var sbEl) && sbEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var sb in sbEl.EnumerateArray())
                {
                    if (sb.ValueKind != JsonValueKind.Array || sb.GetArrayLength() < 2) continue;
                    bp.TerraceSandbags.Add(new LocalPoint2D((float)sb[0].GetDouble(), (float)sb[1].GetDouble()));
                }
            }

            if (el.TryGetProperty("rooftopProps", out var rpEl) && rpEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var rp in rpEl.EnumerateArray())
                {
                    bp.RooftopProps.Add(new VoxelRooftopPropDef
                    {
                        Sprite = GetStr(rp, "sprite"),
                        Gx = GetFloat(rp, "gx"),
                        Gy = GetFloat(rp, "gy"),
                        Lift = GetInt(rp, "lift", 6),
                    });
                }
            }

            if (el.TryGetProperty("upperDoorPassages", out var upEl) && upEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var up in upEl.EnumerateArray())
                {
                    bp.UpperDoorPassages.Add(new VoxelUpperPassageDef
                    {
                        Horizontal = GetBool(up, "horizontal", false),
                        TileX = GetInt(up, "tileX", 0),
                        TileY = GetInt(up, "tileY", 0),
                        RightEdge = GetBool(up, "rightEdge", false),
                        TopEdge = GetBool(up, "topEdge", false),
                        Start = GetInt(up, "start", 0),
                        Count = Math.Max(1, GetInt(up, "count", 2)),
                    });
                }
            }

            return bp;
        }
    }

    internal static class NemesisVoxelFortressBuilder
    {
        private enum ApertureKind : byte
        {
            DoorSingle = 0,
            DoorDouble = 1,
            HangarMegaDoor = 2,
            Window = 3,
        }

        private sealed class ApertureRuntime
        {
            public string Key;
            public string PersistKey;
            public IronCitadelSite Site;
            public PlacedBuildingSpec Spec;
            public ApertureKind Kind;
            public string Side;
            public int StandVz;
            public int LocalX;
            public int LocalY;
            public float WidthTiles;
            public Vector2 GroundFootPos;

            public GameObject AnchorGo;
            public Transform VisualNode;
            public SortingGroup Sg;
            public SpriteRenderer Sr;
            public BoxCollider2D DoorCol;
            public BoxCollider2D OccCol;
            public BoxCollider2D HitCol;
            public int DoorColId;
            public int OccColId;
            public int HitColId;

            public GameObject InteractGo;
            public InteractObjectData InteractData;
            public InteractData InteractEntry;
            public InteractManager.InteractDelegate InteractDelegate;
            public bool InteractAdded;

            public bool IsOpen;
            public bool IsBroken;
            public bool IsDestroyed;
            public float Hp = 75f;
            public float MaxHp = 75f;
            public float BlastHp = 90f;
            public float AiAutoCloseTimer;
            public bool ManualLocked;
            public float CurrentAlpha = 1f;
        }

        private sealed class PassageVisualRuntime
        {
            public int StandVz;
            public Vector2 GroundFootPos;
            public GameObject Go;
            public SpriteRenderer Sr;
            public bool IsFloorPad;
            public bool LastHidden;
        }

        private sealed class SurfaceVisualRuntime
        {
            public int StandVz;
            public Vector2 GroundFootPos;
            public GameObject RootGo;
            public SortingGroup Sg;
            public SpriteRenderer Sr;
            public BoxCollider2D SolidCol;
            public bool IsRooftopProp;
            public bool LastHiddenByRoof;
            public float LastColSyncEnabled = -1f;
        }

        private sealed class FortressBuildingRuntime
        {
            public string Key;
            public IronCitadelSite Site;
            public PlacedBuildingSpec Spec;
            public VoxelBlueprintDef Bp;
            public float MinX, MinY, MaxX, MaxY;
            public bool Visible = true;
            public GameObject IndoorFloorGo;
            public SpriteRenderer IndoorFloorSr;
            public readonly List<PassageVisualRuntime> PassageVisuals = new List<PassageVisualRuntime>(8);
            public readonly List<ApertureRuntime> Apertures = new List<ApertureRuntime>(16);
            public readonly List<SurfaceVisualRuntime> SurfaceItems = new List<SurfaceVisualRuntime>(16);
            public readonly List<TerrainObject> VanillaInteriorBoxes = new List<TerrainObject>(4);
        }

        private static readonly Dictionary<string, FortressBuildingRuntime> BuildingsByKey =
            new Dictionary<string, FortressBuildingRuntime>(32);
        private static readonly Dictionary<int, ApertureRuntime> AperturesByColliderId =
            new Dictionary<int, ApertureRuntime>(256);
        private static readonly List<FortressBuildingRuntime> ActiveBuildings =
            new List<FortressBuildingRuntime>(32);

        private static float _aiDoorScanTimer;
        private static float _vanillaBoxRescanTimer;

        // =====================================================================
        // Static Chunk Voxel Stamping (192x192 Voxels per 96x96 Chunk)
        // =====================================================================

        internal static void StampVoxelBuildingsForChunk(
            ChunkData cd, IronCitadelSite site, Vector2Int coord, bool resetChunkBeforeStamp = false)
        {
            if (cd == null || site == null) return;
            if (!VoxelBlueprintCatalog.EnsureLoaded()) return;
            NemesisVoxelStyleEngine.EnsureRegistryLoaded();
            NemesisVoxelStyleEngine.TryPatchExistingVoxelControllerMaterial();

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.Buildings == null) return;

            int dx = coord.x - site.OriginChunk.x;
            int dy = coord.y - site.OriginChunk.y;
            int offX = dx * cw;
            int offY = dy * ch;

            EnsureChunkVoxelLists(cd);

            var vc = VoxelController.instance;
            VoxelGrid grid = vc != null ? vc.GetOrCreateGrid(coord) : null;
            bool createdTransientGrid = false;
            if (grid == null)
            {
                grid = new VoxelGrid(coord);
                grid.BindStorage(cd.voxelRuns, cd.voxelRunMaterials, cd.voxelDamageKeys, cd.voxelDamageValues, cd.voxelRunOwners);
                createdTransientGrid = true;
            }
            else if (vc != null)
            {
                try { VoxelController.BindGridToChunkData(grid, cd); } catch { }
                if (grid.m_runKeys == null || grid.m_runKeys.Pointer != cd.voxelRuns.Pointer ||
                    grid.m_runMats == null || grid.m_runMats.Pointer != cd.voxelRunMaterials.Pointer ||
                    grid.m_runOwners == null || grid.m_runOwners.Pointer != cd.voxelRunOwners.Pointer)
                {
                    grid.BindStorage(cd.voxelRuns, cd.voxelRunMaterials, cd.voxelDamageKeys, cd.voxelDamageValues, cd.voxelRunOwners);
                }
            }

            bool didReset = false;
            if (resetChunkBeforeStamp)
            {
                bool hadExistingData = (cd.voxelRuns != null && cd.voxelRuns.Count > 0) ||
                                       (cd.voxelRunMaterials != null && cd.voxelRunMaterials.Count > 0) ||
                                       (cd.voxelRunOwners != null && cd.voxelRunOwners.Count > 0) ||
                                       (cd.voxelDamageKeys != null && cd.voxelDamageKeys.Count > 0) ||
                                       NemesisVoxelStyleEngine.GetChunkBoxCount(coord) > 0;
                if (hadExistingData)
                {
                    grid.Clear();
                    if (cd.voxelDamageKeys != null) cd.voxelDamageKeys.Clear();
                    if (cd.voxelDamageValues != null) cd.voxelDamageValues.Clear();
                    if (cd.voxelRunOwners != null && cd.voxelRunOwners.Count > 0) cd.voxelRunOwners.Clear();
                    NemesisVoxelStyleEngine.ClearStylesInVoxelRect(coord, 0, 0, 191, 191);
                    if (vc != null)
                    {
                        float bx0 = coord.x * cw - 48f;
                        float by0 = coord.y * ch - 48f;
                        try
                        {
                            vc.MarkDirtyWorld(bx0 + 1f, by0 + 1f);
                            vc.MarkDirtyWorld(bx0 + cw - 1f, by0 + ch - 1f);
                            VoxelNavRefresh.RefreshWorldRect(new Rect(bx0 - 1f, by0 - 1f, cw + 2f, ch + 2f));
                        }
                        catch { }
                    }
                    didReset = true;
                }
            }

            int stampedCount = 0;
            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                var b = layout.Buildings[i];
                if (b == null || !b.IsVoxelFortress) continue;
                var bp = VoxelBlueprintCatalog.GetBlueprint(b.VoxelBlueprintTag);
                if (bp == null) continue;

                int gx0 = Math.Max(offX, b.X);
                int gy0 = Math.Max(offY, b.Y);
                int gx1 = Math.Min(offX + cw - 1, b.X + b.W - 1);
                int gy1 = Math.Min(offY + ch - 1, b.Y + b.H - 1);
                if (gx0 > gx1 || gy0 > gy1) continue;

                StampSingleBuildingIntoChunkGrid(grid, coord, offX, offY, b, bp, gx0, gy0, gx1, gy1);
                stampedCount++;

                if (vc != null)
                {
                    float wx0 = coord.x * cw - 48f + (gx0 - offX);
                    float wy0 = coord.y * ch - 48f + (gy0 - offY);
                    float wx1 = coord.x * cw - 48f + (gx1 - offX + 1);
                    float wy1 = coord.y * ch - 48f + (gy1 - offY + 1);
                    try
                    {
                        vc.MarkDirtyWorld(wx0, wy0);
                        vc.MarkDirtyWorld(wx1, wy1);
                        VoxelNavRefresh.RefreshWorldRect(new Rect(wx0 - 1f, wy0 - 1f, (wx1 - wx0) + 2f, (wy1 - wy0) + 2f));
                    }
                    catch { }
                }
            }

            if (stampedCount == 0 && !didReset) return;

            // VoxelGrid.BindStorage / BindGridToChunkData 直接共享 ChunkData.voxelRuns 引用；
            // ExportTo 开头会清空目标 List，因此仅当未共享同一底层指针时才执行 ExportTo，避免自清零体素。
            bool sharedStorage =
                grid.m_runKeys != null && cd.voxelRuns != null && grid.m_runKeys.Pointer == cd.voxelRuns.Pointer &&
                grid.m_runMats != null && cd.voxelRunMaterials != null && grid.m_runMats.Pointer == cd.voxelRunMaterials.Pointer &&
                grid.m_runOwners != null && cd.voxelRunOwners != null && grid.m_runOwners.Pointer == cd.voxelRunOwners.Pointer;
            if (!sharedStorage)
            {
                try
                {
                    cd.voxelRuns.Clear();
                    cd.voxelRunMaterials.Clear();
                    cd.voxelRunOwners.Clear();
                    grid.ExportTo(cd.voxelRuns, cd.voxelRunMaterials, cd.voxelRunOwners);
                }
                catch (Exception ex)
                {
                    ZedNemesisPlugin.LogSource?.LogWarning($"[ZedNemesis] 导出区块体素到存档失败 {coord}: {ex.Message}");
                }
            }

            if (vc != null)
            {
                try { vc.RebuildDirtyColliders(); } catch { }
            }
            if (vc != null || createdTransientGrid)
            {
                NemesisVoxelStyleEngine.InvalidateChunkVisuals(coord);
            }
            NemesisVoxelStyleEngine.SaveWorldLedger();
            ZedNemesisPlugin.LogSource?.LogInfo(
                $"[ZedNemesis] 体素要塞区块筑造完成 {coord}: 建筑={stampedCount}栋, voxelRuns={(cd.voxelRuns != null ? cd.voxelRuns.Count : 0)}, styleBoxes={NemesisVoxelStyleEngine.GetChunkBoxCount(coord)}");
        }

        internal static void EnsureChunkVoxelLists(ChunkData cd)
        {
            if (cd == null) return;
            if (cd.voxelRuns == null) cd.voxelRuns = new Il2CppSystem.Collections.Generic.List<uint>();
            if (cd.voxelRunMaterials == null) cd.voxelRunMaterials = new Il2CppSystem.Collections.Generic.List<byte>();
            if (cd.voxelDamageKeys == null) cd.voxelDamageKeys = new Il2CppSystem.Collections.Generic.List<int>();
            if (cd.voxelDamageValues == null) cd.voxelDamageValues = new Il2CppSystem.Collections.Generic.List<float>();
            if (cd.voxelRunOwners == null) cd.voxelRunOwners = new Il2CppSystem.Collections.Generic.List<ulong>();
        }

        private static void StampSingleBuildingIntoChunkGrid(
            VoxelGrid grid,
            Vector2Int coord,
            int offX,
            int offY,
            PlacedBuildingSpec b,
            VoxelBlueprintDef bp,
            int gx0,
            int gy0,
            int gx1,
            int gy1)
        {
            var priStyle = NemesisVoxelStyleEngine.GetStyleByCode(bp.PrimaryStyle);
            var secStyle = NemesisVoxelStyleEngine.GetStyleByCode(bp.SecondaryStyle) ?? priStyle;
            var catStyle = NemesisVoxelStyleEngine.GetStyleByCode("iron_catwalk_grate") ?? priStyle;
            var stStyle = NemesisVoxelStyleEngine.GetStyleByCode("iron_stair_steel") ?? priStyle;
            var conStyle = NemesisVoxelStyleEngine.GetStyleByCode("iron_bunker_concrete") ?? priStyle;
            var glsStyle = NemesisVoxelStyleEngine.GetStyleByCode("iron_bulletproof_glass");

            byte priMat = priStyle != null ? priStyle.VanillaFallbackMaterial : (byte)3;
            byte secMat = secStyle != null ? secStyle.VanillaFallbackMaterial : priMat;
            byte conMat = conStyle != null ? conStyle.VanillaFallbackMaterial : (byte)2;
            byte glassMat = 4;

            byte priId = priStyle != null ? priStyle.StyleId : (byte)0;
            byte secId = secStyle != null ? secStyle.StyleId : priId;
            byte catId = catStyle != null ? catStyle.StyleId : priId;
            byte stId = stStyle != null ? stStyle.StyleId : priId;
            byte conId = conStyle != null ? conStyle.StyleId : priId;
            byte glsId = glsStyle != null ? glsStyle.StyleId : (byte)0;

            int bVx0 = Math.Clamp((gx0 - offX) * 2, 0, 191);
            int bVy0 = Math.Clamp((gy0 - offY) * 2, 0, 191);
            int bVx1 = Math.Clamp((gx1 - offX) * 2 + 1, 0, 191);
            int bVy1 = Math.Clamp((gy1 - offY) * 2 + 1, 0, 191);

            NemesisVoxelStyleEngine.ClearStylesInVoxelRect(coord, bVx0, bVy0, bVx1, bVy1);

            void SetColSafe(int vx, int vy, int z0, int z1, byte mat)
            {
                if ((uint)vx >= 192u || (uint)vy >= 192u || z0 > z1) return;
                grid.SetColumnRange(vx, vy, Math.Max(0, z0), Math.Min(127, z1), mat);
            }

            // 1. Clean any prior voxels inside the footprint & register base primary style box
            for (int vy = bVy0; vy <= bVy1; vy++)
                for (int vx = bVx0; vx <= bVx1; vx++)
                    grid.SetColumnRange(vx, vy, 0, 18, 0);

            NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(coord, bVx0, bVy0, bVx1, bVy1, 0, 15, priId);

            bool IsClosed2FCell(int tx, int ty)
            {
                return (bp.HasUpperClosed2F && bp.HasCell(bp.UpperClosed2FCells, tx, ty))
                    || (bp.HasEastTwoStory && bp.HasCell(bp.EastTwoStoryCells, tx, ty));
            }

            // 2. Perimeter load-bearing walls, 2F slab/catwalk/roof, 2F closed room walls & terrace parapet
            for (int gy = gy0; gy <= gy1; gy++)
            {
                int ty = gy - b.Y;
                int vyB = (gy - offY) * 2;
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    int tx = gx - b.X;
                    int vxB = (gx - offX) * 2;
                    if (!bp.HasCell(bp.FloorCells, tx, ty)) continue;

                    bool isHighBay = bp.HasWestHighBay && bp.HasCell(bp.WestHighBayCells, tx, ty);
                    bool isClosed2F = IsClosed2FCell(tx, ty);
                    bool isTerrace2F = bp.HasTerrace2F && bp.HasCell(bp.Terrace2FCells, tx, ty);
                    bool isCatwalk = bp.HasCatwalk2F && bp.HasCell(bp.Catwalk2FCells, tx, ty);

                    int wallTop1F = isHighBay ? 12 : 5;
                    bool nFloor = bp.HasCell(bp.FloorCells, tx, ty + 1);
                    bool sFloor = bp.HasCell(bp.FloorCells, tx, ty - 1);
                    bool wFloor = bp.HasCell(bp.FloorCells, tx - 1, ty);
                    bool eFloor = bp.HasCell(bp.FloorCells, tx + 1, ty);

                    if (!sFloor)
                    {
                        SetColSafe(vxB, vyB, 0, wallTop1F, priMat);
                        SetColSafe(vxB + 1, vyB, 0, wallTop1F, priMat);
                    }
                    if (!nFloor)
                    {
                        SetColSafe(vxB, vyB + 1, 0, wallTop1F, priMat);
                        SetColSafe(vxB + 1, vyB + 1, 0, wallTop1F, priMat);
                    }
                    if (!wFloor)
                    {
                        SetColSafe(vxB, vyB, 0, wallTop1F, priMat);
                        SetColSafe(vxB, vyB + 1, 0, wallTop1F, priMat);
                    }
                    if (!eFloor)
                    {
                        SetColSafe(vxB + 1, vyB, 0, wallTop1F, priMat);
                        SetColSafe(vxB + 1, vyB + 1, 0, wallTop1F, priMat);
                    }

                    if (isHighBay)
                    {
                        // 6.0m clear ceiling slab at vz=12 (below is open vz=0..11)
                        for (int dy = 0; dy <= 1; dy++)
                            for (int dx = 0; dx <= 1; dx++)
                                SetColSafe(vxB + dx, vyB + dy, 12, 12, priMat);

                        if (isCatwalk)
                        {
                            // Raised 3.0m catwalk grate at vz=5 (top standVz=6)
                            for (int dy = 0; dy <= 1; dy++)
                                for (int dx = 0; dx <= 1; dx++)
                                    SetColSafe(vxB + dx, vyB + dy, 5, 5, 3);
                        }
                        continue;
                    }

                    // 2F floor slab at vz=5..5 (standVz=6, keeps vz=0..4 clear inside 1F)
                    if (isClosed2F || isTerrace2F || bp.HasCell(bp.Upper2FCells, tx, ty))
                    {
                        byte slabMat = isClosed2F ? secMat : priMat;
                        for (int dy = 0; dy <= 1; dy++)
                            for (int dx = 0; dx <= 1; dx++)
                                SetColSafe(vxB + dx, vyB + dy, 5, 5, slabMat);
                    }

                    if (isClosed2F)
                    {
                        // 2F roof slab at vz=11 (clear 2F height vz=6..10)
                        for (int dy = 0; dy <= 1; dy++)
                            for (int dx = 0; dx <= 1; dx++)
                                SetColSafe(vxB + dx, vyB + dy, 11, 11, secMat);

                        bool n2F = IsClosed2FCell(tx, ty + 1);
                        bool s2F = IsClosed2FCell(tx, ty - 1);
                        bool w2F = IsClosed2FCell(tx - 1, ty);
                        bool e2F = IsClosed2FCell(tx + 1, ty);

                        if (!s2F) { SetColSafe(vxB, vyB, 6, 11, secMat); SetColSafe(vxB + 1, vyB, 6, 11, secMat); }
                        if (!n2F) { SetColSafe(vxB, vyB + 1, 6, 11, secMat); SetColSafe(vxB + 1, vyB + 1, 6, 11, secMat); }
                        if (!w2F) { SetColSafe(vxB, vyB, 6, 11, secMat); SetColSafe(vxB, vyB + 1, 6, 11, secMat); }
                        if (!e2F) { SetColSafe(vxB + 1, vyB, 6, 11, secMat); SetColSafe(vxB + 1, vyB + 1, 6, 11, secMat); }
                    }
                    else if (isTerrace2F)
                    {
                        // Concrete bunker parapet vz=6..7 along open exterior edges of roof/terrace
                        bool nUp = bp.HasCell(bp.Upper2FCells, tx, ty + 1);
                        bool sUp = bp.HasCell(bp.Upper2FCells, tx, ty - 1);
                        bool wUp = bp.HasCell(bp.Upper2FCells, tx - 1, ty);
                        bool eUp = bp.HasCell(bp.Upper2FCells, tx + 1, ty);

                        if (!sUp) { SetColSafe(vxB, vyB, 6, 7, conMat); SetColSafe(vxB + 1, vyB, 6, 7, conMat); }
                        if (!nUp) { SetColSafe(vxB, vyB + 1, 6, 7, conMat); SetColSafe(vxB + 1, vyB + 1, 6, 7, conMat); }
                        if (!wUp) { SetColSafe(vxB, vyB, 6, 7, conMat); SetColSafe(vxB, vyB + 1, 6, 7, conMat); }
                        if (!eUp) { SetColSafe(vxB + 1, vyB, 6, 7, conMat); SetColSafe(vxB + 1, vyB + 1, 6, 7, conMat); }
                    }
                }
            }

            // 2b. Merge contiguous 2D regions & 1D parapet spans into compact style boxes (avoids thousands of 2x2 JSON fragments)
            int twChunk = gx1 - gx0 + 1;
            int thChunk = gy1 - gy0 + 1;
            void RegisterMergedTileRects(Func<int, int, bool> matchTile, int vz0, int vz1, byte styleId)
            {
                if (styleId == 0 || twChunk <= 0 || thChunk <= 0) return;
                var done = new bool[twChunk, thChunk];
                for (int ry = 0; ry < thChunk; ry++)
                {
                    int gy = gy0 + ry;
                    int ty = gy - b.Y;
                    for (int rx = 0; rx < twChunk; rx++)
                    {
                        if (done[rx, ry]) continue;
                        int gx = gx0 + rx;
                        int tx = gx - b.X;
                        if (!bp.HasCell(bp.FloorCells, tx, ty) || !matchTile(tx, ty)) continue;

                        int maxRx = rx + 1;
                        while (maxRx < twChunk && !done[maxRx, ry] &&
                               bp.HasCell(bp.FloorCells, gx0 + maxRx - b.X, ty) &&
                               matchTile(gx0 + maxRx - b.X, ty))
                        {
                            maxRx++;
                        }

                        int maxRy = ry + 1;
                        while (maxRy < thChunk)
                        {
                            int tyTest = gy0 + maxRy - b.Y;
                            bool rowOk = true;
                            for (int cx = rx; cx < maxRx; cx++)
                            {
                                int txTest = gx0 + cx - b.X;
                                if (done[cx, maxRy] || !bp.HasCell(bp.FloorCells, txTest, tyTest) || !matchTile(txTest, tyTest))
                                {
                                    rowOk = false;
                                    break;
                                }
                            }
                            if (!rowOk) break;
                            maxRy++;
                        }

                        for (int yy = ry; yy < maxRy; yy++)
                            for (int xx = rx; xx < maxRx; xx++)
                                done[xx, yy] = true;

                        int rVx0 = (gx - offX) * 2;
                        int rVy0 = (gy - offY) * 2;
                        int rVx1 = (gx0 + maxRx - 1 - offX) * 2 + 1;
                        int rVy1 = (gy0 + maxRy - 1 - offY) * 2 + 1;
                        NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(coord, rVx0, rVy0, rVx1, rVy1, vz0, vz1, styleId);
                    }
                }
            }

            RegisterMergedTileRects(
                (tx, ty) => bp.HasWestHighBay && bp.HasCell(bp.WestHighBayCells, tx, ty) && bp.HasCatwalk2F && bp.HasCell(bp.Catwalk2FCells, tx, ty),
                5, 5, catId);

            if (secId != priId)
                RegisterMergedTileRects((tx, ty) => IsClosed2FCell(tx, ty), 5, 11, secId);

            bool IsTerraceCell(int tx, int ty)
            {
                return bp.HasCell(bp.FloorCells, tx, ty)
                    && !(bp.HasWestHighBay && bp.HasCell(bp.WestHighBayCells, tx, ty))
                    && !IsClosed2FCell(tx, ty)
                    && bp.HasTerrace2F && bp.HasCell(bp.Terrace2FCells, tx, ty);
            }

            if (conId != 0 && bp.HasTerrace2F)
            {
                for (int gy = gy0; gy <= gy1; gy++)
                {
                    int ty = gy - b.Y;
                    int vyB = (gy - offY) * 2;
                    foreach (int dirY in new[] { -1, 1 })
                    {
                        int vyEdge = vyB + (dirY > 0 ? 1 : 0);
                        int gx = gx0;
                        while (gx <= gx1)
                        {
                            int tx = gx - b.X;
                            if (!IsTerraceCell(tx, ty) || bp.HasCell(bp.Upper2FCells, tx, ty + dirY)) { gx++; continue; }
                            int startGx = gx;
                            while (gx <= gx1 && IsTerraceCell(gx - b.X, ty) && !bp.HasCell(bp.Upper2FCells, gx - b.X, ty + dirY)) gx++;
                            NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(
                                coord, (startGx - offX) * 2, vyEdge, (gx - 1 - offX) * 2 + 1, vyEdge, 6, 7, conId);
                        }
                    }
                }
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    int tx = gx - b.X;
                    int vxB = (gx - offX) * 2;
                    foreach (int dirX in new[] { -1, 1 })
                    {
                        int vxEdge = vxB + (dirX > 0 ? 1 : 0);
                        int gy = gy0;
                        while (gy <= gy1)
                        {
                            int ty = gy - b.Y;
                            if (!IsTerraceCell(tx, ty) || bp.HasCell(bp.Upper2FCells, tx + dirX, ty)) { gy++; continue; }
                            int startGy = gy;
                            while (gy <= gy1 && IsTerraceCell(tx, gy - b.Y) && !bp.HasCell(bp.Upper2FCells, tx + dirX, gy - b.Y)) gy++;
                            NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(
                                coord, vxEdge, (startGy - offY) * 2, vxEdge, (gy - 1 - offY) * 2 + 1, 6, 7, conId);
                        }
                    }
                }
            }

            // 3. Carve 2F connecting doorways between upperClosed2F rooms and terraces / Hangar catwalk
            void Carve2FDoorPassageXWall(int tileX, bool rightEdge, int yStart, int yCount)
            {
                int vx = (b.X + tileX - offX) * 2 + (rightEdge ? 1 : 0);
                for (int dy = 0; dy < yCount; dy++)
                {
                    int vy0 = (b.Y + yStart + dy - offY) * 2;
                    SetColSafe(vx, vy0, 6, 10, 0);
                    SetColSafe(vx, vy0 + 1, 6, 10, 0);
                }
            }
            void Carve2FDoorPassageYWall(int tileY, bool topEdge, int xStart, int xCount)
            {
                int vy = (b.Y + tileY - offY) * 2 + (topEdge ? 1 : 0);
                for (int dx = 0; dx < xCount; dx++)
                {
                    int vx0 = (b.X + xStart + dx - offX) * 2;
                    SetColSafe(vx0, vy, 6, 10, 0);
                    SetColSafe(vx0 + 1, vy, 6, 10, 0);
                }
            }
            void CarveUpperDoorPassages()
            {
                if (bp.UpperDoorPassages != null && bp.UpperDoorPassages.Count > 0)
                {
                    for (int pIdx = 0; pIdx < bp.UpperDoorPassages.Count; pIdx++)
                    {
                        var up = bp.UpperDoorPassages[pIdx];
                        if (up == null) continue;
                        if (up.Horizontal)
                            Carve2FDoorPassageYWall(up.TileY, up.TopEdge, up.Start, up.Count);
                        else
                            Carve2FDoorPassageXWall(up.TileX, up.RightEdge, up.Start, up.Count);
                    }
                    return;
                }
                if (bp.RoleTag == "Voxel_MainCommand")
                {
                    Carve2FDoorPassageXWall(7, false, 7, 2);
                    Carve2FDoorPassageXWall(14, true, 7, 2);
                }
                else if (bp.RoleTag == "Voxel_HQCommandTower")
                {
                    Carve2FDoorPassageXWall(9, false, 10, 2);
                    Carve2FDoorPassageXWall(18, true, 10, 2);
                }
                else if (bp.RoleTag == "Voxel_BarracksMed")
                {
                    Carve2FDoorPassageXWall(12, true, 6, 2);
                }
                else if (bp.RoleTag == "Voxel_HeavyHangar")
                {
                    Carve2FDoorPassageXWall(18, false, 14, 2);
                }
            }
            CarveUpperDoorPassages();

            // 4. Inside Partition Walls (1F/2F) with 2-tile doorway openings & automatic 1-voxel endpoint scarfing
            bool HasSolidWallAt(int vx, int vy, int zProbe)
            {
                if ((uint)vx < 192u && (uint)vy < 192u)
                    return grid.IsSolid(vx, vy, zProbe);
                return false;
            }

            for (int pass = 0; pass < 2; pass++)
            {
                bool wantHoriz = (pass == 1);
                for (int wIdx = 0; wIdx < bp.InsideWalls.Count; wIdx++)
                {
                    var iw = bp.InsideWalls[wIdx];
                    if (iw.Horizontal != wantHoriz) continue;
                    int z0 = iw.Floor >= 2 ? 6 : 0;
                    int z1 = iw.Floor >= 2 ? 10 : 4;
                    int zProbe = Math.Min(z1, z0 + 1);

                    if (iw.Horizontal)
                    {
                        int vy = (b.Y + iw.Y - offY) * 2;
                        for (int dx = 0; dx < iw.Span; dx++)
                        {
                            if (iw.DoorOffset >= 0 && dx >= iw.DoorOffset && dx < iw.DoorOffset + 2) continue;
                            int vx0 = (b.X + iw.X + dx - offX) * 2;
                            SetColSafe(vx0, vy, z0, z1, priMat);
                            SetColSafe(vx0 + 1, vy, z0, z1, priMat);
                        }

                        if ((uint)vy < 192u)
                        {
                            int vxFirst = (b.X + iw.X - offX) * 2;
                            int vxLast = vxFirst + iw.Span * 2 - 1;
                            if (iw.DoorOffset != 0 && !HasSolidWallAt(vxFirst - 1, vy, zProbe))
                            {
                                bool extLeft = iw.X == 1 && bp.HasCell(bp.FloorCells, 0, iw.Y) && !bp.HasCell(bp.FloorCells, -1, iw.Y);
                                if (extLeft || HasSolidWallAt(vxFirst - 2, vy, zProbe) || HasSolidWallAt(vxFirst - 2, vy + 1, zProbe) || HasSolidWallAt(vxFirst - 2, vy - 1, zProbe))
                                    SetColSafe(vxFirst - 1, vy, z0, z1, priMat);
                            }
                            if ((iw.DoorOffset < 0 || iw.DoorOffset + 2 < iw.Span) && !HasSolidWallAt(vxLast + 1, vy, zProbe))
                            {
                                bool extRight = (iw.X + iw.Span) == (bp.BboxW - 1) && bp.HasCell(bp.FloorCells, bp.BboxW - 1, iw.Y) && !bp.HasCell(bp.FloorCells, bp.BboxW, iw.Y);
                                if (extRight || HasSolidWallAt(vxLast + 2, vy, zProbe) || HasSolidWallAt(vxLast + 2, vy + 1, zProbe) || HasSolidWallAt(vxLast + 2, vy - 1, zProbe))
                                    SetColSafe(vxLast + 1, vy, z0, z1, priMat);
                            }
                        }
                    }
                    else
                    {
                        int vx = (b.X + iw.X - offX) * 2 + (iw.AlignRight ? 1 : 0);
                        for (int dy = 0; dy < iw.Span; dy++)
                        {
                            if (iw.DoorOffset >= 0 && dy >= iw.DoorOffset && dy < iw.DoorOffset + 2) continue;
                            int vy0 = (b.Y + iw.Y + dy - offY) * 2;
                            SetColSafe(vx, vy0, z0, z1, priMat);
                            SetColSafe(vx, vy0 + 1, z0, z1, priMat);
                        }

                        if ((uint)vx < 192u)
                        {
                            int vyFirst = (b.Y + iw.Y - offY) * 2;
                            int vyLast = vyFirst + iw.Span * 2 - 1;
                            if (iw.DoorOffset != 0 && !HasSolidWallAt(vx, vyFirst - 1, zProbe))
                            {
                                bool extBot = iw.Y == 1 && bp.HasCell(bp.FloorCells, iw.X, 0) && !bp.HasCell(bp.FloorCells, iw.X, -1);
                                if (extBot || HasSolidWallAt(vx, vyFirst - 2, zProbe) || HasSolidWallAt(vx + 1, vyFirst - 2, zProbe) || HasSolidWallAt(vx - 1, vyFirst - 2, zProbe))
                                    SetColSafe(vx, vyFirst - 1, z0, z1, priMat);
                            }
                            if ((iw.DoorOffset < 0 || iw.DoorOffset + 2 < iw.Span) && !HasSolidWallAt(vx, vyLast + 1, zProbe))
                            {
                                bool extTop = (iw.Y + iw.Span) == (bp.BboxH - 1) && bp.HasCell(bp.FloorCells, iw.X, bp.BboxH - 1) && !bp.HasCell(bp.FloorCells, iw.X, bp.BboxH);
                                if (extTop || HasSolidWallAt(vx, vyLast + 2, zProbe) || HasSolidWallAt(vx + 1, vyLast + 2, zProbe) || HasSolidWallAt(vx - 1, vyLast + 2, zProbe))
                                    SetColSafe(vx, vyLast + 1, z0, z1, priMat);
                            }
                        }
                    }
                }
            }

            // 5. Bulletproof Glass Curtain Walls (2F panoramic windows)
            for (int gIdx = 0; gIdx < bp.VoxelGlassPanels.Count; gIdx++)
            {
                var gp = bp.VoxelGlassPanels[gIdx];
                bool isNorthSouthSpan = (gp.X0 == gp.X1);
                if (isNorthSouthSpan)
                {
                    // Place on west face of tile X0 (connecting cleanly into adjacent interior wall/catwalk edge)
                    int vx = (b.X + gp.X0 - offX) * 2;
                    int vyStart = (b.Y + Math.Min(gp.Y0, gp.Y1) - offY) * 2;
                    int vyEnd = (b.Y + Math.Max(gp.Y0, gp.Y1) - offY) * 2 + 1;
                    for (int vy = vyStart; vy <= vyEnd; vy++)
                        SetColSafe(vx, vy, gp.Vz0, gp.Vz1, glassMat);
                    if (glsId > 0)
                        NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(coord, vx, vyStart, vx, vyEnd, gp.Vz0, gp.Vz1, glsId);
                }
                else
                {
                    int faceOff = (gp.Y0 >= bp.BboxH - 2) ? 1 : 0;
                    int vy = (b.Y + gp.Y0 - offY) * 2 + faceOff;
                    int vxStart = (b.X + Math.Min(gp.X0, gp.X1) - offX) * 2;
                    int vxEnd = (b.X + Math.Max(gp.X0, gp.X1) - offX) * 2 + 1;
                    for (int vx = vxStart; vx <= vxEnd; vx++)
                        SetColSafe(vx, vy, gp.Vz0, gp.Vz1, glassMat);
                    if (glsId > 0)
                        NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(coord, vxStart, vy, vxEnd, vy, gp.Vz0, gp.Vz1, glsId);
                }
            }

            // Re-carve 2F connecting doorways in case any panoramic glass span crossed them
            CarveUpperDoorPassages();

            // 6. Doors (10-voxel Hangar MegaDoor & 5-voxel Blast Doors preserving lintels)
            for (int dIdx = 0; dIdx < bp.Doors.Count; dIdx++)
            {
                var dr = bp.Doors[dIdx];
                bool isMega = string.Equals(dr.Kind, "hangar_megadoor", StringComparison.OrdinalIgnoreCase);
                int clearTop = isMega ? Math.Max(0, dr.HVoxels - 1) : 4;
                int zOff = dr.Floor >= 2 ? 6 : 0;
                if (dr.Side == "south" || dr.Side == "north")
                {
                    int vy = (b.Y + dr.Y - offY) * 2 + (dr.Side == "north" ? 1 : 0);
                    int vxStart = (b.X + dr.X - offX) * 2;
                    int vxEnd = vxStart + dr.W * 2 - 1;
                    for (int vx = vxStart; vx <= vxEnd; vx++)
                        SetColSafe(vx, vy, zOff, zOff + clearTop, 0);
                }
                else
                {
                    int vx = (b.X + dr.X - offX) * 2 + (dr.Side == "east" ? 1 : 0);
                    int vyStart = (b.Y + dr.Y - offY) * 2;
                    int vyEnd = vyStart + dr.W * 2 - 1;
                    for (int vy = vyStart; vy <= vyEnd; vy++)
                        SetColSafe(vx, vy, zOff, zOff + clearTop, 0);
                }
            }

            // 7. Embedded 32x48 Voxel Windows (1F vz=1..3, 2F vz=7..9 — preserves sill & header!)
            for (int wi = 0; wi < bp.Windows.Count; wi++)
            {
                var wn = bp.Windows[wi];
                int wz0 = wn.Floor >= 2 ? 7 : 1;
                int wz1 = wn.Floor >= 2 ? 9 : 3;
                if (wn.Side == "south" || wn.Side == "north")
                {
                    int vy = (b.Y + wn.Y - offY) * 2 + (wn.Side == "north" ? 1 : 0);
                    int vx0 = (b.X + wn.X - offX) * 2;
                    SetColSafe(vx0, vy, wz0, wz1, 0);
                    SetColSafe(vx0 + 1, vy, wz0, wz1, 0);
                }
                else
                {
                    int vx = (b.X + wn.X - offX) * 2 + (wn.Side == "east" ? 1 : 0);
                    int vy0 = (b.Y + wn.Y - offY) * 2;
                    SetColSafe(vx, vy0, wz0, wz1, 0);
                    SetColSafe(vx, vy0 + 1, wz0, wz1, 0);
                }
            }

            // 8. 5-Step Double-Wide Steel Stairs + Stairwell Clearance (prevents 2F ceiling head-bonk)
            for (int sIdx = 0; sIdx < bp.Stairs.Count; sIdx++)
            {
                var st = bp.Stairs[sIdx];
                int vx0 = Mathf.RoundToInt((b.X + st.X - offX) * 2f);
                int vy0 = Mathf.RoundToInt((b.Y + st.Y - offY) * 2f);
                int stairW = Math.Max(2, Mathf.RoundToInt(st.W * 2f));
                int stairLen = Math.Max(4, Mathf.RoundToInt(st.Len * 2f));
                bool isNorth = !string.Equals(st.Dir, "south", StringComparison.OrdinalIgnoreCase);

                for (int step = 0; step < stairLen; step++)
                {
                    int vy = isNorth ? (vy0 + step) : (vy0 + stairLen - 1 - step);
                    int topZ = Math.Clamp(step, 0, Math.Max(0, st.ToVz - 1));
                    for (int dx = 0; dx < stairW; dx++)
                    {
                        int vx = vx0 + dx;
                        SetColSafe(vx, vy, 0, topZ, 3);
                        SetColSafe(vx, vy, topZ + 1, 10, 0);
                    }
                }

                // Clear 1F entry landing & guarantee solid 2F exit floor + headroom
                int entryVyStart = isNorth ? (vy0 - 2) : (vy0 + stairLen);
                int exitVyStart = isNorth ? (vy0 + stairLen) : (vy0 - 2);
                for (int dx = 0; dx < stairW; dx++)
                {
                    int vx = vx0 + dx;
                    for (int k = 0; k < 2; k++)
                    {
                        SetColSafe(vx, entryVyStart + k, 0, 4, 0);
                        SetColSafe(vx, exitVyStart + k, 5, 5, secMat);
                        SetColSafe(vx, exitVyStart + k, 6, 10, 0);
                    }
                }
                int extMinY = Math.Min(vy0, exitVyStart);
                int extMaxY = Math.Max(vy0 + stairLen - 1, exitVyStart + 1);
                NemesisVoxelStyleEngine.RegisterStyleBoxVoxel(
                    coord, vx0, extMinY, vx0 + stairW - 1, extMaxY, 0, 5, stId);
            }
        }

        // =====================================================================
        // Runtime Interactive Apertures (MegaDoors / Blast Doors / Windows / Props)
        // =====================================================================

        internal static void EnsureRuntimeForBuilding(
            string key,
            IronCitadelSite site,
            PlacedBuildingSpec spec,
            Transform parent,
            int renderLayer,
            int sortLayerId)
        {
            if (string.IsNullOrEmpty(key) || spec == null || parent == null) return;
            if (!spec.IsVoxelFortress || string.IsNullOrEmpty(spec.VoxelBlueprintTag)) return;

            var bp = VoxelBlueprintCatalog.GetBlueprint(spec.VoxelBlueprintTag);
            if (bp == null) return;

            if (BuildingsByKey.TryGetValue(key, out var existing) && existing != null)
                return;

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            Vector2 oMin = site.GetOriginWorldMin(cw, ch);
            float minX = oMin.x + spec.X;
            float minY = oMin.y + spec.Y;

            int wallLayer = NemesisCitadelBuildings.ResolveBuildingWallLayer();
            int occLayer = NemesisCitadelBuildings.ResolveBuildingOccLayer(wallLayer);
            int doorLayer = NemesisCitadelBuildings.ResolveDoorLayer(wallLayer);
            int roofSortLayerId = SortingLayer.NameToID(VoxelSurfaceAnchor.roofSortingLayerName);
            if (roofSortLayerId == 0) roofSortLayerId = sortLayerId;

            var rt = new FortressBuildingRuntime
            {
                Key = key,
                Site = site,
                Spec = spec,
                Bp = bp,
                MinX = minX,
                MinY = minY,
                MaxX = minX + spec.W,
                MaxY = minY + spec.H,
                Visible = true,
            };

            // 1. Doors (8m Hangar MegaDoor & Single/Double Blast Doors)
            for (int i = 0; i < bp.Doors.Count; i++)
            {
                var d = bp.Doors[i];
                string objName = $"VoxelDoor_{i}_{d.Kind}";
                string persistKey = $"{site.SiteId}::{spec.BuildingId}::{objName}";
                if (NemesisInteriorContainers.IsApertureDestroyed(persistKey)) continue;

                bool isMega = string.Equals(d.Kind, "hangar_megadoor", StringComparison.OrdinalIgnoreCase);
                ApertureKind aKind = isMega
                    ? ApertureKind.HangarMegaDoor
                    : (d.W >= 2 ? ApertureKind.DoorDouble : ApertureKind.DoorSingle);

                Sprite closedSp = isMega
                    ? NemesisAssets.HangarMegaDoorClosedSprite
                    : (aKind == ApertureKind.DoorDouble
                        ? NemesisAssets.VoxelBlastDoorDoubleClosedSprite
                        : NemesisAssets.VoxelBlastDoorSingleClosedSprite);

                float edgeY = d.Side == "north" ? (d.Y + 0.85f) : (d.Y + 0.15f);
                float edgeX = (d.Side == "east" || d.Side == "west")
                    ? (d.Side == "east" ? d.X + 0.85f : d.X + 0.15f)
                    : (d.X + d.W * 0.5f);
                float wx = minX + edgeX;
                float wy = minY + (d.Side == "east" || d.Side == "west" ? (d.Y + d.W * 0.5f) : edgeY);
                int standVz = d.Floor >= 2 ? 6 : 0;
                float doorBlastHp = aKind == ApertureKind.HangarMegaDoor ? 260f : (aKind == ApertureKind.DoorDouble ? 180f : 140f);

                CreateApertureRuntime(
                    rt, parent, objName, persistKey, aKind, d.Side, standVz, d.X, d.Y, d.W,
                    new Vector2(wx, wy), 0f, closedSp, renderLayer,
                    standVz >= 6 ? roofSortLayerId : sortLayerId,
                    standVz >= 6 ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0,
                    doorLayer, occLayer, initHp: doorBlastHp, blastHp: doorBlastHp);
            }

            // 2. Embedded 32x48 Bulletproof Windows
            for (int i = 0; i < bp.Windows.Count; i++)
            {
                var w = bp.Windows[i];
                string objName = $"VoxelWindow_{i}_F{w.Floor}";
                string persistKey = $"{site.SiteId}::{spec.BuildingId}::{objName}";
                if (NemesisInteriorContainers.IsApertureDestroyed(persistKey)) continue;

                float wx = minX + w.X + (w.Side == "east" ? 0.85f : (w.Side == "west" ? 0.15f : 0.5f));
                float wy = minY + w.Y + (w.Side == "north" ? 0.85f : (w.Side == "south" ? 0.15f : 0.5f));
                int standVz = w.Floor >= 2 ? 6 : 0;

                // Visual offset sits precisely above 0.5m sill (vz=0 on 1F, vz=6 on 2F)
                CreateApertureRuntime(
                    rt, parent, objName, persistKey, ApertureKind.Window, w.Side, standVz, w.X, w.Y, 1.0f,
                    new Vector2(wx, wy), 0.5f, NemesisAssets.VoxelWindowIntactSprite, renderLayer,
                    standVz >= 6 ? roofSortLayerId : sortLayerId,
                    standVz >= 6 ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0,
                    wallLayer, occLayer, initHp: 75f, blastHp: 90f);
            }

            // 3. 2F Terrace Sandbags (ground collider & SortingGroup on ground footprint for 2F Y-sort parity)
            for (int i = 0; i < bp.TerraceSandbags.Count; i++)
            {
                var sb = bp.TerraceSandbags[i];
                var sbSp = NemesisAssets.SandbagHSprites != null && NemesisAssets.SandbagHSprites.Length > 0
                    ? NemesisAssets.SandbagHSprites[i % NemesisAssets.SandbagHSprites.Length]
                    : null;
                if (sbSp == null) continue;

                Vector2 foot = new Vector2(minX + sb.X, minY + sb.Y);
                var go = new GameObject($"TerraceSandbag_{i}");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = renderLayer;
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(foot.x, foot.y, 0f);
                var sg = go.AddComponent<SortingGroup>();
                sg.sortingLayerID = roofSortLayerId;
                sg.sortingOrder = VoxelSurfaceAnchor.roofSortingOrderOffset;
                sg.enabled = true;

                var colGo = new GameObject("Col");
                colGo.hideFlags = HideFlags.HideAndDontSave;
                colGo.layer = NemesisCitadelBuildings.ResolveUpperLevelSolidLayer();
                colGo.transform.SetParent(go.transform, false);
                colGo.transform.localPosition = new Vector3(0f, 0.26f, 0f);
                var col = colGo.AddComponent<BoxCollider2D>();
                col.size = new Vector2(1.68f, 0.62f);
                col.isTrigger = false;
                col.enabled = false;

                var visGo = new GameObject("Visual");
                visGo.hideFlags = HideFlags.HideAndDontSave;
                visGo.layer = renderLayer;
                visGo.transform.SetParent(go.transform, false);
                visGo.transform.localPosition = new Vector3(0f, VoxelSurfaceAnchor.HeightToWorld(6), 0f);
                var sr = visGo.AddComponent<SpriteRenderer>();
                sr.sprite = sbSp;
                sr.sortingLayerID = roofSortLayerId;
                sr.sortingOrder = 0;
                NemesisAssets.ApplyLitMaterial(sr);

                rt.SurfaceItems.Add(new SurfaceVisualRuntime
                {
                    StandVz = 6,
                    GroundFootPos = foot,
                    RootGo = go,
                    Sg = sg,
                    Sr = sr,
                    SolidCol = col,
                    IsRooftopProp = false,
                });
            }

            // 4. Rooftop Equipment Props (vents, AC, solar panels, radar dishes — auto roof-fade synced)
            for (int i = 0; i < bp.RooftopProps.Count; i++)
            {
                var rp = bp.RooftopProps[i];
                if (string.IsNullOrEmpty(rp.Sprite)) continue;
                if (!NemesisAssets.RooftopPropSprites.TryGetValue(rp.Sprite, out var rSp) || rSp == null)
                {
                    string stem = Path.GetFileNameWithoutExtension(rp.Sprite);
                    if (!NemesisAssets.RooftopPropSprites.TryGetValue(stem, out rSp) || rSp == null) continue;
                }

                Vector2 foot = new Vector2(minX + rp.Gx, minY + rp.Gy);
                var go = new GameObject($"RooftopProp_{i}");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = renderLayer;
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(foot.x, foot.y, 0f);

                var visGo = new GameObject("Visual");
                visGo.hideFlags = HideFlags.HideAndDontSave;
                visGo.layer = renderLayer;
                visGo.transform.SetParent(go.transform, false);
                visGo.transform.localPosition = new Vector3(0f, Math.Max(2.5f, rp.Lift), 0f);
                var sg = visGo.AddComponent<SortingGroup>();
                sg.sortingLayerID = roofSortLayerId;
                sg.sortingOrder = VoxelSurfaceAnchor.roofSortingOrderOffset + 40 + i;
                var sr = visGo.AddComponent<SpriteRenderer>();
                sr.sprite = rSp;
                sr.sortingLayerID = roofSortLayerId;
                sr.sortingOrder = 1;
                NemesisAssets.ApplyLitMaterial(sr);

                rt.SurfaceItems.Add(new SurfaceVisualRuntime
                {
                    StandVz = rp.Lift >= 5 ? 12 : 6,
                    GroundFootPos = foot,
                    Sg = sg,
                    Sr = sr,
                    SolidCol = null,
                    IsRooftopProp = true,
                });
            }

            // 5. 1F Dedicated Military Indoor Floor Layer (covers outdoor slab & windblown snow cleanly)
            var indoorFloorSp = NemesisAssets.GetOrBuildVoxelIndoorFloorSprite(bp);
            if (indoorFloorSp != null)
            {
                var flGo = new GameObject("IndoorFloor1F");
                flGo.hideFlags = HideFlags.HideAndDontSave;
                flGo.layer = renderLayer;
                flGo.transform.SetParent(parent, false);
                flGo.transform.localPosition = Vector3.zero;
                var flSr = flGo.AddComponent<SpriteRenderer>();
                flSr.sprite = indoorFloorSp;
                flSr.sortingLayerID = sortLayerId;
                flSr.sortingOrder = -12;
                NemesisAssets.ApplyLitMaterial(flSr);
                rt.IndoorFloorGo = flGo;
                rt.IndoorFloorSr = flSr;
            }

            // 6. Highlighted Interior Doorway Thresholds & Side-Passage Markers (1F & 2F)
            void SpawnSidePassageHighlight(Vector2 footPos, int standVz, int idxTag)
            {
                float liftY = VoxelSurfaceAnchor.HeightToWorld(standVz);
                int baseSortLayer = standVz >= 6 ? roofSortLayerId : sortLayerId;
                int baseSortOffset = standVz >= 6 ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0;

                if (NemesisAssets.SidePassageFloorSprite != null)
                {
                    var padGo = new GameObject($"SidePassagePad_{standVz}_{idxTag}");
                    padGo.hideFlags = HideFlags.HideAndDontSave;
                    padGo.layer = renderLayer;
                    padGo.transform.SetParent(parent, false);
                    padGo.transform.position = new Vector3(footPos.x, footPos.y + liftY, 0f);
                    var padSr = padGo.AddComponent<SpriteRenderer>();
                    padSr.sprite = NemesisAssets.SidePassageFloorSprite;
                    padSr.sortingLayerID = baseSortLayer;
                    padSr.sortingOrder = baseSortOffset - 8;
                    NemesisAssets.ApplyLitMaterial(padSr);
                    rt.PassageVisuals.Add(new PassageVisualRuntime
                    {
                        StandVz = standVz,
                        GroundFootPos = footPos,
                        Go = padGo,
                        Sr = padSr,
                        IsFloorPad = true,
                    });
                }

                if (NemesisAssets.SidePassageMarkerSprite != null)
                {
                    Vector2 northJambFoot = new Vector2(footPos.x, footPos.y + 0.92f);
                    var mRoot = new GameObject($"SidePassageMarker_{standVz}_{idxTag}");
                    mRoot.hideFlags = HideFlags.HideAndDontSave;
                    mRoot.layer = renderLayer;
                    mRoot.transform.SetParent(parent, false);
                    mRoot.transform.position = new Vector3(northJambFoot.x, northJambFoot.y, 0f);
                    var sg = mRoot.AddComponent<SortingGroup>();
                    sg.sortingLayerID = baseSortLayer;
                    sg.sortingOrder = baseSortOffset;
                    sg.enabled = true;

                    var vis = new GameObject("Visual");
                    vis.hideFlags = HideFlags.HideAndDontSave;
                    vis.layer = renderLayer;
                    vis.transform.SetParent(mRoot.transform, false);
                    vis.transform.localPosition = new Vector3(0f, liftY, 0f);
                    var mSr = vis.AddComponent<SpriteRenderer>();
                    mSr.sprite = NemesisAssets.SidePassageMarkerSprite;
                    mSr.sortingLayerID = baseSortLayer;
                    mSr.sortingOrder = 1;
                    NemesisAssets.ApplyLitMaterial(mSr);
                    rt.PassageVisuals.Add(new PassageVisualRuntime
                    {
                        StandVz = standVz,
                        GroundFootPos = northJambFoot,
                        Go = mRoot,
                        Sr = mSr,
                        IsFloorPad = false,
                    });
                }
            }

            void SpawnHorizPassageHighlight(Vector2 footPos, int standVz, int idxTag)
            {
                if (NemesisAssets.HorizPassageFloorSprite == null) return;
                float liftY = VoxelSurfaceAnchor.HeightToWorld(standVz);
                int baseSortLayer = standVz >= 6 ? roofSortLayerId : sortLayerId;
                int baseSortOffset = standVz >= 6 ? VoxelSurfaceAnchor.roofSortingOrderOffset : 0;

                var padGo = new GameObject($"HorizPassagePad_{standVz}_{idxTag}");
                padGo.hideFlags = HideFlags.HideAndDontSave;
                padGo.layer = renderLayer;
                padGo.transform.SetParent(parent, false);
                padGo.transform.position = new Vector3(footPos.x, footPos.y + liftY, 0f);
                var padSr = padGo.AddComponent<SpriteRenderer>();
                padSr.sprite = NemesisAssets.HorizPassageFloorSprite;
                padSr.sortingLayerID = baseSortLayer;
                padSr.sortingOrder = baseSortOffset - 8;
                NemesisAssets.ApplyLitMaterial(padSr);
                rt.PassageVisuals.Add(new PassageVisualRuntime
                {
                    StandVz = standVz,
                    GroundFootPos = footPos,
                    Go = padGo,
                    Sr = padSr,
                    IsFloorPad = true,
                });
            }

            for (int wIdx = 0; wIdx < bp.InsideWalls.Count; wIdx++)
            {
                var iw = bp.InsideWalls[wIdx];
                if (iw == null || iw.DoorOffset < 0) continue;
                int standVz = iw.Floor >= 2 ? 6 : 0;
                if (!iw.Horizontal)
                {
                    float wx = minX + iw.X + (iw.AlignRight ? 0.75f : 0.25f);
                    float wy = minY + iw.Y + iw.DoorOffset + 1.0f;
                    SpawnSidePassageHighlight(new Vector2(wx, wy), standVz, wIdx);
                }
                else
                {
                    float wx = minX + iw.X + iw.DoorOffset + 1.0f;
                    float wy = minY + iw.Y + 0.25f;
                    SpawnHorizPassageHighlight(new Vector2(wx, wy), standVz, wIdx);
                }
            }

            if (bp.UpperDoorPassages != null && bp.UpperDoorPassages.Count > 0)
            {
                for (int pIdx = 0; pIdx < bp.UpperDoorPassages.Count; pIdx++)
                {
                    var up = bp.UpperDoorPassages[pIdx];
                    if (up == null) continue;
                    if (up.Horizontal)
                    {
                        float wx = minX + up.Start + up.Count * 0.5f;
                        float wy = minY + up.TileY + (up.TopEdge ? 0.75f : 0.25f);
                        SpawnHorizPassageHighlight(new Vector2(wx, wy), 6, 100 + pIdx);
                    }
                    else
                    {
                        float wx = minX + up.TileX + (up.RightEdge ? 0.75f : 0.25f);
                        float wy = minY + up.Start + up.Count * 0.5f;
                        SpawnSidePassageHighlight(new Vector2(wx, wy), 6, 100 + pIdx);
                    }
                }
            }
            else if (bp.RoleTag == "Voxel_MainCommand")
            {
                SpawnSidePassageHighlight(new Vector2(minX + 7.25f, minY + 8.0f), 6, 100);
                SpawnSidePassageHighlight(new Vector2(minX + 14.75f, minY + 8.0f), 6, 101);
            }
            else if (bp.RoleTag == "Voxel_HQCommandTower")
            {
                SpawnSidePassageHighlight(new Vector2(minX + 9.25f, minY + 11.0f), 6, 102);
                SpawnSidePassageHighlight(new Vector2(minX + 18.75f, minY + 11.0f), 6, 103);
            }
            else if (bp.RoleTag == "Voxel_BarracksMed")
            {
                SpawnSidePassageHighlight(new Vector2(minX + 12.75f, minY + 7.0f), 6, 104);
            }
            else if (bp.RoleTag == "Voxel_HeavyHangar")
            {
                SpawnSidePassageHighlight(new Vector2(minX + 18.25f, minY + 15.0f), 6, 105);
            }

            BuildingsByKey[key] = rt;
            ActiveBuildings.Add(rt);
            _vanillaBoxRescanTimer = 0f;
        }

        private static void CreateApertureRuntime(
            FortressBuildingRuntime rt,
            Transform parent,
            string objName,
            string persistKey,
            ApertureKind kind,
            string side,
            int standVz,
            int localX,
            int localY,
            float widthTiles,
            Vector2 groundFootPos,
            float sillOffsetY,
            Sprite initialSprite,
            int renderLayer,
            int sortLayerId,
            int sortOrder,
            int physLayer,
            int occLayer,
            float initHp,
            float blastHp)
        {
            bool upperWalkLayer = (standVz >= 6);
            var anchorGo = new GameObject(objName);
            anchorGo.hideFlags = HideFlags.HideAndDontSave;
            anchorGo.layer = upperWalkLayer ? NemesisCitadelBuildings.ResolveUpperLevelSolidLayer() : physLayer;
            anchorGo.transform.SetParent(parent, false);
            anchorGo.transform.position = new Vector3(groundFootPos.x, groundFootPos.y, 0f);

            var sg = anchorGo.AddComponent<SortingGroup>();
            sg.sortingLayerID = sortLayerId;
            sg.sortingOrder = sortOrder;
            sg.enabled = true;

            bool horiz = (side == "south" || side == "north");
            Vector2 colSize = horiz
                ? new Vector2(widthTiles, 0.48f)
                : new Vector2(0.48f, widthTiles);

            var col = anchorGo.AddComponent<BoxCollider2D>();
            col.size = colSize;
            col.isTrigger = false;
            col.enabled = (standVz == 0);

            BoxCollider2D occCol = null;
            int occColId = 0;
            if (occLayer >= 0 && occLayer != anchorGo.layer)
            {
                var occGo = new GameObject(objName + "_Occ");
                occGo.hideFlags = HideFlags.HideAndDontSave;
                occGo.layer = occLayer;
                occGo.transform.SetParent(anchorGo.transform, false);
                occGo.transform.localPosition = Vector3.zero;
                occCol = occGo.AddComponent<BoxCollider2D>();
                occCol.size = colSize;
                occCol.isTrigger = false;
                occCol.enabled = (standVz == 0);
                occColId = occCol.GetInstanceID();
            }

            BoxCollider2D hitCol = null;
            int hitColId = 0;
            if (upperWalkLayer)
            {
                var hitGo = new GameObject(objName + "_Hit");
                hitGo.hideFlags = HideFlags.HideAndDontSave;
                hitGo.layer = physLayer;
                hitGo.transform.SetParent(anchorGo.transform, false);
                hitGo.transform.localPosition = Vector3.zero;
                hitCol = hitGo.AddComponent<BoxCollider2D>();
                hitCol.size = colSize;
                hitCol.isTrigger = false;
                hitCol.enabled = false;
                hitColId = hitCol.GetInstanceID();
            }

            var visGo = new GameObject("Visual");
            visGo.hideFlags = HideFlags.HideAndDontSave;
            visGo.layer = renderLayer;
            visGo.transform.SetParent(anchorGo.transform, false);
            float liftY = VoxelSurfaceAnchor.HeightToWorld(standVz) + sillOffsetY;
            visGo.transform.localPosition = new Vector3(0f, liftY, 0f);

            var sr = visGo.AddComponent<SpriteRenderer>();
            sr.sprite = initialSprite;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = 0;
            NemesisAssets.ApplyLitMaterial(sr);

            var ap = new ApertureRuntime
            {
                Key = objName,
                PersistKey = persistKey,
                Site = rt.Site,
                Spec = rt.Spec,
                Kind = kind,
                Side = side,
                StandVz = standVz,
                LocalX = localX,
                LocalY = localY,
                WidthTiles = widthTiles,
                GroundFootPos = groundFootPos,
                AnchorGo = anchorGo,
                VisualNode = visGo.transform,
                Sg = sg,
                Sr = sr,
                DoorCol = col,
                OccCol = occCol,
                HitCol = hitCol,
                DoorColId = col.GetInstanceID(),
                OccColId = occColId,
                HitColId = hitColId,
                Hp = initHp,
                MaxHp = initHp,
                BlastHp = blastHp,
            };

            // [F] Interact anchor stays on ground footprint and toggles per player standVz
            var iGo = new GameObject(objName + "_Interact");
            iGo.hideFlags = HideFlags.HideAndDontSave;
            iGo.transform.SetParent(anchorGo.transform, false);
            iGo.transform.localPosition = Vector3.zero;
            ap.InteractGo = iGo;
            ap.InteractDelegate = (Action<Il2CppSystem.Object>)(_ => OnApertureInteract(ap));

            string btnName = NemesisFactionDiplomacy.GetInteractButtonName();
            var entry = new InteractData();
            entry.interactStr = GetApertureInteractPrompt(ap);
            entry.interactButtonName = btnName;
            entry.interactObjectTemp = iGo;
            entry.interactAction = ap.InteractDelegate;
            ap.InteractEntry = entry;

            var iod = new InteractObjectData();
            iod.interactObject = iGo;
            iod.interactType = InteractType.TerrainObject;
            iod.standVz = standVz;
            iod.anchorIncludesStandHeight = false;
            iod.interactRange = kind == ApertureKind.HangarMegaDoor ? 4.0f : 2.8f;
            iod.mouseInteractRange = kind == ApertureKind.HangarMegaDoor ? 2.4f : 1.6f;
            iod.maxPlayerInteractRange = iod.interactRange + 0.6f;
            iod.inSightInteractFlag = false;
            iod.beatsCorpse = true;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
            iod.interactDataList.Add(entry);
            ap.InteractData = iod;

            AperturesByColliderId[ap.DoorColId] = ap;
            if (ap.OccColId != 0) AperturesByColliderId[ap.OccColId] = ap;
            if (ap.HitColId != 0) AperturesByColliderId[ap.HitColId] = ap;
            rt.Apertures.Add(ap);
        }

        private static string GetApertureInteractPrompt(ApertureRuntime ap)
        {
            if (ap.Kind == ApertureKind.Window)
            {
                if (ap.IsBroken || ap.IsOpen) return "翻越战术防弹窗";
                return "打开战术防弹窗";
            }
            if (ap.Kind == ApertureKind.HangarMegaDoor)
                return ap.IsOpen ? "降下机库 8m 重型卷帘门" : "升起机库 8m 重型卷帘门";
            return ap.IsOpen ? "关闭防爆装甲门" : "开启防爆装甲门";
        }

        private static void OnApertureInteract(ApertureRuntime ap)
        {
            if (ap == null) return;
            var player = GameController.instance?.playerCharacter;
            int playerVz = player != null ? player.standVz : 0;
            if (!VoxelSurfaceAnchor.IsSameLevel(playerVz, ap.StandVz)) return;

            if (ap.Kind == ApertureKind.Window)
            {
                if (!ap.IsOpen && !ap.IsBroken)
                {
                    SetApertureState(ap, open: true, byPlayer: true, playAudio: true);
                }
                else if (player != null)
                {
                    VaultPlayerThroughWindow(player, ap);
                }
                return;
            }

            bool nextOpen = !ap.IsOpen;
            if (ap.Kind == ApertureKind.HangarMegaDoor)
                ap.ManualLocked = !nextOpen;
            SetApertureState(ap, open: nextOpen, byPlayer: true, playAudio: true);
        }

        private static void VaultPlayerThroughWindow(HumanCharacterController player, ApertureRuntime ap)
        {
            Vector2 pPos = player.transform.position;
            bool horiz = (ap.Side == "south" || ap.Side == "north");
            Vector2 dst;
            if (horiz)
            {
                float dirY = pPos.y < ap.GroundFootPos.y ? 1.35f : -1.35f;
                dst = new Vector2(ap.GroundFootPos.x, ap.GroundFootPos.y + dirY);
            }
            else
            {
                float dirX = pPos.x < ap.GroundFootPos.x ? 1.35f : -1.35f;
                dst = new Vector2(ap.GroundFootPos.x + dirX, ap.GroundFootPos.y);
            }
            player.transform.position = new Vector3(dst.x, dst.y, player.transform.position.z);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, dst, 0.30f);
        }

        private static void SetApertureState(ApertureRuntime ap, bool open, bool byPlayer, bool playAudio)
        {
            if (ap == null) return;
            if (ap.Kind == ApertureKind.Window && ap.IsBroken) open = true;
            if (ap.IsOpen == open && !ap.IsBroken) return;

            ap.IsOpen = open;
            if (!open) ap.AiAutoCloseTimer = 0f;

            if (ap.Sr != null)
            {
                if (ap.Kind == ApertureKind.Window)
                {
                    ap.Sr.sprite = ap.IsBroken
                        ? NemesisAssets.VoxelWindowBrokenSprite
                        : (open ? NemesisAssets.VoxelWindowOpenSprite : NemesisAssets.VoxelWindowIntactSprite);
                }
                else if (ap.Kind == ApertureKind.HangarMegaDoor)
                {
                    ap.Sr.sprite = open
                        ? NemesisAssets.HangarMegaDoorOpenSprite
                        : NemesisAssets.HangarMegaDoorClosedSprite;
                }
                else if (ap.Kind == ApertureKind.DoorDouble)
                {
                    ap.Sr.sprite = open
                        ? NemesisAssets.VoxelBlastDoorDoubleOpenSprite
                        : NemesisAssets.VoxelBlastDoorDoubleClosedSprite;
                }
                else
                {
                    ap.Sr.sprite = open
                        ? NemesisAssets.VoxelBlastDoorSingleOpenSprite
                        : NemesisAssets.VoxelBlastDoorSingleClosedSprite;
                }
            }

            if (playAudio)
            {
                NemesisAudioSynth.PlayAt(
                    NemesisAudioSynth.ClipShieldRicochet,
                    ap.GroundFootPos,
                    ap.Kind == ApertureKind.HangarMegaDoor ? 0.42f : 0.28f);
            }
        }

        internal static bool IsProtectedCitadelVoxelPos(Vector2 worldPos)
        {
            for (int i = 0; i < ActiveBuildings.Count; i++)
            {
                var rt = ActiveBuildings[i];
                if (rt == null) continue;
                if (worldPos.x >= rt.MinX - 0.75f && worldPos.x <= rt.MaxX + 0.75f &&
                    worldPos.y >= rt.MinY - 0.75f && worldPos.y <= rt.MaxY + 0.75f)
                {
                    return true;
                }
            }

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
            {
                var site = NemesisIronCitadel.CurrentSites[s];
                if (site == null || site.AbortedByPlayerBase) continue;
                if (!site.ContainsWorldPos(worldPos, 2f)) continue;
                var layout = site.CachedLayout;
                if (layout == null || layout.Buildings == null) continue;
                Vector2 oMin = site.GetOriginWorldMin(cw, ch);
                for (int bIdx = 0; bIdx < layout.Buildings.Count; bIdx++)
                {
                    var b = layout.Buildings[bIdx];
                    if (b == null || !b.IsVoxelFortress) continue;
                    float minX = oMin.x + b.X - 0.75f;
                    float minY = oMin.y + b.Y - 0.75f;
                    float maxX = oMin.x + b.X + b.W + 0.75f;
                    float maxY = oMin.y + b.Y + b.H + 0.75f;
                    if (worldPos.x >= minX && worldPos.x <= maxX &&
                        worldPos.y >= minY && worldPos.y <= maxY)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static bool IsVoxelApertureCollider(int colId)
        {
            if (colId == 0) return false;
            if (!AperturesByColliderId.TryGetValue(colId, out var ap) || ap == null || ap.IsDestroyed) return false;
            return !ap.IsOpen && !ap.IsBroken && ap.DoorCol != null && ap.DoorCol.enabled;
        }

        internal static bool ShouldBulletPassApertureCollider(int colId)
        {
            if (colId == 0) return false;
            if (!AperturesByColliderId.TryGetValue(colId, out var ap) || ap == null || ap.IsDestroyed) return false;
            return ap.Kind == ApertureKind.Window && (ap.IsOpen || ap.IsBroken);
        }

        internal static bool TryHandleBulletHit(BasicBullet bullet, int colId, Vector2 hitPt)
        {
            if (colId == 0) return false;
            if (!AperturesByColliderId.TryGetValue(colId, out var ap) || ap == null || ap.IsDestroyed) return false;

            if (ap.IsOpen || ap.IsBroken) return false;

            if (ap.Kind == ApertureKind.Window)
            {
                float dmg = bullet != null
                    ? Mathf.Max(25f, NemesisTacticalProps.ComputeCaliberDamage(bullet, out _))
                    : 35f;
                ap.Hp -= dmg;
                NemesisTacticalProps.SpawnFireSparkBurst(hitPt, 4);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPt, 0.25f);
                if (ap.Hp <= 0f)
                {
                    ap.Hp = 0f;
                    ap.IsBroken = true;
                    ap.IsOpen = true;
                    if (ap.Sr != null && NemesisAssets.VoxelWindowBrokenSprite != null)
                        ap.Sr.sprite = NemesisAssets.VoxelWindowBrokenSprite;
                    // 窗户破碎后保留实体行走阻挡 (仅放行视线)，玩家需按 [F] 翻越
                    if (ap.OccCol != null) ap.OccCol.enabled = false;
                    if (ap.HitCol != null) ap.HitCol.enabled = false;
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipAcidSpit, hitPt, 0.42f);
                }
                return true;
            }

            // Closed blast door / mega hangar roller door stops bullets cleanly (only explosives destroy doors)
            NemesisTacticalProps.SpawnFireSparkBurst(hitPt, 3);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPt, 0.28f);
            return true;
        }

        internal static void ApplyExplosionDamage(
            Vector2 center, float radius, float explodeDamage, BasicCharacterController instigator)
        {
            if (ActiveBuildings.Count == 0) return;

            for (int b = 0; b < ActiveBuildings.Count; b++)
            {
                var rt = ActiveBuildings[b];
                if (rt == null || !rt.Visible) continue;
                for (int i = 0; i < rt.Apertures.Count; i++)
                {
                    var ap = rt.Apertures[i];
                    if (ap == null || ap.IsDestroyed) continue;

                    float effR = radius + ap.WidthTiles * 0.5f + 0.65f;
                    float dist = Vector2.Distance(center, ap.GroundFootPos);
                    if (dist > effR) continue;

                    float falloff = Mathf.Clamp(1f - dist / (effR + 0.8f), 0.32f, 1f);
                    float blastDmg = Mathf.Max(65f, explodeDamage * 1.45f) * falloff;

                    if (ap.Kind == ApertureKind.Window)
                    {
                        if (!ap.IsBroken)
                        {
                            ap.Hp = 0f;
                            ap.IsBroken = true;
                            ap.IsOpen = true;
                            if (ap.Sr != null && NemesisAssets.VoxelWindowBrokenSprite != null)
                                ap.Sr.sprite = NemesisAssets.VoxelWindowBrokenSprite;
                            if (ap.OccCol != null) ap.OccCol.enabled = false;
                            if (ap.HitCol != null) ap.HitCol.enabled = false;
                        }
                        ap.BlastHp -= blastDmg;
                        if (ap.BlastHp <= 0f)
                        {
                            DestroyAperture(rt, ap, instigator);
                        }
                    }
                    else
                    {
                        ap.Hp -= blastDmg;
                        if (ap.Hp <= 0f)
                        {
                            DestroyAperture(rt, ap, instigator);
                        }
                    }
                }
            }
        }

        private static void DestroyAperture(
            FortressBuildingRuntime rt, ApertureRuntime ap, BasicCharacterController instigator)
        {
            if (ap == null || ap.IsDestroyed) return;
            ap.IsDestroyed = true;
            ap.IsBroken = true;
            ap.IsOpen = true;
            ap.Hp = 0f;
            ap.BlastHp = 0f;

            if (!string.IsNullOrEmpty(ap.PersistKey))
                NemesisInteriorContainers.MarkApertureDestroyed(ap.PersistKey);

            if (ap.DoorColId != 0) AperturesByColliderId.Remove(ap.DoorColId);
            if (ap.OccColId != 0) AperturesByColliderId.Remove(ap.OccColId);
            if (ap.HitColId != 0) AperturesByColliderId.Remove(ap.HitColId);

            if (ap.DoorCol != null) ap.DoorCol.enabled = false;
            if (ap.OccCol != null) ap.OccCol.enabled = false;
            if (ap.HitCol != null) ap.HitCol.enabled = false;

            if (ap.InteractAdded && ap.InteractGo != null)
            {
                try { InteractManager.instance?.RemoveInteract(ap.InteractGo); } catch { }
                ap.InteractAdded = false;
            }
            if (ap.Sr != null) ap.Sr.enabled = false;
            if (ap.AnchorGo != null) ap.AnchorGo.SetActive(false);

            // Clear bottom 0.5m sill voxel under destroyed window so player can walk straight through the breach
            if (ap.Kind == ApertureKind.Window && rt != null && VoxelController.instance != null)
            {
                try
                {
                    var vc = VoxelController.instance;
                    int sillZ = ap.StandVz >= 6 ? 6 : 0;
                    if (ap.Side == "south" || ap.Side == "north")
                    {
                        float wy = rt.MinY + ap.LocalY + (ap.Side == "north" ? 0.75f : 0.25f);
                        vc.SetColumnWorld(rt.MinX + ap.LocalX + 0.25f, wy, sillZ, sillZ, 0);
                        vc.SetColumnWorld(rt.MinX + ap.LocalX + 0.75f, wy, sillZ, sillZ, 0);
                    }
                    else
                    {
                        float wx = rt.MinX + ap.LocalX + (ap.Side == "east" ? 0.75f : 0.25f);
                        vc.SetColumnWorld(wx, rt.MinY + ap.LocalY + 0.25f, sillZ, sillZ, 0);
                        vc.SetColumnWorld(wx, rt.MinY + ap.LocalY + 0.75f, sillZ, sillZ, 0);
                    }
                    vc.RebuildDirtyColliders();
                }
                catch { }
            }

            NemesisTacticalProps.SpawnFireSparkBurst(ap.GroundFootPos, 6);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, ap.GroundFootPos, 0.52f);

            var player = GameController.instance?.playerCharacter;
            if (instigator != null && player != null && instigator.Pointer == player.Pointer)
            {
                NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                    2, 16, "爆破钢铁秩序基地装甲门窗", ap.GroundFootPos);
            }
        }

        internal static void SetBuildingVisible(string key, bool visible)
        {
            if (string.IsNullOrEmpty(key) || !BuildingsByKey.TryGetValue(key, out var rt) || rt == null)
                return;
            if (rt.Visible == visible) return;
            rt.Visible = visible;

            if (rt.IndoorFloorGo != null && rt.IndoorFloorGo.activeSelf != visible)
                rt.IndoorFloorGo.SetActive(visible);

            for (int i = 0; i < rt.PassageVisuals.Count; i++)
            {
                var pv = rt.PassageVisuals[i];
                if (pv?.Go != null && pv.Go.activeSelf != visible)
                    pv.Go.SetActive(visible);
            }

            var im = InteractManager.instance;
            for (int i = 0; i < rt.Apertures.Count; i++)
            {
                var ap = rt.Apertures[i];
                if (ap == null || ap.IsDestroyed) continue;
                if (ap.AnchorGo != null && ap.AnchorGo.activeSelf != visible)
                    ap.AnchorGo.SetActive(visible);
                if (!visible && im != null && ap.InteractAdded && ap.InteractGo != null)
                {
                    try { im.RemoveInteract(ap.InteractGo); } catch { }
                    ap.InteractAdded = false;
                }
            }
            for (int i = 0; i < rt.SurfaceItems.Count; i++)
            {
                var si = rt.SurfaceItems[i];
                if (si?.Sg != null && si.Sg.gameObject.activeSelf != visible)
                    si.Sg.gameObject.SetActive(visible);
                if (si?.SolidCol != null && !visible)
                    si.SolidCol.enabled = false;
            }
        }

        internal static void ClearAll()
        {
            var im = InteractManager.instance;
            for (int b = 0; b < ActiveBuildings.Count; b++)
            {
                var rt = ActiveBuildings[b];
                if (rt == null) continue;
                for (int i = 0; i < rt.VanillaInteriorBoxes.Count; i++)
                {
                    var vb = rt.VanillaInteriorBoxes[i];
                    try
                    {
                        if (vb != null)
                        {
                            if (vb.isStandHidden) vb.SetStandHidden(false);
                            if (vb.standHiddenByLevel) vb.SetLowerLevelHidden(false);
                            var boxCol = vb.m_collider;
                            if (boxCol != null) boxCol.enabled = true;
                        }
                    }
                    catch { }
                }
                rt.VanillaInteriorBoxes.Clear();
                for (int i = 0; i < rt.Apertures.Count; i++)
                {
                    var ap = rt.Apertures[i];
                    if (ap == null) continue;
                    if (im != null && ap.InteractAdded && ap.InteractGo != null)
                    {
                        try { im.RemoveInteract(ap.InteractGo); } catch { }
                    }
                    if (ap.AnchorGo != null)
                        UnityEngine.Object.Destroy(ap.AnchorGo);
                }
                for (int i = 0; i < rt.SurfaceItems.Count; i++)
                {
                    var si = rt.SurfaceItems[i];
                    if (si?.RootGo != null)
                        UnityEngine.Object.Destroy(si.RootGo);
                    else if (si?.Sg != null && si.Sg.transform.parent != null && si.IsRooftopProp)
                        UnityEngine.Object.Destroy(si.Sg.transform.parent.gameObject);
                    else if (si?.Sg != null)
                        UnityEngine.Object.Destroy(si.Sg.gameObject);
                    else if (si?.SolidCol != null && si.SolidCol.gameObject != null)
                        UnityEngine.Object.Destroy(si.SolidCol.gameObject);
                }
                if (rt.IndoorFloorGo != null)
                    UnityEngine.Object.Destroy(rt.IndoorFloorGo);
                for (int i = 0; i < rt.PassageVisuals.Count; i++)
                {
                    var pv = rt.PassageVisuals[i];
                    if (pv?.Go != null)
                        UnityEngine.Object.Destroy(pv.Go);
                }
            }
            BuildingsByKey.Clear();
            AperturesByColliderId.Clear();
            ActiveBuildings.Clear();
            _aiDoorScanTimer = 0f;
            _vanillaBoxRescanTimer = 0f;
        }

        internal static void OnBeforeUploadCoverMask()
        {
            if (ActiveBuildings.Count == 0) return;
            var cutArr = VoxelIndoorDetector.s_coverCut;
            int side = VoxelIndoorDetector.coverMaskSide;
            if (cutArr == null || side <= 0 || cutArr.Length < side * side) return;
            Vector2 origin = VoxelIndoorDetector.s_coverMaskOrigin;
            float maxWx = origin.x + side * 0.5f;
            float maxWy = origin.y + side * 0.5f;

            bool TryGetIdx(float wx, float wy, out int idx)
            {
                int ix = Mathf.FloorToInt((wx - origin.x) * 2f);
                int iy = Mathf.FloorToInt((wy - origin.y) * 2f);
                if ((uint)ix >= (uint)side || (uint)iy >= (uint)side)
                {
                    idx = -1;
                    return false;
                }
                idx = iy * side + ix;
                return true;
            }

            void ProtectApertureWallSpan(FortressBuildingRuntime bRt, string sideStr, int localX, int localY, int widthTiles)
            {
                if (sideStr == "south" || sideStr == "north")
                {
                    float wy = bRt.MinY + localY + (sideStr == "north" ? 0.75f : 0.25f);
                    float leftX = bRt.MinX + localX - 0.25f;
                    float rightX = bRt.MinX + localX + widthTiles + 0.25f;
                    bool wallKept = (TryGetIdx(leftX, wy, out int li) && cutArr[li] == 0)
                                 || (TryGetIdx(rightX, wy, out int ri) && cutArr[ri] == 0);
                    if (!wallKept) return;

                    int vxSteps = widthTiles * 2;
                    for (int k = 0; k < vxSteps; k++)
                    {
                        float wx = bRt.MinX + localX + k * 0.5f + 0.25f;
                        if (TryGetIdx(wx, wy, out int ci)) cutArr[ci] = 0;
                    }
                }
                else
                {
                    float wx = bRt.MinX + localX + (sideStr == "east" ? 0.75f : 0.25f);
                    float botY = bRt.MinY + localY - 0.25f;
                    float topY = bRt.MinY + localY + widthTiles + 0.25f;
                    bool wallKept = (TryGetIdx(wx, botY, out int bi) && cutArr[bi] == 0)
                                 || (TryGetIdx(wx, topY, out int ti) && cutArr[ti] == 0);
                    if (!wallKept) return;

                    int vySteps = widthTiles * 2;
                    for (int k = 0; k < vySteps; k++)
                    {
                        float wy = bRt.MinY + localY + k * 0.5f + 0.25f;
                        if (TryGetIdx(wx, wy, out int ci)) cutArr[ci] = 0;
                    }
                }
            }

            for (int b = 0; b < ActiveBuildings.Count; b++)
            {
                var rt = ActiveBuildings[b];
                if (rt == null || !rt.Visible || rt.Bp == null) continue;
                if (rt.MaxX < origin.x - 1f || rt.MinX > maxWx + 1f ||
                    rt.MaxY < origin.y - 1f || rt.MinY > maxWy + 1f)
                    continue;

                for (int i = 0; i < rt.Bp.Doors.Count; i++)
                {
                    var d = rt.Bp.Doors[i];
                    ProtectApertureWallSpan(rt, d.Side, d.X, d.Y, d.W);
                }
                for (int i = 0; i < rt.Bp.Windows.Count; i++)
                {
                    var w = rt.Bp.Windows[i];
                    ProtectApertureWallSpan(rt, w.Side, w.X, w.Y, 1);
                }
            }
        }

        private static void RefreshNearbyVanillaInteriorBoxes(Vector2 playerPos)
        {
            for (int b = 0; b < ActiveBuildings.Count; b++)
                ActiveBuildings[b]?.VanillaInteriorBoxes.Clear();

            TerrainObject[] all;
            try { all = UnityEngine.Object.FindObjectsOfType<TerrainObject>(); }
            catch { return; }
            if (all == null || all.Length == 0) return;

            for (int i = 0; i < all.Length; i++)
            {
                var to = all[i];
                if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) continue;
                string g = to.objectData.terrainObejctGUID;
                if (string.IsNullOrEmpty(g) ||
                    (!g.StartsWith("nemesis_furn_", StringComparison.Ordinal) &&
                     !g.StartsWith("nemesis_vault_", StringComparison.Ordinal)))
                    continue;

                Vector2 pos = to.transform.position;
                if ((pos - playerPos).sqrMagnitude > 75f * 75f) continue;

                for (int b = 0; b < ActiveBuildings.Count; b++)
                {
                    var rt = ActiveBuildings[b];
                    if (rt == null || !rt.Visible) continue;
                    if (pos.x >= rt.MinX + 0.1f && pos.x <= rt.MaxX - 0.1f &&
                        pos.y >= rt.MinY + 0.1f && pos.y <= rt.MaxY - 0.1f)
                    {
                        rt.VanillaInteriorBoxes.Add(to);
                        break;
                    }
                }
            }
        }

        internal static void Tick(float dt, Vector2 playerPos)
        {
            if (ActiveBuildings.Count == 0) return;
            var player = GameController.instance?.playerCharacter;
            int playerVz = player != null ? player.standVz : 0;
            var im = InteractManager.instance;

            _aiDoorScanTimer -= dt;
            bool checkAiDoors = _aiDoorScanTimer <= 0f;
            if (checkAiDoors) _aiDoorScanTimer = 0.35f;

            _vanillaBoxRescanTimer -= dt;
            if (_vanillaBoxRescanTimer <= 0f)
            {
                _vanillaBoxRescanTimer = 2.5f;
                RefreshNearbyVanillaInteriorBoxes(playerPos);
            }

            for (int b = 0; b < ActiveBuildings.Count; b++)
            {
                var rt = ActiveBuildings[b];
                if (rt == null || !rt.Visible) continue;

                Vector2 rtCenter = new Vector2((rt.MinX + rt.MaxX) * 0.5f, (rt.MinY + rt.MaxY) * 0.5f);

                // 0. Roof/Upper-floor occlusion for native interior storage boxes (nemesis_furn_*/nemesis_vault_*)
                for (int i = rt.VanillaInteriorBoxes.Count - 1; i >= 0; i--)
                {
                    var vb = rt.VanillaInteriorBoxes[i];
                    if (vb == null)
                    {
                        rt.VanillaInteriorBoxes.RemoveAt(i);
                        continue;
                    }
                    try
                    {
                        bool hideBox = NemesisInteriorDevices.IsVoxelInteriorOccluded(
                            vb.transform.position, 0, playerVz, rtCenter);
                        if (vb.isStandHidden != hideBox)
                            vb.SetStandHidden(hideBox);
                        bool lowerHide = hideBox && playerVz >= 5;
                        if (vb.standHiddenByLevel != lowerHide)
                            vb.SetLowerLevelHidden(lowerHide);
                        var boxCol = vb.m_collider;
                        if (boxCol != null)
                        {
                            bool wantBoxCol = !hideBox;
                            if (boxCol.enabled != wantBoxCol) boxCol.enabled = wantBoxCol;
                        }
                    }
                    catch { }
                }

                // 0b. Update 1F indoor dedicated floor & highlighted interior passage markers
                if (rt.IndoorFloorSr != null)
                {
                    bool showIndoorFloor = (playerVz < 5);
                    if (rt.IndoorFloorSr.enabled != showIndoorFloor)
                        rt.IndoorFloorSr.enabled = showIndoorFloor;
                    if (showIndoorFloor)
                        NemesisAssets.ApplyLitMaterial(rt.IndoorFloorSr);
                }

                for (int i = 0; i < rt.PassageVisuals.Count; i++)
                {
                    var pv = rt.PassageVisuals[i];
                    if (pv == null || pv.Go == null) continue;
                    bool hidePv = pv.StandVz >= 6
                        ? VoxelSurfaceAnchor.IsHiddenByRoofFade(pv.GroundFootPos, pv.StandVz)
                        : (playerVz >= 5 || NemesisInteriorDevices.IsVoxelInteriorOccluded(pv.GroundFootPos, 0, playerVz, rtCenter));
                    if (pv.LastHidden != hidePv || pv.Go.activeSelf == hidePv)
                    {
                        pv.LastHidden = hidePv;
                        pv.Go.SetActive(!hidePv);
                    }
                    if (!hidePv && pv.Sr != null)
                        NemesisAssets.ApplyLitMaterial(pv.Sr);
                }

                // 1. Update doors & windows (level-aware colliders, megadoor proximity sensor, [F] prompt)
                for (int i = 0; i < rt.Apertures.Count; i++)
                {
                    var ap = rt.Apertures[i];
                    if (ap == null || ap.IsDestroyed || ap.AnchorGo == null) continue;

                    bool sameLevel = VoxelSurfaceAnchor.IsSameLevel(playerVz, ap.StandVz);
                    bool wantWalkCol = ap.Kind == ApertureKind.Window
                        ? (rt.Visible && sameLevel)
                        : (rt.Visible && sameLevel && !ap.IsOpen && !ap.IsBroken);
                    bool wantOccCol = rt.Visible && sameLevel && !ap.IsOpen && !ap.IsBroken;

                    if (ap.DoorCol != null && ap.DoorCol.enabled != wantWalkCol)
                        ap.DoorCol.enabled = wantWalkCol;
                    if (ap.OccCol != null && ap.OccCol.enabled != wantOccCol)
                        ap.OccCol.enabled = wantOccCol;
                    if (ap.HitCol != null && ap.HitCol.enabled != wantOccCol)
                        ap.HitCol.enabled = wantOccCol;

                    if (ap.Sr != null)
                    {
                        Vector2 inwardShift = ap.Side == "north"
                            ? new Vector2(0f, -0.65f)
                            : (ap.Side == "south"
                                ? new Vector2(0f, 0.65f)
                                : (ap.Side == "east" ? new Vector2(-0.65f, 0f) : new Vector2(0.65f, 0f)));
                        Vector2 inwardPos = ap.GroundFootPos + inwardShift;

                        bool hideAperture = false;
                        if (ap.StandVz >= 6)
                        {
                            hideAperture = VoxelSurfaceAnchor.IsHiddenByRoofFade(ap.GroundFootPos, ap.StandVz);
                            if (!hideAperture && ap.Side != "south")
                                hideAperture = NemesisInteriorDevices.IsVoxelInteriorOccluded(inwardPos, ap.StandVz, playerVz, rtCenter);
                        }
                        else if (ap.Side != "south")
                        {
                            if (playerVz >= 5)
                                hideAperture = true;
                            else
                                hideAperture = NemesisInteriorDevices.IsVoxelInteriorOccluded(inwardPos, 0, playerVz, rtCenter);
                        }

                        if (ap.Sr.enabled == hideAperture)
                            ap.Sr.enabled = !hideAperture;

                        if (ap.Sr.enabled)
                        {
                            NemesisAssets.ApplyLitMaterial(ap.Sr);
                            float visH = ap.Kind == ApertureKind.HangarMegaDoor
                                ? 5.0f
                                : (ap.Kind == ApertureKind.Window ? 2.0f : 2.5f);
                            float dy = playerPos.y - ap.GroundFootPos.y;
                            float dx = Mathf.Abs(playerPos.x - ap.GroundFootPos.x);
                            bool horiz = (ap.Side == "south" || ap.Side == "north");
                            bool occludingPlayer = sameLevel && dy > 0.05f && dy < (visH + 0.95f) &&
                                                   dx < (horiz ? (ap.WidthTiles * 0.5f + 1.15f) : 1.15f);
                            float targetAlpha = occludingPlayer ? 0.28f : 1.0f;
                            float nextAlpha = Mathf.MoveTowards(ap.CurrentAlpha, targetAlpha, dt * 6.5f);
                            if (Mathf.Abs(nextAlpha - ap.CurrentAlpha) > 0.004f || Mathf.Abs(ap.Sr.color.a - nextAlpha) > 0.01f)
                            {
                                ap.CurrentAlpha = nextAlpha;
                                ap.Sr.color = new Color(1f, 1f, 1f, nextAlpha);
                            }
                        }
                    }

                    // Hangar 8m MegaDoor automatic proximity sensor for player & vehicles
                    if (ap.Kind == ApertureKind.HangarMegaDoor && !ap.ManualLocked)
                    {
                        float distSq = (playerPos - ap.GroundFootPos).sqrMagnitude;
                        if (!ap.IsOpen && distSq <= 7.8f * 7.8f)
                            SetApertureState(ap, open: true, byPlayer: false, playAudio: true);
                        else if (ap.IsOpen && distSq >= 11.5f * 11.5f && ap.AiAutoCloseTimer <= 0f)
                            SetApertureState(ap, open: false, byPlayer: false, playAudio: true);
                    }

                    // AI soldiers walking through non-locked doors auto-open & re-close
                    if (checkAiDoors && ap.Kind != ApertureKind.Window && !ap.ManualLocked)
                        UpdateAiAutoAperture(ap, 0.35f);

                    // Interact prompt update (same level + unobstructed air position + range)
                    UpdateApertureInteract(ap, playerPos, sameLevel, im);
                }

                // 2. Update 2F terrace sandbags & rooftop props (same-level collider + roof-fade visual sync)
                for (int i = 0; i < rt.SurfaceItems.Count; i++)
                {
                    var si = rt.SurfaceItems[i];
                    if (si == null) continue;

                    if (si.SolidCol != null)
                    {
                        bool sameLevel = VoxelSurfaceAnchor.IsSameLevel(playerVz, si.StandVz);
                        float want = sameLevel ? 1f : 0f;
                        if (Math.Abs(si.LastColSyncEnabled - want) > 0.1f)
                        {
                            si.LastColSyncEnabled = want;
                            si.SolidCol.enabled = sameLevel;
                        }
                    }

                    if (si.Sr != null)
                    {
                        bool hideRoof = VoxelSurfaceAnchor.IsHiddenByRoofFade(si.GroundFootPos, si.StandVz);
                        if (!hideRoof && si.IsRooftopProp && VoxelIndoorDetector.roofFadeStrength > 0.25f)
                        {
                            if (VoxelIndoorDetector.TryGetRoofCutAt(si.GroundFootPos, out float rCut) &&
                                rCut <= si.StandVz * 0.5f + 0.15f)
                            {
                                hideRoof = true;
                            }
                            else if (playerPos.x >= rt.MinX - 0.5f && playerPos.x <= rt.MaxX + 0.5f &&
                                     playerPos.y >= rt.MinY - 0.5f && playerPos.y <= rt.MaxY + 0.5f &&
                                     playerVz < 6)
                            {
                                hideRoof = true;
                            }
                        }
                        if (si.LastHiddenByRoof != hideRoof || si.Sr.enabled == hideRoof)
                        {
                            si.LastHiddenByRoof = hideRoof;
                            si.Sr.enabled = !hideRoof;
                        }
                    }
                }
            }
        }

        private static void UpdateAiAutoAperture(ApertureRuntime ap, float stepDt)
        {
            bool unitNear = false;
            float rSq = (ap.WidthTiles * 0.5f + 2.4f) * (ap.WidthTiles * 0.5f + 2.4f);

            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction != NemesisFaction.IronOrder) continue;
                Vector2 uPos = hu.Host.transform.position;
                if ((uPos - ap.GroundFootPos).sqrMagnitude <= rSq)
                {
                    unitNear = true;
                    break;
                }
            }

            if (!unitNear)
            {
                for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
                {
                    var u = NemesisUnitController.LiveUnits[i];
                    if (u == null || u.IsDeadOrDying()) continue;
                    var def = u.GetDef();
                    if (def == null || def.Faction != NemesisFaction.IronOrder) continue;
                    Vector2 uPos = u.transform.position;
                    if ((uPos - ap.GroundFootPos).sqrMagnitude <= rSq)
                    {
                        unitNear = true;
                        break;
                    }
                }
            }

            if (unitNear)
            {
                if (!ap.IsOpen) SetApertureState(ap, open: true, byPlayer: false, playAudio: false);
                ap.AiAutoCloseTimer = 2.0f;
            }
            else if (ap.AiAutoCloseTimer > 0f)
            {
                ap.AiAutoCloseTimer -= stepDt;
                if (ap.AiAutoCloseTimer <= 0f)
                {
                    ap.AiAutoCloseTimer = 0f;
                    SetApertureState(ap, open: false, byPlayer: false, playAudio: false);
                }
            }
        }

        private static void UpdateApertureInteract(
            ApertureRuntime ap, Vector2 playerPos, bool sameLevel, InteractManager im)
        {
            if (im == null || ap.InteractGo == null) return;

            bool horiz = (ap.Side == "south" || ap.Side == "north");
            float reach = ap.Kind == ApertureKind.HangarMegaDoor ? 4.6f : 3.2f;
            float distSq = (playerPos - ap.GroundFootPos).sqrMagnitude;
            bool inRange = sameLevel && distSq <= reach * reach;

            if (inRange)
            {
                // Offset anchor slightly toward player side so wall ray doesn't occlude [F] highlight
                Vector2 offset = horiz
                    ? new Vector2(0f, playerPos.y >= ap.GroundFootPos.y ? 0.52f : -0.52f)
                    : new Vector2(playerPos.x >= ap.GroundFootPos.x ? 0.52f : -0.52f, 0f);
                ap.InteractGo.transform.position = new Vector3(
                    ap.GroundFootPos.x + offset.x, ap.GroundFootPos.y + offset.y, 0f);

                string wantStr = GetApertureInteractPrompt(ap);
                string btnName = NemesisFactionDiplomacy.GetInteractButtonName();
                if (!ap.InteractAdded ||
                    !string.Equals(ap.InteractEntry.interactStr, wantStr, StringComparison.Ordinal) ||
                    !string.Equals(ap.InteractEntry.interactButtonName, btnName, StringComparison.Ordinal))
                {
                    ap.InteractEntry.interactStr = wantStr;
                    ap.InteractEntry.interactButtonName = btnName;
                    try { if (im.HasInteractData(ap.InteractGo)) im.RemoveInteract(ap.InteractGo); } catch { }
                    try { im.AddInteractObjectData(ap.InteractData); } catch { }
                    ap.InteractAdded = true;
                }
            }
            else if (ap.InteractAdded)
            {
                try { im.RemoveInteract(ap.InteractGo); } catch { }
                ap.InteractAdded = false;
            }
        }

        private static bool IsTileClosed2FOrHighBay(VoxelBlueprintDef bp, int lx, int ly)
        {
            if (bp == null) return false;
            return (bp.HasUpperClosed2F && bp.HasCell(bp.UpperClosed2FCells, lx, ly))
                || (bp.HasEastTwoStory && bp.HasCell(bp.EastTwoStoryCells, lx, ly))
                || (bp.HasWestHighBay && bp.HasCell(bp.WestHighBayCells, lx, ly));
        }

        internal static bool IsPointUnderBuildingRoof(Vector2 worldPos, int standVz)
        {
            if (standVz >= 11) return false;
            for (int i = 0; i < ActiveBuildings.Count; i++)
            {
                var rt = ActiveBuildings[i];
                if (rt == null || !rt.Visible || rt.Bp == null) continue;
                if (worldPos.x < rt.MinX || worldPos.x >= rt.MaxX ||
                    worldPos.y < rt.MinY || worldPos.y >= rt.MaxY)
                    continue;

                int lx = Mathf.FloorToInt(worldPos.x - rt.MinX);
                int ly = Mathf.FloorToInt(worldPos.y - rt.MinY);
                if (!rt.Bp.HasCell(rt.Bp.FloorCells, lx, ly)) continue;

                if (standVz <= 4) return true;
                if (IsTileClosed2FOrHighBay(rt.Bp, lx, ly)) return true;
            }
            return false;
        }

        private static bool TryGetClosedBuildingAt(Vector2 worldPos, int standVz, out FortressBuildingRuntime hitRt)
        {
            hitRt = null;
            if (standVz >= 11) return false;
            for (int i = 0; i < ActiveBuildings.Count; i++)
            {
                var rt = ActiveBuildings[i];
                if (rt == null || !rt.Visible || rt.Bp == null) continue;
                if (worldPos.x < rt.MinX || worldPos.x >= rt.MaxX ||
                    worldPos.y < rt.MinY || worldPos.y >= rt.MaxY)
                    continue;

                int lx = Mathf.FloorToInt(worldPos.x - rt.MinX);
                int ly = Mathf.FloorToInt(worldPos.y - rt.MinY);
                if (!rt.Bp.HasCell(rt.Bp.FloorCells, lx, ly)) continue;

                bool inClosed = standVz <= 4 || IsTileClosed2FOrHighBay(rt.Bp, lx, ly);
                if (inClosed)
                {
                    hitRt = rt;
                    return true;
                }
            }
            return false;
        }

        private static bool HasOpenDoorNearSegment(FortressBuildingRuntime rt, Vector2 a, Vector2 b, int levelVz)
        {
            if (rt == null || rt.Apertures.Count == 0) return false;
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-4f) return true;
            for (int i = 0; i < rt.Apertures.Count; i++)
            {
                var ap = rt.Apertures[i];
                if (ap == null || ap.Kind == ApertureKind.Window) continue;
                if (!ap.IsOpen && !ap.IsBroken) continue;
                if (!VoxelSurfaceAnchor.IsSameLevel(levelVz, ap.StandVz)) continue;

                Vector2 d = ap.GroundFootPos - a;
                float t = Mathf.Clamp01(Vector2.Dot(d, ab) / lenSq);
                Vector2 proj = a + ab * t;
                float tol = ap.Kind == ApertureKind.HangarMegaDoor ? 2.4f : 1.15f;
                if ((ap.GroundFootPos - proj).sqrMagnitude <= tol * tol)
                    return true;
            }
            return false;
        }

        internal static bool AreSeparatedByVoxelBuildingWall(Vector2 a, Vector2 b, int vzA = 0, int vzB = 0)
        {
            bool hasA = TryGetClosedBuildingAt(a, vzA, out var rtA);
            bool hasB = TryGetClosedBuildingAt(b, vzB, out var rtB);
            if (!hasA && !hasB) return false;

            if (hasA && hasB && rtA == rtB)
            {
                // Same building same shell; physics HasLineOfSight already checks interior partitions
                return false;
            }

            if (hasA && !HasOpenDoorNearSegment(rtA, a, b, vzA)) return true;
            if (hasB && !HasOpenDoorNearSegment(rtB, a, b, vzB)) return true;

            // Also guard exterior-to-exterior sightlines crossing straight through a building shell
            if (!hasA && !hasB)
            {
                for (int s = 1; s <= 4; s++)
                {
                    float t = s / 5f;
                    Vector2 mid = Vector2.Lerp(a, b, t);
                    if (TryGetClosedBuildingAt(mid, Math.Max(vzA, vzB), out var midRt) &&
                        !HasOpenDoorNearSegment(midRt, a, b, Math.Max(vzA, vzB)))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
