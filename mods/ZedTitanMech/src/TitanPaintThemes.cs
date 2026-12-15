using System;
using UnityEngine;

namespace ZedTitanMech
{
    internal sealed class TitanPaintTheme
    {
        public string Id;
        public string DisplayName;
        public Color SwatchColor;
        public bool IsNativeLivery;
        public string NativeLiveryId;
        public Color32 ArmorMain;
        public Color32 ArmorTrim;
        public Color32 ArmorDark;
    }

    /// <summary>
    /// 《重装泰坦》10 套机甲底色主题与像素级智能重着色/图层合成管线。
    /// 支持在无独立 Mask 贴图时智能识别发光胸灯、能量管线、警示条纹与深黑机械结构缝。
    /// </summary>
    internal static class TitanPaintThemes
    {
        private static Color32 C32(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        private static Color CF(byte r, byte g, byte b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        internal static readonly TitanPaintTheme[] All =
        {
            new TitanPaintTheme
            {
                Id = "default",
                DisplayName = "原厂绿甲",
                SwatchColor = CF(82, 92, 68),
                IsNativeLivery = true,
                NativeLiveryId = "wasteland_olive",
                ArmorMain = C32(82, 92, 68),
                ArmorTrim = C32(154, 162, 134),
                ArmorDark = C32(46, 50, 42),
            },
            new TitanPaintTheme
            {
                Id = "obsidian_guard",
                DisplayName = "黑曜禁卫",
                SwatchColor = CF(46, 50, 58),
                IsNativeLivery = true,
                NativeLiveryId = "obsidian_guard",
                ArmorMain = C32(46, 50, 58),
                ArmorTrim = C32(182, 132, 46),
                ArmorDark = C32(26, 28, 34),
            },
            new TitanPaintTheme
            {
                Id = "sakura_milk",
                DisplayName = "樱花奶昔",
                SwatchColor = CF(244, 178, 198),
                ArmorMain = C32(244, 178, 198),
                ArmorTrim = C32(255, 240, 246),
                ArmorDark = C32(138, 92, 112),
            },
            new TitanPaintTheme
            {
                Id = "arctic_snow",
                DisplayName = "极地雪狐",
                SwatchColor = CF(232, 238, 246),
                ArmorMain = C32(228, 236, 244),
                ArmorTrim = C32(114, 184, 230),
                ArmorDark = C32(96, 112, 132),
            },
            new TitanPaintTheme
            {
                Id = "crimson_ace",
                DisplayName = "绯红王牌",
                SwatchColor = CF(202, 56, 62),
                ArmorMain = C32(202, 56, 62),
                ArmorTrim = C32(242, 224, 196),
                ArmorDark = C32(92, 30, 36),
            },
            new TitanPaintTheme
            {
                Id = "starlight_navy",
                DisplayName = "星夜深蓝",
                SwatchColor = CF(56, 88, 148),
                ArmorMain = C32(56, 88, 148),
                ArmorTrim = C32(206, 224, 248),
                ArmorDark = C32(28, 44, 78),
            },
            new TitanPaintTheme
            {
                Id = "sunset_amber",
                DisplayName = "落日重工",
                SwatchColor = CF(228, 132, 52),
                ArmorMain = C32(228, 132, 52),
                ArmorTrim = C32(248, 214, 142),
                ArmorDark = C32(116, 64, 34),
            },
            new TitanPaintTheme
            {
                Id = "mint_breeze",
                DisplayName = "薄荷海风",
                SwatchColor = CF(118, 212, 196),
                ArmorMain = C32(118, 212, 196),
                ArmorTrim = C32(228, 248, 242),
                ArmorDark = C32(52, 114, 108),
            },
            new TitanPaintTheme
            {
                Id = "lavender_dream",
                DisplayName = "薰衣草暮光",
                SwatchColor = CF(182, 154, 236),
                ArmorMain = C32(182, 154, 236),
                ArmorTrim = C32(238, 228, 254),
                ArmorDark = C32(84, 66, 126),
            },
            new TitanPaintTheme
            {
                Id = "gilded_iron",
                DisplayName = "鎏金泰坦",
                SwatchColor = CF(216, 176, 84),
                ArmorMain = C32(216, 176, 84),
                ArmorTrim = C32(248, 234, 170),
                ArmorDark = C32(94, 74, 38),
            },
        };

        internal static string NormalizeId(string raw)
        {
            if (string.IsNullOrEmpty(raw) || string.Equals(raw, "wasteland_olive", StringComparison.OrdinalIgnoreCase))
                return "default";
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, raw, StringComparison.OrdinalIgnoreCase))
                    return All[i].Id;
            }
            return "default";
        }

        internal static TitanPaintTheme GetById(string id)
        {
            string norm = NormalizeId(id);
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, norm, StringComparison.Ordinal))
                    return All[i];
            }
            return All[0];
        }

        internal static string GetDisplayName(string id)
        {
            var theme = GetById(id);
            switch (theme.Id)
            {
                case "default": return TitanL10n.L("原厂绿甲", "原廠綠甲", "Olive Factory");
                case "obsidian_guard": return TitanL10n.L("黑曜禁卫", "黑曜禁衛", "Obsidian Guard");
                case "sakura_milk": return TitanL10n.L("樱花奶昔", "櫻花奶昔", "Sakura Milk");
                case "arctic_snow": return TitanL10n.L("极地雪狐", "極地雪狐", "Arctic Fox");
                case "crimson_ace": return TitanL10n.L("绯红王牌", "緋紅王牌", "Crimson Ace");
                case "starlight_navy": return TitanL10n.L("星夜深蓝", "星夜深藍", "Starlight Navy");
                case "sunset_amber": return TitanL10n.L("落日重工", "落日重工", "Sunset Amber");
                case "mint_breeze": return TitanL10n.L("薄荷海风", "薄荷海風", "Mint Breeze");
                case "lavender_dream": return TitanL10n.L("薰衣草暮光", "薰衣草暮光", "Lavender Dusk");
                case "gilded_iron": return TitanL10n.L("鎏金泰坦", "鎏金泰坦", "Gilded Titan");
                default: return TitanL10n.L2(theme.DisplayName, theme.Id);
            }
        }

        internal static bool IsProtectedBrushPixel(Color32 pOff, Color32 pOn)
        {
            // 1. 胸灯发光区：开灯/关灯贴图差异明显
            int lampDiff = Math.Abs(pOn.r - pOff.r) + Math.Abs(pOn.g - pOff.g) + Math.Abs(pOn.b - pOff.b);
            if (lampDiff > 42) return true;

            int maxC = Math.Max(pOff.r, Math.Max(pOff.g, pOff.b));
            int minC = Math.Min(pOff.r, Math.Min(pOff.g, pOff.b));
            float sat = maxC > 0 ? (float)(maxC - minC) / maxC : 0f;

            // 2. 青蓝能量条 / 驾驶舱光学镜 / 能量管道
            if (pOff.b > pOff.r + 22 && pOff.b > pOff.g + 4 && sat > 0.24f) return true;

            // 3. 高饱和红灯 / 发射筒弹头 / 传感器红点
            if (pOff.r > pOff.g + 52 && pOff.r > pOff.b + 52 && pOff.r > 110) return true;

            // 4. 极深结构黑缝 / 炮管内膛
            float lum = (0.299f * pOff.r + 0.587f * pOff.g + 0.114f * pOff.b) / 255f;
            if (lum < 0.068f) return true;

            return false;
        }

        internal static bool IsThemeDetailPreservePixel(Color32 pOff, Color32 pOn)
        {
            if (IsProtectedBrushPixel(pOff, pOn)) return true;

            int maxC = Math.Max(pOff.r, Math.Max(pOff.g, pOff.b));
            int minC = Math.Min(pOff.r, Math.Min(pOff.g, pOff.b));
            float sat = maxC > 0 ? (float)(maxC - minC) / maxC : 0f;
            float lum = (0.299f * pOff.r + 0.587f * pOff.g + 0.114f * pOff.b) / 255f;

            // 保留工程黑黄警示条与深暗机械框架
            if (pOff.r > pOff.b + 42 && pOff.g > 64 && sat > 0.36f) return true;
            if (lum < 0.095f) return true;
            return false;
        }

        internal static void ComputeThemeBasePixels(
            Color32[] oliveOff,
            Color32[] oliveOn,
            Color32[] obsidianOff,
            Color32[] obsidianOn,
            string themeId,
            bool lampOn,
            Color32[] dstPixels)
        {
            if (dstPixels == null || dstPixels.Length == 0) return;

            string norm = NormalizeId(themeId);
            Color32[] srcOlive = lampOn ? (oliveOn ?? oliveOff) : (oliveOff ?? oliveOn);
            Color32[] srcObs = lampOn ? (obsidianOn ?? obsidianOff) : (obsidianOff ?? obsidianOn);

            if (string.Equals(norm, "default", StringComparison.Ordinal))
            {
                Color32[] s = srcOlive ?? srcObs;
                if (s != null && s.Length == dstPixels.Length) Array.Copy(s, dstPixels, dstPixels.Length);
                return;
            }
            if (string.Equals(norm, "obsidian_guard", StringComparison.Ordinal))
            {
                Color32[] s = srcObs ?? srcOlive;
                if (s != null && s.Length == dstPixels.Length) Array.Copy(s, dstPixels, dstPixels.Length);
                return;
            }

            Color32[] refOff = oliveOff ?? obsidianOff;
            Color32[] refOn = oliveOn ?? refOff;
            Color32[] refCur = lampOn ? (refOn ?? refOff) : refOff;
            if (refOff == null || refCur == null || refOff.Length != dstPixels.Length || refCur.Length != dstPixels.Length)
            {
                if (srcOlive != null && srcOlive.Length == dstPixels.Length) Array.Copy(srcOlive, dstPixels, dstPixels.Length);
                return;
            }

            var theme = GetById(norm);
            int total = dstPixels.Length;

            for (int i = 0; i < total; i++)
            {
                Color32 pOff = refOff[i];
                Color32 pOn = refOn[i];
                Color32 pCur = refCur[i];

                if (IsThemeDetailPreservePixel(pOff, pOn))
                {
                    dstPixels[i] = pCur;
                    continue;
                }

                int maxC = Math.Max(pOff.r, Math.Max(pOff.g, pOff.b));
                int minC = Math.Min(pOff.r, Math.Min(pOff.g, pOff.b));
                float sat = maxC > 0 ? (float)(maxC - minC) / maxC : 0f;
                float lum = (0.299f * pOff.r + 0.587f * pOff.g + 0.114f * pOff.b) / 255f;

                Color32 targetCol;
                float refNormLum;
                if (pOff.g >= pOff.r - 5 && pOff.g >= pOff.b + 4)
                {
                    // 原厂橄榄绿主装甲 -> 主题主甲色
                    targetCol = theme.ArmorMain;
                    refNormLum = 0.285f;
                }
                else if (lum >= 0.42f && sat < 0.24f)
                {
                    // 较亮中性灰/浅色涂装块 -> 主题装饰亮色
                    targetCol = theme.ArmorTrim;
                    refNormLum = 0.56f;
                }
                else if (sat < 0.16f && lum < 0.26f)
                {
                    // 机械关节/金属骨架 -> 主题深甲冷灰
                    targetCol = theme.ArmorDark;
                    refNormLum = 0.18f;
                }
                else
                {
                    // 过渡灰甲面 -> Dark 与 Main 平滑衔接
                    float t = Mathf.Clamp01((lum - 0.12f) / 0.24f);
                    targetCol = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Lerp(theme.ArmorDark.r, theme.ArmorMain.r, t)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(theme.ArmorDark.g, theme.ArmorMain.g, t)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(theme.ArmorDark.b, theme.ArmorMain.b, t)),
                        255);
                    refNormLum = 0.26f;
                }

                float rel = Mathf.Clamp(lum / Mathf.Max(0.10f, refNormLum), 0.38f, 1.32f);
                float lit = Mathf.Lerp(0.92f, rel, 0.72f);

                // 保留金属战损亮白倒角高光
                float wear = Mathf.Clamp01((lum - 0.58f) / 0.28f) * (1f - sat) * 0.45f;
                float invW = 1f - wear;

                float r = (targetCol.r * invW + 218f * wear) * lit;
                float g = (targetCol.g * invW + 224f * wear) * lit;
                float b = (targetCol.b * invW + 232f * wear) * lit;

                dstPixels[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(r), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(g), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(b), 0, 255),
                    255);
            }
        }

        internal static void CompositePartPixels(
            Color32[] baseThemePixels,
            Color32[] workingLayer,
            bool realisticShading,
            Color32[] dstPixels)
        {
            if (baseThemePixels == null || dstPixels == null || baseThemePixels.Length != dstPixels.Length)
                return;

            if (workingLayer == null || workingLayer.Length != dstPixels.Length)
            {
                Array.Copy(baseThemePixels, dstPixels, dstPixels.Length);
                return;
            }

            int total = dstPixels.Length;
            for (int i = 0; i < total; i++)
            {
                Color32 src = workingLayer[i];
                if (src.a == 0)
                {
                    dstPixels[i] = baseThemePixels[i];
                    continue;
                }

                Color32 bg = baseThemePixels[i];
                float pr = src.r;
                float pg = src.g;
                float pb = src.b;

                if (realisticShading)
                {
                    float baseLum = (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) / 255f;
                    float lit = Mathf.Clamp(baseLum / 0.34f, 0.46f, 1.24f);
                    float blendLit = 0.28f + 0.72f * lit;
                    pr *= blendLit;
                    pg *= blendLit;
                    pb *= blendLit;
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

        internal static void CompositePartPixelsRegion(
            Color32[] baseThemePixels,
            Color32[] workingLayer,
            bool realisticShading,
            Color32[] dstPixels,
            int width,
            int height,
            int minX,
            int minY,
            int maxX,
            int maxY)
        {
            if (baseThemePixels == null || dstPixels == null || baseThemePixels.Length != dstPixels.Length)
                return;
            if (width <= 0 || height <= 0 || baseThemePixels.Length != width * height)
                return;

            if (minX < 0) minX = 0;
            if (minY < 0) minY = 0;
            if (maxX >= width) maxX = width - 1;
            if (maxY >= height) maxY = height - 1;
            if (minX > maxX || minY > maxY) return;

            bool hasWork = workingLayer != null && workingLayer.Length == dstPixels.Length;
            if (!hasWork)
            {
                int rowW = maxX - minX + 1;
                for (int py = minY; py <= maxY; py++)
                {
                    int off = py * width + minX;
                    Array.Copy(baseThemePixels, off, dstPixels, off, rowW);
                }
                return;
            }

            const float lumFactor = (1f / 255f) / 0.34f;
            for (int py = minY; py <= maxY; py++)
            {
                int rowOff = py * width;
                for (int px = minX; px <= maxX; px++)
                {
                    int idx = rowOff + px;
                    Color32 src = workingLayer[idx];
                    if (src.a == 0)
                    {
                        dstPixels[idx] = baseThemePixels[idx];
                        continue;
                    }

                    Color32 bg = baseThemePixels[idx];
                    float pr = src.r;
                    float pg = src.g;
                    float pb = src.b;

                    if (realisticShading)
                    {
                        float lit = (0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b) * lumFactor;
                        if (lit < 0.46f) lit = 0.46f;
                        else if (lit > 1.24f) lit = 1.24f;
                        float blendLit = 0.28f + 0.72f * lit;
                        pr *= blendLit;
                        pg *= blendLit;
                        pb *= blendLit;
                    }

                    if (src.a == 255)
                    {
                        int rr = (int)(pr + 0.5f); if (rr < 0) rr = 0; else if (rr > 255) rr = 255;
                        int gg = (int)(pg + 0.5f); if (gg < 0) gg = 0; else if (gg > 255) gg = 255;
                        int bb = (int)(pb + 0.5f); if (bb < 0) bb = 0; else if (bb > 255) bb = 255;
                        dstPixels[idx] = new Color32((byte)rr, (byte)gg, (byte)bb, 255);
                    }
                    else
                    {
                        float a = src.a * (1f / 255f);
                        float invA = 1f - a;
                        int rr = (int)(bg.r * invA + pr * a + 0.5f); if (rr < 0) rr = 0; else if (rr > 255) rr = 255;
                        int gg = (int)(bg.g * invA + pg * a + 0.5f); if (gg < 0) gg = 0; else if (gg > 255) gg = 255;
                        int bb = (int)(bg.b * invA + pb * a + 0.5f); if (bb < 0) bb = 0; else if (bb > 255) bb = 255;
                        dstPixels[idx] = new Color32((byte)rr, (byte)gg, (byte)bb, 255);
                    }
                }
            }
        }

        internal static bool HasAnyVisiblePixels(Color32[] pixels)
        {
            if (pixels == null) return false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > 0) return true;
            }
            return false;
        }
    }
}
