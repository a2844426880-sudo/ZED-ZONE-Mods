using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ZedDevToolkit
{
    internal sealed class TeleportBookmark
    {
        public string Name = "";
        public float X;
        public float Y;
        public sbyte ZLevel;
    }

    internal sealed class SavedWorldPos
    {
        public float X;
        public float Y;
        public sbyte ZLevel;
    }

    internal static class DevCheatState
    {
        // 1. 状态与战斗开关
        public static bool GodMode;
        public static bool VehicleGodMode;
        public static bool LockVitals;
        public static bool InfiniteStamina;
        public static bool NoOverweight;
        public static float MoveSpeedMultiplier = 1.0f;
        public static bool StealthMode;
        public static bool OneHitKill;
        public static float DamageMultiplier = 1.0f;
        public static bool InfiniteAmmo;
        public static bool NoDurabilityLoss;

        // 2. 建造、制作、时间、天气、地图与载具
        public static bool FreeBuild;
        public static bool InstantBuild;
        public static bool InstantCraft;
        public static bool FreezeTime;
        public static bool LockClearWeather;
        public static bool RevealFullMap;
        public static bool LockVehicleResources;

        // 3. 大地图传送与实用设置（读取配置默认开启）
        public static bool EnableShiftClickMapTeleport = true;
        public static bool TeleportWithVehicle = true;
        public static bool TeleportAvoidWater = true;
        public static bool CloseMapAfterTeleport = true;
        public static bool ShowCornerBadge = true;
        public static bool RememberIslandReturnPos = true;

        // 4. 运行时保护与历史
        public static float TeleportGraceUntil = -10f;
        private static readonly List<SavedWorldPos> _tpHistory = new List<SavedWorldPos>(16);
        private static readonly List<TeleportBookmark> _bookmarks = new List<TeleportBookmark>(32);
        private static bool _bookmarksLoaded;

        // Toast 提示（供 UI 面板与右上角横幅共用）
        public static string ToastMessage = "";
        public static float ToastUntil = -10f;

        private static string BookmarkFilePath
        {
            get
            {
                try
                {
                    string cfgDir = BepInEx.Paths.ConfigPath;
                    if (!string.IsNullOrEmpty(cfgDir))
                    {
                        return Path.Combine(cfgDir, "ZedDevToolkit_Bookmarks.json");
                    }
                }
                catch { }
                return "";
            }
        }

        public static void SyncFromConfig()
        {
            EnableShiftClickMapTeleport = ZedDevToolkitPlugin.CfgEnableShiftClickTeleport == null || ZedDevToolkitPlugin.CfgEnableShiftClickTeleport.Value;
            TeleportWithVehicle = ZedDevToolkitPlugin.CfgTeleportWithVehicle == null || ZedDevToolkitPlugin.CfgTeleportWithVehicle.Value;
            TeleportAvoidWater = ZedDevToolkitPlugin.CfgTeleportAvoidWater == null || ZedDevToolkitPlugin.CfgTeleportAvoidWater.Value;
            CloseMapAfterTeleport = ZedDevToolkitPlugin.CfgCloseMapAfterTeleport == null || ZedDevToolkitPlugin.CfgCloseMapAfterTeleport.Value;
            ShowCornerBadge = ZedDevToolkitPlugin.CfgShowCornerBadge == null || ZedDevToolkitPlugin.CfgShowCornerBadge.Value;
            RememberIslandReturnPos = ZedDevToolkitPlugin.CfgRememberIslandReturnPos == null || ZedDevToolkitPlugin.CfgRememberIslandReturnPos.Value;
        }

        public static void Notify(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            ToastMessage = message;
            ToastUntil = Time.unscaledTime + 3.2f;
            ZedDevToolkitPlugin.LogInfo(message);
            try
            {
                // 调用静态安全通知入口，避免 UI 单例懒加载及可空颜色重载
                SystemNotificationPanel.ShowNotificationSafe(message, false);
            }
            catch { }
        }

        public static void ArmTeleportGrace(float seconds = 1.5f)
        {
            float t = Time.unscaledTime + seconds;
            if (t > TeleportGraceUntil) TeleportGraceUntil = t;
        }

        public static bool IsPlayerProtected(BasicCharacterController ch)
        {
            if (ch == null || !ch.isPlayer) return false;
            return GodMode || Time.unscaledTime < TeleportGraceUntil;
        }

        public static void RecordPreTeleportPosition(Vector3 pos, sbyte zLevel)
        {
            if (_tpHistory.Count >= 16) _tpHistory.RemoveAt(0);
            _tpHistory.Add(new SavedWorldPos { X = pos.x, Y = pos.y, ZLevel = zLevel });
        }

        public static int HistoryCount => _tpHistory.Count;

        public static bool TryPopPreTeleportPosition(out SavedWorldPos pos)
        {
            if (_tpHistory.Count > 0)
            {
                int last = _tpHistory.Count - 1;
                pos = _tpHistory[last];
                _tpHistory.RemoveAt(last);
                return true;
            }
            pos = null;
            return false;
        }

        public static string GetActiveCheatSummary()
        {
            var parts = new List<string>(8);
            if (GodMode) parts.Add("无敌");
            if (LockVitals) parts.Add("锁状态");
            if (InfiniteStamina) parts.Add("无限体力");
            if (NoOverweight) parts.Add("零负重");
            if (MoveSpeedMultiplier > 1.05f) parts.Add($"移速{MoveSpeedMultiplier:0.#}x");
            if (StealthMode) parts.Add("隐身");
            if (OneHitKill) parts.Add("一击必杀");
            else if (DamageMultiplier > 1.05f) parts.Add($"伤害{DamageMultiplier:0.#}x");
            if (InfiniteAmmo) parts.Add("无限弹药");
            if (NoDurabilityLoss) parts.Add("零耐久");
            if (FreeBuild) parts.Add("免费造");
            if (InstantBuild) parts.Add("秒建");
            if (InstantCraft) parts.Add("秒搓");
            if (FreezeTime) parts.Add("冻时间");
            if (LockClearWeather) parts.Add("锁晴");
            if (RevealFullMap) parts.Add("全图视野");
            if (VehicleGodMode) parts.Add("车无敌");
            if (LockVehicleResources) parts.Add("车锁油电");
            return parts.Count == 0 ? "未开启测试项" : string.Join(" | ", parts);
        }

        public static void DisableAllCheats()
        {
            GodMode = false;
            VehicleGodMode = false;
            LockVitals = false;
            InfiniteStamina = false;
            NoOverweight = false;
            MoveSpeedMultiplier = 1.0f;
            StealthMode = false;
            OneHitKill = false;
            DamageMultiplier = 1.0f;
            InfiniteAmmo = false;
            NoDurabilityLoss = false;
            FreeBuild = false;
            InstantBuild = false;
            InstantCraft = false;
            FreezeTime = false;
            LockClearWeather = false;
            LockVehicleResources = false;
            if (RevealFullMap)
            {
                DevBuildCraftWorldPatches.SetFullMapReveal(false);
            }
            try
            {
                if (GameController.instance != null)
                {
                    GameController.instance.SetTimeScale(1f);
                }
            }
            catch { }
            Notify("已一键关闭全部测试开挂开关并恢复 1.0x 时间流速");
        }

        public static List<TeleportBookmark> GetBookmarks()
        {
            if (!_bookmarksLoaded)
            {
                LoadBookmarks();
            }
            return _bookmarks;
        }

        public static void AddBookmark(string name, float x, float y, sbyte zLevel)
        {
            if (!_bookmarksLoaded) LoadBookmarks();
            string clean = string.IsNullOrWhiteSpace(name) ? $"标记点 ({x:F0},{y:F0})" : name.Trim();
            _bookmarks.Add(new TeleportBookmark { Name = clean, X = x, Y = y, ZLevel = zLevel });
            SaveBookmarks();
        }

        public static void RemoveBookmarkAt(int index)
        {
            if (!_bookmarksLoaded) LoadBookmarks();
            if (index >= 0 && index < _bookmarks.Count)
            {
                _bookmarks.RemoveAt(index);
                SaveBookmarks();
            }
        }

        private static void LoadBookmarks()
        {
            _bookmarksLoaded = true;
            _bookmarks.Clear();
            string path = BookmarkFilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string line = raw.Trim();
                    if (line == "[" || line == "]" || line == "{") continue;
                    // 简单行协议或 JSON 数组条目解析
                    if (line.StartsWith("{"))
                    {
                        string name = ExtractJsonString(line, "name");
                        float x = ExtractJsonFloat(line, "x", 0f);
                        float y = ExtractJsonFloat(line, "y", 0f);
                        sbyte z = (sbyte)Math.Clamp((int)ExtractJsonFloat(line, "z", 0f), -10, 10);
                        if (!string.IsNullOrEmpty(name))
                        {
                            _bookmarks.Add(new TeleportBookmark { Name = name, X = x, Y = y, ZLevel = z });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("读取传送书签失败: " + ex.Message);
            }
        }

        private static void SaveBookmarks()
        {
            string path = BookmarkFilePath;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var sb = new StringBuilder();
                sb.AppendLine("[");
                for (int i = 0; i < _bookmarks.Count; i++)
                {
                    var b = _bookmarks[i];
                    string esc = EscapeJson(b.Name);
                    string comma = (i + 1 < _bookmarks.Count) ? "," : "";
                    sb.AppendLine($"  {{\"name\":\"{esc}\",\"x\":{b.X.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"y\":{b.Y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"z\":{b.ZLevel}}}{comma}");
                }
                sb.AppendLine("]");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("保存传送书签失败: " + ex.Message);
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        private static string ExtractJsonString(string json, string key)
        {
            string pat = $"\"{key}\":\"";
            int idx = json.IndexOf(pat, StringComparison.Ordinal);
            if (idx < 0) return "";
            int start = idx + pat.Length;
            var sb = new StringBuilder();
            for (int i = start; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '\\' && i + 1 < json.Length)
                {
                    sb.Append(json[i + 1]);
                    i++;
                }
                else if (ch == '"')
                {
                    break;
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        private static float ExtractJsonFloat(string json, string key, float fallback)
        {
            string pat = $"\"{key}\":";
            int idx = json.IndexOf(pat, StringComparison.Ordinal);
            if (idx < 0) return fallback;
            int start = idx + pat.Length;
            int end = start;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-' || json[end] == '+' || json[end] == '.'))
            {
                end++;
            }
            if (end <= start) return fallback;
            string sub = json.Substring(start, end - start);
            if (float.TryParse(sub, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float val))
            {
                return val;
            }
            return fallback;
        }
    }
}
