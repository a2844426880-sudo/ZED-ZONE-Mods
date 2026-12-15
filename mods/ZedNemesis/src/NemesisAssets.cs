using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    internal sealed class PartSpriteRecord
    {
        public string Name;
        public Sprite Sprite;
        public float ScaledW; // Width in PPU=64 stage pixel coordinates (doubles PPU=32 parts cleanly)
        public float ScaledH;
        public float PivotPxX;
        public float PivotPxY;
    }

    internal sealed class EnemyAtlasBundle
    {
        public string Id;
        public Texture2D AtlasTexture;
        public Texture2D CodexTexture;
        public Dictionary<string, PartSpriteRecord> Parts = new Dictionary<string, PartSpriteRecord>(StringComparer.Ordinal);
    }

    internal static class NemesisAssets
    {
        internal static bool IsLoaded { get; private set; }
        internal static string LastError { get; private set; }

        internal static readonly Dictionary<string, EnemyAtlasBundle> Bundles = new Dictionary<string, EnemyAtlasBundle>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, Texture2D> CodexTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        internal static Sprite SoftShadowSprite { get; private set; }
        internal static Sprite AcidPoolSprite { get; private set; }
        internal static Sprite WhiteGlowDiscSprite { get; private set; }
        internal static Sprite WhiteSolidSprite { get; private set; }
        internal static Sprite WhiteLeftBarSprite { get; private set; }
        internal static Sprite DroneControlPadSprite { get; private set; }
        internal static Sprite IronOutpostMarkerSprite { get; private set; }
        internal static Sprite IronCitadelHqMarkerSprite { get; private set; }
        internal static Sprite SearchlightMastSprite { get; private set; }
        internal static Sprite PowerGenSprite { get; private set; }

        // v3.1.0 Tactical Citadel Structures & Destructible Cover Sprites (PPU=32)
        internal static Sprite WatchtowerIntactSprite { get; private set; }
        internal static Sprite WatchtowerRuinedSprite { get; private set; }
        internal static Sprite WatchtowerSniperBodySprite { get; private set; }
        internal static Sprite WatchtowerSniperRifleSprite { get; private set; }
        internal static Sprite[] SandbagHSprites { get; private set; }
        internal static Sprite[] SandbagVSprites { get; private set; }
        internal static Sprite SandbagRubbleSprite { get; private set; }
        internal static Sprite FuelBarrelIntactSprite { get; private set; }
        internal static Sprite FuelBarrelBurningSprite { get; private set; }
        internal static Sprite FuelBarrelWreckSprite { get; private set; }
        internal static Sprite HedgehogIntactSprite { get; private set; }
        internal static Sprite HedgehogRuinedSprite { get; private set; }
        internal static Sprite RadarTowerSprite { get; private set; }
        internal static Sprite RadarTowerRuinedSprite { get; private set; }
        internal static Sprite AmmoBunkerCratesSprite { get; private set; }

        // v4.0 Modular Military Blast Wall Kit (PPU=32, 2.5D Ortho H/V + V-NorthEnds + SouthCap + Corners + Gate Pillars)
        internal static Sprite WallIronHIntactSprite { get; private set; }
        internal static Sprite WallIronHDamagedSprite { get; private set; }
        internal static Sprite WallIronHRuinedSprite { get; private set; }
        internal static Sprite WallIronVIntactSprite { get; private set; }
        internal static Sprite WallIronVDamagedSprite { get; private set; }
        internal static Sprite WallIronVTopIntactSprite { get; private set; }
        internal static Sprite WallIronVTopDamagedSprite { get; private set; }
        internal static Sprite WallIronV1mTopIntactSprite { get; private set; }
        internal static Sprite WallIronV1mTopDamagedSprite { get; private set; }
        internal static Sprite WallIronVRuinedSprite { get; private set; }
        internal static Sprite WallIronVSouthCapSprite { get; private set; }
        internal static Sprite WallIronVSouthCapDamagedSprite { get; private set; }
        internal static Sprite WallIronCornerSprite { get; private set; }
        internal static Sprite WallIronGatePillarSprite { get; private set; }
        internal static Sprite WallIronPillarRuinedSprite { get; private set; }

        internal sealed class CitadelBuildingSpriteSet
        {
            public Sprite Interior;
            public Sprite FrontWall;
            public Sprite Roof;
            public Sprite DoorClosed;
            public Sprite DoorOpen;
        }

        internal static readonly Dictionary<string, CitadelBuildingSpriteSet> BuildingSprites =
            new Dictionary<string, CitadelBuildingSpriteSet>(StringComparer.OrdinalIgnoreCase);

        internal static readonly Dictionary<string, Sprite> InteriorPropSprites =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        internal static Sprite InnerWallHSprite { get; private set; }
        internal static Sprite InnerDoorHSprite { get; private set; }
        internal static Sprite InnerWallVSprite { get; private set; }
        internal static Sprite InnerWallVCapSprite { get; private set; }
        internal static Sprite InnerDoorVSprite { get; private set; }

        // v0.5.0 Voxel Fortress Apertures & Rooftop Sprites (PPU=32)
        internal static Sprite HangarMegaDoorClosedSprite { get; private set; }
        internal static Sprite HangarMegaDoorOpenSprite { get; private set; }
        internal static Sprite VoxelWindowIntactSprite { get; private set; }
        internal static Sprite VoxelWindowOpenSprite { get; private set; }
        internal static Sprite VoxelWindowBrokenSprite { get; private set; }
        internal static Sprite VoxelBlastDoorSingleClosedSprite { get; private set; }
        internal static Sprite VoxelBlastDoorSingleOpenSprite { get; private set; }
        internal static Sprite VoxelBlastDoorDoubleClosedSprite { get; private set; }
        internal static Sprite VoxelBlastDoorDoubleOpenSprite { get; private set; }

        // v0.5.7 Interior Passage Guides & 1F Indoor Floor Cache (PPU=32)
        internal static Sprite SidePassageFloorSprite { get; private set; }
        internal static Sprite HorizPassageFloorSprite { get; private set; }
        internal static Sprite SidePassageMarkerSprite { get; private set; }

        internal static readonly Dictionary<string, Sprite> RooftopPropSprites =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        private sealed class PixelSheet
        {
            public int W;
            public int H;
            public Color32[] Pixels;
        }

        private static readonly Dictionary<string, PixelSheet> ModularPixels =
            new Dictionary<string, PixelSheet>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CitadelBuildingSpriteSet> ModularBuildingCache =
            new Dictionary<string, CitadelBuildingSpriteSet>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Sprite> VoxelIndoorFloorCache =
            new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Color32[]> VoxelFloorTileCache =
            new Dictionary<string, Color32[]>(StringComparer.OrdinalIgnoreCase);

        private static Material _lineMaterial;
        private static Material _litSpriteMaterial;
        private static bool _litSpriteMatLogged;
        private static GameObject _cachedExplosionPrefab;
        private static bool _searchedExplosionPrefab;
        private static readonly Il2CppSystem.Collections.Generic.List<UnityEngine.Object> PinnedObjects =
            new Il2CppSystem.Collections.Generic.List<UnityEngine.Object>();

        internal static void PinObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            obj.hideFlags = HideFlags.HideAndDontSave;
            PinnedObjects.Add(obj);
        }

        internal static bool EnsureLoaded(string modDir)
        {
            if (IsLoaded) return true;
            try
            {
                string assetsDir = Path.Combine(modDir, "assets");
                string rigPath = Path.Combine(assetsDir, "nemesis_2d_rig.json");
                if (!File.Exists(rigPath))
                {
                    LastError = "Missing rig metadata file: " + rigPath;
                    ZedNemesisPlugin.LogSource?.LogError("[ZedNemesis] " + LastError);
                    return false;
                }

                string json = File.ReadAllText(rigPath);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("enemies", out var enemiesEl))
                {
                    LastError = "Invalid nemesis_2d_rig.json (no 'enemies' root property).";
                    return false;
                }

                Bundles.Clear();
                foreach (var prop in enemiesEl.EnumerateObject())
                {
                    string eid = prop.Name;
                    var eObj = prop.Value;
                    string atlasFile = eObj.GetProperty("atlas_file").GetString();
                    string atlasPath = Path.Combine(assetsDir, atlasFile);
                    if (!File.Exists(atlasPath))
                    {
                        LastError = "Missing atlas file: " + atlasPath;
                        ZedNemesisPlugin.LogSource?.LogError("[ZedNemesis] " + LastError);
                        return false;
                    }

                    Texture2D atlasTex = LoadCrispTexture(atlasPath);
                    if (atlasTex == null)
                    {
                        LastError = "Failed to decode atlas PNG: " + atlasPath;
                        return false;
                    }

                    string codexPath = Path.Combine(assetsDir, "codex_" + eid + ".png");
                    Texture2D codexTex = File.Exists(codexPath) ? LoadCrispTexture(codexPath) : null;

                    var bundle = new EnemyAtlasBundle
                    {
                        Id = eid,
                        AtlasTexture = atlasTex,
                        CodexTexture = codexTex,
                    };

                    var partsEl = eObj.GetProperty("parts");
                    foreach (var pProp in partsEl.EnumerateObject())
                    {
                        string pname = pProp.Name;
                        var pObj = pProp.Value;
                        int x = pObj.GetProperty("x").GetInt32();
                        int y = pObj.GetProperty("y").GetInt32();
                        int w = pObj.GetProperty("w").GetInt32();
                        int h = pObj.GetProperty("h").GetInt32();
                        int ppu = pObj.GetProperty("ppu").GetInt32();

                        float u = 0.5f;
                        float v = 0.5f;
                        if (pObj.TryGetProperty("pivot_uv", out var pivEl) && pivEl.GetArrayLength() >= 2)
                        {
                            u = pivEl[0].GetSingle();
                            v = pivEl[1].GetSingle();
                        }

                        // Convert PNG top-down rect/pivot to Unity bottom-up Sprite coordinates cleanly.
                        float unityY = atlasTex.height - (y + h);
                        Rect rect = new Rect(x, unityY, w, h);
                        Vector2 unityPivot = new Vector2(u, 1.0f - v);

                        Sprite sp = Sprite.Create(atlasTex, rect, unityPivot, ppu, 0u, SpriteMeshType.FullRect);
                        sp.name = eid + "_" + pname;
                        PinObject(sp);

                        float stageScale = NemesisCatalog.StagePpu / Mathf.Max(1, ppu);
                        float scaledW = w * stageScale;
                        float scaledH = h * stageScale;

                        bundle.Parts[pname] = new PartSpriteRecord
                        {
                            Name = pname,
                            Sprite = sp,
                            ScaledW = scaledW,
                            ScaledH = scaledH,
                            PivotPxX = u * scaledW,
                            PivotPxY = v * scaledH,
                        };
                    }

                    Bundles[eid] = bundle;
                }

                BuildProceduralSprites();
                CodexTextures.Clear();
                string codexRootDir = Path.Combine(modDir, "assets");
                foreach (string roleId in NemesisCatalog.OrderedIds)
                {
                    if (Bundles.TryGetValue(roleId, out var bundle) && bundle != null && bundle.CodexTexture != null)
                    {
                        CodexTextures[roleId] = bundle.CodexTexture;
                        continue;
                    }
                    string codexPath = Path.Combine(codexRootDir, "codex_" + roleId + ".png");
                    if (File.Exists(codexPath))
                    {
                        var codexTex = LoadCrispTexture(codexPath);
                        if (codexTex != null) CodexTextures[roleId] = codexTex;
                    }
                }
                NemesisHumanVisuals.EnsureLoaded(modDir);
                LoadStructureSprites(assetsDir);
                IsLoaded = Bundles.Count >= 6;
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 2D 纸片强敌资源包加载完成: {Bundles.Count} 名异形图集, {NemesisHumanVisuals.Packs.Count} 个人类定制套件, {CodexTextures.Count} 张图鉴头像！");
                return IsLoaded;
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();
                ZedNemesisPlugin.LogSource?.LogError("[ZedNemesis] 加载图集失败: " + ex);
                return false;
            }
        }

        internal static Texture2D LoadCrispTexture(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var il2cppBytes = new Il2CppStructArray<byte>(bytes.Length);
            for (int i = 0; i < bytes.Length; i++)
            {
                il2cppBytes[i] = bytes[i];
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (!ImageConversion.LoadImage(tex, il2cppBytes, false) || tex.width <= 4 || tex.height <= 4)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] LoadCrispTexture invalid image: " + path);
                return null;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            PinObject(tex);
            return tex;
        }

        private static void BuildProceduralSprites()
        {
            if (SoftShadowSprite == null)
            {
                int w = 64, h = 32;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                var cols = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    float ny = (y + 0.5f) / (h * 0.5f) - 1.0f;
                    for (int x = 0; x < w; x++)
                    {
                        float nx = (x + 0.5f) / (w * 0.5f) - 1.0f;
                        float r2 = nx * nx + ny * ny;
                        float a = r2 <= 1.0f ? Mathf.Pow(1.0f - r2, 0.45f) * 0.68f : 0f;
                        cols[y * w + x] = new Color(0.04f, 0.05f, 0.06f, a);
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                PinObject(tex);
                SoftShadowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
                PinObject(SoftShadowSprite);
            }

            if (AcidPoolSprite == null)
            {
                int w = 64, h = 64;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var cols = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    float ny = (y + 0.5f) / (h * 0.5f) - 1.0f;
                    for (int x = 0; x < w; x++)
                    {
                        float nx = (x + 0.5f) / (w * 0.5f) - 1.0f;
                        float wave = 0.08f * Mathf.Sin(nx * 9f + ny * 5f) + 0.06f * Mathf.Cos(ny * 11f - nx * 4f);
                        float d = Mathf.Sqrt(nx * nx + ny * ny) + wave;
                        if (d <= 0.92f)
                        {
                            bool rim = d > 0.78f;
                            bool bubble = ((x * 17 + y * 31) % 97) == 0 && d < 0.72f;
                            if (bubble)
                                cols[y * w + x] = new Color(0.90f, 1.00f, 0.55f, 0.92f);
                            else if (rim)
                                cols[y * w + x] = new Color(0.72f, 0.96f, 0.25f, 0.85f);
                            else
                                cols[y * w + x] = new Color(0.45f, 0.88f, 0.14f, 0.62f);
                        }
                        else
                        {
                            cols[y * w + x] = Color.clear;
                        }
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                PinObject(tex);
                AcidPoolSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
                PinObject(AcidPoolSprite);
            }

            if (WhiteGlowDiscSprite == null)
            {
                int w = 32, h = 32;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Bilinear;
                var cols = new Color[w * h];
                for (int y = 0; y < h; y++)
                {
                    float ny = (y + 0.5f) / (h * 0.5f) - 1.0f;
                    for (int x = 0; x < w; x++)
                    {
                        float nx = (x + 0.5f) / (w * 0.5f) - 1.0f;
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        float a = Mathf.Clamp01(1.0f - d);
                        cols[y * w + x] = new Color(1f, 1f, 1f, a * a);
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                PinObject(tex);
                WhiteGlowDiscSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
                PinObject(WhiteGlowDiscSprite);
            }

            if (WhiteSolidSprite == null || WhiteLeftBarSprite == null)
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var cols = new Color[16];
                for (int i = 0; i < 16; i++) cols[i] = Color.white;
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                PinObject(tex);
                if (WhiteSolidSprite == null)
                {
                    WhiteSolidSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                    PinObject(WhiteSolidSprite);
                }
                if (WhiteLeftBarSprite == null)
                {
                    WhiteLeftBarSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0f, 0.5f), 4f);
                    PinObject(WhiteLeftBarSprite);
                }
            }

            if (DroneControlPadSprite == null)
            {
                DroneControlPadSprite = BuildDroneControlPadSprite();
            }

            if (IronOutpostMarkerSprite == null)
            {
                IronOutpostMarkerSprite = BuildCitadelMarkerSprite(32, false);
            }
            if (IronCitadelHqMarkerSprite == null)
            {
                IronCitadelHqMarkerSprite = BuildCitadelMarkerSprite(40, true);
            }
            if (SearchlightMastSprite == null)
            {
                SearchlightMastSprite = BuildSearchlightMastSprite();
            }
            if (PowerGenSprite == null)
            {
                PowerGenSprite = BuildPowerGenSprite();
            }
            if (SidePassageFloorSprite == null)
            {
                SidePassageFloorSprite = BuildPassageFloorSprite(isVerticalWallOpening: true);
            }
            if (HorizPassageFloorSprite == null)
            {
                HorizPassageFloorSprite = BuildPassageFloorSprite(isVerticalWallOpening: false);
            }
            if (SidePassageMarkerSprite == null)
            {
                SidePassageMarkerSprite = BuildSidePassageMarkerSprite();
            }
        }

        private static Sprite BuildPassageFloorSprite(bool isVerticalWallOpening)
        {
            int w = 64;
            int h = isVerticalWallOpening ? 64 : 48;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];

            var plateDark = new Color32(42, 47, 52, 235);
            var plateMid = new Color32(58, 65, 72, 240);
            var plateRib = new Color32(78, 86, 94, 245);
            var borderDark = new Color32(20, 23, 26, 250);
            var warnYellow = new Color32(238, 178, 36, 250);
            var warnBlack = new Color32(26, 28, 30, 250);
            var arrowGlow = new Color32(158, 240, 224, 252);
            var arrowRim = new Color32(26, 64, 62, 250);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (isVerticalWallOpening)
                    {
                        bool outerEdge = (y <= 1 || y >= h - 2 || x == 0 || x == w - 1);
                        if (outerEdge)
                        {
                            cols[y * w + x] = borderDark;
                            continue;
                        }
                        if (x <= 6 || x >= w - 7)
                        {
                            bool stripe = (((x + y) / 5) & 1) == 0;
                            cols[y * w + x] = (x == 7 || x == w - 8) ? borderDark : (stripe ? warnYellow : warnBlack);
                            continue;
                        }
                        if (x == 7 || x == w - 8)
                        {
                            cols[y * w + x] = borderDark;
                            continue;
                        }
                        bool rib = ((y % 8) == 0 || (y % 8) == 1);
                        cols[y * w + x] = rib ? plateRib : (((x + y) & 1) == 0 ? plateMid : plateDark);
                    }
                    else
                    {
                        bool outerEdge = (x <= 1 || x >= w - 2 || y == 0 || y == h - 1);
                        if (outerEdge)
                        {
                            cols[y * w + x] = borderDark;
                            continue;
                        }
                        if (y <= 5 || y >= h - 6)
                        {
                            bool stripe = (((x + y) / 5) & 1) == 0;
                            cols[y * w + x] = (y == 6 || y == h - 7) ? borderDark : (stripe ? warnYellow : warnBlack);
                            continue;
                        }
                        if (y == 6 || y == h - 7)
                        {
                            cols[y * w + x] = borderDark;
                            continue;
                        }
                        bool rib = ((x % 8) == 0 || (x % 8) == 1);
                        cols[y * w + x] = rib ? plateRib : (((x + y) & 1) == 0 ? plateMid : plateDark);
                    }
                }
            }

            void DrawArrowPixel(int px, int py, Color32 c)
            {
                if ((uint)px < (uint)w && (uint)py < (uint)h)
                    cols[py * w + px] = c;
            }

            if (isVerticalWallOpening)
            {
                int cy = h / 2;
                // Left/Right directional chevrons at y=cy and y=cy-14 so visible even above/below 2.5D wall cap
                int[] rowCenters = { cy + 12, cy - 12 };
                for (int r = 0; r < rowCenters.Length; r++)
                {
                    int ry = rowCenters[r];
                    for (int s = 0; s < 6; s++)
                    {
                        for (int t = -s; t <= s; t++)
                        {
                            DrawArrowPixel(14 + s, ry + t, (Math.Abs(t) == s || s == 5) ? arrowRim : arrowGlow);
                            DrawArrowPixel(w - 15 - s, ry + t, (Math.Abs(t) == s || s == 5) ? arrowRim : arrowGlow);
                        }
                    }
                    for (int bx = 20; bx <= w - 21; bx++)
                    {
                        DrawArrowPixel(bx, ry - 2, arrowRim);
                        DrawArrowPixel(bx, ry + 2, arrowRim);
                        DrawArrowPixel(bx, ry - 1, arrowGlow);
                        DrawArrowPixel(bx, ry, arrowGlow);
                        DrawArrowPixel(bx, ry + 1, arrowGlow);
                    }
                }
            }
            else
            {
                int cx = w / 2;
                int[] colCenters = { cx - 14, cx + 14 };
                for (int cIdx = 0; cIdx < colCenters.Length; cIdx++)
                {
                    int rx = colCenters[cIdx];
                    for (int s = 0; s < 5; s++)
                    {
                        for (int t = -s; t <= s; t++)
                        {
                            DrawArrowPixel(rx + t, 12 + s, (Math.Abs(t) == s || s == 4) ? arrowRim : arrowGlow);
                            DrawArrowPixel(rx + t, h - 13 - s, (Math.Abs(t) == s || s == 4) ? arrowRim : arrowGlow);
                        }
                    }
                    for (int by = 17; by <= h - 18; by++)
                    {
                        DrawArrowPixel(rx - 2, by, arrowRim);
                        DrawArrowPixel(rx + 2, by, arrowRim);
                        DrawArrowPixel(rx - 1, by, arrowGlow);
                        DrawArrowPixel(rx, by, arrowGlow);
                        DrawArrowPixel(rx + 1, by, arrowGlow);
                    }
                }
            }

            tex.SetPixels32((Il2CppStructArray<Color32>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f, 0u, SpriteMeshType.FullRect);
            sp.name = isVerticalWallOpening ? "passage_floor_side" : "passage_floor_horiz";
            PinObject(sp);
            return sp;
        }

        private static Sprite BuildSidePassageMarkerSprite()
        {
            int w = 28, h = 52;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];

            var rimDark = new Color32(22, 25, 29, 255);
            var steelPost = new Color32(72, 80, 88, 255);
            var steelHi = new Color32(104, 114, 124, 255);
            var warnYellow = new Color32(236, 178, 42, 255);
            var warnBlack = new Color32(28, 30, 34, 255);
            var greenLamp = new Color32(118, 245, 172, 255);
            var greenRim = new Color32(36, 98, 64, 255);

            // Top overhead lintel sign bar + slim side jamb highlights (transparent middle so door opening stays open)
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (y >= h - 14)
                    {
                        bool rim = (y == h - 1 || y == h - 14 || x == 0 || x == w - 1);
                        if (rim)
                        {
                            cols[y * w + x] = rimDark;
                        }
                        else if (y >= h - 10 && y <= h - 5 && x >= 7 && x <= w - 8)
                        {
                            bool border = (y == h - 10 || y == h - 5 || x == 7 || x == w - 8);
                            cols[y * w + x] = border ? greenRim : greenLamp;
                        }
                        else
                        {
                            cols[y * w + x] = (y == h - 2 || x == 1) ? steelHi : steelPost;
                        }
                    }
                    else if (x <= 3 || x >= w - 4)
                    {
                        bool edge = (x == 0 || x == w - 1 || x == 3 || x == w - 4 || y == 0);
                        if (edge)
                        {
                            cols[y * w + x] = rimDark;
                        }
                        else if (y <= 14)
                        {
                            bool stripe = (((x + y) / 4) & 1) == 0;
                            cols[y * w + x] = stripe ? warnYellow : warnBlack;
                        }
                        else
                        {
                            cols[y * w + x] = steelPost;
                        }
                    }
                    else
                    {
                        cols[y * w + x] = new Color32(0, 0, 0, 0);
                    }
                }
            }

            tex.SetPixels32((Il2CppStructArray<Color32>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.0f), 32f, 0u, SpriteMeshType.FullRect);
            sp.name = "passage_marker_side";
            PinObject(sp);
            return sp;
        }

        private static Sprite BuildCitadelMarkerSprite(int size, bool isHq)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[size * size];

            Color border = isHq ? new Color(0.95f, 0.25f, 0.18f, 1f) : new Color(0.92f, 0.62f, 0.18f, 1f);
            Color innerBorder = isHq ? new Color(0.98f, 0.80f, 0.26f, 1f) : new Color(0.28f, 0.30f, 0.34f, 1f);
            Color fill = isHq ? new Color(0.16f, 0.08f, 0.09f, 0.96f) : new Color(0.10f, 0.12f, 0.15f, 0.95f);
            Color emblem = isHq ? new Color(1.0f, 0.82f, 0.28f, 1f) : new Color(0.95f, 0.65f, 0.20f, 1f);

            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - half);
                    float dy = Mathf.Abs(y + 0.5f - half);
                    float manhattan = dx + dy;
                    float limit = half * (isHq ? 1.48f : 1.38f);
                    float cheb = Mathf.Max(dx, dy);

                    if (cheb > half - 1f || manhattan > limit)
                    {
                        cols[y * size + x] = Color.clear;
                        continue;
                    }
                    bool outerRim = cheb >= half - 3f || manhattan >= limit - 2.4f;
                    bool innerRim = !outerRim && (cheb >= half - 4.5f || manhattan >= limit - 4.2f);
                    bool coreStar = (dx <= 2.5f && dy <= half * 0.52f) || (dy <= 2.5f && dx <= half * 0.52f)
                        || (isHq && dx + dy <= half * 0.55f);

                    if (outerRim) cols[y * size + x] = border;
                    else if (innerRim) cols[y * size + x] = innerBorder;
                    else if (coreStar) cols[y * size + x] = emblem;
                    else cols[y * size + x] = fill;
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
            PinObject(sp);
            return sp;
        }

        private static Sprite BuildSearchlightMastSprite()
        {
            int w = 24, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var cols = new Color[w * h];
            Color dark = new Color(0.14f, 0.16f, 0.18f, 1f);
            Color steel = new Color(0.45f, 0.49f, 0.54f, 1f);
            Color glow = new Color(1.0f, 0.88f, 0.36f, 1f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int dx = Mathf.Abs(x - 12);
                    if (y < 18 && dx <= 4 && (dx >= 2 || y % 5 == 0))
                        cols[y * w + x] = (dx >= 3) ? dark : steel;
                    else if (y >= 18 && y <= 26 && dx <= 6)
                        cols[y * w + x] = (dx <= 3 && y >= 20 && y <= 24) ? glow : dark;
                    else
                        cols[y * w + x] = Color.clear;
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.12f), 24f);
            PinObject(sp);
            return sp;
        }

        private static Sprite BuildPowerGenSprite()
        {
            int w = 28, h = 28;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var cols = new Color[w * h];
            Color bg = new Color(0.10f, 0.12f, 0.16f, 0.92f);
            Color rim = new Color(0.95f, 0.72f, 0.22f, 1f);
            Color bolt = new Color(1.0f, 0.94f, 0.32f, 1f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = (x <= 1 || x >= w - 2 || y <= 1 || y >= h - 2);
                    float nx = (x - 14f);
                    float ny = (y - 14f);
                    bool inBolt = (ny > 0f && Mathf.Abs(nx - (ny * 0.4f - 2f)) < 2.2f && ny < 10f)
                               || (ny <= 0f && Mathf.Abs(nx - (ny * 0.4f + 2f)) < 2.2f && ny > -10f)
                               || (Mathf.Abs(ny) <= 1.2f && Mathf.Abs(nx) <= 4.5f);
                    if (edge) cols[y * w + x] = rim;
                    else if (inBolt) cols[y * w + x] = bolt;
                    else cols[y * w + x] = bg;
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 28f);
            PinObject(sp);
            return sp;
        }

        private static Sprite BuildDroneControlPadSprite()
        {
            int w = 16, h = 14;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[w * h];
            Color caseDark = new Color(0.16f, 0.19f, 0.22f, 1f);
            Color caseRim = new Color(0.36f, 0.42f, 0.48f, 1f);
            Color screenBg = new Color(0.06f, 0.24f, 0.34f, 1f);
            Color screenGlow = new Color(0.28f, 0.92f, 1.0f, 1f);
            Color antTip = new Color(1.0f, 0.45f, 0.22f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (y >= 10)
                    {
                        if (x == 12) cols[y * w + x] = (y == 13) ? antTip : caseRim;
                        else cols[y * w + x] = Color.clear;
                        continue;
                    }
                    if (x <= 0 || x >= w - 1 || y <= 0)
                    {
                        cols[y * w + x] = Color.clear;
                        continue;
                    }
                    bool rim = (x == 1 || x == w - 2 || y == 1 || y == 9);
                    if (rim) cols[y * w + x] = caseRim;
                    else if (x >= 3 && x <= w - 4 && y >= 3 && y <= 7)
                    {
                        bool radarDot = (x == 7 && y == 5) || (x == 10 && y == 6) || (y == 4 && x >= 5 && x <= 11);
                        cols[y * w + x] = radarDot ? screenGlow : screenBg;
                    }
                    else
                    {
                        cols[y * w + x] = caseDark;
                    }
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            PinObject(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 28f);
            PinObject(sp);
            return sp;
        }

        internal static Material GetLitSpriteMaterial()
        {
            if (_litSpriteMaterial != null) return _litSpriteMaterial;

            string sourceTag = null;
            bool IsGoodLitMat(Material mat)
            {
                if (mat == null || mat.shader == null) return false;
                string sname = mat.shader.name ?? string.Empty;
                if (sname.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) < 0) return false;
                if (sname.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                try
                {
                    if (CircleTransparencyHole.IsHoleEnabled(mat)) return false;
                }
                catch { }
                return true;
            }

            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    if (IsGoodLitMat(gc.defaultMaterial))
                    {
                        _litSpriteMaterial = gc.defaultMaterial;
                        sourceTag = "GameController.defaultMaterial";
                    }
                    else if (IsGoodLitMat(gc.characterDefaultMaterial))
                    {
                        _litSpriteMaterial = gc.characterDefaultMaterial;
                        sourceTag = "GameController.characterDefaultMaterial";
                    }
                    else if (gc.playerCharacter != null)
                    {
                        var pSrs = gc.playerCharacter.GetComponentsInChildren<SpriteRenderer>(true);
                        if (pSrs != null)
                        {
                            for (int i = 0; i < pSrs.Length; i++)
                            {
                                var psr = pSrs[i];
                                if (psr == null || psr == gc.playerCharacter.shadowSprite || psr == gc.playerCharacter.shadowMaskClone) continue;
                                if (IsGoodLitMat(psr.sharedMaterial))
                                {
                                    _litSpriteMaterial = psr.sharedMaterial;
                                    sourceTag = "playerCharacter.SpriteRenderer";
                                    break;
                                }
                            }
                        }
                    }

                    if (_litSpriteMaterial == null && gc.defaultTerrainObjectPrefab != null)
                    {
                        var defSr = gc.defaultTerrainObjectPrefab.GetComponent<SpriteRenderer>();
                        if (defSr != null && IsGoodLitMat(defSr.sharedMaterial))
                        {
                            _litSpriteMaterial = defSr.sharedMaterial;
                            sourceTag = "defaultTerrainObjectPrefab";
                        }
                    }
                }
            }
            catch { }

            if (_litSpriteMaterial == null)
            {
                try
                {
                    Shader litSh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
                    if (litSh != null)
                    {
                        _litSpriteMaterial = new Material(litSh);
                        PinObject(_litSpriteMaterial);
                        sourceTag = "Shader.Find(Sprite-Lit-Default)";
                    }
                }
                catch { }
            }

            if (_litSpriteMaterial != null && !_litSpriteMatLogged)
            {
                _litSpriteMatLogged = true;
                string shName = _litSpriteMaterial.shader != null ? _litSpriteMaterial.shader.name : "unknown";
                ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 已锁定原版 2D 受光材质: shader={shName} (source={sourceTag})");
            }

            return _litSpriteMaterial;
        }

        internal static void ApplyLitMaterial(SpriteRenderer sr)
        {
            if (sr == null) return;
            var mat = GetLitSpriteMaterial();
            if (mat != null && sr.sharedMaterial != mat)
            {
                sr.sharedMaterial = mat;
            }
        }

        private static Color32[] LoadVoxelFloor128Pixels(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (VoxelFloorTileCache.TryGetValue(fileName, out var cached)) return cached;

            try
            {
                string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".";
                string path = Path.Combine(modDir, "assets", "voxel_styles", "iron_order", fileName);
                if (!File.Exists(path)) return null;
                var tex = LoadCrispTexture(path);
                if (tex == null) return null;
                var il = tex.GetPixels32();
                if (il == null || il.Length < 128 * 128) return null;
                var arr = new Color32[128 * 128];
                for (int i = 0; i < arr.Length; i++) arr[i] = il[i];
                VoxelFloorTileCache[fileName] = arr;
                return arr;
            }
            catch
            {
                return null;
            }
        }

        internal static Sprite GetOrBuildVoxelIndoorFloorSprite(VoxelBlueprintDef bp)
        {
            if (bp == null || bp.FloorCells == null || bp.BboxW <= 0 || bp.BboxH <= 0) return null;
            if (VoxelIndoorFloorCache.TryGetValue(bp.RoleTag ?? "", out var cached) && cached != null)
                return cached;

            var cmdPx = LoadVoxelFloor128Pixels("iron_cmd_armor_floor_top.png");
            var barPx = LoadVoxelFloor128Pixels("iron_barracks_olive_floor_top.png") ?? cmdPx;
            var medPx = LoadVoxelFloor128Pixels("iron_med_sterile_floor_top.png") ?? cmdPx;
            var hangarPx = LoadVoxelFloor128Pixels("iron_hangar_corrugated_floor_top.png") ?? cmdPx;
            var bunkerPx = LoadVoxelFloor128Pixels("iron_bunker_concrete_floor_top.png") ?? cmdPx;
            if (cmdPx == null) return null;

            int cw = bp.BboxW * 32;
            int ch = bp.BboxH * 32;
            var dst = new Color32[cw * ch];
            var trimRim = new Color32(28, 32, 36, 255);
            var bayHazard = new Color32(154, 120, 42, 255);

            bool isBarracksMed = string.Equals(bp.RoleTag, "Voxel_BarracksMed", StringComparison.OrdinalIgnoreCase);

            Color32[] ResolveFloorPalette(string styleId, Color32[] fallback)
            {
                if (string.IsNullOrEmpty(styleId)) return fallback;
                switch (styleId)
                {
                    case "iron_med_sterile": return medPx;
                    case "iron_barracks_olive": return barPx;
                    case "iron_bunker_concrete": return bunkerPx;
                    case "iron_hangar_corrugated": return hangarPx;
                    case "iron_cmd_armor": return cmdPx;
                    default: return fallback;
                }
            }

            Color32[] priPx = ResolveFloorPalette(bp.PrimaryStyle, cmdPx);
            Color32[] secPx = ResolveFloorPalette(bp.SecondaryStyle, priPx);

            for (int ty = 0; ty < bp.BboxH; ty++)
            {
                for (int tx = 0; tx < bp.BboxW; tx++)
                {
                    if (!bp.HasCell(bp.FloorCells, tx, ty)) continue;

                    Color32[] tileSrc = priPx;
                    float tint = 0.86f;
                    bool inHighBay = bp.HasWestHighBay && bp.HasCell(bp.WestHighBayCells, tx, ty);
                    bool inEast2F = bp.HasEastTwoStory && bp.HasCell(bp.EastTwoStoryCells, tx, ty);
                    if (inHighBay)
                    {
                        tileSrc = hangarPx;
                        tint = 0.82f;
                    }
                    else if (isBarracksMed)
                    {
                        bool inMedWing = tx >= 13;
                        tileSrc = inMedWing ? medPx : barPx;
                        tint = inMedWing ? 0.88f : 0.86f;
                    }
                    else if (inEast2F)
                    {
                        tileSrc = secPx;
                        tint = 0.85f;
                    }
                    else
                    {
                        tileSrc = priPx;
                        tint = priPx == bunkerPx ? 0.84f : (priPx == medPx ? 0.88f : 0.86f);
                    }

                    bool nEdge = !bp.HasCell(bp.FloorCells, tx, ty + 1);
                    bool sEdge = !bp.HasCell(bp.FloorCells, tx, ty - 1);
                    bool wEdge = !bp.HasCell(bp.FloorCells, tx - 1, ty);
                    bool eEdge = !bp.HasCell(bp.FloorCells, tx + 1, ty);

                    bool bayLineE = inHighBay && bp.HasCell(bp.FloorCells, tx + 1, ty) && !bp.HasCell(bp.WestHighBayCells, tx + 1, ty);
                    bool bayLineS = inHighBay && bp.HasCell(bp.FloorCells, tx, ty - 1) && !bp.HasCell(bp.WestHighBayCells, tx, ty - 1);

                    int baseX = tx * 32;
                    int baseY = ty * 32;
                    for (int sy = 0; sy < 32; sy++)
                    {
                        int gy = baseY + sy;
                        int texY = gy & 127;
                        int srcRow = texY * 128;
                        int dstRow = gy * cw;
                        for (int sx = 0; sx < 32; sx++)
                        {
                            int gx = baseX + sx;
                            if ((sEdge && sy < 2) || (nEdge && sy >= 30) || (wEdge && sx < 2) || (eEdge && sx >= 30))
                            {
                                dst[dstRow + gx] = trimRim;
                                continue;
                            }
                            if ((bayLineE && sx >= 30) || (bayLineS && sy < 2))
                            {
                                dst[dstRow + gx] = bayHazard;
                                continue;
                            }
                            int texX = gx & 127;
                            Color32 c = tileSrc[srcRow + texX];
                            dst[dstRow + gx] = new Color32(
                                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * tint), 0, 255),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * tint), 0, 255),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * tint), 0, 255),
                                255);
                        }
                    }
                }
            }

            var outTex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            outTex.hideFlags = HideFlags.HideAndDontSave;
            outTex.filterMode = FilterMode.Point;
            outTex.wrapMode = TextureWrapMode.Clamp;
            outTex.SetPixels32((Il2CppStructArray<Color32>)dst);
            outTex.Apply(false, false);
            PinObject(outTex);

            var floorSp = Sprite.Create(outTex, new Rect(0f, 0f, cw, ch), new Vector2(0.5f, 0.5f), 32f, 0u, SpriteMeshType.FullRect);
            floorSp.name = "voxel_indoor_floor_" + (bp.RoleTag ?? "default");
            PinObject(floorSp);
            VoxelIndoorFloorCache[bp.RoleTag ?? ""] = floorSp;
            return floorSp;
        }

        internal static Material GetOrCreateLineMaterial()
        {
            if (_lineMaterial != null) return _lineMaterial;
            try
            {
                _lineMaterial = FactoryMechEffects.LineMaterial;
            }
            catch { }
            if (_lineMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (sh != null)
                {
                    _lineMaterial = new Material(sh);
                    PinObject(_lineMaterial);
                }
            }
            return _lineMaterial;
        }

        internal static GameObject GetCachedExplosionPrefab()
        {
            if (_searchedExplosionPrefab) return _cachedExplosionPrefab;
            _searchedExplosionPrefab = true;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.explosionBrickEffectPrefab != null)
                {
                    _cachedExplosionPrefab = gc.explosionBrickEffectPrefab;
                    return _cachedExplosionPrefab;
                }
                var allExp = Resources.FindObjectsOfTypeAll<BasicExplosion>();
                if (allExp != null)
                {
                    for (int i = 0; i < allExp.Length; i++)
                    {
                        var be = allExp[i];
                        if (be != null && (be.name.IndexOf("Grenade", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           be.name.IndexOf("Explos", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            _cachedExplosionPrefab = be.gameObject;
                            break;
                        }
                    }
                    if (_cachedExplosionPrefab == null && allExp.Length > 0 && allExp[0] != null)
                        _cachedExplosionPrefab = allExp[0].gameObject;
                }
            }
            catch { }
            return _cachedExplosionPrefab;
        }

        private static Sprite LoadStructureSprite(string dir, string fileName, float pivotX, float pivotY, float ppu = 32f)
        {
            string path = Path.Combine(dir, fileName);
            if (!File.Exists(path)) return null;
            var tex = LoadCrispTexture(path);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(pivotX, pivotY), ppu, 0u, SpriteMeshType.FullRect);
            sp.name = "struct_" + Path.GetFileNameWithoutExtension(fileName);
            PinObject(sp);
            return sp;
        }

        private static void LoadStructureSprites(string assetsDir)
        {
            string structDir = Path.Combine(assetsDir, "structures");
            if (!Directory.Exists(structDir))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到建筑设施贴图目录: " + structDir);
                return;
            }

            WatchtowerIntactSprite = LoadStructureSprite(structDir, "watchtower_intact.png", 0.5f, 0.045f, 32f);
            WatchtowerRuinedSprite = LoadStructureSprite(structDir, "watchtower_ruined.png", 0.5f, 0.08f, 32f);
            WatchtowerSniperBodySprite = LoadStructureSprite(structDir, "watchtower_sniper_body.png", 0.5f, 0.35f, 32f);
            WatchtowerSniperRifleSprite = LoadStructureSprite(structDir, "watchtower_sniper_rifle.png", 0.26f, 0.50f, 32f);

            SandbagHSprites = new[]
            {
                LoadStructureSprite(structDir, "sandbag_h_0.png", 0.5f, 0.30f, 32f),
                LoadStructureSprite(structDir, "sandbag_h_1.png", 0.5f, 0.30f, 32f),
                LoadStructureSprite(structDir, "sandbag_h_2.png", 0.5f, 0.30f, 32f),
            };
            SandbagVSprites = new[]
            {
                LoadStructureSprite(structDir, "sandbag_v_0.png", 0.5f, 0.28f, 32f),
                LoadStructureSprite(structDir, "sandbag_v_1.png", 0.5f, 0.28f, 32f),
                LoadStructureSprite(structDir, "sandbag_v_2.png", 0.5f, 0.28f, 32f),
            };
            SandbagRubbleSprite = LoadStructureSprite(structDir, "sandbag_rubble.png", 0.5f, 0.34f, 32f);

            FuelBarrelIntactSprite = LoadStructureSprite(structDir, "fuel_barrel_intact.png", 0.5f, 0.16f, 32f);
            FuelBarrelBurningSprite = LoadStructureSprite(structDir, "fuel_barrel_burning.png", 0.5f, 0.16f, 32f);
            FuelBarrelWreckSprite = LoadStructureSprite(structDir, "fuel_barrel_wreck.png", 0.5f, 0.18f, 32f);

            HedgehogIntactSprite = LoadStructureSprite(structDir, "hedgehog_intact.png", 0.5f, 0.22f, 32f);
            HedgehogRuinedSprite = LoadStructureSprite(structDir, "hedgehog_ruined.png", 0.5f, 0.22f, 32f);

            RadarTowerSprite = LoadStructureSprite(structDir, "radar_tower.png", 0.5f, 0.08f, 32f);
            RadarTowerRuinedSprite = LoadStructureSprite(structDir, "radar_tower_ruined.png", 0.5f, 0.08f, 32f);

            AmmoBunkerCratesSprite = LoadStructureSprite(structDir, "ammo_bunker_crates.png", 0.5f, 0.20f, 32f);

            WallIronHIntactSprite = LoadStructureSprite(structDir, "wall_iron_h_intact.png", 0.5f, 0.22f, 32f);
            WallIronHDamagedSprite = LoadStructureSprite(structDir, "wall_iron_h_damaged.png", 0.5f, 0.22f, 32f);
            WallIronHRuinedSprite = LoadStructureSprite(structDir, "wall_iron_h_ruined.png", 0.5f, 0.30f, 32f);
            WallIronVIntactSprite = LoadStructureSprite(structDir, "wall_iron_v_intact.png", 0.5f, 0.50f, 32f);
            WallIronVDamagedSprite = LoadStructureSprite(structDir, "wall_iron_v_damaged.png", 0.5f, 0.50f, 32f);
            WallIronVTopIntactSprite = LoadStructureSprite(structDir, "wall_iron_v_top_intact.png", 0.5f, 44f / 96f, 32f);
            WallIronVTopDamagedSprite = LoadStructureSprite(structDir, "wall_iron_v_top_damaged.png", 0.5f, 44f / 96f, 32f);
            WallIronV1mTopIntactSprite = LoadStructureSprite(structDir, "wall_iron_v_1m_top_intact.png", 0.5f, 28f / 64f, 32f);
            WallIronV1mTopDamagedSprite = LoadStructureSprite(structDir, "wall_iron_v_1m_top_damaged.png", 0.5f, 28f / 64f, 32f);
            WallIronVRuinedSprite = LoadStructureSprite(structDir, "wall_iron_v_ruined.png", 0.5f, 0.48f, 32f);
            WallIronVSouthCapSprite = LoadStructureSprite(structDir, "wall_iron_v_southcap.png", 0.5f, 0.22f, 32f);
            WallIronVSouthCapDamagedSprite = LoadStructureSprite(structDir, "wall_iron_v_southcap_damaged.png", 0.5f, 0.22f, 32f);
            WallIronCornerSprite = LoadStructureSprite(structDir, "wall_iron_corner.png", 0.5f, 0.22f, 32f);
            WallIronGatePillarSprite = LoadStructureSprite(structDir, "wall_iron_gate_pillar.png", 0.5f, 0.21f, 32f);
            WallIronPillarRuinedSprite = LoadStructureSprite(structDir, "wall_iron_pillar_ruined.png", 0.5f, 0.26f, 32f);

            LoadBuildingSprites(assetsDir);
        }

        private static void LoadBuildingSprites(string assetsDir)
        {
            BuildingSprites.Clear();
            string bldgDir = Path.Combine(assetsDir, "buildings");
            if (!Directory.Exists(bldgDir))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到自制军事建筑贴图目录: " + bldgDir);
                return;
            }

            (string RoleTag, string Key, int H, int RoofExtra)[] defs =
            {
                ("MainCommand", "main_command", 10, 4),
                ("ArmoryVault", "armory_vault",  9, 3),
                ("Barracks",    "barracks",      8, 3),
                ("PowerHouse",  "power_house",   8, 3),
                ("Hangar",      "hangar",       10, 4),
                ("MedPost",     "med_post",      7, 3),
            };

            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                float pivY = (d.H * 0.5f) / (d.H + d.RoofExtra);
                BuildingSprites[d.RoleTag] = new CitadelBuildingSpriteSet
                {
                    Interior = LoadStructureSprite(bldgDir, $"bldg_{d.Key}_interior.png", 0.5f, pivY, 32f),
                    FrontWall = LoadStructureSprite(bldgDir, $"bldg_{d.Key}_front.png", 0.5f, pivY, 32f),
                    Roof = LoadStructureSprite(bldgDir, $"bldg_{d.Key}_roof.png", 0.5f, pivY, 32f),
                    DoorClosed = LoadStructureSprite(bldgDir, $"bldg_{d.Key}_door_closed.png", 0.5f, pivY, 32f),
                    DoorOpen = LoadStructureSprite(bldgDir, $"bldg_{d.Key}_door_open.png", 0.5f, pivY, 32f),
                };
            }

            LoadModularAndInteriorSprites(bldgDir, assetsDir);
        }

        private static void LoadModularAndInteriorSprites(string bldgDir, string assetsDir)
        {
            ModularPixels.Clear();
            ModularBuildingCache.Clear();
            InteriorPropSprites.Clear();

            InnerWallHSprite = LoadStructureSprite(bldgDir, "mod_inner_wall_h.png", 0.5f, 0f, 32f);
            InnerDoorHSprite = LoadStructureSprite(bldgDir, "mod_inner_door_h.png", 0.5f, 0f, 32f);
            InnerWallVSprite = LoadStructureSprite(bldgDir, "mod_inner_wall_v.png", 0.5f, 0f, 32f);
            InnerWallVCapSprite = LoadStructureSprite(bldgDir, "mod_inner_wall_v_cap.png", 0.5f, 0f, 32f);
            InnerDoorVSprite = LoadStructureSprite(bldgDir, "mod_inner_door_v.png", 0.5f, 0f, 32f);

            void CacheSheet(string key, string path)
            {
                if (!File.Exists(path)) return;
                var tex = LoadCrispTexture(path);
                if (tex == null) return;
                try
                {
                    var ilArr = tex.GetPixels32();
                    if (ilArr == null) return;
                    var managed = new Color32[ilArr.Length];
                    for (int i = 0; i < ilArr.Length; i++) managed[i] = ilArr[i];
                    ModularPixels[key] = new PixelSheet { W = tex.width, H = tex.height, Pixels = managed };
                }
                catch { }
            }

            CacheSheet("mod_inner_wall_h", Path.Combine(bldgDir, "mod_inner_wall_h.png"));
            string[] rooftopNames = { "mod_rooftop_ac", "mod_rooftop_vent", "mod_rooftop_dish", "mod_rooftop_solar", "mod_rooftop_sandbag" };
            for (int i = 0; i < rooftopNames.Length; i++)
                CacheSheet(rooftopNames[i], Path.Combine(bldgDir, rooftopNames[i] + ".png"));

            string[] themes = { "barracks", "armory_vault", "power_house", "med_post" };
            string[] parts = { "wall_front", "wall_win", "door_closed", "door_open", "roof_tile", "roof_trim", "floor_tile" };
            for (int t = 0; t < themes.Length; t++)
            {
                for (int p = 0; p < parts.Length; p++)
                {
                    string key = $"mod_{themes[t]}_{parts[p]}";
                    CacheSheet(key, Path.Combine(bldgDir, key + ".png"));
                }
            }

            string intDir = Path.Combine(assetsDir, "interior");
            if (Directory.Exists(intDir))
            {
                string[] pngs = Directory.GetFiles(intDir, "*.png");
                for (int i = 0; i < pngs.Length; i++)
                {
                    string nameNoExt = Path.GetFileNameWithoutExtension(pngs[i]);
                    var sp = LoadStructureSprite(intDir, Path.GetFileName(pngs[i]), 0.5f, 0f, 32f);
                    if (sp != null) InteriorPropSprites[nameNoExt] = sp;
                }
            }

            RooftopPropSprites.Clear();
            for (int i = 0; i < rooftopNames.Length; i++)
            {
                var rSp = LoadStructureSprite(bldgDir, rooftopNames[i] + ".png", 0.5f, 0f, 32f);
                if (rSp != null)
                {
                    RooftopPropSprites[rooftopNames[i]] = rSp;
                    RooftopPropSprites[rooftopNames[i] + ".png"] = rSp;
                }
            }

            LoadVoxelApertureSprites(assetsDir);
        }

        private static void LoadVoxelApertureSprites(string assetsDir)
        {
            string ironVoxelDir = Path.Combine(assetsDir, "voxel_styles", "iron_order");
            string doorsDir = Path.Combine(assetsDir, "voxel_styles", "doors");

            HangarMegaDoorClosedSprite = LoadStructureSprite(ironVoxelDir, "iron_hangar_megadoor_closed.png", 0.5f, 0f, 32f);
            HangarMegaDoorOpenSprite = LoadStructureSprite(ironVoxelDir, "iron_hangar_megadoor_open.png", 0.5f, 0f, 32f);
            VoxelWindowIntactSprite = LoadStructureSprite(ironVoxelDir, "iron_voxel_window_intact.png", 0.5f, 0f, 32f);
            VoxelWindowOpenSprite = LoadStructureSprite(ironVoxelDir, "iron_voxel_window_open.png", 0.5f, 0f, 32f);
            VoxelWindowBrokenSprite = LoadStructureSprite(ironVoxelDir, "iron_voxel_window_broken.png", 0.5f, 0f, 32f);

            VoxelBlastDoorSingleClosedSprite = LoadStructureSprite(doorsDir, "iron_door_blast_single.png", 0.5f, 0f, 32f);
            VoxelBlastDoorSingleOpenSprite = LoadStructureSprite(doorsDir, "iron_door_blast_single_open.png", 0.5f, 0f, 32f)
                                             ?? VoxelBlastDoorSingleClosedSprite;
            VoxelBlastDoorDoubleClosedSprite = LoadStructureSprite(doorsDir, "iron_door_blast_double.png", 0.5f, 0f, 32f);
            VoxelBlastDoorDoubleOpenSprite = LoadStructureSprite(doorsDir, "iron_door_blast_double_open.png", 0.5f, 0f, 32f)
                                             ?? VoxelBlastDoorDoubleClosedSprite;
        }

        internal static Sprite GetInteriorPropSprite(string propId, int direction)
        {
            if (string.IsNullOrEmpty(propId)) return null;
            int d = ((direction % 4) + 4) % 4;
            string key = d == 1 ? (propId + "_n") : (d == 2 ? (propId + "_e") : (d == 3 ? (propId + "_w") : propId));
            if (InteriorPropSprites.TryGetValue(key, out var sp) && sp != null) return sp;
            return InteriorPropSprites.TryGetValue(propId, out var fallback) ? fallback : null;
        }

        private static string MapRoleTagToModularTheme(string roleTag)
        {
            switch (roleTag)
            {
                case "ArmoryVault": return "armory_vault";
                case "PowerHouse": return "power_house";
                case "MedPost": return "med_post";
                case "Barracks":
                default: return "barracks";
            }
        }

        internal static CitadelBuildingSpriteSet GetOrBuildModularBuildingSprites(PlacedBuildingSpec spec)
        {
            if (spec == null) return null;
            if (!spec.IsModular)
            {
                return BuildingSprites.TryGetValue(spec.RoleTag ?? "", out var fixedSet) ? fixedSet : null;
            }

            string cacheKey = $"{spec.RoleTag}_{spec.W}x{spec.H}_{spec.Seed}";
            if (ModularBuildingCache.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            string theme = MapRoleTagToModularTheme(spec.RoleTag);
            if (!ModularPixels.TryGetValue($"mod_{theme}_floor_tile", out var shFloor) ||
                !ModularPixels.TryGetValue($"mod_{theme}_wall_front", out var shWall) ||
                !ModularPixels.TryGetValue($"mod_{theme}_wall_win", out var shWin) ||
                !ModularPixels.TryGetValue($"mod_{theme}_door_closed", out var shDoorClosed) ||
                !ModularPixels.TryGetValue($"mod_{theme}_door_open", out var shDoorOpen) ||
                !ModularPixels.TryGetValue($"mod_{theme}_roof_tile", out var shRoof) ||
                !ModularPixels.TryGetValue($"mod_{theme}_roof_trim", out var shTrim))
            {
                return BuildingSprites.TryGetValue(spec.RoleTag ?? "", out var fallbackSet) ? fallbackSet : null;
            }

            ModularPixels.TryGetValue("mod_inner_wall_h", out var shInnerNorth);

            int wt = Math.Max(6, spec.W);
            int ht = Math.Max(6, spec.H);
            int rx = Math.Max(3, spec.RoofNorthExtra);
            int cw = wt * 32;
            int ch = (ht + rx) * 32;
            int footTopY = ht * 32; // Bottom-up Unity coords: floor lives in [0 .. footTopY), roof north overhang in [footTopY .. ch)
            float pivY = (ht * 0.5f) / (ht + rx);

            void Blit(Color32[] dst, PixelSheet src, int dx, int dy, int maxH = -1)
            {
                if (src == null || src.Pixels == null) return;
                int copyH = maxH > 0 ? Math.Min(src.H, maxH) : src.H;
                for (int sy = 0; sy < copyH; sy++)
                {
                    int ty = dy + sy;
                    if (ty < 0 || ty >= ch) continue;
                    int dRow = ty * cw;
                    int sRow = sy * src.W;
                    for (int sx = 0; sx < src.W; sx++)
                    {
                        int tx = dx + sx;
                        if (tx < 0 || tx >= cw) continue;
                        var px = src.Pixels[sRow + sx];
                        if (px.a >= 128)
                        {
                            px.a = 255;
                            dst[dRow + tx] = px;
                        }
                    }
                }
            }

            void FillRect(Color32[] dst, int x0, int y0, int x1, int y1, Color32 col)
            {
                x0 = Math.Max(0, x0); y0 = Math.Max(0, y0);
                x1 = Math.Min(cw, x1); y1 = Math.Min(ch, y1);
                for (int y = y0; y < y1; y++)
                {
                    int row = y * cw;
                    for (int x = x0; x < x1; x++) dst[row + x] = col;
                }
            }

            Sprite FinalizeLayerSprite(Color32[] px, string nameSuffix)
            {
                // Enforce top-left 2x2 fully transparent & binary alpha (Pitfall / Art Spec lock)
                px[(ch - 1) * cw + 0] = new Color32(0, 0, 0, 0);
                px[(ch - 1) * cw + 1] = new Color32(0, 0, 0, 0);
                px[(ch - 2) * cw + 0] = new Color32(0, 0, 0, 0);
                px[(ch - 2) * cw + 1] = new Color32(0, 0, 0, 0);

                var tex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.SetPixels32((Il2CppStructArray<Color32>)px);
                tex.Apply(false, false);
                PinObject(tex);
                var sp = Sprite.Create(tex, new Rect(0f, 0f, cw, ch), new Vector2(0.5f, pivY), 32f, 0u, SpriteMeshType.FullRect);
                sp.name = cacheKey + "_" + nameSuffix;
                PinObject(sp);
                return sp;
            }

            // 1. Interior Floor + North Back Wall + East/West Caps
            var intPx = new Color32[cw * ch];
            for (int ty = 0; ty < ht; ty++)
                for (int tx = 0; tx < wt; tx++)
                    Blit(intPx, shFloor, tx * 32, ty * 32);

            if (shInnerNorth != null)
            {
                int nwY = footTopY - shInnerNorth.H;
                for (int tx = 0; tx < wt; tx++)
                    Blit(intPx, shInnerNorth, tx * 32, nwY);
            }
            var steelFill = new Color32(70, 74, 78, 255);
            var steelRim = new Color32(28, 30, 32, 255);
            FillRect(intPx, 0, 0, 10, footTopY, steelFill);
            FillRect(intPx, 0, 0, 2, footTopY, steelRim);
            FillRect(intPx, 9, 0, 10, footTopY, steelRim);
            FillRect(intPx, cw - 10, 0, cw, footTopY, steelFill);
            FillRect(intPx, cw - 10, 0, cw - 9, footTopY, steelRim);
            FillRect(intPx, cw - 2, 0, cw, footTopY, steelRim);
            FillRect(intPx, 0, footTopY - 1, cw, footTopY, steelRim);

            // 2. Front Wall (south edge y=[0..96), skip 2 center door tiles)
            var frPx = new Color32[cw * ch];
            int doorL = wt / 2 - 1;
            for (int tx = 0; tx < wt; tx++)
            {
                if (tx == doorL || tx == doorL + 1) continue;
                bool useWin = (tx % 2 == 1) && tx > 0 && tx < wt - 1 && Math.Abs(tx - wt / 2) > 1;
                Blit(frPx, useWin ? shWin : shWall, tx * 32, 0);
            }
            FillRect(frPx, 0, 0, 1, 96, steelRim);
            FillRect(frPx, cw - 1, 0, cw, 96, steelRim);

            // 3 & 4. Door Closed & Door Open
            var dcPx = new Color32[cw * ch];
            var doPx = new Color32[cw * ch];
            Blit(dcPx, shDoorClosed, doorL * 32, 0);
            Blit(doPx, shDoorOpen, doorL * 32, 0);

            // 5. Continuous Corrugated Roof + Parapet Trim + Rooftop Props
            var rfPx = new Color32[cw * ch];
            int roofBotY = 94;
            int roofTopY = ch - 2;
            for (int py = roofBotY; py < roofTopY; py += 32)
            {
                int sliceH = Math.Min(32, roofTopY - py);
                for (int tx = 0; tx < wt; tx++)
                    Blit(rfPx, shRoof, tx * 32, py, sliceH);
            }
            for (int tx = 0; tx < wt; tx++)
            {
                Blit(rfPx, shTrim, tx * 32, roofBotY);
                Blit(rfPx, shTrim, tx * 32, roofTopY - shTrim.H);
            }
            // Crisp 1px perimeter border on roof deck
            FillRect(rfPx, 0, roofBotY, cw, roofBotY + 1, steelRim);
            FillRect(rfPx, 0, roofTopY - 1, cw, roofTopY, steelRim);
            FillRect(rfPx, 0, roofBotY, 1, roofTopY, steelRim);
            FillRect(rfPx, cw - 1, roofBotY, cw, roofTopY, steelRim);

            if (string.Equals(spec.RoleTag, "MedPost", StringComparison.Ordinal))
            {
                int rCx = cw / 2;
                int rCy = (roofBotY + roofTopY) / 2;
                var redCross = new Color32(154, 54, 54, 255);
                FillRect(rfPx, rCx - 19, rCy - 7, rCx + 19, rCy + 7, steelRim);
                FillRect(rfPx, rCx - 7, rCy - 19, rCx + 7, rCy + 19, steelRim);
                FillRect(rfPx, rCx - 18, rCy - 6, rCx + 18, rCy + 6, redCross);
                FillRect(rfPx, rCx - 6, rCy - 18, rCx + 6, rCy + 18, redCross);
            }

            if (spec.RooftopProps != null)
            {
                for (int i = 0; i < spec.RooftopProps.Count; i++)
                {
                    var rp = spec.RooftopProps[i];
                    if (rp == null || !ModularPixels.TryGetValue(rp.SpriteName ?? "", out var pSheet) || pSheet == null)
                        continue;
                    int px = Math.Max(14, Math.Min(cw - pSheet.W - 14, rp.OffsetXpx));
                    // Convert top-down preview offset cleanly into roof deck Y bounds
                    int py = ch - rp.OffsetYpx - pSheet.H;
                    py = Math.Max(roofBotY + 16, Math.Min(roofTopY - 16 - pSheet.H, py));
                    Blit(rfPx, pSheet, px, py);
                }
            }

            var builtSet = new CitadelBuildingSpriteSet
            {
                Interior = FinalizeLayerSprite(intPx, "int"),
                FrontWall = FinalizeLayerSprite(frPx, "front"),
                DoorClosed = FinalizeLayerSprite(dcPx, "dc"),
                DoorOpen = FinalizeLayerSprite(doPx, "do"),
                Roof = FinalizeLayerSprite(rfPx, "roof"),
            };
            ModularBuildingCache[cacheKey] = builtSet;
            return builtSet;
        }
    }

    internal static class NemesisRenderHelper
    {
        private static int _cachedSpriteLayer = -1;
        private static int _cachedSortingLayerId;
        private static bool _hasSortingLayer;
        private static int _cachedBaseOrder = 20;
        private static bool _loggedDiagnostic;

        internal static void CaptureFromVanillaHost(
            ZombieController host,
            out int spriteLayer,
            out int sortingLayerId,
            out int baseOrder,
            out Quaternion spriteRot,
            out float spriteZ)
        {
            spriteLayer = -1;
            sortingLayerId = 0;
            baseOrder = 20;
            spriteRot = Quaternion.identity;
            spriteZ = 0f;
            if (host == null) return;

            try
            {
                if (host.spriteParent != null)
                {
                    spriteRot = host.spriteParent.rotation;
                    spriteZ = host.spriteParent.position.z;
                }
                int rootLayer = host.gameObject.layer;
                var srs = host.GetComponentsInChildren<SpriteRenderer>(true);
                if (srs != null)
                {
                    for (int i = 0; i < srs.Length; i++)
                    {
                        var sr = srs[i];
                        if (sr == null || sr == host.shadowSprite || sr == host.shadowMaskClone) continue;
                        if (sr.gameObject.layer == rootLayer) continue;

                        spriteLayer = sr.gameObject.layer;
                        sortingLayerId = sr.sortingLayerID;
                        baseOrder = sr.sortingOrder;
                        _cachedSpriteLayer = spriteLayer;
                        if (sortingLayerId != 0)
                        {
                            _cachedSortingLayerId = sortingLayerId;
                            _hasSortingLayer = true;
                        }
                        _cachedBaseOrder = baseOrder;
                        break;
                    }
                }
            }
            catch { }
        }

        internal static void ResolveSpriteLayerAndSorting(
            ZombieController host,
            Vector2 worldPos,
            int hostOrigLayer,
            int hostOrigSortId,
            int hostOrigOrder,
            out int renderLayer,
            out int sortingLayerId,
            out int baseOrder)
        {
            SpriteRenderer playerBodySr = null;
            float refY = worldPos.y;
            try
            {
                var player = GameController.instance?.playerCharacter;
                if (player != null)
                {
                    int pRootLayer = player.gameObject.layer;
                    var pSrs = player.GetComponentsInChildren<SpriteRenderer>(true);
                    if (pSrs != null)
                    {
                        for (int i = 0; i < pSrs.Length; i++)
                        {
                            var sr = pSrs[i];
                            if (sr == null || sr == player.shadowSprite || sr == player.shadowMaskClone) continue;
                            if (sr.gameObject.layer == pRootLayer) continue;
                            playerBodySr = sr;
                            break;
                        }
                    }
                    if (playerBodySr != null)
                    {
                        _cachedSpriteLayer = playerBodySr.gameObject.layer;
                        if (playerBodySr.sortingLayerID != 0)
                        {
                            _cachedSortingLayerId = playerBodySr.sortingLayerID;
                            _hasSortingLayer = true;
                        }
                        _cachedBaseOrder = playerBodySr.sortingOrder;
                    }
                    refY = (player.isDriving && player.drivingVehicle != null)
                        ? player.drivingVehicle.transform.position.y
                        : player.transform.position.y;
                }
            }
            catch { }

            if (hostOrigLayer >= 0) renderLayer = hostOrigLayer;
            else if (_cachedSpriteLayer >= 0) renderLayer = _cachedSpriteLayer;
            else
            {
                int charLayer = LayerMask.NameToLayer("Character");
                renderLayer = charLayer >= 0 ? charLayer : 0;
            }

            int mask = 0;
            try
            {
                Camera mainCam = null;
                try { mainCam = CameraControl.mainCam; } catch { }
                if (mainCam == null) mainCam = Camera.main;
                Camera charCam = null;
                try { charCam = CameraControl.instance != null ? CameraControl.instance.characterRenderCamera : null; } catch { }
                mask = (mainCam != null && mainCam.enabled ? mainCam.cullingMask : 0)
                     | (charCam != null && charCam.enabled ? charCam.cullingMask : 0);
                if (mask != 0 && (mask & (1 << renderLayer)) == 0)
                {
                    renderLayer = 0;
                }
            }
            catch { }

            if (hostOrigSortId != 0) sortingLayerId = hostOrigSortId;
            else if (_hasSortingLayer) sortingLayerId = _cachedSortingLayerId;
            else sortingLayerId = SortingLayer.NameToID("Character");

            int refOrder = playerBodySr != null
                ? playerBodySr.sortingOrder
                : (hostOrigOrder != 0 ? hostOrigOrder : _cachedBaseOrder);
            int yOffset = host != null ? Mathf.Clamp(Mathf.RoundToInt((refY - worldPos.y) * 6f), -30, 30) : 0;
            baseOrder = refOrder + yOffset;

            if (!_loggedDiagnostic)
            {
                _loggedDiagnostic = true;
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 渲染图层就绪: layer={renderLayer} sortingLayer={sortingLayerId} baseOrder={baseOrder} camMask={mask}");
            }
        }

        internal static void ResolveFxLayerAndSorting(out int renderLayer, out int sortingLayerId, out int baseOrder)
        {
            ResolveSpriteLayerAndSorting(null, Vector2.zero, -1, 0, _cachedBaseOrder, out renderLayer, out sortingLayerId, out baseOrder);
        }
    }
}
