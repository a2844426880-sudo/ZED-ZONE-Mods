namespace ZedTitanMech
{
    public static class ZedTitanMechDevBridge
    {
        public static string DevToolkitGroupName => "重装泰坦机甲 (ZedTitanMech)";
        public static string DevToolkitGroupDesc => "自助拼装机甲测试台、免费空投召回与军工涂装切换";
        public static int DevToolkitSortOrder => 50;

        public static string[] GetDevToolkitActionSpecs()
        {
            return new string[]
            {
                "open_sandbox_builder|打开自助拼装机甲台 (自由测试)|像龙门架一样自由混搭5大部位/涂装与流派预设，免材料免电网一键出厂或原地改造|1|primary",
                "summon_or_recall|召回或空投泰坦机甲|已有泰坦则战术召回到身旁，无则免费空投|0|accent",
                "spawn_new|额外空投一台新泰坦机甲|直接在附近空阔处额外空投一台全新泰坦|0|normal",
                "switch_livery|切换附近泰坦军工涂装|切换正在驾驶或14米内泰坦的军工涂装|0|normal"
            };
        }

        public static void InvokeDevToolkitAction(string actionId)
        {
            switch (actionId)
            {
                case "open_sandbox_builder":
                    TitanFactoryUI.OpenSandboxBuilder();
                    break;
                case "summon_or_recall":
                    TitanMechManager.DevSummonOrRecall(false);
                    break;
                case "spawn_new":
                    TitanMechManager.DevSummonOrRecall(true);
                    break;
                case "switch_livery":
                    TitanMechManager.DevSwitchLivery();
                    break;
            }
        }
    }
}
