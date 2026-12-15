namespace ZedRV
{
    public static class ZedRVDevBridge
    {
        public static string DevToolkitGroupName => "房车与移动小家 (ZedRV)";
        public static string DevToolkitGroupDesc => "试驾召唤轻型/重型房车（后备箱附带全套外挂升级测试材料）";
        public static int DevToolkitSortOrder => 40;

        public static string[] GetDevToolkitActionSpecs()
        {
            return new string[]
            {
                "spawn_light|召唤轻型露营房车(含测试料)|身旁刷出完好轻型露营房车及全套8项升级料|0|primary",
                "spawn_heavy|召唤重型拓展房车(含测试料)|身旁刷出完好重型拓展房车及全套8项升级料|0|accent"
            };
        }

        public static void InvokeDevToolkitAction(string actionId)
        {
            switch (actionId)
            {
                case "spawn_light":
                    RvManager.DevSpawnTestRv(RvKind.LightCamper);
                    break;
                case "spawn_heavy":
                    RvManager.DevSpawnTestRv(RvKind.HeavyExpandable);
                    break;
            }
        }
    }
}
