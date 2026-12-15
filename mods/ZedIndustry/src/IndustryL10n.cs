using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ZedIndustry
{
    /// <summary>
    /// 废土重工 (ZedIndustry) 三语自动识别与本地化系统 (zh-CN / zh-TW / English)。
    /// 参考 RvL10n 实战架构：优先读取 GameSettingsData / LanguageRegistry，并辅以原版物品库文本探针自动判定简/繁/英。
    /// </summary>
    internal static class IndustryL10n
    {
        private const string TradProbeChars = "繃藥醫劑紗縫鎮櫃攜溫彈槍輛護頭鐵電線廢塊魚雞鴨鵝豬蝦麵餅鹽體開關選儲終";
        private const string SimpProbeChars = "绷药医剂纱缝镇柜携温弹枪辆护头铁电线废块鱼鸡鸭鹅猪虾面饼盐";

        // 0 = Auto, 1 = zh-CN, 2 = zh-TW, 3 = English
        private static int _effectiveLang = 1;
        private static float _lastCheckAt = -100f;
        private static bool _initialized;

        private static readonly Dictionary<char, char> _sc2tc = BuildScToTcMap();

        private static Dictionary<char, char> BuildScToTcMap()
        {
            const string sc = "业东丝两严个临为义乌乐乔书买乱争于亏云亚产亲亿仅从仑仓仪们价众优伙会伞伟传伤伦伪体余佛作侠侦侧侨保信修俱倍倒候借值倾假偏做停健偶偷偿储傲像儿允元充兄先光克免兑党兰关兴养内兽军农冠冬冷准净凉凝几凡凤凭凯出击分切刑划列则刚创初删判别利刮到制刷刺刻剂前剑剧剩剪副割力功加务劣动助努劫励劲劳势勃勇勉勋勒勤勾包化北匹区医十千升午华协单卖南博占卡卫危即却卵卷厂厅历压厌厕原去参又及反发取受变叙口古只叫可台史右叶号司吃各合吉吊同名后吐向吓吗君吧听启吸吹呆呈告员周味呼命和咏响哈哎哟哭哲哺唐售唯唱商啊啥啦喂善喊喜喝喷喻嗅嘴器噪严四回因团园困固国图圆圈土圣在场坂均坎坐坑块坚坛坝坡坤坦坪垂型垒垢垛垦垫垮城域培基堂堆堕堡堪塑塔填境墙增墨壁压坏垄";
            const string tc = "業東絲兩嚴個臨為義烏樂喬書買亂爭於虧雲亞產親億僅從侖倉儀們價眾優伙會傘偉傳傷倫偽體餘佛作俠偵側僑保信修俱倍倒候借值傾假偏做停健偶偷償儲傲像兒允元充兄先光克免兌黨蘭關興養內獸軍農冠冬冷準淨涼凝幾凡鳳憑凱出擊分切刑劃列則剛創初刪判別利刮到制刷刺刻劑前劍劇剩剪副割力功加務劣動助努劫勵勁勞勢勃勇勉勳勒勤勾包化北匹區醫十千升午華協單賣南博占卡衛危即卻卵卷廠廳歷壓厭廁原去參又及反發取受變敘口古只叫可台史右葉號司吃各合吉吊同名後吐向嚇嗎君吧聽啟吸吹呆呈告員周味呼命和詠響哈哎喲哭哲哺唐售唯唱商啊啥啦餵善喊喜喝噴喻嗅嘴器噪嚴四回因團園困固國圖圓圈土聖在場坂均坎坐坑塊堅壇壩坡坤坦坪垂型壘垢垛墾墊垮城域培基堂堆墮堡堪塑塔填境牆增墨壁壓壞壟";
            const string sc2 = "矿铁钢铜铝铅锌钛钨铬硅铀炭硫硝盐胶树木林浆液酸碱药火电线网机炉压塔堆舱站泵井管网炮弹枪械甲芯板件齿轮轴杆阀带链锯镐激光雾喷雷管扳手罗盘雷达芯管槽槽位仓栏产进余燃料水储满开关启停电源负载欠压缓冲离线自动识别配方选优先补取拆收包退全额建未完成操作拆除无损扩展升级过载节能消音扩域模块插拔点空筛选放库存箱终端附近工具原晶圆橡胶芳纶无烟蚀刻催化生物突变组织甲壳神经导电菌群孢子冷光水培种子肥料堆肥产量倍半翻加速降速损耗噪音半径范围钻探取样岩芯矿床枯竭搬迁剩余总量主副群落";
            const string tc2 = "礦鐵鋼銅鋁鉛鋅鈦鎢鉻矽鈾炭硫硝鹽膠樹木林漿液酸鹼藥火電線網機爐壓塔堆艙站泵井管網砲彈槍械甲芯板件齒輪軸桿閥帶鏈鋸鎬雷射霧噴雷管扳手羅盤雷達芯管槽槽位倉欄產進餘燃料水儲滿開關啟停電源負載欠壓緩衝離線自動識別配方選優先補取拆收包退全額建未完成操作拆除無損擴展升級過載節能消音擴域模組插拔點空篩選放庫存箱終端附近工具原晶圓橡膠芳綸無煙蝕刻催化生物突變組織甲殼神經導電菌群孢子冷光水培種子肥料堆肥產量倍半翻加速降速損耗噪音半徑範圍鑽探取樣岩芯礦床枯竭搬遷剩餘總量主副群落";
            const string sc3 = "废土重工工业精密军工数控坊岸电坞房车供电输出入运行待机缺少已满请取出请先建造查看说明提示确定取消关闭页面翻页上一页下一页匹配检索清空批量份数领取掉落背包挂装集胶持续周期收集砍伐软化击穿振动冲击爆破精炼冶炼合炼锻造熔炼分馏裂解提纯再处理浓缩培育孵化压装装弹扫射护甲穿透耐久过热冷却";
            const string tc3 = "廢土重工工業精密軍工數控坊岸電塢房車供電輸出入運行待機缺少已滿請取出請先建造查看說明提示確定取消關閉頁面翻頁上一頁下一頁匹配檢索清空批量份數領取掉落背包掛裝集膠持續週期收集砍伐軟化擊穿振動衝擊爆破精煉冶煉合煉鍛造熔煉分餾裂解提純再處理濃縮培育孵化壓裝裝彈掃射護甲穿透耐久過熱冷卻";

            var map = new Dictionary<char, char>(512);
            void AddPair(string s, string t)
            {
                int n = Math.Min(s.Length, t.Length);
                for (int i = 0; i < n; i++)
                {
                    if (s[i] != t[i] && !map.ContainsKey(s[i]))
                        map[s[i]] = t[i];
                }
            }
            AddPair(sc, tc);
            AddPair(sc2, tc2);
            AddPair(sc3, tc3);
            map['里'] = '裡';
            map['面'] = '面';
            map['级'] = '級';
            map['阶'] = '階';
            map['种'] = '種';
            map['类'] = '類';
            map['组'] = '組';
            map['条'] = '條';
            map['项'] = '項';
            map['设'] = '設';
            map['备'] = '備';
            map['处'] = '處';
            map['理'] = '理';
            map['数'] = '數';
            map['量'] = '量';
            map['现'] = '現';
            map['实'] = '實';
            map['时'] = '時';
            map['间'] = '間';
            map['秒'] = '秒';
            map['钟'] = '鐘';
            map['状'] = '狀';
            map['态'] = '態';
            map['设'] = '設';
            map['置'] = '置';
            map['语'] = '語';
            map['言'] = '言';
            map['换'] = '換';
            map['切'] = '切';
            map['随'] = '隨';
            map['统'] = '統';
            map['系'] = '係';
            map['调'] = '調';
            map['整'] = '整';
            map['显'] = '顯';
            map['示'] = '示';
            map['隐'] = '隱';
            map['藏'] = '藏';
            map['锁'] = '鎖';
            map['定'] = '定';
            map['绑'] = '綁';
            map['连'] = '連';
            map['接'] = '接';
            map['通'] = '通';
            map['断'] = '斷';
            map['异'] = '異';
            map['常'] = '常';
            map['错'] = '錯';
            map['误'] = '誤';
            map['警'] = '警';
            map['报'] = '報';
            map['告'] = '告';
            map['请'] = '請';
            map['求'] = '求';
            map['响'] = '響';
            map['应'] = '應';
            map['试'] = '試';
            map['验'] = '驗';
            map['证'] = '證';
            map['存'] = '存';
            map['档'] = '檔';
            map['盘'] = '盤';
            map['保'] = '保';
            map['留'] = '留';
            map['遗'] = '遺';
            map['失'] = '失';
            map['重'] = '重';
            map['新'] = '新';
            map['载'] = '載';
            map['加'] = '加';
            map['速'] = '速';
            map['缓'] = '緩';
            map['冲'] = '衝';
            return map;
        }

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

        internal static string ToTraditionalIfNeeded(string zh)
        {
            if (string.IsNullOrEmpty(zh) || !IsTw) return zh ?? "";
            var sb = new StringBuilder(zh.Length);
            for (int i = 0; i < zh.Length; i++)
            {
                char ch = zh[i];
                sb.Append(_sc2tc.TryGetValue(ch, out char tc) ? tc : ch);
            }
            return sb.ToString();
        }

        internal static string L(string zhCN, string en)
        {
            if (IsEn) return en ?? zhCN ?? "";
            if (IsTw) return ToTraditionalIfNeeded(zhCN ?? "");
            return zhCN ?? en ?? "";
        }

        internal static string L(string zhCN, string zhTW, string en)
        {
            switch (EffectiveLang)
            {
                case 2: return zhTW ?? ToTraditionalIfNeeded(zhCN ?? "") ?? en ?? "";
                case 3: return en ?? zhCN ?? zhTW ?? "";
                default: return zhCN ?? zhTW ?? en ?? "";
            }
        }

        internal static string Pick(string zh, string en)
        {
            if (IsEn) return !string.IsNullOrEmpty(en) ? en : (zh ?? "");
            if (IsTw) return ToTraditionalIfNeeded(zh ?? en ?? "");
            return !string.IsNullOrEmpty(zh) ? zh : (en ?? "");
        }

        internal static void ResetSession()
        {
            _initialized = false;
            _lastCheckAt = -100f;
        }

        internal static int GetConfiguredMode()
        {
            int m = ZedIndustryPlugin.CfgLanguageMode != null ? ZedIndustryPlugin.CfgLanguageMode.Value : 0;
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
            if (ZedIndustryPlugin.CfgLanguageMode != null)
                ZedIndustryPlugin.CfgLanguageMode.Value = next;
            RefreshAutoLanguageIfNeeded(force: true);

            string toast = next switch
            {
                1 => "工业模组界面语言已切换为：简体中文",
                2 => "工業模組介面語言已切換為：繁體中文",
                3 => "ZedIndustry Language switched to: English",
                _ => L("工业模组界面语言已切换为：自动跟随游戏", "工業模組介面語言已切換為：跟隨遊戲自動識別", "ZedIndustry Language: Auto-Detect"),
            };
            ZedIndustryPlugin.ShowToast(toast, true);
        }

        internal static void RefreshAutoLanguageIfNeeded(bool force)
        {
            float interval = _initialized ? 6.0f : 1.0f;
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
            try { IndustryCatalog.RefreshLocaleStrings(); } catch { }
        }
    }
}
