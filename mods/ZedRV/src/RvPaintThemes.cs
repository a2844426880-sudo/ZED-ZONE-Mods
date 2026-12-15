using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    internal enum RvSpriteRole
    {
        Base = 0,
        FrontWall = 1,
        Roof = 2,
        Door = 3,
        Awning = 4,
    }

    internal sealed class RvPaintTheme
    {
        public string Id;
        public string NameCn;
        public string NameTw;
        public string NameEn;
        public string DescCn;
        public string DescTw;
        public string DescEn;
        public Color SwatchMain;
        public Color SwatchAccent;

        internal string GetName() => RvL10n.L(NameCn, NameTw ?? NameCn, NameEn ?? NameCn);
        internal string GetDesc() => RvL10n.L(DescCn, DescTw ?? DescCn, DescEn ?? DescCn);

        public Color32 LightBodyDark;
        public Color32 LightBodyMain;
        public Color32 LightBodyLight;
        public Color32 LightStripe;

        public Color32 HeavyArmorDark;
        public Color32 HeavyArmorMain;
        public Color32 HeavyArmorLight;
        public Color32 HeavyTrim;
        public Color32 HeavyHazard;

        public Color32 AwningDark;
        public Color32 AwningMain;
        public Color32 AwningLight;
    }

    internal static class RvPaintThemes
    {
        internal static readonly string[] SuggestedNamesLight =
        {
            "奶油小蜗牛",
            "晚风露营号",
            "流浪咖啡屋",
            "星光小木屋",
            "田野慢生活",
            "拾光小筑",
        };

        internal static readonly string[] SuggestedNamesHeavy =
        {
            "移动堡垒",
            "领航者一号",
            "曙光方舟",
            "铁甲小家",
            "流浪灯塔",
            "荒原方舟",
        };

        internal static readonly string[] SuggestedNamesLightEn =
        {
            "Creamy Snail",
            "Breeze Camper",
            "Nomad Cafe",
            "Starlight Cabin",
            "Meadow Hopper",
            "Wanderer",
        };

        internal static readonly string[] SuggestedNamesHeavyEn =
        {
            "Mobile Bastion",
            "Vanguard I",
            "Dawn Ark",
            "Iron Hearth",
            "Nomad Beacon",
            "Wasteland Ark",
        };

        internal static string[] GetSuggestedNames(RvKind kind)
        {
            if (RvL10n.IsEn)
                return kind == RvKind.HeavyExpandable ? SuggestedNamesHeavyEn : SuggestedNamesLightEn;
            return kind == RvKind.HeavyExpandable ? SuggestedNamesHeavy : SuggestedNamesLight;
        }

        private static Color32 C32(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        private static Color CF(byte r, byte g, byte b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        internal static readonly RvPaintTheme[] All =
        {
            new RvPaintTheme
            {
                Id = "default",
                NameCn = "原厂经典", NameTw = "原廠經典", NameEn = "Factory Classic",
                DescCn = "复古橄榄/哑光黑曜", DescTw = "復古橄欖/啞光黑曜", DescEn = "Retro Olive / Matte Charcoal",
                SwatchMain = CF(196, 198, 162),
                SwatchAccent = CF(204, 132, 44),
                LightBodyDark = C32(86, 84, 76),
                LightBodyMain = C32(156, 157, 126),
                LightBodyLight = C32(226, 219, 200),
                LightStripe = C32(82, 70, 56),
                HeavyArmorDark = C32(32, 34, 38),
                HeavyArmorMain = C32(52, 55, 60),
                HeavyArmorLight = C32(72, 76, 82),
                HeavyTrim = C32(204, 132, 44),
                HeavyHazard = C32(194, 126, 42),
                AwningDark = C32(84, 96, 70),
                AwningMain = C32(116, 130, 98),
                AwningLight = C32(142, 160, 122),
            },
            new RvPaintTheme
            {
                Id = "sakura_milk",
                NameCn = "樱花奶昔", NameTw = "櫻花奶昔", NameEn = "Sakura Shake",
                DescCn = "柔粉奶白·蜜桃拉花", DescTw = "柔粉奶白·蜜桃拉花", DescEn = "Blush Cream & Peach Trim",
                SwatchMain = CF(248, 224, 230),
                SwatchAccent = CF(234, 142, 166),
                LightBodyDark = C32(194, 154, 166),
                LightBodyMain = C32(246, 222, 228),
                LightBodyLight = C32(255, 244, 247),
                LightStripe = C32(228, 132, 158),
                HeavyArmorDark = C32(148, 114, 126),
                HeavyArmorMain = C32(214, 174, 188),
                HeavyArmorLight = C32(246, 218, 228),
                HeavyTrim = C32(236, 142, 168),
                HeavyHazard = C32(240, 146, 172),
                AwningDark = C32(166, 104, 122),
                AwningMain = C32(226, 158, 178),
                AwningLight = C32(248, 202, 214),
            },
            new RvPaintTheme
            {
                Id = "mint_breeze",
                NameCn = "薄荷海风", NameTw = "薄荷海風", NameEn = "Mint Breeze",
                DescCn = "清透薄荷·奶油浪纹", DescTw = "清透薄荷·奶油浪紋", DescEn = "Fresh Mint & Cream Stripes",
                SwatchMain = CF(168, 226, 214),
                SwatchAccent = CF(246, 240, 224),
                LightBodyDark = C32(104, 164, 154),
                LightBodyMain = C32(168, 226, 214),
                LightBodyLight = C32(214, 246, 238),
                LightStripe = C32(238, 230, 206),
                HeavyArmorDark = C32(58, 104, 100),
                HeavyArmorMain = C32(92, 154, 146),
                HeavyArmorLight = C32(142, 202, 192),
                HeavyTrim = C32(226, 236, 220),
                HeavyHazard = C32(220, 238, 218),
                AwningDark = C32(72, 132, 124),
                AwningMain = C32(118, 184, 174),
                AwningLight = C32(168, 224, 214),
            },
            new RvPaintTheme
            {
                Id = "sunset_amber",
                NameCn = "落日暖橘", NameTw = "落日暖橘", NameEn = "Sunset Amber",
                DescCn = "暖杏日落·焦糖暖褐", DescTw = "暖杏日落·焦糖暖褐", DescEn = "Warm Apricot & Caramel",
                SwatchMain = CF(242, 184, 128),
                SwatchAccent = CF(164, 92, 46),
                LightBodyDark = C32(182, 124, 78),
                LightBodyMain = C32(242, 186, 130),
                LightBodyLight = C32(252, 222, 180),
                LightStripe = C32(162, 88, 42),
                HeavyArmorDark = C32(108, 66, 42),
                HeavyArmorMain = C32(174, 112, 66),
                HeavyArmorLight = C32(224, 158, 102),
                HeavyTrim = C32(246, 206, 142),
                HeavyHazard = C32(244, 196, 112),
                AwningDark = C32(148, 84, 42),
                AwningMain = C32(212, 134, 76),
                AwningLight = C32(242, 178, 120),
            },
            new RvPaintTheme
            {
                Id = "starlight_navy",
                NameCn = "星夜深蓝", NameTw = "星夜深藍", NameEn = "Starlight Navy",
                DescCn = "午夜星蓝·银白星辉", DescTw = "午夜星藍·銀白星輝", DescEn = "Midnight Blue & Silver",
                SwatchMain = CF(58, 86, 134),
                SwatchAccent = CF(214, 224, 240),
                LightBodyDark = C32(42, 62, 98),
                LightBodyMain = C32(74, 106, 156),
                LightBodyLight = C32(118, 152, 204),
                LightStripe = C32(212, 224, 240),
                HeavyArmorDark = C32(28, 42, 72),
                HeavyArmorMain = C32(50, 74, 118),
                HeavyArmorLight = C32(84, 114, 168),
                HeavyTrim = C32(204, 218, 242),
                HeavyHazard = C32(186, 212, 246),
                AwningDark = C32(36, 56, 94),
                AwningMain = C32(62, 92, 142),
                AwningLight = C32(104, 138, 192),
            },
            new RvPaintTheme
            {
                Id = "lavender_dream",
                NameCn = "薰衣草暮光", NameTw = "薰衣草暮光", NameEn = "Lavender Twilight",
                DescCn = "淡紫芋泥·星雾银条", DescTw = "淡紫芋泥·星霧銀條", DescEn = "Soft Lilac & Mist Silver",
                SwatchMain = CF(196, 178, 228),
                SwatchAccent = CF(240, 232, 250),
                LightBodyDark = C32(134, 116, 168),
                LightBodyMain = C32(196, 178, 228),
                LightBodyLight = C32(230, 218, 248),
                LightStripe = C32(144, 108, 184),
                HeavyArmorDark = C32(76, 64, 104),
                HeavyArmorMain = C32(124, 108, 164),
                HeavyArmorLight = C32(174, 156, 214),
                HeavyTrim = C32(230, 218, 248),
                HeavyHazard = C32(218, 198, 244),
                AwningDark = C32(104, 88, 138),
                AwningMain = C32(156, 136, 194),
                AwningLight = C32(202, 186, 234),
            },
            new RvPaintTheme
            {
                Id = "forest_ranger",
                NameCn = "林地野营", NameTw = "林地野營", NameEn = "Forest Ranger",
                DescCn = "松林军绿·沙卡其条", DescTw = "松林軍綠·沙卡其條", DescEn = "Pine Olive & Khaki Trim",
                SwatchMain = CF(92, 122, 86),
                SwatchAccent = CF(202, 184, 140),
                LightBodyDark = C32(62, 84, 58),
                LightBodyMain = C32(98, 128, 90),
                LightBodyLight = C32(138, 170, 126),
                LightStripe = C32(204, 184, 138),
                HeavyArmorDark = C32(44, 58, 42),
                HeavyArmorMain = C32(74, 96, 68),
                HeavyArmorLight = C32(110, 136, 100),
                HeavyTrim = C32(198, 180, 132),
                HeavyHazard = C32(206, 184, 118),
                AwningDark = C32(52, 72, 48),
                AwningMain = C32(84, 110, 76),
                AwningLight = C32(122, 150, 110),
            },
            new RvPaintTheme
            {
                Id = "arctic_snow",
                NameCn = "极地雪狐", NameTw = "極地雪狐", NameEn = "Arctic Snow",
                DescCn = "霜雪纯白·冰川浅蓝", DescTw = "霜雪純白·冰川淺藍", DescEn = "Frost White & Glacier Blue",
                SwatchMain = CF(238, 244, 248),
                SwatchAccent = CF(118, 182, 224),
                LightBodyDark = C32(178, 192, 204),
                LightBodyMain = C32(236, 242, 248),
                LightBodyLight = C32(252, 254, 255),
                LightStripe = C32(114, 178, 222),
                HeavyArmorDark = C32(144, 158, 172),
                HeavyArmorMain = C32(206, 218, 228),
                HeavyArmorLight = C32(242, 247, 252),
                HeavyTrim = C32(104, 174, 224),
                HeavyHazard = C32(96, 178, 232),
                AwningDark = C32(118, 146, 172),
                AwningMain = C32(174, 202, 226),
                AwningLight = C32(218, 236, 248),
            },
            new RvPaintTheme
            {
                Id = "crimson_rescue",
                NameCn = "炽焰救援", NameTw = "熾焰救援", NameEn = "Crimson Rescue",
                DescCn = "复古赤红·象牙救援条", DescTw = "復古赤紅·象牙救援條", DescEn = "Retro Crimson & Ivory Stripe",
                SwatchMain = CF(184, 62, 56),
                SwatchAccent = CF(242, 234, 218),
                LightBodyDark = C32(122, 40, 36),
                LightBodyMain = C32(186, 64, 58),
                LightBodyLight = C32(226, 108, 98),
                LightStripe = C32(242, 234, 218),
                HeavyArmorDark = C32(92, 30, 28),
                HeavyArmorMain = C32(148, 48, 44),
                HeavyArmorLight = C32(194, 82, 74),
                HeavyTrim = C32(240, 232, 214),
                HeavyHazard = C32(244, 226, 196),
                AwningDark = C32(116, 40, 36),
                AwningMain = C32(176, 68, 62),
                AwningLight = C32(218, 114, 106),
            },
            new RvPaintTheme
            {
                Id = "obsidian_gold",
                NameCn = "黑曜鎏金", NameTw = "黑曜鎏金", NameEn = "Obsidian Gold",
                DescCn = "哑光纯黑·香槟鎏金", DescTw = "啞光純黑·香檳鎏金", DescEn = "Matte Black & Champagne Gold",
                SwatchMain = CF(36, 38, 44),
                SwatchAccent = CF(228, 186, 86),
                LightBodyDark = C32(28, 30, 34),
                LightBodyMain = C32(48, 52, 60),
                LightBodyLight = C32(78, 82, 92),
                LightStripe = C32(228, 186, 86),
                HeavyArmorDark = C32(20, 22, 26),
                HeavyArmorMain = C32(36, 38, 44),
                HeavyArmorLight = C32(62, 66, 76),
                HeavyTrim = C32(232, 190, 88),
                HeavyHazard = C32(236, 192, 84),
                AwningDark = C32(34, 34, 38),
                AwningMain = C32(58, 54, 48),
                AwningLight = C32(124, 106, 64),
            },
        };

        internal static string NormalizeId(string paintId)
        {
            if (string.IsNullOrWhiteSpace(paintId)) return "default";
            string trimmed = paintId.Trim();
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, trimmed, StringComparison.OrdinalIgnoreCase))
                    return All[i].Id;
            }
            return "default";
        }

        internal static RvPaintTheme GetById(string paintId)
        {
            string norm = NormalizeId(paintId);
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, norm, StringComparison.Ordinal))
                    return All[i];
            }
            return All[0];
        }

        internal static string GetDefaultModelTitle(RvKind kind)
        {
            return kind == RvKind.HeavyExpandable
                ? RvL10n.L("重型重工拓展房车·重工领航者", "重型重工拓展房車·重工領航者", "Heavy Tactical RV · Vanguard")
                : RvL10n.L("轻型复古露营房车·荒野露营者", "輕型復古露營房車·荒野露營者", "Light Vintage Camper · Nomad");
        }

        internal static string GetShortModelTitle(RvKind kind)
        {
            return kind == RvKind.HeavyExpandable
                ? RvL10n.L("重工领航者(重型)", "重工領航者(重型)", "Vanguard (Heavy)")
                : RvL10n.L("荒野露营者(轻型)", "荒野露營者(輕型)", "Nomad (Light)");
        }

        private static Color32 TriLerp(Color32 dark, Color32 mid, Color32 light, float t)
        {
            float cl = Mathf.Clamp01(t);
            if (cl <= 0.5f)
                return Color32.Lerp(dark, mid, cl * 2f);
            return Color32.Lerp(mid, light, (cl - 0.5f) * 2f);
        }

        private static Color32 ScaleColor(Color32 src, float factor, byte alpha)
        {
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(src.r * factor), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(src.g * factor), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(src.b * factor), 0, 255);
            return new Color32(r, g, b, alpha);
        }

        private static bool IsProtectedInteriorPixel(RvKind kind, RvFacing facing, int px, int py)
        {
            if (kind == RvKind.LightCamper)
            {
                if (facing == RvFacing.North)
                    return px >= 20 && px <= 92 && py >= 60 && py <= 173;
                if (facing == RvFacing.South)
                    return px >= 20 && px <= 92 && py >= 18 && py <= 128;
                return px >= 13 && px <= 133 && py >= 12 && py <= 78;
            }

            if (facing == RvFacing.North)
            {
                if (px >= 42 && px <= 118 && py >= 60 && py <= 189) return true;
                if (px >= 15 && px <= 145 && py >= 106 && py <= 169) return true;
                return false;
            }
            if (facing == RvFacing.South)
            {
                if (px >= 42 && px <= 118 && py >= 60 && py <= 189) return true;
                if (px >= 15 && px <= 145 && py >= 88 && py <= 151) return true;
                return false;
            }

            if (px >= 58 && px <= 192 && py >= 45 && py <= 110) return true;
            if (px >= 79 && px <= 136 && py >= 22 && py <= 64) return true;
            if (px >= 76 && px <= 133 && py >= 80 && py <= 120) return true;
            return false;
        }

        internal static Sprite BuildPaintedSprite(
            Sprite src,
            RvKind kind,
            RvFacing facing,
            RvSpriteRole role,
            RvPaintTheme theme)
        {
            if (src == null || src.texture == null || theme == null ||
                string.Equals(theme.Id, "default", StringComparison.Ordinal))
            {
                return src;
            }

            var srcTex = src.texture;
            int w = srcTex.width;
            int h = srcTex.height;
            if (w <= 0 || h <= 0) return src;

            Color32[] raw = srcTex.GetPixels32();
            if (raw == null || raw.Length != w * h) return src;

            var outPx = new Color32[raw.Length];
            bool checkInteriorMask = role == RvSpriteRole.Base;

            for (int unityY = 0; unityY < h; unityY++)
            {
                int py = (h - 1) - unityY;
                int rowStart = unityY * w;
                for (int px = 0; px < w; px++)
                {
                    int idx = rowStart + px;
                    Color32 c = raw[idx];
                    if (c.a < 16)
                    {
                        outPx[idx] = c;
                        continue;
                    }

                    if (checkInteriorMask && IsProtectedInteriorPixel(kind, facing, px, py))
                    {
                        outPx[idx] = c;
                        continue;
                    }

                    byte r = c.r;
                    byte g = c.g;
                    byte b = c.b;
                    float lum = (0.299f * r + 0.587f * g + 0.114f * b) / 255f;
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));
                    float sat = maxC > 0 ? (maxC - minC) / (float)maxC : 0f;

                    Color32 mapped = c;

                    if (role == RvSpriteRole.Awning)
                    {
                        if (lum >= 0.16f)
                        {
                            float t = (lum - 0.14f) / 0.50f;
                            mapped = TriLerp(theme.AwningDark, theme.AwningMain, theme.AwningLight, t);
                            mapped.a = c.a;
                        }
                    }
                    else if (kind == RvKind.LightCamper)
                    {
                        bool isDarkOutlineOrTire = lum < 0.25f;
                        bool isBlueGlass = b > r + 14 && b > g + 6 && sat > 0.18f;
                        bool isHeadlight = r > 235 && g > 210 && b < 170 && lum > 0.78f;
                        if (!isDarkOutlineOrTire && !isBlueGlass && !isHeadlight)
                        {
                            bool isStripe = role != RvSpriteRole.Roof &&
                                            r > b + 28 && r > g + 12 && sat > 0.28f && lum <= 0.65f;
                            if (isStripe)
                            {
                                float shade = Mathf.Clamp(0.55f + (lum - 0.17f) * 1.15f, 0.50f, 1.15f);
                                mapped = ScaleColor(theme.LightStripe, shade, c.a);
                            }
                            else
                            {
                                float t = role == RvSpriteRole.Roof
                                    ? (lum - 0.30f) / 0.56f
                                    : (lum - 0.26f) / 0.58f;
                                mapped = TriLerp(theme.LightBodyDark, theme.LightBodyMain, theme.LightBodyLight, t);
                                mapped.a = c.a;
                            }
                        }
                    }
                    else
                    {
                        bool isDarkOutlineOrSlot = lum < 0.145f;
                        bool isBlueGlass = b > r + 14 && sat > 0.18f;
                        bool isHeadlight = r > 220 && g > 200 && b < 190 && lum > 0.78f;
                        if (!isDarkOutlineOrSlot && !isBlueGlass && !isHeadlight)
                        {
                            bool isHazardOrTrim = r > b + 24 && r > 98 && sat > 0.26f;
                            if (isHazardOrTrim)
                            {
                                float shade = Mathf.Clamp(0.60f + lum * 0.70f, 0.55f, 1.15f);
                                mapped = ScaleColor(theme.HeavyHazard, shade, c.a);
                            }
                            else
                            {
                                float t = (lum - 0.15f) / 0.30f;
                                mapped = TriLerp(theme.HeavyArmorDark, theme.HeavyArmorMain, theme.HeavyArmorLight, t);
                                mapped.a = c.a;
                            }
                        }
                    }

                    outPx[idx] = mapped;
                }
            }

            var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outTex.hideFlags = HideFlags.HideAndDontSave;
            outTex.filterMode = FilterMode.Point;
            outTex.wrapMode = TextureWrapMode.Clamp;
            outTex.SetPixels32((Il2CppStructArray<Color32>)outPx);
            outTex.Apply(false, false);

            var outSp = Sprite.Create(outTex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), src.pixelsPerUnit);
            outSp.hideFlags = HideFlags.HideAndDontSave;
            return outSp;
        }

        internal static void GetRvBodyBoundsPx(RvKind kind, RvFacing facing, out int x0, out int y0, out int x1, out int y1)
        {
            if (kind == RvKind.LightCamper)
            {
                if (facing == RvFacing.North) { x0 = 16; y0 = 6; x1 = 96; y1 = 184; }
                else if (facing == RvFacing.South) { x0 = 16; y0 = 12; x1 = 96; y1 = 186; }
                else { x0 = 6; y0 = 8; x1 = 186; y1 = 86; }
                return;
            }
            if (facing == RvFacing.North || facing == RvFacing.South)
            {
                x0 = 13; y0 = 8; x1 = 147; y1 = 248;
            }
            else
            {
                x0 = 6; y0 = 12; x1 = 250; y1 = 126;
            }
        }

        internal static Sprite OverlayOfficialPaintLayer(
            Sprite baseOrThemeSprite,
            RvKind kind,
            RvFacing facing,
            RvSpriteRole role,
            Color32[] paintLayerPixels,
            int layerW,
            int layerH,
            RectInt snapBounds)
        {
            if (baseOrThemeSprite == null || baseOrThemeSprite.texture == null ||
                paintLayerPixels == null || layerW <= 0 || layerH <= 0 ||
                paintLayerPixels.Length < layerW * layerH ||
                snapBounds.width < 4 || snapBounds.height < 4)
            {
                return baseOrThemeSprite;
            }
            if (role == RvSpriteRole.Awning)
                return baseOrThemeSprite;

            var srcTex = baseOrThemeSprite.texture;
            int w = srcTex.width;
            int h = srcTex.height;
            if (w <= 0 || h <= 0) return baseOrThemeSprite;

            Color32[] raw = srcTex.GetPixels32();
            if (raw == null || raw.Length != w * h) return baseOrThemeSprite;

            var outPx = new Color32[raw.Length];
            bool checkInteriorMask = role == RvSpriteRole.Base;
            GetRvBodyBoundsPx(kind, facing, out int bx0, out int by0, out int bx1, out int by1);
            int spanX = Math.Max(1, bx1 - bx0);
            int spanY = Math.Max(1, by1 - by0);
            float frontWallAtten = role == RvSpriteRole.FrontWall ? 0.88f : 1.0f;

            for (int unityY = 0; unityY < h; unityY++)
            {
                int py = (h - 1) - unityY;
                int rowStart = unityY * w;
                for (int px = 0; px < w; px++)
                {
                    int idx = rowStart + px;
                    Color32 c = raw[idx];
                    if (c.a < 16)
                    {
                        outPx[idx] = c;
                        continue;
                    }
                    if (checkInteriorMask && IsProtectedInteriorPixel(kind, facing, px, py))
                    {
                        outPx[idx] = c;
                        continue;
                    }
                    if (px < bx0 || px > bx1 || py < by0 || py > by1)
                    {
                        outPx[idx] = c;
                        continue;
                    }

                    byte r = c.r;
                    byte g = c.g;
                    byte b = c.b;
                    float lum = (0.299f * r + 0.587f * g + 0.114f * b) / 255f;
                    int maxC = Math.Max(r, Math.Max(g, b));
                    int minC = Math.Min(r, Math.Min(g, b));
                    float sat = maxC > 0 ? (maxC - minC) / (float)maxC : 0f;

                    bool isDark = kind == RvKind.LightCamper ? (lum < 0.23f) : (lum < 0.135f);
                    bool isBlueGlass = b > r + 14 && sat > 0.18f;
                    bool isHeadlight = r > 225 && g > 205 && b < 185 && lum > 0.78f;
                    if (isDark || isBlueGlass || isHeadlight)
                    {
                        outPx[idx] = c;
                        continue;
                    }

                    float nx = Mathf.Clamp01((px - bx0) / (float)spanX);
                    float ny = Mathf.Clamp01((py - by0) / (float)spanY);

                    float uNose, vLeft;
                    if (facing == RvFacing.North)
                    {
                        uNose = 1f - ny;
                        vLeft = 1f - nx;
                    }
                    else if (facing == RvFacing.South)
                    {
                        uNose = ny;
                        vLeft = nx;
                    }
                    else
                    {
                        uNose = nx;
                        vLeft = 1f - ny;
                    }

                    int sx = Mathf.Clamp(snapBounds.x + Mathf.RoundToInt(uNose * (snapBounds.width - 1)), 0, layerW - 1);
                    int sy = Mathf.Clamp(snapBounds.y + Mathf.RoundToInt(vLeft * (snapBounds.height - 1)), 0, layerH - 1);
                    Color32 ov = paintLayerPixels[sy * layerW + sx];
                    if (ov.a <= 12)
                    {
                        outPx[idx] = c;
                        continue;
                    }

                    float a = (ov.a / 255f) * frontWallAtten;
                    float detail = Mathf.Clamp(0.84f + lum * 0.28f, 0.78f, 1.06f);
                    byte ovR = (byte)Mathf.Clamp(Mathf.RoundToInt(ov.r * detail), 0, 255);
                    byte ovG = (byte)Mathf.Clamp(Mathf.RoundToInt(ov.g * detail), 0, 255);
                    byte ovB = (byte)Mathf.Clamp(Mathf.RoundToInt(ov.b * detail), 0, 255);

                    byte fr = (byte)Mathf.Clamp(Mathf.RoundToInt(c.r + (ovR - c.r) * a), 0, 255);
                    byte fg = (byte)Mathf.Clamp(Mathf.RoundToInt(c.g + (ovG - c.g) * a), 0, 255);
                    byte fb = (byte)Mathf.Clamp(Mathf.RoundToInt(c.b + (ovB - c.b) * a), 0, 255);
                    outPx[idx] = new Color32(fr, fg, fb, c.a);
                }
            }

            var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outTex.hideFlags = HideFlags.HideAndDontSave;
            outTex.filterMode = FilterMode.Point;
            outTex.wrapMode = TextureWrapMode.Clamp;
            outTex.SetPixels32((Il2CppStructArray<Color32>)outPx);
            outTex.Apply(false, false);

            var outSp = Sprite.Create(outTex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), baseOrThemeSprite.pixelsPerUnit);
            outSp.hideFlags = HideFlags.HideAndDontSave;
            return outSp;
        }

        internal static void DisposeOwnedSpriteSet(RvDirectionalSpriteSet owned, RvDirectionalSpriteSet sharedRef)
        {
            if (owned == null) return;
            void DestroyIfNotShared(Sprite sp, Sprite refSp)
            {
                if (sp == null || sp == refSp) return;
                try
                {
                    var t = sp.texture;
                    UnityEngine.Object.Destroy(sp);
                    if (t != null && (refSp == null || t != refSp.texture))
                        UnityEngine.Object.Destroy(t);
                }
                catch { }
            }
            DestroyIfNotShared(owned.Base, sharedRef?.Base);
            DestroyIfNotShared(owned.FrontWall, sharedRef?.FrontWall);
            DestroyIfNotShared(owned.Roof, sharedRef?.Roof);
            DestroyIfNotShared(owned.DoorClosed, sharedRef?.DoorClosed);
            DestroyIfNotShared(owned.DoorOpen, sharedRef?.DoorOpen);
        }
    }
}
