using System;
using System.Text;
using UnityEngine;

namespace ZedRV
{
    internal static class RvL10n
    {
        private const string TradProbeChars = "繃藥醫劑紗縫鎮櫃攜溫彈槍輛護頭鐵電線廢塊魚雞鴨鵝豬蝦麵餅鹽體開關選儲終";
        private const string SimpProbeChars = "绷药医剂纱缝镇柜携温弹枪辆护头铁电线废块鱼鸡鸭鹅猪虾面饼盐";

        // 0 = Auto, 1 = zh-CN, 2 = zh-TW, 3 = English
        private static int _effectiveLang = 1;
        private static float _lastCheckAt = -100f;
        private static bool _initialized;

        internal static int EffectiveLang
        {
            get
            {
                if (!_initialized) RefreshAutoLanguageIfNeeded(force: true);
                return _effectiveLang;
            }
        }

        internal static bool IsEn => EffectiveLang == 3;
        internal static bool IsTw => EffectiveLang == 2;

        internal static string L(string zhCN, string zhTW, string en)
        {
            switch (EffectiveLang)
            {
                case 2: return zhTW ?? zhCN ?? en ?? "";
                case 3: return en ?? zhCN ?? zhTW ?? "";
                default: return zhCN ?? zhTW ?? en ?? "";
            }
        }

        internal static void ResetSession()
        {
            _initialized = false;
            _lastCheckAt = -100f;
        }

        internal static int GetConfiguredMode()
        {
            int m = ZedRVPlugin.CfgLanguageMode != null ? ZedRVPlugin.CfgLanguageMode.Value : 0;
            return (m >= 0 && m <= 3) ? m : 0;
        }

        internal static string GetBadgeButtonText()
        {
            switch (GetConfiguredMode())
            {
                case 1: return "语言: 简体";
                case 2: return "語言: 繁體";
                case 3: return "Lang: EN";
                default:
                    if (EffectiveLang == 2) return "語言: 自動";
                    if (EffectiveLang == 3) return "Lang: Auto";
                    return "语言: 自动";
            }
        }

        internal static void CycleLanguageMode()
        {
            int cur = GetConfiguredMode();
            int next = (cur + 1) % 4;
            if (ZedRVPlugin.CfgLanguageMode != null)
            {
                ZedRVPlugin.CfgLanguageMode.Value = next;
            }
            RefreshAutoLanguageIfNeeded(force: true);

            string toast = next switch
            {
                1 => "界面语言已切换为：简体中文",
                2 => "介面語言已切換為：繁體中文",
                3 => "UI Language switched to: English",
                _ => L("界面语言已切换为：跟随游戏自动识别", "介面語言已切換為：跟隨遊戲自動識別", "UI Language switched to: Auto-Detect"),
            };
            RvManager.ShowToast(toast, true);
        }

        internal static void RefreshAutoLanguageIfNeeded(bool force)
        {
            float interval = _initialized ? 8.0f : 1.2f;
            if (!force && Time.unscaledTime - _lastCheckAt < interval) return;
            _lastCheckAt = Time.unscaledTime;

            int cfg = GetConfiguredMode();
            int nextEff = (cfg >= 1 && cfg <= 3) ? cfg : DetectGameAutoLanguage();
            bool changed = !_initialized || nextEff != _effectiveLang;
            _effectiveLang = nextEff;
            _initialized = true;

            if (changed)
            {
                ApplyLanguageChangedSideEffects();
            }
        }

        private static int DetectGameAutoLanguage()
        {
            bool regCn = true;
            try { regCn = LanguageRegistry.IsCurrentChinese(); } catch { regCn = true; }

            string sample = "";
            try
            {
                var im = ItemManager.instance;
                if (im != null && im.itemAttrDic != null && im.itemAttrDic.Count > 0)
                {
                    int[] probeIds = { 221, 222, 249, 0, 204 };
                    var sb = new StringBuilder(64);
                    for (int i = 0; i < probeIds.Length; i++)
                    {
                        var a = im.GetItemAttrById(probeIds[i]);
                        if (a != null && !string.IsNullOrEmpty(a.ItemName))
                            sb.Append(a.ItemName).Append(' ');
                    }
                    sample = sb.ToString();
                }
            }
            catch { sample = ""; }

            if (!string.IsNullOrEmpty(sample))
            {
                for (int i = 0; i < sample.Length; i++)
                {
                    char ch = sample[i];
                    if ((ch >= '\u3040' && ch <= '\u30ff') || (ch >= '\uac00' && ch <= '\ud7af'))
                        return 3;
                }
                for (int i = 0; i < sample.Length; i++)
                {
                    if (TradProbeChars.IndexOf(sample[i]) >= 0)
                        return 2;
                }
                if (regCn) return 1;
                for (int i = 0; i < sample.Length; i++)
                {
                    if (SimpProbeChars.IndexOf(sample[i]) >= 0)
                        return 1;
                }
                return 3;
            }

            return regCn ? 1 : 3;
        }

        private static void ApplyLanguageChangedSideEffects()
        {
            try { RvCatalogAndAssets.RefreshRemoteLocalization(); } catch { }
            try { RvManager.RefreshAssemblyPadLocalization(); } catch { }
            try { RvBunkBedSystem.RefreshBunkLocalization(); } catch { }
            try { RvFurnitureSystem.RefreshAllFurnitureLocalization(); } catch { }
            try { RvVehicleAttachment.RefreshAllRvsLocalization(); } catch { }
        }
    }
}
