using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    internal sealed class InteriorSurfaceEntry
    {
        public string Key = "";
        public string TitleCn = "";
        public string TitleTw = "";
        public string TitleEn = "";
        public bool IsFloor;
        public bool IsPreset;
        public bool IsDefault;
        public Texture2D Texture;

        public string GetTitle() => RvL10n.L(TitleCn, TitleTw, TitleEn);
    }

    /// <summary>
    /// 房车车厢内壁墙纸 &amp; 地板纸资产与本地自定义导图管理器（支持无缝平铺与持久化）。
    /// </summary>
    internal static class RvInteriorSurfaces
    {
        internal const float DEFAULT_WALL_TILE = 1.0f;
        internal const float DEFAULT_FLOOR_TILE = 2.0f;
        private const int PresetTexSize = 256;

        private static bool _loaded;
        private static readonly List<InteriorSurfaceEntry> _wallCatalog = new List<InteriorSurfaceEntry>(24);
        private static readonly List<InteriorSurfaceEntry> _floorCatalog = new List<InteriorSurfaceEntry>(24);

        internal static string NormalizeKey(string key) => (key ?? "").Trim();

        internal static float ClampTile(float tile, bool isFloor)
        {
            if (float.IsNaN(tile) || float.IsInfinity(tile) || tile <= 0.01f)
                return isFloor ? DEFAULT_FLOOR_TILE : DEFAULT_WALL_TILE;
            return Mathf.Clamp(tile, 0.5f, 6.0f);
        }

        internal static bool IsSyncablePresetOrDefault(string key)
        {
            string k = NormalizeKey(key);
            return string.IsNullOrEmpty(k) || k.StartsWith("preset:", StringComparison.Ordinal);
        }

        internal static string GetCustomSurfaceDiskPath(string key, bool isFloor)
        {
            string norm = NormalizeKey(key);
            if (!norm.StartsWith("file:", StringComparison.Ordinal)) return "";
            string fname = Path.GetFileName(norm.Substring(5));
            if (string.IsNullOrEmpty(fname)) return "";
            return Path.Combine(GetCacheDir(isFloor), fname);
        }

        internal static bool TryExtractNetHashFromKey(string key, out string hash8)
        {
            hash8 = "";
            string norm = NormalizeKey(key);
            if (!norm.StartsWith("file:net_", StringComparison.OrdinalIgnoreCase) ||
                !norm.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string raw = norm.Substring(9, norm.Length - 13);
            if (raw.Length != 8) return false;
            for (int i = 0; i < 8; i++)
            {
                char c = raw[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            hash8 = raw.ToLowerInvariant();
            return true;
        }

        internal static bool SaveRemoteCustomSurfaceBytes(string hash8, bool isFloor, byte[] rawBytes, out string resultKey)
        {
            resultKey = "";
            if (string.IsNullOrEmpty(hash8) || rawBytes == null || rawBytes.Length < 16) return false;

            var sb = new StringBuilder(8);
            for (int i = 0; i < hash8.Length && sb.Length < 8; i++)
            {
                char c = char.ToLowerInvariant(hash8[i]);
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))
                    sb.Append(c);
            }
            if (sb.Length != 8) return false;

            string cleanHash = sb.ToString();
            string fname = "net_" + cleanHash + ".png";
            resultKey = "file:" + fname;
            EnsureLoaded();

            var list = isFloor ? _floorCatalog : _wallCatalog;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Key, resultKey, StringComparison.Ordinal))
                    return true;
            }

            string diskPath = Path.Combine(GetCacheDir(isFloor), fname);
            if (File.Exists(diskPath) && ResolveTexture(resultKey, isFloor) != null)
                return true;

            if (!TryDecodeSurfaceBytes(rawBytes, out Texture2D tex))
                return false;

            try
            {
                var ilPng = ImageConversion.EncodeToPNG(tex);
                if (ilPng == null || ilPng.Length < 16)
                {
                    UnityEngine.Object.Destroy(tex);
                    return false;
                }
                var managedPng = new byte[ilPng.Length];
                for (int i = 0; i < managedPng.Length; i++) managedPng[i] = ilPng[i];

                string tmp = diskPath + ".tmp";
                File.WriteAllBytes(tmp, managedPng);
                File.Copy(tmp, diskPath, true);
                File.Delete(tmp);

                tex.name = $"ZedRV_Int_{(isFloor ? "Fl" : "Wl")}_{fname}";
                string short4 = cleanHash.Substring(0, 4).ToUpperInvariant();
                var entry = new InteriorSurfaceEntry
                {
                    Key = resultKey,
                    TitleCn = isFloor ? ("联机地板_" + short4) : ("联机墙纸_" + short4),
                    TitleTw = isFloor ? ("連線地板_" + short4) : ("連線壁紙_" + short4),
                    TitleEn = isFloor ? ("NetFloor_" + short4) : ("NetWall_" + short4),
                    IsFloor = isFloor,
                    IsPreset = false,
                    Texture = tex,
                };
                int insertIdx = list.Count > 0 && list[0].IsDefault ? 1 : 0;
                list.Insert(insertIdx, entry);
                return true;
            }
            catch
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                return false;
            }
        }

        internal static string GetSummaryLabel(string wallKey, string floorKey)
        {
            bool hasWall = !string.IsNullOrEmpty(NormalizeKey(wallKey));
            bool hasFloor = !string.IsNullOrEmpty(NormalizeKey(floorKey));
            if (!hasWall && !hasFloor) return "";
            if (hasWall && hasFloor)
                return RvL10n.L("含内饰墙纸+地板", "含內裝壁紙+地板", "Interior Wall + Floor");
            return hasWall
                ? RvL10n.L("含内饰墙纸", "含內裝壁紙", "Interior Wallpaper")
                : RvL10n.L("含内饰地板纸", "含內裝地板紙", "Interior Flooring");
        }

        internal static string GetCacheDir(bool isFloor)
        {
            string dir = Path.Combine(
                Application.persistentDataPath,
                "ZedRV",
                isFloor ? "interior_floor" : "interior_wall");
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            _wallCatalog.Clear();
            _floorCatalog.Clear();

            // 1. 原厂默认项（索引 0）
            _wallCatalog.Add(new InteriorSurfaceEntry
            {
                Key = "",
                TitleCn = "原厂默认壁面",
                TitleTw = "原廠預設壁面",
                TitleEn = "Factory Default",
                IsFloor = false,
                IsDefault = true,
                Texture = null,
            });
            _floorCatalog.Add(new InteriorSurfaceEntry
            {
                Key = "",
                TitleCn = "原厂默认木地板",
                TitleTw = "原廠預設木地板",
                TitleEn = "Factory Wood",
                IsFloor = true,
                IsDefault = true,
                Texture = null,
            });

            // 2. 扫描本地持久化的自定义壁纸与地板纸（按时间新->旧插在原厂之后）
            LoadCustomDiskEntries(isFloor: false, _wallCatalog);
            LoadCustomDiskEntries(isFloor: true, _floorCatalog);

            // 3. 7 款无缝墙纸预设
            AddWallPreset("preset:cream_wood", "奶油暖木护墙板", "奶油暖木護牆板", "Cream Wood", BuildCreamWoodWall());
            AddWallPreset("preset:nordic_tile", "北欧淡灰几何砖", "北歐淡灰幾何磚", "Nordic Tile", BuildNordicTileWall());
            AddWallPreset("preset:retro_plaid", "复古温馨格纹", "復古溫馨格紋", "Retro Plaid", BuildRetroPlaidWall());
            AddWallPreset("preset:sakura_stripe", "樱花奶油条纹", "櫻花奶油條紋", "Sakura Stripe", BuildSakuraStripeWall());
            AddWallPreset("preset:cafe_brick", "暖砖咖啡壁面", "暖磚咖啡壁面", "Cafe Brick", BuildCafeBrickWall());
            AddWallPreset("preset:steel_rivet", "工业拉丝铆钉钢", "工業拉絲鉚釘鋼", "Steel Rivet", BuildSteelRivetWall());
            AddWallPreset("preset:starry_navy", "静谧深蓝星空", "靜謐深藍星空", "Starry Navy", BuildStarryNavyWall());

            // 4. 7 款无缝地板纸预设
            AddFloorPreset("preset:honey_herringbone", "蜂蜜原木人字拼", "蜂蜜原木人字拼", "Honey Herringbone", BuildHoneyHerringboneFloor());
            AddFloorPreset("preset:walnut_plank", "胡桃深木长条板", "胡桃深木長條板", "Walnut Plank", BuildWalnutPlankFloor());
            AddFloorPreset("preset:retro_checker", "复古黑白棋盘格", "復古黑白棋盤格", "Retro Checker", BuildRetroCheckerFloor());
            AddFloorPreset("preset:cream_terrazzo", "奶油碎石水磨石", "奶油碎石水磨石", "Cream Terrazzo", BuildCreamTerrazzoFloor());
            AddFloorPreset("preset:marble_gray", "浅灰大理石方砖", "淺灰大理石方磚", "Gray Marble", BuildMarbleGrayFloor());
            AddFloorPreset("preset:tread_steel", "重工防滑花纹钢", "重工防滑花紋鋼", "Tread Steel", BuildTreadSteelFloor());
            AddFloorPreset("preset:warm_tatami", "暖棕编织榻榻米", "暖棕編織榻榻米", "Warm Tatami", BuildWarmTatamiFloor());
        }

        private static void AddWallPreset(string key, string cn, string tw, string en, Texture2D tex)
        {
            _wallCatalog.Add(new InteriorSurfaceEntry
            {
                Key = key,
                TitleCn = cn,
                TitleTw = tw,
                TitleEn = en,
                IsFloor = false,
                IsPreset = true,
                Texture = tex,
            });
        }

        private static void AddFloorPreset(string key, string cn, string tw, string en, Texture2D tex)
        {
            _floorCatalog.Add(new InteriorSurfaceEntry
            {
                Key = key,
                TitleCn = cn,
                TitleTw = tw,
                TitleEn = en,
                IsFloor = true,
                IsPreset = true,
                Texture = tex,
            });
        }

        private static void LoadCustomDiskEntries(bool isFloor, List<InteriorSurfaceEntry> target)
        {
            try
            {
                string dir = GetCacheDir(isFloor);
                if (!Directory.Exists(dir)) return;
                var files = Directory.GetFiles(dir, "*.png");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = files.Length - 1; i >= 0; i--)
                {
                    try
                    {
                        string filePath = files[i];
                        byte[] raw = File.ReadAllBytes(filePath);
                        if (!TryDecodeSurfaceBytes(raw, out Texture2D tex)) continue;
                        string fname = Path.GetFileName(filePath);
                        string friendly = StripTimestampSuffix(Path.GetFileNameWithoutExtension(filePath));
                        tex.name = $"ZedRV_Int_{(isFloor ? "Fl" : "Wl")}_{fname}";
                        target.Add(new InteriorSurfaceEntry
                        {
                            Key = "file:" + fname,
                            TitleCn = friendly,
                            TitleTw = friendly,
                            TitleEn = friendly,
                            IsFloor = isFloor,
                            IsPreset = false,
                            Texture = tex,
                        });
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static string StripTimestampSuffix(string stem)
        {
            if (string.IsNullOrEmpty(stem)) return "Custom";
            if (stem.Length > 12)
            {
                int idx = stem.Length - 12;
                if (stem[idx] == '_' && stem[idx + 5] == '_')
                {
                    bool digits = true;
                    for (int k = 1; k <= 4; k++) if (!char.IsDigit(stem[idx + k])) digits = false;
                    for (int k = 6; k <= 11; k++) if (!char.IsDigit(stem[idx + k])) digits = false;
                    if (digits && idx > 0) return stem.Substring(0, idx);
                }
            }
            return stem;
        }

        internal static List<InteriorSurfaceEntry> GetCatalog(bool isFloor)
        {
            EnsureLoaded();
            return isFloor ? _floorCatalog : _wallCatalog;
        }

        internal static InteriorSurfaceEntry FindEntry(string key, bool isFloor)
        {
            EnsureLoaded();
            string norm = NormalizeKey(key);
            var list = isFloor ? _floorCatalog : _wallCatalog;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Key, norm, StringComparison.Ordinal))
                    return list[i];
            }
            return list.Count > 0 ? list[0] : null;
        }

        internal static Texture2D ResolveTexture(string key, bool isFloor)
        {
            EnsureLoaded();
            string norm = NormalizeKey(key);
            if (string.IsNullOrEmpty(norm)) return null;

            var list = isFloor ? _floorCatalog : _wallCatalog;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Key, norm, StringComparison.Ordinal))
                    return list[i].Texture;
            }

            if (norm.StartsWith("file:", StringComparison.Ordinal))
            {
                string fname = Path.GetFileName(norm.Substring(5));
                if (!string.IsNullOrEmpty(fname))
                {
                    string diskPath = Path.Combine(GetCacheDir(isFloor), fname);
                    if (File.Exists(diskPath))
                    {
                        try
                        {
                            byte[] raw = File.ReadAllBytes(diskPath);
                            if (TryDecodeSurfaceBytes(raw, out Texture2D tex))
                            {
                                string friendly = StripTimestampSuffix(Path.GetFileNameWithoutExtension(fname));
                                tex.name = $"ZedRV_Int_{(isFloor ? "Fl" : "Wl")}_{fname}";
                                var entry = new InteriorSurfaceEntry
                                {
                                    Key = "file:" + fname,
                                    TitleCn = friendly,
                                    TitleTw = friendly,
                                    TitleEn = friendly,
                                    IsFloor = isFloor,
                                    Texture = tex,
                                };
                                int insertPos = list.Count > 0 && list[0].IsDefault ? 1 : 0;
                                list.Insert(insertPos, entry);
                                return tex;
                            }
                        }
                        catch { }
                    }
                }
            }

            return null;
        }

        internal static bool ImportCustomSurfaceFromDisk(string srcPath, bool isFloor, out InteriorSurfaceEntry added, out string errMsg)
        {
            added = null;
            errMsg = "";
            EnsureLoaded();

            try
            {
                if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath))
                {
                    errMsg = RvL10n.L("图片文件不存在或无法读取。", "圖片檔案不存在或無法讀取。", "Image file does not exist.");
                    return false;
                }

                byte[] raw = File.ReadAllBytes(srcPath);
                if (!TryDecodeSurfaceBytes(raw, out Texture2D tex))
                {
                    errMsg = RvL10n.L("图片解码失败，请确认是标准 PNG/JPG/BMP 格式！", "圖片解碼失敗，請確認是標準 PNG/JPG/BMP 格式！", "Failed to decode image (use PNG/JPG/BMP).");
                    return false;
                }

                string rawStem = Path.GetFileNameWithoutExtension(srcPath);
                string cleanStem = SanitizeStem(rawStem);
                string fileName = cleanStem + "_" + DateTime.Now.ToString("MMdd_HHmmss") + ".png";
                string dstPath = Path.Combine(GetCacheDir(isFloor), fileName);

                var ilPng = ImageConversion.EncodeToPNG(tex);
                if (ilPng == null || ilPng.Length < 16)
                {
                    UnityEngine.Object.Destroy(tex);
                    errMsg = RvL10n.L("保存自定义贴图缓存失败。", "儲存自訂貼圖快取失敗。", "Failed to encode cached PNG.");
                    return false;
                }
                var managedPng = new byte[ilPng.Length];
                for (int i = 0; i < managedPng.Length; i++) managedPng[i] = ilPng[i];
                File.WriteAllBytes(dstPath, managedPng);

                tex.name = $"ZedRV_Int_{(isFloor ? "Fl" : "Wl")}_{fileName}";
                string displayName = string.IsNullOrEmpty(rawStem) ? cleanStem : rawStem.Trim();
                added = new InteriorSurfaceEntry
                {
                    Key = "file:" + fileName,
                    TitleCn = displayName,
                    TitleTw = displayName,
                    TitleEn = displayName,
                    IsFloor = isFloor,
                    IsPreset = false,
                    Texture = tex,
                };

                var list = isFloor ? _floorCatalog : _wallCatalog;
                int insertIdx = list.Count > 0 && list[0].IsDefault ? 1 : 0;
                list.Insert(insertIdx, added);
                return true;
            }
            catch (Exception ex)
            {
                errMsg = ex.Message;
                return false;
            }
        }

        private static bool TryDecodeSurfaceBytes(byte[] raw, out Texture2D outTex)
        {
            outTex = null;
            if (raw == null || raw.Length < 16) return false;

            Texture2D tmp = null;
            try
            {
                tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tmp.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tmp, (Il2CppStructArray<byte>)raw, false))
                    return false;

                int srcW = tmp.width;
                int srcH = tmp.height;
                if (srcW <= 0 || srcH <= 0) return false;

                var ilSrc = tmp.GetPixels32();
                if (ilSrc == null || ilSrc.Length != srcW * srcH) return false;

                const int maxSide = 512;
                int dstW = srcW;
                int dstH = srcH;
                if (srcW > maxSide || srcH > maxSide)
                {
                    if (srcW >= srcH)
                    {
                        dstW = maxSide;
                        dstH = Mathf.Max(8, Mathf.RoundToInt(srcH * (maxSide / (float)srcW)));
                    }
                    else
                    {
                        dstH = maxSide;
                        dstW = Mathf.Max(8, Mathf.RoundToInt(srcW * (maxSide / (float)srcH)));
                    }
                }

                var dstPx = new Color32[dstW * dstH];
                if (dstW == srcW && dstH == srcH)
                {
                    for (int i = 0; i < dstPx.Length; i++)
                    {
                        Color32 c = ilSrc[i];
                        dstPx[i] = new Color32(c.r, c.g, c.b, 255);
                    }
                }
                else
                {
                    for (int y = 0; y < dstH; y++)
                    {
                        float fy = (y + 0.5f) / dstH * srcH - 0.5f;
                        int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, srcH - 1);
                        int y1 = Mathf.Min(y0 + 1, srcH - 1);
                        float ty = Mathf.Clamp01(fy - y0);
                        for (int x = 0; x < dstW; x++)
                        {
                            float fx = (x + 0.5f) / dstW * srcW - 0.5f;
                            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, srcW - 1);
                            int x1 = Mathf.Min(x0 + 1, srcW - 1);
                            float tx = Mathf.Clamp01(fx - x0);
                            Color32 c00 = ilSrc[y0 * srcW + x0];
                            Color32 c10 = ilSrc[y0 * srcW + x1];
                            Color32 c01 = ilSrc[y1 * srcW + x0];
                            Color32 c11 = ilSrc[y1 * srcW + x1];
                            dstPx[y * dstW + x] = new Color32(
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, tx), Mathf.Lerp(c01.r, c11.r, tx), ty)),
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, tx), Mathf.Lerp(c01.g, c11.g, tx), ty)),
                                (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, tx), Mathf.Lerp(c01.b, c11.b, tx), ty)),
                                255);
                        }
                    }
                }

                outTex = CreateRepeatingTex("ZedRV_CustomSurface", dstW, dstH, dstPx);
                return true;
            }
            catch
            {
                if (outTex != null) { UnityEngine.Object.Destroy(outTex); outTex = null; }
                return false;
            }
            finally
            {
                if (tmp != null) UnityEngine.Object.Destroy(tmp);
            }
        }

        private static string SanitizeStem(string s)
        {
            if (string.IsNullOrEmpty(s)) return "surface";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            string res = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(res) ? "surface" : (res.Length > 24 ? res.Substring(0, 24) : res);
        }

        internal static void Dispose()
        {
            for (int i = 0; i < _wallCatalog.Count; i++)
            {
                if (_wallCatalog[i]?.Texture != null) UnityEngine.Object.Destroy(_wallCatalog[i].Texture);
            }
            for (int i = 0; i < _floorCatalog.Count; i++)
            {
                if (_floorCatalog[i]?.Texture != null) UnityEngine.Object.Destroy(_floorCatalog[i].Texture);
            }
            _wallCatalog.Clear();
            _floorCatalog.Clear();
            _loaded = false;
        }

        // ---------------------------------------------------------------------
        // 程序化 256x256 零接缝高质感内置预设纹理生成器
        // ---------------------------------------------------------------------

        private static Texture2D CreateRepeatingTex(string name, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.name = name;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static float Hash01(int x, int y, int seed)
        {
            uint n = (uint)((x & 255) * 374761393 + (y & 255) * 668265263 + seed * 1442695041);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFu) / 65535f;
        }

        private static Color32 MakeC32(float r, float g, float b)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(r), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(g), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(b), 0, 255),
                255);
        }

        private static Texture2D BuildCreamWoodWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                bool lowerPanel = y < 92;
                bool chairRail = y >= 92 && y <= 98;
                bool chairRailHi = y == 97 || y == 98;
                for (int x = 0; x < n; x++)
                {
                    int slat = (x >> 5);
                    int lx = x & 31;
                    float r = 224f, g = 214f, b = 196f;
                    float grain = Mathf.Sin((y + slat * 19) * 0.14f + Mathf.Sin(x * 0.65f) * 2.1f) * 4f
                                + (Hash01(x >> 1, y >> 2, 11) - 0.5f) * 4f;
                    if (chairRail)
                    {
                        r = chairRailHi ? 236f : 190f;
                        g = chairRailHi ? 226f : 176f;
                        b = chairRailHi ? 208f : 154f;
                    }
                    else
                    {
                        if (lowerPanel)
                        {
                            r -= 14f; g -= 16f; b -= 20f;
                        }
                        if (lx <= 1)
                        {
                            r -= 24f; g -= 24f; b -= 22f;
                        }
                        else if (lx == 2)
                        {
                            r += 8f; g += 8f; b += 6f;
                        }
                        float alt = (slat % 2 == 0) ? 2f : -2f;
                        r += grain + alt; g += grain + alt; b += grain * 0.8f + alt;
                    }
                    px[y * n + x] = MakeC32(r, g, b);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_CreamWood", n, n, px);
        }

        private static Texture2D BuildNordicTileWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int row = y >> 5;
                int ly = y & 31;
                int shift = (row & 1) == 1 ? 32 : 0;
                for (int x = 0; x < n; x++)
                {
                    int sx = (x + shift) & 255;
                    int col = sx >> 6;
                    int lx = sx & 63;
                    bool grout = ly <= 1 || lx <= 1;
                    if (grout)
                    {
                        px[y * n + x] = MakeC32(166f, 172f, 178f);
                    }
                    else
                    {
                        float tint = (Hash01(col, row, 23) - 0.5f) * 14f;
                        float glaze = (ly / 31f - 0.5f) * 8f + (Hash01(x, y, 29) - 0.5f) * 3f;
                        px[y * n + x] = MakeC32(212f + tint + glaze, 216f + tint + glaze, 222f + tint + glaze);
                    }
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_NordicTile", n, n, px);
        }

        private static Texture2D BuildRetroPlaidWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int py = y & 63;
                for (int x = 0; x < n; x++)
                {
                    int pxx = x & 63;
                    float r = 216f, g = 202f, b = 176f;
                    bool bandX = pxx >= 8 && pxx < 22;
                    bool bandY = py >= 8 && py < 22;
                    bool thinX = pxx == 40 || pxx == 41 || pxx == 48;
                    bool thinY = py == 40 || py == 41 || py == 48;
                    if (bandX) { r = r * 0.72f + 172f * 0.28f; g = g * 0.72f + 114f * 0.28f; b = b * 0.72f + 72f * 0.28f; }
                    if (bandY) { r = r * 0.72f + 172f * 0.28f; g = g * 0.72f + 114f * 0.28f; b = b * 0.72f + 72f * 0.28f; }
                    if (thinX) { r -= 26f; g -= 16f; b -= 26f; }
                    if (thinY) { r -= 26f; g -= 16f; b -= 26f; }
                    float weave = (((x + y) & 1) == 0 ? 3f : -3f) + (Hash01(x, y, 37) - 0.5f) * 4f;
                    px[y * n + x] = MakeC32(r + weave, g + weave, b + weave);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_RetroPlaid", n, n, px);
        }

        private static Texture2D BuildSakuraStripeWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int lx = x & 31;
                    float r, g, b;
                    if (lx < 15)
                    {
                        r = 234f; g = 225f; b = 222f;
                    }
                    else if (lx == 15 || lx == 31)
                    {
                        r = 216f; g = 188f; b = 152f;
                    }
                    else
                    {
                        r = 228f; g = 186f; b = 198f;
                    }
                    float soft = Mathf.Sin(y * (Mathf.PI * 2f / 64f) + x * (Mathf.PI * 2f / 32f)) * 2.5f;
                    px[y * n + x] = MakeC32(r + soft, g + soft * 0.8f, b + soft);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_SakuraStripe", n, n, px);
        }

        private static Texture2D BuildCafeBrickWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int row = y >> 4;
                int ly = y & 15;
                int shift = (row & 1) == 1 ? 24 : 0;
                for (int x = 0; x < n; x++)
                {
                    int sx = (x + shift) % 48;
                    int col = ((x + shift) & 255) / 48;
                    bool mortar = ly <= 1 || sx <= 1;
                    if (mortar)
                    {
                        float mn = (Hash01(x, y, 41) - 0.5f) * 8f;
                        px[y * n + x] = MakeC32(184f + mn, 176f + mn, 166f + mn);
                    }
                    else
                    {
                        float h = Hash01(col, row, 43);
                        float rough = (Hash01(x, y, 47) - 0.5f) * 14f;
                        float br = Mathf.Lerp(150f, 182f, h) + rough;
                        float bg = Mathf.Lerp(84f, 108f, h) + rough * 0.7f;
                        float bb = Mathf.Lerp(64f, 82f, h) + rough * 0.5f;
                        px[y * n + x] = MakeC32(br, bg, bb);
                    }
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_CafeBrick", n, n, px);
        }

        private static Texture2D BuildSteelRivetWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int ly = y & 127;
                for (int x = 0; x < n; x++)
                {
                    int lx = x & 127;
                    float brush = (Hash01(x >> 2, y, 53) - 0.5f) * 9f;
                    float r = 128f + brush, g = 136f + brush, b = 146f + brush;

                    if (lx <= 1 || ly <= 1)
                    {
                        r -= 36f; g -= 38f; b -= 40f;
                    }
                    else if (lx == 2 || ly == 126)
                    {
                        r += 16f; g += 16f; b += 18f;
                    }

                    int dx = Mathf.Min(Mathf.Abs(lx - 10), Mathf.Abs(lx - 118));
                    int dy = Mathf.Min(Mathf.Abs(ly - 10), Mathf.Abs(ly - 118));
                    int d2 = dx * dx + dy * dy;
                    if (d2 <= 9)
                    {
                        if (d2 <= 4) { r = 166f; g = 174f; b = 184f; }
                        else { r = 82f; g = 88f; b = 96f; }
                    }
                    px[y * n + x] = MakeC32(r, g, b);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_SteelRivet", n, n, px);
        }

        private static Texture2D BuildStarryNavyWall()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                float ny = y / (float)n;
                float grad = Mathf.Cos(ny * Mathf.PI * 2f) * 8f;
                for (int x = 0; x < n; x++)
                {
                    float nx = x / (float)n;
                    float nebula = Mathf.Sin(nx * Mathf.PI * 2f + ny * Mathf.PI * 2f) * 6f
                                 + Mathf.Cos(nx * Mathf.PI * 4f - ny * Mathf.PI * 2f) * 4f;
                    px[y * n + x] = MakeC32(32f + nebula * 0.7f, 46f + grad + nebula, 78f + grad + nebula * 1.2f);
                }
            }
            // 确定性无缝散点星空
            for (int s = 0; s < 96; s++)
            {
                int sx = Mathf.FloorToInt(Hash01(s, 1, 71) * n) & 255;
                int sy = Mathf.FloorToInt(Hash01(s, 2, 73) * n) & 255;
                bool gold = (s % 3) != 0;
                Color32 core = gold ? MakeC32(252f, 232f, 168f) : MakeC32(224f, 238f, 255f);
                Color32 halo = gold ? MakeC32(124f, 118f, 112f) : MakeC32(106f, 126f, 158f);
                px[sy * n + sx] = core;
                if (s % 4 == 0)
                {
                    int lx = (sx - 1 + n) & 255, rx = (sx + 1) & 255;
                    int dy = (sy - 1 + n) & 255, uy = (sy + 1) & 255;
                    px[sy * n + lx] = halo;
                    px[sy * n + rx] = halo;
                    px[dy * n + sx] = halo;
                    px[uy * n + sx] = halo;
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_StarryNavy", n, n, px);
        }

        private static Texture2D BuildHoneyHerringboneFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int col = x >> 5;
                    int lx = x & 31;
                    bool flip = (col & 1) == 1;
                    int u = flip ? y + (31 - lx) : y + lx;
                    int plank = u >> 5;
                    int lu = u & 31;
                    bool seam = lx == 0 || lu == 0;
                    float h = Hash01(col, plank & 255, 81);
                    float grain = Mathf.Sin((flip ? lx : 31 - lx) * 0.45f + h * 12f) * 5f
                                + (Hash01(x, y, 83) - 0.5f) * 4f;
                    float r = Mathf.Lerp(172f, 200f, h) + grain;
                    float g = Mathf.Lerp(124f, 148f, h) + grain * 0.8f;
                    float b = Mathf.Lerp(74f, 94f, h) + grain * 0.6f;
                    if (seam) { r -= 38f; g -= 32f; b -= 24f; }
                    px[y * n + x] = MakeC32(r, g, b);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_HoneyHerringbone", n, n, px);
        }

        private static Texture2D BuildWalnutPlankFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int plankRow = y >> 5;
                int ly = y & 31;
                int shift = (plankRow * 96) & 255;
                for (int x = 0; x < n; x++)
                {
                    int sx = (x + shift) & 255;
                    int plankCol = sx >> 7;
                    int lx = sx & 127;
                    bool seam = ly == 0 || lx == 0;
                    float h = Hash01(plankCol, plankRow, 91);
                    float grain = Mathf.Sin(y * 0.55f + Mathf.Sin(sx * 0.098f) * 3.5f + h * 10f) * 6f
                                + (Hash01(x, y, 97) - 0.5f) * 5f;
                    float r = Mathf.Lerp(98f, 126f, h) + grain;
                    float g = Mathf.Lerp(70f, 92f, h) + grain * 0.75f;
                    float b = Mathf.Lerp(48f, 64f, h) + grain * 0.55f;
                    if (seam) { r -= 28f; g -= 22f; b -= 16f; }
                    px[y * n + x] = MakeC32(r, g, b);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_WalnutPlank", n, n, px);
        }

        private static Texture2D BuildRetroCheckerFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int cy = y >> 6;
                int ly = y & 63;
                for (int x = 0; x < n; x++)
                {
                    int cx = x >> 6;
                    int lx = x & 63;
                    bool white = ((cx + cy) & 1) == 0;
                    bool grout = lx == 0 || ly == 0;
                    float grit = (Hash01(x, y, 101) - 0.5f) * 6f;
                    if (grout)
                    {
                        px[y * n + x] = MakeC32(118f, 120f, 124f);
                    }
                    else if (white)
                    {
                        px[y * n + x] = MakeC32(216f + grit, 212f + grit, 204f + grit);
                    }
                    else
                    {
                        px[y * n + x] = MakeC32(54f + grit, 58f + grit, 64f + grit);
                    }
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_RetroChecker", n, n, px);
        }

        private static Texture2D BuildCreamTerrazzoFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float grain = (Hash01(x, y, 109) - 0.5f) * 8f;
                    px[y * n + x] = MakeC32(214f + grain, 208f + grain, 198f + grain);
                }
            }

            Color32[] chips =
            {
                MakeC32(158f, 114f, 82f),
                MakeC32(106f, 128f, 112f),
                MakeC32(86f,  90f,  98f),
                MakeC32(188f, 152f, 94f),
            };

            for (int i = 0; i < 340; i++)
            {
                int cx = Mathf.FloorToInt(Hash01(i, 1, 113) * n) & 255;
                int cy = Mathf.FloorToInt(Hash01(i, 2, 127) * n) & 255;
                int rad = 2 + (i % 3);
                Color32 col = chips[i & 3];
                for (int dy = -rad; dy <= rad; dy++)
                {
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (dx * dx + dy * dy > rad * rad + (i % 2)) continue;
                        int xx = (cx + dx + n) & 255;
                        int yy = (cy + dy + n) & 255;
                        px[yy * n + xx] = col;
                    }
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_CreamTerrazzo", n, n, px);
        }

        private static Texture2D BuildMarbleGrayFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            float k2 = Mathf.PI * 2f / n;
            for (int y = 0; y < n; y++)
            {
                int ly = y & 127;
                for (int x = 0; x < n; x++)
                {
                    int lx = x & 127;
                    float fx = x * k2;
                    float fy = y * k2;
                    float swirl = Mathf.Sin(fx * 2f + fy * 3f + Mathf.Sin(fx * 4f - fy * 2f) * 1.4f);
                    float vein = Mathf.Clamp01(1f - Mathf.Abs(swirl) * 4.5f);
                    float baseL = 194f + Mathf.Cos(fx - fy * 2f) * 8f - vein * 42f + (Hash01(x, y, 131) - 0.5f) * 4f;
                    float r = baseL, g = baseL + 3f, b = baseL + 8f;
                    if (lx == 0 || ly == 0) { r -= 32f; g -= 32f; b -= 30f; }
                    px[y * n + x] = MakeC32(r, g, b);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_MarbleGray", n, n, px);
        }

        private static Texture2D BuildTreadSteelFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int cellX = x >> 5;
                    int cellY = y >> 5;
                    int lx = (x & 31) - 16;
                    int ly = (y & 31) - 16;
                    bool horiz = ((cellX + cellY) & 1) == 0;
                    int u = horiz ? lx : ly;
                    int v = horiz ? ly : lx;
                    float d = Mathf.Abs(u) / 10f + Mathf.Abs(v) / 3.2f;
                    float r = 74f, g = 80f, b = 88f;
                    float grit = (Hash01(x, y, 139) - 0.5f) * 6f;
                    if (d <= 1.0f)
                    {
                        float hi = (u + v) > 0 ? 44f : 16f;
                        r += hi; g += hi + 2f; b += hi + 4f;
                    }
                    else if (d <= 1.25f)
                    {
                        r -= 16f; g -= 16f; b -= 16f;
                    }
                    px[y * n + x] = MakeC32(r + grit, g + grit, b + grit);
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_TreadSteel", n, n, px);
        }

        private static Texture2D BuildWarmTatamiFloor()
        {
            int n = PresetTexSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int lx = x & 127;
                    bool border = lx < 7 || lx >= 121 || y < 2 || y >= 254;
                    if (border)
                    {
                        float pat = (((x + y) & 3) == 0) ? 10f : 0f;
                        px[y * n + x] = MakeC32(72f + pat, 54f + pat, 40f + pat);
                    }
                    else
                    {
                        float reed = Mathf.Sin(y * 1.57f) * 6f + (Hash01(x >> 2, y, 149) - 0.5f) * 7f;
                        px[y * n + x] = MakeC32(192f + reed, 174f + reed * 0.9f, 126f + reed * 0.7f);
                    }
                }
            }
            return CreateRepeatingTex("ZedRV_Preset_WarmTatami", n, n, px);
        }
    }
}
