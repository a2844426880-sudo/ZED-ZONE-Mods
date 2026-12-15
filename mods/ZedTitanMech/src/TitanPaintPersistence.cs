using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    /// <summary>
    /// 《重装泰坦》3D 定制涂装图层与自导痛机贴纸持久化系统。
    /// </summary>
    internal static class TitanPaintPersistence
    {
        internal static string GeneratePaintUid()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        internal static string SanitizeSegment(string raw, string fallback = "item")
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            string res = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(res) ? fallback : res;
        }

        internal static string GetCustomPaintsRootDir()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedTitanMech", "custom_paints");
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        internal static string GetMechPaintDir(string paintUid, bool createIfMissing)
        {
            if (string.IsNullOrEmpty(paintUid)) return null;
            string dir = Path.Combine(GetCustomPaintsRootDir(), SanitizeSegment(paintUid, "titan"));
            if (createIfMissing)
            {
                try
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                }
                catch { }
            }
            return dir;
        }

        internal static string GetPartPaintFilePath(string paintUid, string partId, bool createDir)
        {
            string dir = GetMechPaintDir(paintUid, createDir);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(partId)) return null;
            return Path.Combine(dir, SanitizeSegment(partId, "part") + ".png");
        }

        internal static bool SavePartLayerPng(string paintUid, string partId, Color32[] pixels, int w, int h)
        {
            if (string.IsNullOrEmpty(paintUid) || string.IsNullOrEmpty(partId)) return false;

            if (!TitanPaintThemes.HasAnyVisiblePixels(pixels))
            {
                DeletePartLayerPng(paintUid, partId);
                return true;
            }

            if (pixels == null || w <= 0 || h <= 0 || pixels.Length != w * h)
                return false;

            Texture2D tex = null;
            try
            {
                string path = GetPartPaintFilePath(paintUid, partId, createDir: true);
                if (string.IsNullOrEmpty(path)) return false;
                string tmp = path + ".tmp";

                tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
                tex.Apply(false, false);

                var ilBytes = ImageConversion.EncodeToPNG(tex);
                if (ilBytes == null || ilBytes.Length == 0) return false;

                var managed = new byte[ilBytes.Length];
                for (int i = 0; i < managed.Length; i++) managed[i] = ilBytes[i];

                File.WriteAllBytes(tmp, managed);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning($"[ZedTitanMech] 保存机甲部件 3D 涂装 PNG 失败 ({partId}): {ex.Message}");
                return false;
            }
            finally
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        internal static bool LoadPartLayerPng(string paintUid, string partId, int expectedW, int expectedH, out Color32[] pixels)
        {
            pixels = null;
            if (string.IsNullOrEmpty(paintUid) || string.IsNullOrEmpty(partId) || expectedW <= 0 || expectedH <= 0)
                return false;

            Texture2D tex = null;
            try
            {
                string path = GetPartPaintFilePath(paintUid, partId, createDir: false);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

                byte[] bytes = File.ReadAllBytes(path);
                if (bytes == null || bytes.Length < 16) return false;

                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, (Il2CppStructArray<byte>)bytes, false))
                    return false;

                int tw = tex.width;
                int th = tex.height;
                if (tw <= 0 || th <= 0) return false;

                var ilPx = tex.GetPixels32();
                if (ilPx == null || ilPx.Length != tw * th) return false;

                if (tw == expectedW && th == expectedH)
                {
                    pixels = new Color32[ilPx.Length];
                    for (int i = 0; i < pixels.Length; i++) pixels[i] = ilPx[i];
                    return true;
                }

                // 尺寸不一致时双线性安全重采样
                pixels = new Color32[expectedW * expectedH];
                for (int y = 0; y < expectedH; y++)
                {
                    float v = (y + 0.5f) / expectedH * th - 0.5f;
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, th - 1);
                    int y1 = Mathf.Clamp(y0 + 1, 0, th - 1);
                    float fy = Mathf.Clamp01(v - y0);
                    for (int x = 0; x < expectedW; x++)
                    {
                        float u = (x + 0.5f) / expectedW * tw - 0.5f;
                        int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, tw - 1);
                        int x1 = Mathf.Clamp(x0 + 1, 0, tw - 1);
                        float fx = Mathf.Clamp01(u - x0);

                        Color32 c00 = ilPx[y0 * tw + x0];
                        Color32 c10 = ilPx[y0 * tw + x1];
                        Color32 c01 = ilPx[y1 * tw + x0];
                        Color32 c11 = ilPx[y1 * tw + x1];
                        pixels[y * expectedW + x] = new Color32(
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, fx), Mathf.Lerp(c01.r, c11.r, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, fx), Mathf.Lerp(c01.g, c11.g, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, fx), Mathf.Lerp(c01.b, c11.b, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, fx), Mathf.Lerp(c01.a, c11.a, fx), fy)));
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning($"[ZedTitanMech] 读取机甲部件 3D 涂装 PNG 失败 ({partId}): {ex.Message}");
                pixels = null;
                return false;
            }
            finally
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        internal static void DeletePartLayerPng(string paintUid, string partId)
        {
            try
            {
                string path = GetPartPaintFilePath(paintUid, partId, createDir: false);
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        internal static void DeleteAllLayersForUid(string paintUid)
        {
            if (string.IsNullOrEmpty(paintUid)) return;
            try
            {
                string dir = GetMechPaintDir(paintUid, createIfMissing: false);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch { }
        }

        internal static string GetDecalsDirectory()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedTitanMech", "decals");
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        internal static List<string> CollectAllCustomDecalPaths()
        {
            var result = new List<string>(32);
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void ScanDir(string dir)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                try
                {
                    var files = Directory.GetFiles(dir, "*.png");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    for (int i = files.Length - 1; i >= 0; i--)
                    {
                        string fname = Path.GetFileName(files[i]);
                        if (seenNames.Add(fname))
                            result.Add(files[i]);
                    }
                }
                catch { }
            }

            // 优先机甲专属目录，再兼扫 ZedRV 已有痛车贴纸目录，实现双端图片共享！
            ScanDir(GetDecalsDirectory());
            try
            {
                string rvDecalDir = Path.Combine(Application.persistentDataPath, "ZedRV", "decals");
                ScanDir(rvDecalDir);
            }
            catch { }

            return result;
        }
    }
}
