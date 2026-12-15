namespace ZedArsenal
{
    public static class ZedArsenalDevBridge
    {
        public static string DevToolkitGroupName => "废土军械库 (ZedArsenal)";
        public static string DevToolkitGroupDesc => "自由自选补给台与各类测试套装发放（仅限测试调试台触发）";
        public static int DevToolkitSortOrder => 10;

        public static string[] GetDevToolkitActionSpecs()
        {
            return new string[]
            {
                "open_supply|打开自由自选补给台|弹出全部分类与搜索的军械自由领取窗口|1|primary",
                "kit_pilot|领定制枪+配件+护具全套|14把定制枪、28配件与全套2.0护具测试包|0|normal",
                "kit_armor|领 2.0 全套战术护具(20件)|全套模块化防弹背心、头盔与基础插板内衬|0|normal",
                "kit_vest|领 3 背心+全插板与内衬|3件洁净携板背心及全套基础插板与内衬|0|normal",
                "kit_crossover|领重工联动重武+生物板|4把重工独占重型武器、专属弹匣与活体甲壳板|0|accent"
            };
        }

        public static void InvokeDevToolkitAction(string actionId)
        {
            switch (actionId)
            {
                case "open_supply":
                    ArsenalDevSupplyUI.Open("all");
                    break;
                case "kit_pilot":
                    Phase2PilotContent.SpawnPilotTestKitByHotkey();
                    break;
                case "kit_armor":
                    Phase2PilotContent.SpawnArmorOnlyTestKitByHotkey(onlyVestsAndMods: false);
                    break;
                case "kit_vest":
                    Phase2PilotContent.SpawnArmorOnlyTestKitByHotkey(onlyVestsAndMods: true);
                    break;
                case "kit_crossover":
                {
                    var im = ItemManager.instance;
                    if (im != null && !ArsenalIndustryBridge.IsCrossoverUnlocked(im))
                    {
                        SystemNotificationPanel.ShowNotificationSafe(
                            "【废土军械】未检测到《废土重工》(ZedIndustry) 联动解锁，无法发放重工联动独占武装。",
                            false);
                        return;
                    }
                    Phase2PilotContent.SpawnCrossoverTestKitByHotkey();
                    break;
                }
            }
        }
    }
}
