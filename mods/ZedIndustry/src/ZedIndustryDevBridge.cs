using System;
using System.Reflection;
using UnityEngine;

namespace ZedIndustry
{
    public static class ZedIndustryDevBridge
    {
        private static bool _devCheatChecked;
        private static FieldInfo _freeBuildField;
        private static FieldInfo _instantBuildField;
        private static FieldInfo _instantCraftField;

        private static void EnsureDevCheatFields()
        {
            if (_devCheatChecked) return;
            _devCheatChecked = true;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var ty = asms[i].GetType("ZedDevToolkit.DevCheatState", false);
                    if (ty != null)
                    {
                        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
                        _freeBuildField = ty.GetField("FreeBuild", flags);
                        _instantBuildField = ty.GetField("InstantBuild", flags);
                        _instantCraftField = ty.GetField("InstantCraft", flags);
                        break;
                    }
                }
            }
            catch { }
        }

        internal static bool IsDevFreeBuildEnabled()
        {
            EnsureDevCheatFields();
            try
            {
                bool free = _freeBuildField != null && (bool)_freeBuildField.GetValue(null);
                bool instant = _instantBuildField != null && (bool)_instantBuildField.GetValue(null);
                return free || instant;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsDevInstantCraftEnabled()
        {
            EnsureDevCheatFields();
            try
            {
                return _instantCraftField != null && (bool)_instantCraftField.GetValue(null);
            }
            catch
            {
                return false;
            }
        }

        public static string DevToolkitGroupName => "废土重工 (ZedIndustry)";
        public static string DevToolkitGroupDesc => "自由领料台、工业采掘工具、建厂材料与矿脉探测测试入口";
        public static int DevToolkitSortOrder => 20;

        public static string[] GetDevToolkitActionSpecs()
        {
            return new string[]
            {
                "open_supply|打开废土重工自由领料台|弹出全部分类重工物资与设备自由领取界面|1|primary",
                "give_tools|一键领全套工业采掘工具(8)|油锯、风镐、采矿雷、激光矿枪、雷达等8件|0|normal",
                "give_conduits|一键领管材与传送带各 x32|传送带、密闭物流管、加压输水管、高压电缆各32节|0|normal",
                "give_mats|一键领核心建厂材料 x8|橡胶、硬铝、钛合金、碳化钨、核燃料丸等|0|normal",
                "give_chips|一键领三升级芯片各 x4|加速、节能与消音扩域芯片各4枚|0|normal",
                "give_batteries|一键领满电便携储能块与蓄电材料|满电 T1/T3 便携储能块各×2 + 建储能柜核心材料|0|normal",
                "radar_scan|打开矿脉勘探地图|携带【手持地质矿脉雷达】打开分块实时矿脉地图|0|accent"
            };
        }

        public static void InvokeDevToolkitAction(string actionId)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null) return;

            Vector2 pPos = (Vector2)player.transform.position;

            switch (actionId)
            {
                case "open_supply":
                    IndustryMachineUI.OpenDevKit();
                    break;
                case "give_tools":
                {
                    string[] tools =
                    {
                        IndustryCatalog.G_TOOL_SAP_TAPPER, IndustryCatalog.G_TOOL_CHAINSAW,
                        IndustryCatalog.G_TOOL_JACKHAMMER, IndustryCatalog.G_TOOL_MINING_CHARGE,
                        IndustryCatalog.G_TOOL_MINING_LASER, IndustryCatalog.G_TOOL_ACID_SPRAYER,
                        IndustryCatalog.G_TOOL_CONFIG_WRENCH, IndustryCatalog.G_TOOL_ORE_PROSPECTOR,
                    };
                    for (int i = 0; i < tools.Length; i++)
                    {
                        int qty = tools[i] == IndustryCatalog.G_TOOL_MINING_CHARGE ? 5 : 1;
                        IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(tools[i]), qty, pPos);
                    }
                    ZedIndustryPlugin.ShowToast("已发放全 8 款工业采掘与自动化工具！", true);
                    break;
                }
                case "give_conduits":
                {
                    string[] parts =
                    {
                        IndustryCatalog.G_PART_CONVEYOR_BELT, IndustryCatalog.G_PART_LOGISTICS_PIPE,
                        IndustryCatalog.G_PART_FLUID_PIPE, IndustryCatalog.G_PART_POWER_CABLE,
                    };
                    for (int i = 0; i < parts.Length; i++)
                        IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(parts[i]), 32, pPos);
                    ZedIndustryPlugin.ShowToast("已发放工业滚轴传送带、物流管、输水管与高压电缆各 ×32！", true);
                    break;
                }
                case "give_mats":
                {
                    string[] mats =
                    {
                        IndustryCatalog.G_RAW_LATEX, IndustryCatalog.G_CHEM_RUBBER, IndustryCatalog.G_INGOT_DURALUMIN,
                        IndustryCatalog.G_INGOT_SPRING_STEEL, IndustryCatalog.G_INGOT_TITANIUM, IndustryCatalog.G_INGOT_WC,
                        IndustryCatalog.G_PART_PCB, IndustryCatalog.G_PART_HV_CABLE, IndustryCatalog.G_PART_GEARBOX,
                        IndustryCatalog.G_PART_SILICON_WAFER, IndustryCatalog.G_NUC_FUEL_PELLET,
                    };
                    for (int i = 0; i < mats.Length; i++)
                    {
                        IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(mats[i]), 8, pPos);
                    }
                    ZedIndustryPlugin.ShowToast("已发放全套核心工业材料与核燃料丸！", true);
                    break;
                }
                case "give_chips":
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_SPEED), 4, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_ENERGY), 4, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_MUFFLER), 4, pPos);
                    ZedIndustryPlugin.ShowToast("已发放加速 / 节能 / 消音扩域芯片各 ×4！", true);
                    break;
                case "give_batteries":
                    IndustryEnergyStorageSystem.GiveFullPortableCellToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T1), 2, pPos);
                    IndustryEnergyStorageSystem.GiveFullPortableCellToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T3), 2, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_INGOT_LEAD_PLATE), 12, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_INGOT_DURALUMIN), 12, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_CHEM_RUBBER), 8, pPos);
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_HV_CABLE), 12, pPos);
                    ZedIndustryPlugin.ShowToast("已发放满电 T1/T3 便携储能块各×2 及建造储能柜核心材料！", true);
                    break;
                case "radar_scan":
                    IndustryOreMapSystem.OpenOreMapFromDirectTrigger(player);
                    break;
            }
        }
    }
}
