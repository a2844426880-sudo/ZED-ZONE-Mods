using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace ZedDevToolkit
{
    internal sealed class ItemCatalogEntry
    {
        public int ItemId;
        public string DisplayName = "";
        public string EnglishName = "";
        public string PinyinInitials = "";
        public string SearchLower = "";
        public ItemType Type;
        public int StackNumber;
        public bool IsMod;
        public ItemAttr AttrRef;
    }

    internal sealed class VehicleCatalogEntry
    {
        public int VehicleId;
        public string DisplayName = "";
        public bool IsElectric;
    }

    internal static class DevBuildCraftWorldPatches
    {
        private static MapPanel _activeMapPanel;
        private static bool _allowInternalTimeStep;
        private static bool _fillingBuildInfo;

        private static readonly List<ItemCatalogEntry> _itemCatalog = new List<ItemCatalogEntry>(1024);
        private static int _itemCatalogSourceCount = -1;
        private static readonly List<VehicleCatalogEntry> _vehicleCatalog = new List<VehicleCatalogEntry>(32);
        private static bool _vehicleCatalogBuilt;

        // GB2312 23 个拼音首字母音序界标（零 IL2CPP 分配，完全隔离坏 Mod 数据）
        private static readonly string[] PinyinBoundaries =
        {
            "啊", "芭", "擦", "搭", "蛾", "发", "噶", "哈",
            "击", "喀", "垃", "妈", "拿", "哦", "啪", "期",
            "然", "撒", "塌", "挖", "昔", "压", "匝"
        };
        private static readonly char[] PinyinLetters =
        {
            'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h',
            'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q',
            'r', 's', 't', 'w', 'x', 'y', 'z'
        };
        private static readonly CompareInfo ZhCnCompare = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
        private static readonly Dictionary<char, char> PinyinCharCache = new Dictionary<char, char>(512);

        // ==================== 免费建造 / 秒建 / 秒制作 ====================

        private static void CompleteTerrainObjectBuildImmediately(TerrainObject to, BuildInfoPanel panel)
        {
            if (to == null || to.objectData == null) return;
            try
            {
                if (to.objectData.buildSequenceData != null)
                {
                    to.objectData.buildSequenceData.workingProcess = Mathf.Max(to.objectData.buildSequenceData.totalTime, 1f);
                }
                if (!to.IsBuildFinishApplied)
                {
                    to.OnBuildFinish();
                }
                if (panel != null && panel.gameObject != null && panel.gameObject.activeInHierarchy)
                {
                    panel.ClosePanel();
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("秒建完工异常: " + ex.Message);
            }
        }

        private static void FillBlueprintMaterialsForFree(TerrainObject to)
        {
            if (to == null || to.objectData == null) return;
            var wsd = to.objectData.buildSequenceData;
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (wsd == null || gc == null || im == null) return;

            var ta = to.attr ?? gc.GetTerrainObjectAttrById(to.objectData.objectAttrId);
            if (ta == null || ta.recipeData == null || ta.recipeData.recipeItems == null) return;

            if (wsd.inputItemList == null) return;

            // 先统计已投入材料
            var present = new Dictionary<int, float>();
            for (int i = 0; i < wsd.inputItemList.Count; i++)
            {
                var it = wsd.inputItemList[i];
                if (it == null || it.itemId < 0) continue;
                present.TryGetValue(it.itemId, out float cur);
                present[it.itemId] = cur + Mathf.Max(1f, it.itemNumberFloat);
            }

            var reqs = ta.recipeData.recipeItems;
            for (int i = 0; i < reqs.Count; i++)
            {
                var req = reqs[i];
                if (req == null || req.itemId < 0) continue;
                present.TryGetValue(req.itemId, out float hasNum);
                float need = req.itemNumber - hasNum;
                if (need <= 0.001f) continue;

                var attr = im.GetItemAttrById(req.itemId);
                if (attr == null) continue;
                int cnt = Mathf.CeilToInt(need);
                int maxStack = Mathf.Max(1, attr.stackNumber);
                while (cnt > 0)
                {
                    int batch = Math.Min(cnt, maxStack);
                    var data = im.GetRandomDataByAttr(attr, false, true);
                    if (data == null) break;
                    data.itemNumberFloat = batch;
                    data.durability = 1f;
                    wsd.inputItemList.Add(data);
                    cnt -= batch;
                }
            }
        }

        [HarmonyPatch(typeof(ConstructionPanel), nameof(ConstructionPanel.CanAfford))]
        [HarmonyPostfix]
        public static void OnConstructionCanAffordPostfix(ref bool __result)
        {
            if (!__result && (DevCheatState.FreeBuild || DevCheatState.InstantBuild))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(BuildInfoPanel), nameof(BuildInfoPanel.OpenPanel))]
        [HarmonyPostfix]
        public static void OnBuildOpenPanelPostfix(BuildInfoPanel __instance)
        {
            if (_fillingBuildInfo || __instance == null || __instance.currentTerrainObject == null) return;
            if (!DevCheatState.FreeBuild && !DevCheatState.InstantBuild) return;
            _fillingBuildInfo = true;
            try
            {
                FillBlueprintMaterialsForFree(__instance.currentTerrainObject);
                try { __instance.Refresh(); } catch { }
            }
            catch { }
            finally
            {
                _fillingBuildInfo = false;
            }
        }

        [HarmonyPatch(typeof(BuildInfoPanel), nameof(BuildInfoPanel.StartBuild))]
        [HarmonyPrefix]
        public static bool OnBuildStartBuildPrefix(BuildInfoPanel __instance)
        {
            if (__instance == null || __instance.currentTerrainObject == null) return true;
            if (DevCheatState.InstantBuild)
            {
                CompleteTerrainObjectBuildImmediately(__instance.currentTerrainObject, __instance);
                return false;
            }
            if (DevCheatState.FreeBuild)
            {
                FillBlueprintMaterialsForFree(__instance.currentTerrainObject);
            }
            return true;
        }

        [HarmonyPatch(typeof(BuildInfoPanel), nameof(BuildInfoPanel.UpdateBuilding))]
        [HarmonyPrefix]
        public static bool OnBuildUpdateBuildingPrefix(BuildInfoPanel __instance)
        {
            if (__instance == null || __instance.currentTerrainObject == null) return true;
            if (DevCheatState.InstantBuild)
            {
                CompleteTerrainObjectBuildImmediately(__instance.currentTerrainObject, __instance);
                return false;
            }
            if (DevCheatState.FreeBuild)
            {
                FillBlueprintMaterialsForFree(__instance.currentTerrainObject);
            }
            return true;
        }

        [HarmonyPatch(typeof(WorkSequenceManager), nameof(WorkSequenceManager.StartWorkSequence))]
        [HarmonyPostfix]
        public static void OnStartWorkSequencePostfix(WorkSequenceData __0, BasicCharacterController __1)
        {
            try
            {
                if (!DevCheatState.InstantCraft || __0 == null || __0.finishedFlag) return;
                var actor = __1 ?? __0.workingCharacter;
                if (actor == null || !actor.isPlayer) return;
                __0.workingProcess = Mathf.Max(__0.totalTime, 1f);
                __0.OnWorkFinished();
            }
            catch { }
        }

        [HarmonyPatch(typeof(WorkSequenceManager), nameof(WorkSequenceManager.AdvanceSequenceLocally))]
        [HarmonyPrefix]
        public static void OnAdvanceWorkSequencePrefix(WorkSequenceData __0, ref float __1)
        {
            if (!DevCheatState.InstantCraft || __0 == null) return;
            if (__0.workingCharacter != null && __0.workingCharacter.isPlayer)
            {
                __1 = Mathf.Max(__1, __0.totalTime + 10f);
            }
        }

        public static void SupplyCurrentCraftMaterials()
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || im == null || gc.playerCharacter == null)
                {
                    DevCheatState.Notify("不在游戏世界内");
                    return;
                }

                var cp = CraftPanel._instance;
                if (cp == null || cp.gameObject == null || !cp.gameObject.activeInHierarchy || cp.selectedRecipeData == null)
                {
                    DevCheatState.Notify("请先打开工作台或制作面板并选中一个配方");
                    return;
                }

                var recipe = cp.selectedRecipeData;
                if (recipe.recipeItems == null || recipe.recipeItems.Count == 0)
                {
                    DevCheatState.Notify("当前选中配方无需材料");
                    return;
                }

                int totalGiven = 0;
                for (int i = 0; i < recipe.recipeItems.Count; i++)
                {
                    var req = recipe.recipeItems[i];
                    if (req == null || req.itemId < 0) continue;
                    int count = Mathf.Max(1, Mathf.CeilToInt(req.itemNumber));
                    totalGiven += GiveItemToPlayer(req.itemId, count);
                }
                gc.RefreshInventoryPanels();
                DevCheatState.Notify($"已补齐当前配方所需材料（共发放 {totalGiven} 份）");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("补齐配方材料失败: " + ex.Message);
            }
        }

        // ==================== 时间与天气控制 ====================

        [HarmonyPatch(typeof(TimeController), nameof(TimeController.AdvanceWorldTime))]
        [HarmonyPrefix]
        public static bool OnAdvanceWorldTimePrefix()
        {
            if (DevCheatState.FreezeTime && !_allowInternalTimeStep)
            {
                return false;
            }
            return true;
        }

        public static void StepTimeHours(float hours)
        {
            var tc = TimeController.instance;
            var gd = GameController.instance?.gameData;
            if (tc == null || gd == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            float cur = gd.inGameTime;
            float target = Mathf.Max(0.01f, cur + hours / 24f);
            _allowInternalTimeStep = true;
            try
            {
                tc.ChangeTimeTo(target);
            }
            finally
            {
                _allowInternalTimeStep = false;
            }
            DevCheatState.Notify($"时间已调整: 第 {(int)Mathf.Floor(gd.inGameTime) + 1} 天 {GetFormattedClock(gd.inGameTime)}");
        }

        public static void SetTimeOfDay(float dayFraction)
        {
            var tc = TimeController.instance;
            var gd = GameController.instance?.gameData;
            if (tc == null || gd == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            float cur = gd.inGameTime;
            float dayBase = Mathf.Floor(cur);
            float frac = Mathf.Repeat(dayFraction, 1f);
            float target = dayBase + frac;
            if (target < cur - 0.002f) target += 1f;
            _allowInternalTimeStep = true;
            try
            {
                tc.ChangeTimeTo(target);
            }
            finally
            {
                _allowInternalTimeStep = false;
            }
            DevCheatState.Notify($"已跳转至 第 {(int)Mathf.Floor(gd.inGameTime) + 1} 天 {GetFormattedClock(gd.inGameTime)}");
        }

        public static string GetFormattedClock(float inGameTime)
        {
            float frac = Mathf.Repeat(inGameTime, 1f);
            int totalMins = Mathf.FloorToInt(frac * 1440f) % 1440;
            int h = totalMins / 60;
            int m = totalMins % 60;
            return $"{h:00}:{m:00}";
        }

        public static void SetWeatherMode(int mode) // 0=晴天, 1=下雨, 2=血雨
        {
            var wc = WeatherController.instance;
            if (wc == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            try
            {
                if (mode == 0)
                {
                    wc.StopRain();
                    wc.StopBloodRain();
                    wc.ClearWeatherEffects();
                    DevCheatState.Notify("天气已切换为：晴朗无雨");
                }
                else if (mode == 1)
                {
                    DevCheatState.LockClearWeather = false;
                    wc.StopBloodRain();
                    wc.StartRaining(0.5f);
                    DevCheatState.Notify("天气已切换为：降雨");
                }
                else if (mode == 2)
                {
                    DevCheatState.LockClearWeather = false;
                    wc.StartBloodRain(180f);
                    DevCheatState.Notify("天气已切换为：血雨");
                }
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("切换天气失败: " + ex.Message);
            }
        }

        // ==================== 纯内存全图去迷雾 ====================

        public static void SetFullMapReveal(bool enabled)
        {
            DevCheatState.RevealFullMap = enabled;
            try
            {
                if (_activeMapPanel != null && _activeMapPanel.gameObject != null && _activeMapPanel.gameObject.activeInHierarchy)
                {
                    _activeMapPanel.GenerateMap();
                }
            }
            catch { }
            try
            {
                var mini = MinimapPanel._instance;
                if (mini != null && mini.gameObject != null && mini.gameObject.activeInHierarchy)
                {
                    mini.RebindCellTextures();
                    mini.RefreshChunkCells();
                }
            }
            catch { }
            DevCheatState.Notify(enabled
                ? "测试全图视野已开启：地图无迷雾显示全岛（纯内存零改档）"
                : "已恢复原版战争迷雾与真实探索进度");
        }

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.IsChunkExplored), new Type[] { typeof(Vector2Int) })]
        [HarmonyPrefix]
        public static bool OnMapPanelIsChunkExploredPrefix(ref bool __result)
        {
            if (DevCheatState.RevealFullMap)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(MinimapPanel), nameof(MinimapPanel.IsChunkExploredMinimap), new Type[] { typeof(Vector2Int) })]
        [HarmonyPrefix]
        public static bool OnMinimapIsChunkExploredPrefix(ref bool __result)
        {
            if (DevCheatState.RevealFullMap)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.Init))]
        [HarmonyPostfix]
        public static void OnMapPanelInitPostfix(MapPanel __instance)
        {
            _activeMapPanel = __instance;
        }

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.OnDestroy))]
        [HarmonyPrefix]
        public static void OnMapPanelDestroyTrackPrefix(MapPanel __instance)
        {
            if (__instance == _activeMapPanel)
            {
                _activeMapPanel = null;
            }
        }

        // ==================== 载具维护与刷车 ====================

        public static BasicVehicle FindNearestOrDrivenVehicle(float maxDistance = 24f)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null) return null;
            if (player.isDriving && player.drivingVehicle != null) return player.drivingVehicle;

            var live = BasicVehicle.s_liveVehicles;
            if (live == null || live.Count == 0) return null;

            Vector2 pPos = player.transform.position;
            float bestSq = maxDistance * maxDistance;
            BasicVehicle best = null;
            for (int i = 0; i < live.Count; i++)
            {
                var v = live[i];
                if (v == null || v.gameObject == null || !v.gameObject.activeInHierarchy) continue;
                Vector2 vPos = v.transform.position;
                float sq = (vPos - pPos).sqrMagnitude;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    best = v;
                }
            }
            return best;
        }

        public static void RefillVehicleResourcesOnly(BasicVehicle veh)
        {
            if (veh == null) return;
            try
            {
                var vd = veh.vehicleData;
                if (vd != null && vd.vehiclePartDatas != null)
                {
                    float tankMax = Mathf.Max(veh.vehicleFuelTankSize, vd.vehicleFuelTankSize, 60f);
                    for (int i = 0; i < vd.vehiclePartDatas.Count; i++)
                    {
                        var part = vd.vehiclePartDatas[i];
                        if (part == null) continue;
                        if (part.vehiclePartType == VehiclePartType.FuelTank)
                        {
                            part.fuel = tankMax;
                        }
                        if (part.IsBatteryPowerManaged())
                        {
                            float cap = part.GetBatteryCapacity();
                            if (cap > 0f) part.SetBatteryPower(cap);
                        }
                    }
                }
            }
            catch { }
        }

        public static void RepairAndRefillNearestVehicle()
        {
            var veh = FindNearestOrDrivenVehicle(30f);
            if (veh == null)
            {
                DevCheatState.Notify("周围 30 米内没有可维护的载具（请先靠近或坐上载具）");
                return;
            }

            try
            {
                var vd = veh.vehicleData;
                if (vd != null && vd.vehiclePartDatas != null)
                {
                    float tankMax = Mathf.Max(veh.vehicleFuelTankSize, vd.vehicleFuelTankSize, 60f);
                    float bodyMax = veh.vehicleBodyWorkHP > 10f ? veh.vehicleBodyWorkHP : 100f;
                    for (int i = 0; i < vd.vehiclePartDatas.Count; i++)
                    {
                        var part = vd.vehiclePartDatas[i];
                        if (part == null) continue;
                        if (part.maxhp > 0f) part.hp = part.maxhp;
                        part.durability = 1f;
                        if (part.vehiclePartType == VehiclePartType.BodyWork && part.maxhp > bodyMax)
                        {
                            bodyMax = part.maxhp;
                        }
                        if (part.vehiclePartType == VehiclePartType.FuelTank)
                        {
                            part.fuel = tankMax;
                        }
                        if (part.IsBatteryPowerManaged())
                        {
                            float cap = part.GetBatteryCapacity();
                            if (cap > 0f) part.SetBatteryPower(cap);
                        }
                    }
                    vd.vehicleDurabilityTemp = 1f;
                    if (veh.bodyworkData != null && veh.bodyworkData.maxhp > 0f)
                    {
                        veh.bodyworkData.hp = veh.bodyworkData.maxhp;
                    }
                }

                try { veh.RefreshBatteryParts(); } catch { }
                try { veh.RefreshVehicleAppearance(); } catch { }
                try { veh.RefreshVehicleDisplay(); } catch { }
                try
                {
                    var dp = DrivingPanel._instance;
                    if (dp != null && dp.gameObject != null && dp.gameObject.activeInHierarchy)
                    {
                        dp.RefreshAllDisplay();
                    }
                }
                catch { }

                string vName = "载具";
                try { vName = veh.GetDisplayName(); } catch { }
                DevCheatState.Notify($"已完成 [{vName}] 全部位满修、满油、满电");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("载具满修满油失败: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.ConsumePackPower))]
        [HarmonyPrefix]
        public static bool OnConsumePackPowerPrefix(BasicVehicle __instance)
        {
            if (DevCheatState.LockVehicleResources && __instance != null)
            {
                var driver = __instance.driverCharacterController;
                if (driver != null && driver.isPlayer)
                {
                    return false;
                }
            }
            return true;
        }

        public static List<VehicleCatalogEntry> GetVehicleCatalog()
        {
            if (_vehicleCatalogBuilt) return _vehicleCatalog;
            var gc = GameController.instance;
            if (gc == null) return _vehicleCatalog;

            _vehicleCatalogBuilt = true;
            _vehicleCatalog.Clear();
            for (int id = 0; id < 64; id++)
            {
                try
                {
                    if (!gc.IsValidVehicleId(id)) continue;
                    var cfg = gc.GetVehiclePrefabConfig(id);
                    string vName = $"载具 #{id}";
                    if (cfg != null)
                    {
                        try
                        {
                            string dn = cfg.GetDisplayName();
                            if (!string.IsNullOrWhiteSpace(dn)) vName = dn;
                        }
                        catch { }
                    }
                    bool isElec = false;
                    try { isElec = gc.IsElectricVehicleId(id); } catch { }
                    _vehicleCatalog.Add(new VehicleCatalogEntry
                    {
                        VehicleId = id,
                        DisplayName = vName,
                        IsElectric = isElec
                    });
                }
                catch { }
            }
            return _vehicleCatalog;
        }

        public static void SpawnVehicleNearPlayer(int vehicleId)
        {
            try
            {
                var gc = GameController.instance;
                var igc = InGameController.instance;
                var mc = MapController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (gc == null || igc == null || mc == null || player == null)
                {
                    DevCheatState.Notify("不在游戏世界内");
                    return;
                }
                if (!gc.IsValidVehicleId(vehicleId))
                {
                    DevCheatState.Notify($"无效的载具 ID={vehicleId}");
                    return;
                }

                Vector2 spawnPos = (Vector2)player.transform.position + new Vector2(3.8f, 0f);
                var vd = gc.GetPristineVehicleData(vehicleId, 0f);
                if (vd == null) vd = gc.GetRandomVehicleDataById(vehicleId, 0f, false);
                if (vd == null)
                {
                    DevCheatState.Notify($"创建载具数据失败 ID={vehicleId}");
                    return;
                }

                vd.worldCoordinate = spawnPos;
                vd.zLevel = mc.currentZLevel;
                vd.isPlayersVehicle = true;

                var chunkCoord = mc.GetChunkCoordinateByPosition(spawnPos);
                var cdm = ChunkDataManager.instance;
                if (cdm != null)
                {
                    try { cdm.LoadChunkData(chunkCoord); } catch { }
                }

                var chunk = mc.GetChunkByCoordinate(chunkCoord);
                var spawned = igc.AddVehicle(vd, chunk, true);
                if (spawned != null)
                {
                    RefillVehicleResourcesOnly(spawned);
                    string vName = $"#{vehicleId}";
                    try { vName = spawned.GetDisplayName(); } catch { }
                    DevCheatState.Notify($"已在身旁刷出满状态载具：{vName}");
                }
                else
                {
                    DevCheatState.Notify($"生成载具失败 ID={vehicleId}");
                }
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("刷出载具失败: " + ex.Message);
            }
        }

        // ==================== 全物品图鉴搜索刷取器（严格保留 ID=0 木材） ====================

        public static List<ItemCatalogEntry> GetItemCatalog()
        {
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return _itemCatalog;

            int curCount = im.itemAttrDic.Count;
            if (curCount == _itemCatalogSourceCount && _itemCatalog.Count > 0)
            {
                return _itemCatalog;
            }

            _itemCatalogSourceCount = curCount;
            _itemCatalog.Clear();

            foreach (var kv in im.itemAttrDic)
            {
                try
                {
                    var attr = kv.Value;
                    if (attr == null) continue;
                    // 铁律：木材 ID 为 0，仅过滤负数 ID
                    if (attr.itemId < 0) continue;

                    string nameZh = "";
                    string nameEn = "";
                    try { nameZh = attr.ItemName ?? attr.itemName ?? ""; } catch { nameZh = attr.itemName ?? ""; }
                    try { nameEn = attr.ItemName_EN ?? attr.itemName ?? ""; } catch { nameEn = attr.itemName ?? ""; }

                    if (string.IsNullOrWhiteSpace(nameZh) && string.IsNullOrWhiteSpace(nameEn)) continue;
                    string primary = !string.IsNullOrWhiteSpace(nameZh) ? nameZh.Trim() : nameEn.Trim();
                    string secondary = !string.IsNullOrWhiteSpace(nameEn) ? nameEn.Trim() : primary;

                    // 仅过滤既 hiddenItem 又完全无重无价的内部虚拟占位道具（不误杀生肉/鲜鱼/熟食）
                    if (attr.hiddenItem && attr.weight <= 0.0001f && attr.itemPrice <= 0.0001f && attr.stackNumber <= 1 &&
                        (primary.Contains("空手") || secondary.IndexOf("Unarmed", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        continue;
                    }

                    string py = BuildPinyinInitials(primary);
                    string lower = (attr.itemId.ToString() + " " + primary + " " + secondary + " " + py).ToLowerInvariant();
                    bool isMod = !string.IsNullOrEmpty(attr.modGuid) || attr.itemId >= 100000;

                    _itemCatalog.Add(new ItemCatalogEntry
                    {
                        ItemId = attr.itemId,
                        DisplayName = primary,
                        EnglishName = secondary,
                        PinyinInitials = py,
                        SearchLower = lower,
                        Type = attr.itemType,
                        StackNumber = Math.Max(1, attr.stackNumber),
                        IsMod = isMod,
                        AttrRef = attr
                    });
                }
                catch { }
            }

            _itemCatalog.Sort((a, b) => a.ItemId.CompareTo(b.ItemId));
            return _itemCatalog;
        }

        public static int GiveItemToPlayer(int itemId, int amount)
        {
            if (itemId < 0 || amount <= 0) return 0;
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || im == null || gc.playerCharacter == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return 0;
            }

            var attr = im.GetItemAttrById(itemId) ?? im.FindItemAttrById(itemId);
            if (attr == null)
            {
                DevCheatState.Notify($"找不到物品 ID={itemId}");
                return 0;
            }

            int stackMax = Math.Max(1, attr.stackNumber);
            int left = amount;
            int given = 0;

            while (left > 0)
            {
                int batch = Math.Min(left, stackMax);
                var data = im.GetRandomDataByAttr(attr, false, true);
                if (data == null) break;
                data.itemNumberFloat = batch;
                data.durability = 1f;
                gc.AddItemToPlayer(data, true);
                given += batch;
                left -= batch;
            }

            try { gc.RefreshInventoryPanels(); } catch { }
            return given;
        }

        private static string BuildPinyinInitials(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
                else if (ch >= 0x4E00 && ch <= 0x9FA5)
                {
                    sb.Append(GetHanziInitial(ch));
                }
            }
            return sb.ToString();
        }

        private static char GetHanziInitial(char ch)
        {
            if (PinyinCharCache.TryGetValue(ch, out char cached)) return cached;

            string s = ch.ToString();
            int lo = 0;
            int hi = PinyinBoundaries.Length - 1;
            char res = 'z';

            if (ZhCnCompare.Compare(s, PinyinBoundaries[0], CompareOptions.None) < 0)
            {
                res = ch;
            }
            else
            {
                while (lo <= hi)
                {
                    int mid = (lo + hi) >> 1;
                    int cmp = ZhCnCompare.Compare(s, PinyinBoundaries[mid], CompareOptions.None);
                    if (cmp >= 0)
                    {
                        res = PinyinLetters[mid];
                        lo = mid + 1;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }
            }

            if (PinyinCharCache.Count < 4096) PinyinCharCache[ch] = res;
            return res;
        }
    }
}
