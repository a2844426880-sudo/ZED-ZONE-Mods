using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ZedTitanMech
{
    internal enum TitanLang
    {
        ZhCn = 0,
        ZhTw = 1,
        En = 2,
    }

    /// <summary>
    /// 《重装泰坦机甲》简中 / 繁中 / 英文三语本地化与动态刷新核心系统。
    /// 支持自动探测游戏语言，也支持在龙门架 / 3D 涂装工坊界面一键手动切换并持久化到配置。
    /// </summary>
    internal static class TitanL10n
    {
        private static float _nextAutoProbeAt = -1f;
        private static string _lastDetectedAutoLangTag = "";

        internal static TitanLang EffectiveLang { get; private set; } = TitanLang.ZhCn;
        internal static bool IsEnglish => EffectiveLang == TitanLang.En;
        internal static bool IsTraditionalChinese => EffectiveLang == TitanLang.ZhTw;
        internal static bool IsSimplifiedChinese => EffectiveLang == TitanLang.ZhCn;

        private static readonly string[] TradProbeChars =
        {
            "鐵", "鋁", "鋼", "銅", "塑膠", "電", "彈", "機", "車", "裝",
            "維", "修", "錘", "輪", "發", "門", "燈", "槍", "砲", "艙", "塗"
        };

        private static readonly string[] SimpProbeChars =
        {
            "铁", "铝", "钢", "铜", "塑料", "电", "弹", "机", "车", "装",
            "维", "锤", "轮", "发", "门", "灯", "枪", "炮", "舱", "涂"
        };

        private static readonly Dictionary<char, char> ScToTcMap = BuildScToTcMap();
        private static readonly Dictionary<string, string> PhraseTwOverrides = BuildPhraseTwOverrides();
        private static readonly Dictionary<string, string> ExactToastMapEn = BuildExactToastMapEn();

        private static Dictionary<char, char> BuildScToTcMap()
        {
            const string sc =
                "万与专东丝两严丧个丰临为丽举么义乌乐乔习乡书买乱争于亏云亚产亲亵亿仅从仑仓仪们件价任仿企伊伍伏伐休众优伙会伞伟传伤伦伪伯估伴伸似但位低住体何余佛作你佣佩佳使例供依侠侣侦侧侨保信俩修俯俱倍倒候借倦值倾假伟偏做停健偷偿储傲傻像儿允充光克免兑入全两八公六关兴养兼兽内冈再冒写军农冠冬冰冲决况冻净准凉减凑凝几凡凤凭凯出击凿分切划列刘则刚创初删判别利刮到制刷券刹刺刻剂削前剑剔剖刚剥剧剩剪副割力劝办功加务劣动助努劫励劲劳势勇勉勋勤匀包化北医区十千升午华协单卖南博占卡卢卫却卷厂历厉压厌厕原去参又发变叙古另只叫召可台史右叶号司吃各合吉吊同后向吓吗君吟否吧含听启吸吹呆告呐员呛呜呢周味呵呼命和咱品哄响哑哥哨哪哭哮哲唤售唯唱商啊啥啦喂善喊喜喝喧喷喻单嘉嘴器喷严四回因团园困围固国图圆圈在场坏坐坚坛坝坟坠坡坦坪垂型垒垢垛垫垮埃埋城域培基堂堆堕堡堪塑塔涂塘塞填尘境墙增墨墩壁压壮声壳处备复夏多够梦大天太夫央失头奇奈奉奋奔套奖奥女好如妄妇妈妖妙妥妨妹妻始姐姑姓威娇娘娜婚妇婴子孔字存孙学孩宁宅宇守安安完宗官定宜宝实审客宣室宫害宵家容宽宾宿寂寄密富寒察寡寝实对寻导寿将尊小少尔尘尚尝尤就尺尼尽局层居屈屋屏展属山岁岂岗岛岩岭岳岸峡峰峻崇崩川州巡工左巧巨差己已巴币市布师希帐帕帖帝带席帮常帽幅幕干平年并幸幼广庄庆庇床序库应底店庙府庞废度座庭康庸廉廊延建开异弃弄式引张弥弦弯弱弹强归当录形彩影彻彼往征径待很律后徒得御复微德心必忆忌忍志忘忙忠忧快念忽怀态怒怕思急怨怪总恋恐恒恢恤恨恩息恰恶恳恶情惊惜惠恶惨想愁愈愉意愚爱感愧慈态慌慎愿慕慢慧慰庆忧宪应怀悬恋惩成我戒战截戴户房所扁扇手才扎扑扒打扔托扛扣执扩扫扬扭扮扯扰扶批找承技抄把抑抓投抗折抚抛抢护报担拆拉拌拍拐拒拔拖拘招拜拟拥拦拧拨择括拾拿持挂指按挑挖挨挪挫振挺挽捂捅捆捉捍捎捏捐捕捞损捡换据捷掉掌排挂掠采探接控推掩措提插握援搓搅搏搜搞搬搭携摄摆摇摔摘摸撑撒撕撞撤撩撬播撮撰扑撵撼擂操擎擦支改攻放政故效敌敏救教敛散敬数整敲文斋斑斗料斜斤断斯新方施旁旅旋族旗无既日早时旺昆昌明昏易星映春昨昭是显晃晋晒晓晕晚暂暑暖暗暮暴曲更书曹曼曾替最月有服朗望朝期木未末本术朱朵机杀杂权杆李材村杖杜束条来杨杭杯杰松板极构枪枫枯架柏某染柔柜查柱柳标栈栏树校样核根格格栽桂桃框案桌档桥桦桩桶梁梅梦梯械检棉棋棍棒棕棚森棱棵植检椭楼概槛模槽标模横樱橡橱机欢欣欧欲欺款歇歉歌止正此步武歧齿岁历归死残殖殴毁毅母每毒比毛毫毕毡民气氧氨水永求汇汉汗汝江池汤汪汹汽沃沉没沧沫浅法泛泡波泣泥注泪泰泳泽洁洋洒洗洛洞津洪洲活洽派流浅测济浑浓浙浦浩浪浮浴海浸消涉涌涂消涉液涵淋淑淘淡淤净淫深混添清渊渐渔渗渡渣温测港游渺浑凑湖湘汤源溜溪滋滑满滥滨滩滴漂漏演漠漫渍涨渐浆泼洁潜润潮溃澄澈泼洁潜浊浓济湿济瀑濒灌火灭灯灰灵灶灿炉炎炒炕炫炮炸点炼烂烈烤烦烧热焦焰然煎煤照煮熄熊熏熔燃爆爪爬爱爵父爷爸爽片版牌牙牛牢牧物牲牵特牺犬犯状犹狂狐狗狠狡独狭狮狱狼猎猛猜猫献猴犹玄率玉王玩环现玻珊珍珠班球理琉琐琢琳琴琼瑞瑟瑰瑶璃瓜瓦瓶瓷甜生产用甩田由电男画畅界留略番画异疏疑疗疯疫疮疤疹疼疾症痕痛痢痛痴痹瘟瘤瘦瘫瘾癫白百的皂的皇皮皱盆盈益监盒盖盗盘盛盟目盲直相盾省眉看真眠眼着睁睡督瞄瞬瞳矛矫矢知短石矿码砂砍研砖破砸砾础硅硕硬确碎碗碟碑碗碧碰碱碳磁磨磷示礼社祖祝神祥票祭禁禅福祸离禽禾秀私秋种科秒秘租秤秦秧秩积称移稀税程稳稻稿谷穷究空穿突窄窗窑窝立竞竟章童端竹笑笔笛符第笼等筋筑筒答策筛筹签简算管箱箭篇篮篱篷类粉粒粗粘粥精糊糕糖糟糠系紊素索紧紫累繁纠红纤约级纪纬纯纱纲纳纵纷纸纹纺纽线练组绅细织终绊经结绕绘给络绝统继绩续维绵绷绸综绿缀缅缓编缘缠缩缴网罗罚罢罩罪置署羊美羞群义羽翁翅翔翘翠翻翼耀老考者而耍耐耕耗耳耸耻耽职联聘聚聪声肉肚肥肩肯育肺肾胃胆背胎胖胜胡胸能脂脆脉脊脏脑脱脸脾腊腐腕腥腮腰腹腾腿臂臣自臭至致舍舒舞舟航般舰舱色艳艺艾节芋芒芝芦芬芭花芳苍苏苗若苦英苹茂范茄茅茎茧茶草荒荣药荷莉莎莫莱莲获菜菠营萧萨落著葛葡蒂蒋蒙蒜蒸蓄蓉蓝蔓蔑蔽蔬薄薪薯藉藏藤药虏虑虚虫虽虾蚀蚁蚂蚊蚕蛇蛋蛙蜘蛛蜜蜡蝇蝉蝎蟹蠢血行街衡衣补表袋袍裂装裕裤西要覆见观规觅视览觉角解触言订计认讨让训议讯记讲讳讶许论讼设访证评识诈诉诊词译试诗诚话诞询该详语误说请诸诺读课谁调谅谈谊谋谍谎谐谜谢谣谨谬谱谴谷豆象豪貌贝贞负贡财责贤败账货质贩贪贫购贮贯贰贱贴贵贷贸费贺贼贾贿资赏赐赔赖赚赛赞赠赢赤赫走赴赵赶起趁超越趣趋足跃跑距跟跨路跳踏踢踩蹲踪身躬躯躲躺车轨军轩软轻较载辅辆辈辉辑输辐辖碾辞辩边达迁迅过迈迎运近返还这进远违连迟追退送适逃选逊透逐递途通逛逝速造逢连逮逸逻逼遇遍道遗遭遮遵避选遗邪那邦邮邻郎部郭都鄙酌配酒酷酸酿醉醒采释里重野量金鉴针钉钙钝钞钟钠钢钦钩钮钱钳钻铁铅铆铜铝铭铲银铸铺链销锁锄锅锋锌锐错锡锣锤锦键锯锰锹锻镀镇镊镍镜长门闪闭问闲间闷闸闹闻阀阁阅阉阔阑暗阔防阳阴阵阶阻阿附际陆陈降限院除险陪阴陈陵陶陷隆随隐隔障难雄雅集雇雏雕雨雪雷雾雹需震霜霞露青静非靠面革鞋靶鞍鞠音韵响顶项顺须顽顾顿颁颂预领颇颈频颗题额颜愿颠类颤显风飘飞食餐饥饭饮饰饱饲蚀饶饺饼饿馆馈余首香马驱驳驶驻驾验骑骗骚骤骨高鬓斗闹鬼魂魄魅魔鱼鲁鲜鲤鲸鳄鸟鸡鸣鸭鸽鹅鸿鹏鹰鹿麦麻黄黎黑默鼓鼠鼻齐齿龄龙龟";

            const string tc =
                "萬與專東絲兩嚴喪個豐臨為麗舉麼義烏樂喬習鄉書買亂爭於虧雲亞產親褻億僅從侖倉儀們件價任仿企伊伍伏伐休眾優夥會傘偉傳傷倫偽伯估伴伸似但位低住體何餘佛作你傭佩佳使例供依俠侶偵側僑保信倆修俯俱倍倒候借倦值傾假偉偏做停健偷償儲傲傻像兒允充光克免兌入全兩八公六關興養兼獸內岡再冒寫軍農冠冬冰沖決況凍淨準涼減湊凝幾凡鳳憑凱出擊鑿分切劃列劉則剛創初刪判別利刮到制刷券剎刺刻劑削前劍剔剖剛剝劇剩剪副割力勸辦功加務劣動助努劫勵勁勞勢勇勉勳勤勻包化北醫區十千升午華協單賣南博占卡盧衛卻捲廠歷厲壓厭廁原去參又發變敘古另只叫召可台史右葉號司吃各合吉吊同後向嚇嗎君吟否吧含聽啟吸吹呆告吶員嗆嗚呢周味呵呼命和咱品哄響啞哥哨哪哭哮哲喚售唯唱商啊啥啦餵善喊喜喝喧噴喻單嘉嘴器噴嚴四回因團園困圍固國圖圓圈在場壞坐堅壇壩墳墜坡坦坪垂型壘垢垛墊垮埃埋城域培基堂堆墮堡堪塑塔塗塘塞填塵境牆增墨墩壁壓壯聲殼處備複夏多夠夢大天太夫央失頭奇奈奉奮奔套獎奧女好如妄婦媽妖妙妥妨妹妻始姐姑姓威嬌娘娜婚婦嬰子孔字存孫學孩寧宅宇守安安完宗官定宜寶實審客宣室宮害宵家容寬賓宿寂寄密富寒察寡寢實對尋導壽將尊小少爾塵尚嘗尤就尺尼盡局層居屈屋屏展屬山歲豈崗島岩嶺岳岸峽峰峻崇崩川州巡工左巧巨差己已巴幣市布師希帳帕帖帝帶席幫常帽幅幕干平年並幸幼廣莊慶庇床序庫應底店廟府龐廢度座庭康庸廉廊延建開異棄弄式引張彌弦彎弱彈強歸當錄形彩影徹彼往徵徑待很律後徒得禦復微德心必憶忌忍志忘忙忠憂快念忽懷態怒怕思急怨怪總戀恐恆恢恤恨恩息恰惡懇惡情驚惜惠惡慘想愁愈愉意愚愛感愧慈態慌慎願慕慢慧慰慶憂憲應懷懸戀懲成我戒戰截戴戶房所扁扇手才扎撲扒打扔托扛扣執擴掃揚扭扮扯擾扶批找承技抄把抑抓投抗折撫拋搶護報擔拆拉拌拍拐拒拔拖拘招拜擬擁攔擰撥擇括拾拿持掛指按挑挖挨挪挫振挺挽捂捅捆捉捍捎捏捐捕撈損撿換據捷掉掌排掛掠採探接控推掩措提插握援搓攪搏搜搞搬搭攜攝擺搖摔摘摸撐撒撕撞撤撩撬播撮撰撲攆撼擂操擎擦支改攻放政故效敵敏救教斂散敬數整敲文齋斑鬥料斜斤斷斯新方施旁旅旋族旗無既日早時旺昆昌明昏易星映春昨昭是顯晃晉曬曉暈晚暫暑暖暗暮暴曲更書曹曼曾替最月有服朗望朝期木未末本術朱朵機殺雜權桿李材村杖杜束條來楊杭杯傑松板極構槍楓枯架柏某染柔櫃查柱柳標棧欄樹校樣核根格格栽桂桃框案桌檔橋樺樁桶梁梅夢梯械檢棉棋棍棒棕棚森棱棵植檢橢樓概檻模槽標模橫櫻橡櫥機歡欣歐欲欺款歇歉歌止正此步武歧齒歲歷歸死殘殖毆毀毅母每毒比毛毫畢氈民氣氧氨水永求匯漢汗汝江池湯汪洶汽沃沉沒滄沫淺法泛泡波泣泥注淚泰泳澤潔洋灑洗洛洞津洪洲活洽派流淺測濟渾濃浙浦浩浪浮浴海浸消涉湧塗消涉液涵淋淑淘淡淤淨淫深混添清淵漸漁滲渡渣溫測港遊渺渾湊湖湘湯源溜溪滋滑滿濫濱灘滴漂漏演漠漫漬漲漸漿潑潔潛潤潮潰澄澈潑潔潛濁濃濟濕濟瀑瀕灌火滅燈灰靈灶燦爐炎炒炕炫砲炸點煉爛烈烤煩燒熱焦焰然煎煤照煮熄熊熏熔燃爆爪爬愛爵父爺爸爽片版牌牙牛牢牧物牲牽特犧犬犯狀猶狂狐狗狠狡獨狹獅獄狼獵猛猜貓獻猴猶玄率玉王玩環現玻珊珍珠班球理琉瑣琢琳琴瓊瑞瑟瑰瑤璃瓜瓦瓶瓷甜生產用甩田由電男畫暢界留略番畫異疏疑療瘋疫瘡疤疹疼疾症痕痛痢痛癡痺瘟瘤瘦癱癮癲白百的皂的皇皮皺盆盈益監盒蓋盜盤盛盟目盲直相盾省眉看真眠眼著睜睡督瞄瞬瞳矛矯矢知短石礦碼砂砍研磚破砸礫礎矽碩硬確碎碗碟碑碗碧碰鹼碳磁磨磷示禮社祖祝神祥票祭禁禪福禍離禽禾秀私秋種科秒秘租秤秦秧秩積稱移稀稅程穩稻稿穀窮究空穿突窄窗窯窩立競竟章童端竹笑筆笛符第籠等筋築筒答策篩籌簽簡算管箱箭篇籃籬篷類粉粒粗黏粥精糊糕糖糟糠系紊素索緊紫累繁糾紅纖約級紀緯純紗綱納縱紛紙紋紡紐線練組紳細織終絆經結繞繪給絡絕統繼績續維綿繃綢綜綠綴緬緩編緣纏縮繳網羅罰罷罩罪置署羊美羞群義羽翁翅翔翹翠翻翼耀老考者而耍耐耕耗耳聳恥耽職聯聘聚聰聲肉肚肥肩肯育肺腎胃膽背胎胖勝胡胸能脂脆脈脊臟腦脫臉脾臘腐腕腥腮腰腹騰腿臂臣自臭至致舍舒舞舟航般艦艙色豔藝艾節芋芒芝蘆芬芭花芳蒼蘇苗若苦英蘋茂範茄茅莖繭茶草荒榮藥荷莉莎莫萊蓮獲菜菠營蕭薩落著葛葡蒂蔣蒙蒜蒸蓄蓉藍蔓蔑蔽蔬薄薪薯藉藏藤藥虜慮虛蟲雖蝦蝕蟻螞蚊蠶蛇蛋蛙蜘蛛蜜蠟蠅蟬蠍蟹蠢血行街衡衣補表袋袍裂裝裕褲西要覆見觀規覓視覽覺角解觸言訂計認討讓訓議訊記講諱訝許論訟設訪證評識詐訴診詞譯試詩誠話誕詢該詳語誤說請諸諾讀課誰調諒談誼謀諜謊諧謎謝謠謹謬譜譴穀豆象豪貌貝貞負貢財責賢敗賬貨質販貪貧購貯貫貳賤貼貴貸貿費賀賊賈賄資賞賜賠賴賺賽贊贈贏赤赫走赴趙趕起趁超越趣趨足躍跑距跟跨路跳踏踢踩蹲蹤身躬軀躲躺車軌軍軒軟輕較載輔輛輩輝輯輸輻轄碾辭辯邊達遷迅過邁迎運近返還這進遠違連遲追退送適逃選遜透逐遞途通逛逝速造逢連逮逸邏逼遇遍道遺遭遮遵避選遺邪那邦郵鄰郎部郭都鄙酌配酒酷酸釀醉醒采釋裡重野量金鑒針釘鈣鈍鈔鐘鈉鋼欽鉤鈕錢鉗鑽鐵鉛鉚銅鋁銘鏟銀鑄鋪鏈銷鎖鋤鍋鋒鋅銳錯錫鑼錘錦鍵鋸錳鍬鍛鍍鎮鑷鎳鏡長門閃閉問閒間悶閘鬧聞閥閣閱閹闊闌暗闊防陽陰陣階阻阿附際陸陳降限院除險陪陰陳陵陶陷隆隨隱隔障難雄雅集雇雛雕雨雪雷霧雹需震霜霞露青靜非靠面革鞋靶鞍鞠音韻響頂項順須頑顧頓頒頌預領頗頸頻顆題額顏願顛類顫顯風飄飛食餐飢飯飲飾飽飼蝕饒餃餅餓館饋餘首香馬驅駁駛駐駕驗騎騙騷驟骨高鬢鬥鬧鬼魂魄魅魔魚魯鮮鯉鯨鱷鳥雞鳴鴨鴿鵝鴻鵬鷹鹿麥麻黃黎黑默鼓鼠鼻齊齒齡龍龜";

            int n = Math.Min(sc.Length, tc.Length);
            var map = new Dictionary<char, char>(n);
            for (int i = 0; i < n; i++)
            {
                if (sc[i] != tc[i])
                    map[sc[i]] = tc[i];
            }
            // Extra key chars missed or nuanced in batch string
            map['战'] = '戰';
            map['泰'] = '泰';
            map['硅'] = '矽';
            map['线'] = '線';
            map['弹'] = '彈';
            map['装'] = '裝';
            map['甲'] = '甲';
            map['画'] = '畫';
            map['机'] = '機';
            map['涂'] = '塗';
            map['炮'] = '砲';
            map['台'] = '台';
            map['里'] = '裡';
            map['后'] = '後';
            map['干'] = '幹';
            map['复'] = '復';
            return map;
        }

        private static Dictionary<string, string> BuildPhraseTwOverrides()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "龙门架", "龍門架" },
                { "干净", "乾淨" },
                { "干燥", "乾燥" },
                { "干扰", "干擾" },
                { "干脆", "乾脆" },
                { "后台", "後台" },
                { "皇后", "皇后" },
                { "公里", "公里" },
                { "这里", "這裡" },
                { "那里", "那裡" },
                { "重复", "重複" },
                { "复杂", "複雜" },
                { "恢复", "恢復" },
                { "修复", "修復" },
                { "头发", "頭髮" },
                { "发展", "發展" },
                { "发射", "發射" },
                { "启动", "啟動" },
                { "系统", "系統" },
                { "软件", "軟體" },
                { "硬件", "硬體" },
                { "鼠标", "滑鼠" },
                { "屏幕", "螢幕" },
                { "默认", "預設" },
                { "信息", "資訊" },
                { "联机", "連線" },
                { "房主", "房主" },
                { "客机", "客端" },
            };
        }

        private static Dictionary<string, string> BuildExactToastMapEn()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "该机甲已拆解回收。", "This mech has already been disassembled." },
                { "该机甲当前处于未激活状态，无法登舱。", "This mech is currently inactive and cannot be boarded." },
                { "此重装机甲正在驾驶舱锁定状态，请直接进舱。", "Titan Mech cockpit is active — board directly." },
                { "重装泰坦机甲由重型反应堆驱动，请通过工具菜单或热键控制核心开关！", "Titan Mech uses a heavy reactor core — toggle ignition via the tool wheel or hotkey." },
                { "重装泰坦机甲双腿直立固定，请勿对其实施车辆拖车/翻车重置！", "Titan Mech biped chassis is stabilized; vehicle unflip/tow is disabled." },
                { "重装泰坦机甲全装甲密封且配重达数十吨，禁止拆车或改造常规车载零件！", "Titan Mech chassis is sealed armor; standard vehicle part stripping is disabled." },
                { "请先在【重装泰坦总装龙门架】打开 [3D 自由涂装] 喷绘贴纸，随时按 [T] 可开关真实光影！", "Open [3D Paint Studio] at the Titan Gantry to customize paint & decals!" },
                { "机甲缺少【核心躯干 / 下肢底盘 / 动力炉心】关键部件，无法驾驶！请先在总装龙门架装齐。", "Missing core parts (Torso / Legs / Core)! Complete assembly at the Titan Gantry." },
                { "泰坦机甲核心正在低温启动...", "Titan Mech reactor spooling up..." },
                { "泰坦机甲核心已熄火休眠。", "Titan Mech reactor shut down." },
                { "泰坦大灯已开启！", "Titan chest headlights ON." },
                { "泰坦大灯已关闭！", "Titan chest headlights OFF." },
                { "高能电磁护盾展开 (减伤80% · 5秒) + 950 伤 EMP 冲击脉冲！", "EMP Shield deployed (-80% DMG, 5s) + 950 DMG shock pulse!" },
                { "60mm重型弹药耗尽！请在【弹药仓】装填 [60mm重型榴弹/火箭组]。", "60mm ordnance depleted! Load [60mm Heavy Ordnance Crate] in Ammo Bay." },
                { "60mm重型弹药耗尽！强酸迫击炮无法发射。", "60mm ordnance depleted! Acid mortar cannot fire." },
                { "60mm重型弹药耗尽！蜂群微飞弹无法发射。", "60mm ordnance depleted! Swarm missiles cannot fire." },
                { "左肩战术挂架为空！请在龙门架装配副武器或护盾模块。", "Left shoulder mount is empty! Install a secondary module at the Gantry." },
                { "右臂尚未装配武器！", "No right-arm weapon installed!" },
                { "右臂未安装武器模块，无法开火。", "No right-arm weapon module installed." },
                { "105mm 电磁重炮过热冷却中，请稍候！", "105mm Railgun overheated — cooling down!" },
                { "105mm 电磁重炮过热已散尽，蓄力系统就绪！", "105mm Railgun cooled down and ready!" },
                { "30mm 重机炮弹尽！请在弹药仓补充 [30mm 穿甲弹链箱]！", "30mm Vulcan out of ammo! Load [30mm AP Belt Box] in Ammo Bay." },
                { "105mm 钨芯穿甲弹束耗尽！", "105mm tungsten APFSDS rounds depleted!" },
                { "高压铝热燃油罐已喷空！", "High-pressure thermite fuel depleted!" },
                { "泰坦机甲总装完毕！请在【弹药仓】装入对应重型弹药后即可登机出战。", "Titan Mech assembled! Load heavy ammo in the Ammo Bay and board." },
                { "驾驶员仍在驾驶舱内，请先下机再拆解整台机甲！", "Pilot still in cockpit! Disembark before full disassembly." },
                { "整机拆解完成！全部模块与剩余弹药箱已回收至背包/龙门架地面。", "Full disassembly complete! All modules & crates returned." },
                { "重装泰坦核心能源已完全耗尽！请下机按 [Q] 货舱或工具菜单加注燃料！", "Titan reactor fuel depleted! Refuel via [Q] cargo trunk or tool menu." },
                { "【能源低位预警】机甲动力能源低于 15%，请尽快按 [Q] 打开货舱加注燃料！", "[LOW FUEL] Reactor power below 15%! Open [Q] cargo trunk to refuel." },
                { "动力能源充沛（>= 99%），无需加注。", "Reactor fuel already full (>= 99%)." },
                { "高频热能链锯战刃已冷却就绪！", "Thermite Chainsaw cooled down and ready!" },
                { "高频热能链锯战刃过热停机！请等待冷却至 35% 以下后再启动。", "Thermite Chainsaw overheated! Wait until temp drops below 35%." },
                { "【泰坦机甲】当前处于“装甲瘫痪”状态（HP≤1），无法启动！请按 [R] 工具轮盘或走近按 [F] 就地应急焊补。", "[TITAN] Chassis crippled (HP<=1)! Use [R] field repair or gantry repair." },
                { "已拆除【重装泰坦总装龙门架】并返还建造成分。", "Titan Gantry dismantled and construction materials refunded." },
                { "正在向房主请求总装机甲，请稍候…", "Requesting Titan Mech assembly from host..." },
                { "正在向房主请求整机拆解，请稍候…", "Requesting full mech disassembly from host..." },
                { "房主总装请求超时，请检查网络连接或稍后再试。", "Host assembly request timed out." },
                { "房主整机拆解请求超时，请检查网络连接或稍后再试。", "Host disassembly request timed out." },
                { "机甲引擎已熄火！请按 [K] 或点击 HUD【引擎熄火】重新点火。", "Mech engine is off! Press [K] or click [Engine OFF] on HUD to ignite." },
                { "机甲装甲过载瘫痪，无法启动或作战！请下机打开工具菜单执行【野外应急焊补】，或返回龙门架大修。", "Mech armor crippled! Disembark for [Field Weld Repair] or return to Gantry." },
                { "【装甲临界瘫痪】泰坦机甲结构严重受损，核心已强制熄火锁定以保护部件与货舱！请下机通过工具菜单执行【野外应急焊补】，或返回龙门架电弧大修。", "[ARMOR CRITICAL] Mech structure crippled; core locked to protect parts & cargo! Use [Field Weld Repair] or Gantry." },
                { "机甲装甲完好，无需维修。", "Mech hull armor is intact; no repair needed." },
                { "野外应急焊补最高只能恢复至 50% 装甲！完整修复请开回基地【重装泰坦总装龙门架】执行电弧大修。", "Field welding caps at 50% armor! Return to [Titan Assembly Gantry] for full arc repair." },
                { "未能解析金属焊补材料编号，请回基地龙门架维修。", "Could not resolve weld material ID; repair at base Gantry." },
                { "应急焊补扣料失败，请检查材料是否在随身背包或未上锁的机甲货舱内。", "Failed to consume weld materials; check bag or unlocked mech cargo." },
                { "右臂武器槽为空！请在【总装龙门架】装配主武器后再开火。", "Right arm weapon slot is empty! Install a primary weapon at the Gantry." },
                { "警告！105mm 电磁重炮蓄力超时过热瘫痪，锁死冷却 10 秒！", "Warning! 105mm Railgun overcharged & overheated — locked for 10s!" },
                { "请先载入存档进入游戏后再召唤泰坦机甲！", "Load a save and enter the world before deploying a Titan Mech!" },
                { "【泰坦机甲】找不到 3D 蓝图文件 (assets/mech_blueprint.json)，请检查模组文件完整度！", "[Titan Mech] Missing 3D blueprint (assets/mech_blueprint.json). Check mod integrity!" },
                { "【重装泰坦】机甲已战术空降召唤到你身旁！靠近按 [F] 即可登舱驾驶", "[Heavy Titan] Mech deployed nearby! Approach and press [F] to board." },
                { "【重装泰坦机甲就绪】4.65m 泰坦已空投！走近按 [F] 登舱｜左键火神炮｜右键6联榴弹｜空格重踏", "[Titan Ready] 4.65m Titan dropped! [F] Board | LMB Primary | RMB Secondary | Space Skill" },
                { "【重装泰坦】当前区块暂未加载就绪或找不到合适载具底盘，请站到开阔地面再试！", "[Heavy Titan] Chunk not ready or no clear spawn spot. Move to open ground and retry!" },
                { "请先进入游戏后再切换涂装！", "Enter the world before switching liveries!" },
                { "【重装泰坦】附近或当前没有已部署的泰坦机甲，请先空投或走近机甲！", "[Heavy Titan] No Titan Mech deployed nearby. Walk closer or deploy one first!" },
                { "你已经在驾驶载具中，请先离舱再登机！", "Already piloting a vehicle! Disembark before boarding." },
                { "该泰坦机甲已有驾驶员占用！", "This Titan Mech is already occupied by another pilot!" },
                { "机甲核心模块（躯干/下肢/炉心）不完整，无法登舱驾驶！", "Core modules (Torso/Legs/Core) incomplete — cannot board!" },
                { "上一笔总装请求仍在等待房主确认，请稍候！", "Previous assembly request still awaiting host confirmation!" },
                { "上一笔拆解请求仍在等待房主确认，请稍候！", "Previous disassembly request still awaiting host confirmation!" },
                { "未能获取到该机甲的联机编号，请稍后重试！", "Failed to resolve mech network ID; retry shortly!" },
                { "房主总装失败，所有部件均已保留未被扣除。", "Host assembly failed; all your parts were kept safely." },
                { "房主未找到该机甲或状态已变动，无法拆解。", "Host could not find that mech or its state changed; disassembly cancelled." },
            };
        }

        internal static void RefreshAutoLanguageIfNeeded(bool force)
        {
            float now = Time.unscaledTime;
            if (!force && now < _nextAutoProbeAt) return;
            _nextAutoProbeAt = now + 1.5f;

            int cfg = ZedTitanMechPlugin.CfgLanguageMode != null
                ? Mathf.Clamp(ZedTitanMechPlugin.CfgLanguageMode.Value, 0, 3)
                : 0;

            TitanLang target;
            if (cfg == 1) target = TitanLang.ZhCn;
            else if (cfg == 2) target = TitanLang.ZhTw;
            else if (cfg == 3) target = TitanLang.En;
            else target = DetectGameAutoLanguage();

            if (target != EffectiveLang || force)
            {
                bool changed = target != EffectiveLang;
                EffectiveLang = target;
                if (changed)
                {
                    ZedTitanMechPlugin.LogInfo($"[L10n] 语言切换 -> {EffectiveLang} (mode={cfg}, auto={_lastDetectedAutoLangTag})");
                    ApplyLanguageChangedSideEffects();
                }
            }
        }

        internal static TitanLang DetectGameAutoLanguage()
        {
            try
            {
                if (!LanguageRegistry.IsCurrentChinese())
                {
                    _lastDetectedAutoLangTag = "en (LanguageRegistry)";
                    return TitanLang.En;
                }

                var im = ItemManager.instance;
                if (im != null)
                {
                    int tradScore = 0;
                    int simpScore = 0;
                    int[] probeIds = { 221, 222, 249, 0, 204 };
                    for (int i = 0; i < probeIds.Length; i++)
                    {
                        var attr = im.GetItemAttrById(probeIds[i]);
                        string s = attr != null ? (attr.ItemName ?? attr.itemName_Runtime ?? attr.itemName) : null;
                        if (string.IsNullOrEmpty(s)) continue;
                        for (int k = 0; k < TradProbeChars.Length; k++)
                        {
                            if (s.IndexOf(TradProbeChars[k], StringComparison.Ordinal) >= 0) tradScore++;
                        }
                        for (int k = 0; k < SimpProbeChars.Length; k++)
                        {
                            if (s.IndexOf(SimpProbeChars[k], StringComparison.Ordinal) >= 0) simpScore++;
                        }
                    }

                    if (tradScore > simpScore && tradScore > 0)
                    {
                        _lastDetectedAutoLangTag = $"zh-TW (t={tradScore}, s={simpScore})";
                        return TitanLang.ZhTw;
                    }
                    _lastDetectedAutoLangTag = $"zh-CN (t={tradScore}, s={simpScore})";
                    return TitanLang.ZhCn;
                }
            }
            catch { }
            _lastDetectedAutoLangTag = "zh-CN (fallback)";
            return TitanLang.ZhCn;
        }

        internal static string ToTraditional(string sc)
        {
            if (string.IsNullOrEmpty(sc)) return sc;
            string s = sc;
            foreach (var kv in PhraseTwOverrides)
            {
                if (s.IndexOf(kv.Key, StringComparison.Ordinal) >= 0)
                    s = s.Replace(kv.Key, kv.Value);
            }
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                sb.Append(ScToTcMap.TryGetValue(ch, out char tc) ? tc : ch);
            }
            return sb.ToString();
        }

        internal static string L(string cn, string tw, string en)
        {
            switch (EffectiveLang)
            {
                case TitanLang.En: return en ?? cn;
                case TitanLang.ZhTw: return !string.IsNullOrEmpty(tw) ? tw : ToTraditional(cn);
                default: return cn;
            }
        }

        internal static string L2(string cn, string en)
        {
            switch (EffectiveLang)
            {
                case TitanLang.En: return en ?? cn;
                case TitanLang.ZhTw: return ToTraditional(cn);
                default: return cn;
            }
        }

        internal static string Tr(string cnText)
        {
            if (string.IsNullOrEmpty(cnText)) return cnText;
            if (EffectiveLang == TitanLang.ZhCn) return cnText;
            if (EffectiveLang == TitanLang.ZhTw) return ToTraditional(cnText);

            if (ExactToastMapEn.TryGetValue(cnText, out string mapped))
                return mapped;

            return cnText;
        }

        internal static string GetBadgeButtonText()
        {
            int mode = ZedTitanMechPlugin.CfgLanguageMode != null
                ? Mathf.Clamp(ZedTitanMechPlugin.CfgLanguageMode.Value, 0, 3)
                : 0;
            switch (mode)
            {
                case 1: return L("语言: 简中", "語言: 簡中", "Lang: ZH-CN");
                case 2: return L("语言: 繁中", "語言: 繁中", "Lang: ZH-TW");
                case 3: return "Lang: EN";
                default:
                    if (EffectiveLang == TitanLang.En) return "Lang: Auto (EN)";
                    if (EffectiveLang == TitanLang.ZhTw) return "語言: 自動 (繁)";
                    return "语言: 自动 (简)";
            }
        }

        internal static void CycleLanguageMode()
        {
            if (ZedTitanMechPlugin.CfgLanguageMode == null) return;
            int next = (ZedTitanMechPlugin.CfgLanguageMode.Value + 1) % 4;
            ZedTitanMechPlugin.CfgLanguageMode.Value = next;
            try { ZedTitanMechPlugin.Instance?.Config?.Save(); } catch { }
            RefreshAutoLanguageIfNeeded(force: true);
        }

        internal static void ApplyLanguageChangedSideEffects()
        {
            try { TitanModularCatalog.RefreshAllLocalizedMetadata(); } catch { }
            try { TitanFactoryManager.RefreshFactoryLocalizedAttr(); } catch { }
            try
            {
                var liveMechs = new List<TitanMechAttachment>(8);
                TitanMechAttachment.PruneAndCollect(liveMechs);
                for (int i = 0; i < liveMechs.Count; i++)
                {
                    if (liveMechs[i] != null)
                        liveMechs[i].RefreshLocalizedTexts();
                }
            }
            catch { }
            try { Titan3DPaintStudio.RefreshLocalizedTexts(); } catch { }
        }

        // -----------------------------------------------------------------
        // Modular Catalog (17 Parts + 4 Heavy Ammo Crates) Localization
        // -----------------------------------------------------------------

        internal static string GetPartName(string id, string cnFallback)
        {
            switch (id)
            {
                case "torso_standard": return L2(cnFallback, "Standard Wedge Titan Cockpit");
                case "torso_fortress": return L2(cnFallback, "\"Siege Rhino\" Reactive Fortress Torso");
                case "torso_recon":    return L2(cnFallback, "\"Titan Hunter\" Phased-Array Recon Torso");

                case "arm_vulcan":     return L2(cnFallback, "30mm Six-Barrel Vulcan Rotary Cannon");
                case "arm_railgun":    return L2(cnFallback, "105mm \"Titan Hunter\" Heavy Railgun");
                case "arm_flamer":     return L2(cnFallback, "\"Inferno\" Twin Thermite Flamer");
                case "arm_blade":      return L2(cnFallback, "\"Crimson Bolt\" High-Freq Thermite Chainsaw");

                case "left_grenade":     return L2(cnFallback, "6-Tube HE Grenade Pod + Buckler Claw");
                case "left_acid_mortar": return L2(cnFallback, "\"Bane Beast\" Quad Acid-Corrosive Mortar");
                case "left_emp_shield":  return L2(cnFallback, "\"Volt\" Energy Aegis & EMP Arc Pylon");
                case "left_swarm":       return L2(cnFallback, "12-Cell \"Swarm\" Guided Micro-Missile Pod");

                case "legs_hydraulic": return L2(cnFallback, "Standard Hydraulic Siege Bipedal Legs");
                case "legs_tracked":   return L2(cnFallback, "\"Juggernaut\" Heavy Tracked Crawler Legs");
                case "legs_thruster":  return L2(cnFallback, "\"White Falcon\" Vector Thruster Assault Legs");

                case "core_diesel":     return L2(cnFallback, "Twin-Turbo Diesel-Electric Hybrid Core");
                case "core_fusion":     return L2(cnFallback, "\"Cold Fusion\" Magnetic Confinement Core");
                case "core_autoloader": return L2(cnFallback, "Heavy Autoloader & Nanite Auto-Repair Pack");
                default: return L2(cnFallback, id);
            }
        }

        internal static string GetPartStats(string id, string cnFallback)
        {
            switch (id)
            {
                case "torso_standard": return L2(cnFallback, "Balanced 20,000 Armor | 12×16 Cargo | Baseline Firing Speed");
                case "torso_fortress": return L2(cnFallback, "34,000 Armor | -35% Incoming DMG | 16×16 Heavy Cargo | -12% Move Speed");
                case "torso_recon":    return L2(cnFallback, "15,000 Armor | +25% Speed | +42% Crit | +25% Fire Rate | Auto Radar");

                case "arm_vulcan":     return L2(cnFallback, "Uses [30mm AP Belt] | 6-Barrel High-ROF Piercing Barrage (4x Pierce)");
                case "arm_railgun":    return L2(cnFallback, "Uses [105mm APFSDS] | Hold LMB Charge 2s: Up to 4,800 DMG / 10x Pierce");
                case "arm_flamer":     return L2(cnFallback, "Uses [Thermite Tank] | Armor-Piercing Sweeping Cone Heatwave");
                case "arm_blade":      return L2(cnFallback, "Zero-Ammo Energy Melee | 5m Sweep Saw + Heat Management");

                case "left_grenade":     return L2(cnFallback, "Uses [60mm Ordnance] | [RMB] 6-Round HE Arc Salvo");
                case "left_acid_mortar": return L2(cnFallback, "Uses [60mm Ordnance] | [RMB] Acid Mortar + Melt Pools (+45% DMG taken)");
                case "left_emp_shield":  return L2(cnFallback, "32 Energy | [RMB] 5s -80% Aegis + 950 DMG EMP Stun Pulse");
                case "left_swarm":       return L2(cnFallback, "Uses [60mm Ordnance] | [RMB] 12 Homing Micro-Missiles");

                case "legs_hydraulic": return L2(cnFallback, "20 Energy | [Space] Heavy Shockwave Stomp (5.2m Knockdown)");
                case "legs_tracked":   return L2(cnFallback, "25 Energy | [Space] Juggernaut Bull-Charge | 2x Trample & Crush");
                case "legs_thruster":  return L2(cnFallback, "18 Energy | [Space] Vector Jet-Leap Dash + +50% Turn Speed");

                case "core_diesel":     return L2(cnFallback, "1,000 Fuel Capacity | 1.0x Burn | Dual-Fuel Diesel & Charcoal");
                case "core_fusion":     return L2(cnFallback, "2,000 Fuel Capacity | 0.45x Burn | +88% Energy Regen & Fast Charge");
                case "core_autoloader": return L2(cnFallback, "1,200 Fuel | Out-of-Combat Nanite Repair | +40% Fire Rate / +4 Cargo Rows");
                default: return L2(cnFallback, cnFallback);
            }
        }

        internal static string GetAmmoName(string id, string cnFallback)
        {
            switch (id)
            {
                case "ammo_30mm_box":      return L2(cnFallback, "30mm AP Vulcan Belt Box");
                case "ammo_105mm_apfsds":  return L2(cnFallback, "105mm Tungsten APFSDS Bundle");
                case "ammo_60mm_ordnance": return L2(cnFallback, "60mm Tactical Grenade / Acid Magazine");
                case "ammo_thermite_tank": return L2(cnFallback, "Pressurized Thermite Fuel Tank");
                default: return L2(cnFallback, id);
            }
        }

        internal static string GetAmmoDesc(string id, string cnFallback)
        {
            switch (id)
            {
                case "ammo_30mm_box":
                    return L2(cnFallback, "Heavy ammunition for the [30mm Vulcan Cannon]. 240 AP rounds per belt box.");
                case "ammo_105mm_apfsds":
                    return L2(cnFallback, "Heavy electromagnetic rounds for the [105mm Railgun]. 12 tungsten APFSDS rods per bundle.");
                case "ammo_60mm_ordnance":
                    return L2(cnFallback, "Universal heavy ordnance for [6-Tube Grenade / Acid Mortar / Swarm Pod] (18 rounds).");
                case "ammo_thermite_tank":
                    return L2(cnFallback, "Fuel canister for the [Inferno Twin Thermite Flamer]. Contains 250 pressurized units.");
                default: return L2(cnFallback, cnFallback);
            }
        }

        internal static string GetSlotLabel(TitanSlotType slot)
        {
            switch (slot)
            {
                case TitanSlotType.Torso: return L("核心躯干", "核心軀幹", "Torso Chassis");
                case TitanSlotType.RightArm: return L("右臂主武器", "右臂主武器", "Right Weapon");
                case TitanSlotType.LeftShoulder: return L("左肩/副挂", "左肩/副掛", "Left Shoulder");
                case TitanSlotType.Legs: return L("下肢推进器", "下肢推進器", "Leg Propulsion");
                case TitanSlotType.Core: return L("背囊/动力炉", "背囊/動力爐", "Reactor Core");
                default: return slot.ToString();
            }
        }

        internal static string GetMoveStateLabel(string cnState)
        {
            switch (cnState)
            {
                case "引擎已熄火": return L("引擎已熄火", "引擎已熄火", "Engine Off");
                case "矢量喷跃中": return L("矢量喷跃中", "矢量噴躍中", "Jet-Leaping");
                case "野牛重装冲锋": return L("野牛重装冲锋", "野牛重裝衝鋒", "Bull-Charging");
                case "履带平移推进": return L("履带平移推进", "履帶平移推進", "Tracked Drive");
                case "履带平移倒车": return L("履带平移倒车", "履帶平移倒車", "Tracked Reverse");
                case "推进迈步": return L("推进迈步", "推進邁步", "Advancing");
                case "倒退迈步": return L("倒退迈步", "倒退邁步", "Reversing");
                case "履带左转": return L("履带左转", "履帶左轉", "Track Pivot L");
                case "履带右转": return L("履带右转", "履帶右轉", "Track Pivot R");
                case "左转踏步": return L("左转踏步", "左轉踏步", "Turn Step L");
                case "右转踏步": return L("右转踏步", "右轉踏步", "Turn Step R");
                case "远程联机同步": return L("远程联机同步", "遠程連線同步", "Remote Sync");
                default: return L("驻停待命", "駐停待命", "Standing By");
            }
        }
    }
}
