using UnityEngine;

namespace ZedNemesis
{
    public static class ZedNemesisDevBridge
    {
        public static string DevToolkitGroupName => "多阵营强敌与基地 (ZedNemesis)";
        public static string DevToolkitGroupDesc => "强敌战术指挥台、单兵/多方混战空降、测试前哨、通缉调试与清场";
        public static int DevToolkitSortOrder => 30;

        public static string[] GetDevToolkitActionSpecs()
        {
            return new string[]
            {
                "open_panel|打开强敌战术指挥台|完整17兵种单兵空降、阵营生态与通缉面板|1|primary",
                "spawn_single|就近空降当前选中强敌|在玩家附近生成当前选中的反机甲强敌|0|normal",
                "spawn_skirmish_2|召唤双阵营遭遇战|就近生成两支敌对阵营小队现场交火|0|normal",
                "spawn_skirmish_4|召唤四方势力大混战|就近同时召唤四大阵营展开混战|0|accent",
                "spawn_outpost|就近生成测试 1x1 钢铁前哨|在附近规划并生成测试用钢铁秩序军事前哨|0|accent",
                "focus_base|大地图聚焦最近钢铁基地|定位最近钢铁秩序基地坐标并提示位置|0|normal",
                "wanted_add|+1 钢铁秩序通缉星|手动提高 1 级钢铁秩序 GTA 通缉等级|0|normal",
                "wanted_clear|清空通缉星|立刻消除当前全部钢铁秩序通缉等级|0|normal",
                "clear_all|一键清理战场全部强敌|清除在场所有模组强敌、异形与战地特效|0|danger"
            };
        }

        public static void InvokeDevToolkitAction(string actionId)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null) return;

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            switch (actionId)
            {
                case "open_panel":
                    NemesisManager.DevOpenPanel();
                    break;
                case "spawn_single":
                    NemesisManager.DevSpawnSelected();
                    break;
                case "spawn_skirmish_2":
                    NemesisManager.DevSpawnSkirmish(false);
                    break;
                case "spawn_skirmish_4":
                    NemesisManager.DevSpawnSkirmish(true);
                    break;
                case "spawn_outpost":
                    NemesisIronCitadel.TryPlanTestOutpostNearPlayer(player, out string baseMsg);
                    NemesisManager.ShowAlertToast("【基地控制台】" + baseMsg, true);
                    break;
                case "focus_base":
                    NemesisIronCitadel.TryFocusNearestSiteOnMap(pPos, out string focusMsg);
                    NemesisManager.ShowAlertToast("【基地坐标】" + focusMsg, false);
                    break;
                case "wanted_add":
                    NemesisFactionDiplomacy.DebugAddWantedStar();
                    break;
                case "wanted_clear":
                    NemesisFactionDiplomacy.ClearWantedStars(false);
                    break;
                case "clear_all":
                    NemesisUnitController.ClearAllLive();
                    NemesisHumanUnit.ClearAll();
                    NemesisSquadDirector.ClearAll();
                    NemesisCombatEffects.ClearAll();
                    NemesisFactionDiplomacy.AbortActiveRaidForDebugClear();
                    NemesisManager.ShowAlertToast("【战术指挥台】已清理当前战场全部敌对小队、异形及战地特效。", false);
                    break;
            }
        }
    }
}
