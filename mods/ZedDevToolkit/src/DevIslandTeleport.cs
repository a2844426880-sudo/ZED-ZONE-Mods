using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using ZedZone.Net;

namespace ZedDevToolkit
{
    /// <summary>
    /// 沙盒 1 岛 / 2 岛一键安全跨岛直传状态机（零开船过场，全原版数据切岛流程，不破坏原版小船）。
    /// </summary>
    internal static class DevIslandTeleport
    {
        private enum SwitchPhase
        {
            Idle = 0,
            WaitSurfaceFloor,
            SaveOldIsland,
            SwapAndInitMap,
            WaitMapInit,
            PositionAndLoadChunks,
            WaitLandingChunks,
            FinalizeAndSave,
            WaitFinalSave
        }

        private static SwitchPhase _phase = SwitchPhase.Idle;
        private static int _sourceIsland;
        private static int _targetIsland;
        private static string _saveId = "";
        private static float _phaseStartTime;
        private static bool _saveTriggered;
        private static int _saveTriggerFrame;
        private static Vector2 _targetLandingPos;
        private static float _nextChunkRefreshTime;

        // 记录同一个存档在 1 岛、2 岛最后一次离岛前的地表位置，便于反复横跳直达上次站点
        private static readonly Dictionary<string, Vector2> _lastSurfacePosByKey =
            new Dictionary<string, Vector2>(16, StringComparer.Ordinal);

        public static bool IsSwitching => _phase != SwitchPhase.Idle;
        public static string StatusText { get; private set; } = "";

        public static void ResetRuntimeState()
        {
            _phase = SwitchPhase.Idle;
            _sourceIsland = 0;
            _targetIsland = 0;
            _saveId = "";
            _phaseStartTime = 0f;
            _saveTriggered = false;
            _saveTriggerFrame = 0;
            _targetLandingPos = Vector2.zero;
            _nextChunkRefreshTime = 0f;
            StatusText = "";
        }

        /// <summary>
        /// 返回当前所在岛屿索引：0 = 第 1 岛（主岛），1 = 第 2 岛，-1 = 不在游戏中。
        /// </summary>
        public static int GetCurrentIslandIndex()
        {
            try
            {
                var gc = GameController.instance;
                var gd = gc != null ? gc.gameData : null;
                if (gd == null || gc.playerCharacter == null) return -1;
                return gd.isOnSecondIsland ? 1 : 0;
            }
            catch
            {
                return -1;
            }
        }

        public static bool IsStoryModeActive()
        {
            try
            {
                var gd = GameController.instance != null ? GameController.instance.gameData : null;
                return gd != null && gd.isStoryMode;
            }
            catch
            {
                return false;
            }
        }

        public static bool RequestSwitchIsland(int targetIsland)
        {
            if (targetIsland != 0 && targetIsland != 1)
            {
                DevCheatState.Notify("目标岛屿编号无效");
                return false;
            }

            if (IsSwitching)
            {
                DevCheatState.Notify("正在执行跨岛切换，请稍候完成");
                return false;
            }

            var gc = GameController.instance;
            var mc = MapController.instance;
            var igc = InGameController.instance;
            if (gc == null || mc == null || igc == null)
            {
                DevCheatState.Notify("当前不在游戏世界内，无法跨岛传送");
                return false;
            }

            var gd = gc.gameData;
            var player = gc.playerCharacter;
            if (gd == null || player == null)
            {
                DevCheatState.Notify("未找到角色或存档数据，无法跨岛传送");
                return false;
            }

            if (NetworkManager.isOnline)
            {
                DevCheatState.Notify("联机模式暂不支持跨岛直传，请切回单人模式");
                return false;
            }

            if (gd.isStoryMode)
            {
                DevCheatState.Notify("当前为剧情模式，仅沙盒存档支持 1 岛与 2 岛跨岛直传");
                return false;
            }

            if (player.deadFlag || player.netDeadFlag)
            {
                DevCheatState.Notify("角色死亡状态下无法跨岛传送");
                return false;
            }

            if (mc.IsChangingFloor)
            {
                DevCheatState.Notify("正在切换楼层中，请稍候再跨岛");
                return false;
            }

            if (mc.isMapSwitchMode)
            {
                DevCheatState.Notify("地图仍在切换加载中，请稍候再试");
                return false;
            }

            var vm = SecondIslandVoyageManager._instance;
            if ((vm != null && vm.isVoyaging) || SecondIslandVoyageManager.IsPreparingDeparture)
            {
                DevCheatState.Notify("正在执行原版航行，请等待航行结束");
                return false;
            }

            int cur = gd.isOnSecondIsland ? 1 : 0;
            if (cur == targetIsland)
            {
                DevCheatState.Notify($"当前已经在第 {targetIsland + 1} 岛，无需切换");
                return false;
            }

            if (targetIsland == 0)
            {
                var sidCheck = gd.secondIslandData;
                if (sidCheck == null || sidCheck.inactiveMapConfigData == null || sidCheck.inactiveMapConfigData.mapData == null)
                {
                    DevCheatState.Notify("未找到第 1 岛存档数据，已取消切换");
                    return false;
                }
            }

            string saveId = gd.id ?? "";
            string curKey = saveId + "|" + cur;
            Vector3 curPos = player.transform.position;
            if (mc.currentZLevel == 0 || !_lastSurfacePosByKey.ContainsKey(curKey))
            {
                _lastSurfacePosByKey[curKey] = new Vector2(curPos.x, curPos.y);
            }

            // 先关闭调试面板与 PDA 大地图，防止跨岛期间阻塞输入或残留旧岛贴图
            try { DevToolkitPanelUI.SetPanelOpen(false); } catch { }
            try
            {
                var pda = PDAPanel._instance;
                if (pda != null && pda.gameObject != null && pda.gameObject.activeInHierarchy)
                {
                    pda.ClosePanel();
                }
            }
            catch { }

            // 切岛前若正在驾车，先下车以便随后把载具安全释放回当前岛区块
            if (player.isDriving)
            {
                try { player.GetOutVehicle(); }
                catch (Exception ex) { ZedDevToolkitPlugin.LogWarn("跨岛前退出载具提示: " + ex.Message); }
            }

            DevCheatState.ArmTeleportGrace(35f);
            _sourceIsland = cur;
            _targetIsland = targetIsland;
            _saveId = saveId;
            _saveTriggered = false;
            _saveTriggerFrame = 0;
            _targetLandingPos = Vector2.zero;
            _nextChunkRefreshTime = 0f;

            if (mc.currentZLevel != 0)
            {
                try
                {
                    mc.ChangeMapZLevel(0);
                    EnterPhase(SwitchPhase.WaitSurfaceFloor,
                        $"正在跨岛传送至第 {targetIsland + 1} 岛：返回地表 (1/6)...");
                }
                catch (Exception ex)
                {
                    ZedDevToolkitPlugin.LogWarn("切换回地表异常: " + ex.Message);
                    BeginSaveOldIsland(igc, gd);
                }
            }
            else
            {
                BeginSaveOldIsland(igc, gd);
            }

            return true;
        }

        public static void Tick()
        {
            if (_phase == SwitchPhase.Idle) return;

            try
            {
                var gc = GameController.instance;
                var mc = MapController.instance;
                var igc = InGameController.instance;
                var gd = gc != null ? gc.gameData : null;
                var player = gc != null ? gc.playerCharacter : null;

                if (gc == null || mc == null || igc == null || gd == null || player == null)
                {
                    ZedDevToolkitPlugin.LogWarn("跨岛状态机检测到游戏世界已卸载，自动复位");
                    ResetRuntimeState();
                    return;
                }

                DevCheatState.ArmTeleportGrace(15f);
                float elapsed = Time.unscaledTime - _phaseStartTime;

                switch (_phase)
                {
                    case SwitchPhase.WaitSurfaceFloor:
                        if ((mc.currentZLevel == 0 && !mc.IsChangingFloor) || elapsed >= 8f)
                        {
                            BeginSaveOldIsland(igc, gd);
                        }
                        break;

                    case SwitchPhase.SaveOldIsland:
                        if (!_saveTriggered)
                        {
                            if (!igc.isSaveInProgress)
                            {
                                igc.SaveCurrentGameData(gd.saveSlotIndex, true, null);
                                _saveTriggered = true;
                                _saveTriggerFrame = Time.frameCount;
                            }
                            else if (elapsed >= 8f)
                            {
                                _saveTriggered = true;
                                _saveTriggerFrame = Time.frameCount;
                            }
                        }
                        else if ((Time.frameCount >= _saveTriggerFrame + 2 && !igc.isSaveInProgress) || elapsed >= 15f)
                        {
                            EnterPhase(SwitchPhase.SwapAndInitMap,
                                $"正在跨岛传送至第 {_targetIsland + 1} 岛：重建地图与贴图 (3/6)...");
                            ExecuteSwapAndStartMapInit(gc, mc, gd, player);
                        }
                        break;

                    case SwitchPhase.WaitMapInit:
                        if ((mc.dataInitialized && !mc.isMapSwitchMode) || elapsed >= 60f)
                        {
                            if (elapsed >= 60f)
                            {
                                ZedDevToolkitPlugin.LogWarn("等待目标岛初始化超时 (60s)，强制继续落地");
                                mc.dataInitialized = true;
                                mc.isMapSwitchMode = false;
                            }
                            ExecutePositionAndStartChunkLoad(gc, mc, gd, player);
                        }
                        break;

                    case SwitchPhase.WaitLandingChunks:
                        HoldPlayerAtLanding(gc, player, _targetLandingPos);
                        var chunkCoord = mc.GetChunkCoordinateByPosition(_targetLandingPos);
                        bool loaded = mc.GetChunkByCoordinate(chunkCoord) != null;
                        if (loaded || elapsed >= 12f)
                        {
                            if (!loaded)
                            {
                                ZedDevToolkitPlugin.LogWarn($"等待目标岛区块 {chunkCoord} 加载超时 (12s)，继续收尾");
                            }
                            ExecuteFinalizeAndSave(gc, mc, igc, gd, player);
                        }
                        else if (Time.unscaledTime >= _nextChunkRefreshTime)
                        {
                            _nextChunkRefreshTime = Time.unscaledTime + 0.35f;
                            try { mc.RefreshChunks(true); } catch { }
                        }
                        break;

                    case SwitchPhase.WaitFinalSave:
                        if ((Time.frameCount >= _saveTriggerFrame + 2 && !igc.isSaveInProgress) || elapsed >= 5f)
                        {
                            int arrivedIsland = _targetIsland + 1;
                            Vector2 arrivedPos = _targetLandingPos;
                            ResetRuntimeState();
                            DevCheatState.ArmTeleportGrace(2.5f);
                            DevCheatState.Notify($"已传送至第 {arrivedIsland} 岛 ({arrivedPos.x:F0}, {arrivedPos.y:F0})");
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogError("跨岛状态机执行异常: " + ex);
                ResetRuntimeState();
                DevCheatState.Notify("跨岛传送过程中断: " + ex.Message);
            }
        }

        private static void EnterPhase(SwitchPhase next, string status)
        {
            _phase = next;
            _phaseStartTime = Time.unscaledTime;
            StatusText = status ?? "";
        }

        private static void BeginSaveOldIsland(InGameController igc, GameData gd)
        {
            _saveTriggered = false;
            _saveTriggerFrame = Time.frameCount;
            EnterPhase(SwitchPhase.SaveOldIsland,
                $"正在跨岛传送至第 {_targetIsland + 1} 岛：保存当前岛屿进度 (2/6)...");
            try
            {
                if (!igc.isSaveInProgress)
                {
                    igc.SaveCurrentGameData(gd.saveSlotIndex, true, null);
                    _saveTriggered = true;
                    _saveTriggerFrame = Time.frameCount;
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("切岛前存盘触发异常: " + ex.Message);
                _saveTriggered = true;
            }
        }

        private static void ExecuteSwapAndStartMapInit(GameController gc, MapController mc, GameData gd, HumanCharacterController player)
        {
            if (player.isDriving)
            {
                try { player.GetOutVehicle(); } catch { }
            }

            // 目标为 2 岛时：按原版流程首次生成配置，或对已有旧版二岛执行发船前重建检查（不触碰玩家岸边小船）
            if (_targetIsland == 1)
            {
                if (gd.secondIslandData == null ||
                    gd.secondIslandData.inactiveMapConfigData == null ||
                    gd.secondIslandData.inactiveMapConfigData.mapData == null)
                {
                    int seed = SecondIslandVoyageManager.GetSecondIslandSeed(gd);
                    MapConfigData cfg2 = SecondIslandGenerator.CreateSecondIslandConfig(seed);
                    if (cfg2 == null || cfg2.mapData == null || string.IsNullOrEmpty(cfg2.mapId))
                    {
                        ResetRuntimeState();
                        DevCheatState.Notify("生成第 2 岛地图数据失败，已安全取消切换");
                        return;
                    }

                    if (gd.secondIslandData == null)
                    {
                        var sidNew = new SecondIslandData();
                        sidNew.island2MapId = cfg2.mapId;
                        sidNew.inactiveMapConfigData = cfg2;
                        sidNew.homeBoatPos = new Vector2(player.transform.position.x, player.transform.position.y);
                        sidNew.bossDefeated = new Il2CppStructArray<bool>(3);
                        sidNew.progressLayoutVersion = 3;
                        gd.secondIslandData = sidNew;
                        gd.activeIslandIndex = 0;
                    }
                    else
                    {
                        gd.secondIslandData.island2MapId = cfg2.mapId;
                        gd.secondIslandData.inactiveMapConfigData = cfg2;
                    }
                }
                else
                {
                    try
                    {
                        if (SecondIslandRebuild.NeedsRebuildOnDepart(gd))
                        {
                            SecondIslandRebuild.RebuildBeforeDeparture(gd);
                        }
                    }
                    catch (Exception ex)
                    {
                        ZedDevToolkitPlugin.LogWarn("二岛结构重建检查异常（将继续切岛）: " + ex.Message);
                    }
                }
            }

            var sid = gd.secondIslandData;
            if (sid == null || sid.inactiveMapConfigData == null || sid.inactiveMapConfigData.mapData == null)
            {
                ResetRuntimeState();
                DevCheatState.Notify("目标岛屿配置为空，已取消切换");
                return;
            }

            // 1. 先把当前岛上的玩家载具安全写回当前岛所在 ChunkData，避免丢车或把车带到错误的岛
            try
            {
                BasicVehicle.ReleasePlayersVehiclesForIslandSwitch();
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("释放原岛载具异常: " + ex.Message);
            }

            // 2. 清理旧岛场景区块、Tilemap、RuleTileCache 与对象池
            mc.CleanupForMapSwitch();

            // 3. 正式交换激活岛屿配置与索引
            MapConfigData prevCfg = gd.mapConfigData;
            gd.mapConfigData = sid.inactiveMapConfigData;
            sid.inactiveMapConfigData = prevCfg;
            gd.activeIslandIndex = _targetIsland;
            if (_targetIsland == 1)
            {
                sid.hasArrivedOnce = true;
            }

            // 4. 清理旧岛非玩家角色、GOAP NPC 与尸潮（不触发 StoryModeManager 懒单例）
            ClearNonPlayerActorsSafely(gc, player);

            // 5. 按目标岛 mapSize 同步 MapController.mapSizeX / mapSizeY
            SyncMapDimensionsFromConfig(gd.mapConfigData.mapSize);

            // 6. 绑定新岛 MapData 并执行重载 + 清色调 + 复位已存在的大地图初始化状态
            mc.mapData = gd.mapConfigData.mapData;
            mc.ReloadMapData();

            try
            {
                var cpf = ColorPaletteFeature.instance;
                if (cpf != null)
                {
                    cpf.ClearGlobalTone(0f);
                }
            }
            catch { }

            ResetExistingMapPanelIfPresent();

            // 7. 启动原版异步地图建图协程（内部自动调用 TerrainTileSetSwitcher、生成道路与基底层/迷雾/二岛区域）
            mc.dataInitialized = false;
            mc.isMapSwitchMode = true;
            EnterPhase(SwitchPhase.WaitMapInit,
                $"正在跨岛传送至第 {_targetIsland + 1} 岛：重建地图与贴图 (3/6)...");
            mc.StartCoroutine(mc.InitMapTextureForSwitch());
        }

        private static void ClearNonPlayerActorsSafely(GameController gc, HumanCharacterController player)
        {
            var smm = StoryModeManager._instance;
            if (smm != null)
            {
                try
                {
                    smm.DestroyNonPlayerCharacters(gc);
                    return;
                }
                catch (Exception ex)
                {
                    ZedDevToolkitPlugin.LogWarn("调用 StoryModeManager.DestroyNonPlayerCharacters 异常，改走兜底清理: " + ex.Message);
                }
            }

            try
            {
                var goap = GOAPNPCManager.instance;
                if (goap != null)
                {
                    goap.DisableAllActiveNPCs();
                    goap.OnIslandChanged();
                }
            }
            catch { }

            try
            {
                var chars = gc.characterList;
                if (chars != null)
                {
                    for (int i = chars.Count - 1; i >= 0; i--)
                    {
                        var ch = chars[i];
                        if (ch != null && (ch == player || ch.isPlayer)) continue;
                        if (ch != null && ch.gameObject != null)
                        {
                            try { UnityEngine.Object.Destroy(ch.gameObject); } catch { }
                        }
                        chars.RemoveAt(i);
                    }
                }
            }
            catch { }

            try
            {
                var ais = gc.aiList;
                if (ais != null)
                {
                    for (int i = ais.Count - 1; i >= 0; i--)
                    {
                        var ai = ais[i];
                        if (ai != null)
                        {
                            var bcc = ai.character;
                            if (bcc != null && (bcc == player || bcc.isPlayer)) continue;
                            if (ai.gameObject != null)
                            {
                                try { UnityEngine.Object.Destroy(ai.gameObject); } catch { }
                            }
                        }
                        ais.RemoveAt(i);
                    }
                }
            }
            catch { }

            try { HordeZombieManager.ClearAllIfExists(); } catch { }
        }

        private static void SyncMapDimensionsFromConfig(int mapSize)
        {
            // 数值表源自 GameAssembly.dll StoryModeManager.UpdateMapSize (@ 0x1804BE490) 实证反汇编
            switch (mapSize)
            {
                case 2:
                    MapController.mapSizeX = 64;
                    MapController.mapSizeY = 40;
                    break;
                case 1:
                    MapController.mapSizeX = 32;
                    MapController.mapSizeY = 20;
                    break;
                case 0:
                    MapController.mapSizeX = 16;
                    MapController.mapSizeY = 10;
                    break;
                case -1:
                    MapController.mapSizeX = 6;
                    MapController.mapSizeY = 4;
                    break;
                case -2:
                    MapController.mapSizeX = 8;
                    MapController.mapSizeY = 6;
                    break;
            }
        }

        private static void ResetExistingMapPanelIfPresent()
        {
            try
            {
                // 严禁直接访问 UI 单例，仅从已激活/已挂载的 PDAPanel._instance 查找子面板
                var pda = PDAPanel._instance;
                if (pda == null || pda.gameObject == null) return;
                var mp = pda.GetComponentInChildren<MapPanel>(true);
                if (mp != null)
                {
                    mp.isPanelInitialized = false;
                }
            }
            catch { }
        }

        private static void ExecutePositionAndStartChunkLoad(GameController gc, MapController mc, GameData gd, HumanCharacterController player)
        {
            Vector2 landing = ResolveTargetLandingPosition(gd, mc, _targetIsland, _saveId);
            _targetLandingPos = landing;
            HoldPlayerAtLanding(gc, player, landing);

            try
            {
                player.ForceResetStandHeight();
                player.SnapStandVisual();
            }
            catch { }

            try
            {
                var cam = CameraControl.instance;
                if (cam != null)
                {
                    cam.MoveToNoLimit(new Vector3(landing.x, landing.y, cam.targetPosition.z));
                }
            }
            catch { }

            try
            {
                mc.RefreshChunks(true);
            }
            catch { }

            _nextChunkRefreshTime = Time.unscaledTime + 0.35f;
            EnterPhase(SwitchPhase.WaitLandingChunks,
                $"正在跨岛传送至第 {_targetIsland + 1} 岛：加载目标区块 (4/6)...");
        }

        private static Vector2 ResolveTargetLandingPosition(GameData gd, MapController mc, int targetIsland, string saveId)
        {
            Vector2 pos = Vector2.zero;
            bool found = false;

            string key = (saveId ?? "") + "|" + targetIsland;
            if (DevCheatState.RememberIslandReturnPos &&
                _lastSurfacePosByKey.TryGetValue(key, out Vector2 savedPos) &&
                IsFiniteVec2(savedPos))
            {
                pos = savedPos;
                found = true;
            }

            if (!found)
            {
                if (targetIsland == 1)
                {
                    try
                    {
                        if (mc.mapData != null)
                        {
                            Vector2 disembark = SecondIslandGenerator.GetPlayerDisembarkPosition(mc.mapData);
                            if (IsFiniteVec2(disembark) && disembark.sqrMagnitude > 1f)
                            {
                                pos = disembark;
                                found = true;
                            }
                        }
                    }
                    catch { }

                    if (!found)
                    {
                        try
                        {
                            if (SecondIslandGenerator.TryGetBeachLandingWorldPosition(mc, out Vector2 beach) &&
                                IsFiniteVec2(beach) && beach.sqrMagnitude > 1f)
                            {
                                pos = beach;
                                found = true;
                            }
                        }
                        catch { }
                    }
                }
                else
                {
                    try
                    {
                        if (InGameController.TryGetPlayerBornWorldPosition(out Vector2 born) && IsFiniteVec2(born))
                        {
                            pos = born;
                            found = true;
                        }
                    }
                    catch { }

                    if (!found && gd.secondIslandData != null)
                    {
                        Vector2 hb = gd.secondIslandData.homeBoatPos;
                        if (IsFiniteVec2(hb) && hb.sqrMagnitude > 1f)
                        {
                            pos = hb;
                            found = true;
                        }
                    }
                }
            }

            try
            {
                pos = MapMarkerStore.ClampToMap(pos);
            }
            catch { }

            // 无论来源坐标来自记忆还是出生/登陆点，最终均通过海洋检测与最近陆地收敛防落水
            try
            {
                Vector3 probe = new Vector3(pos.x, pos.y, 0f);
                bool inOcean = false;
                try { inOcean = mc.IsInOcean(probe); } catch { }
                Vector3 land = mc.FindNearestLandPosition(probe, 220f);
                if (IsFiniteVec3(land))
                {
                    float dist = Vector2.Distance(new Vector2(land.x, land.y), pos);
                    if (inOcean || dist <= 22f)
                    {
                        pos = new Vector2(land.x, land.y);
                    }
                }
            }
            catch { }

            return pos;
        }

        private static void HoldPlayerAtLanding(GameController gc, HumanCharacterController player, Vector2 pos)
        {
            try
            {
                if (player.m_rigidbody != null)
                {
                    player.m_rigidbody.velocity = Vector2.zero;
                    player.m_rigidbody.position = pos;
                }
            }
            catch { }

            try
            {
                player.transform.position = new Vector3(pos.x, pos.y, player.transform.position.z);
            }
            catch { }

            try
            {
                if (player.characterData != null)
                {
                    player.characterData.SetCharacterPosition(new Vector3(pos.x, pos.y, 0f));
                }
            }
            catch { }

            try
            {
                gc.playerWorldPosition = new Vector3(pos.x, pos.y, 0f);
            }
            catch { }
        }

        private static void ExecuteFinalizeAndSave(GameController gc, MapController mc, InGameController igc, GameData gd, HumanCharacterController player)
        {
            StatusText = $"正在跨岛传送至第 {_targetIsland + 1} 岛：刷新地形与导航 (5/6)...";

            HoldPlayerAtLanding(gc, player, _targetLandingPos);
            try
            {
                player.ForceResetStandHeight();
                player.SnapStandVisual();
            }
            catch { }

            try
            {
                var cam = CameraControl.instance;
                if (cam != null)
                {
                    cam.MoveToNoLimit(new Vector3(_targetLandingPos.x, _targetLandingPos.y, cam.targetPosition.z));
                }
            }
            catch { }

            try
            {
                mc.RefreshTerrain(
                    new Vector3Int(Mathf.RoundToInt(_targetLandingPos.x), Mathf.RoundToInt(_targetLandingPos.y), 0),
                    true, true, 32, 32, false, null);
            }
            catch { }

            try
            {
                var nav = NavigateManager.instance;
                if (nav != null)
                {
                    nav.RebuildAllInRange_Sync(false);
                }
            }
            catch { }

            try
            {
                var goap = GOAPNPCManager.instance;
                if (goap != null)
                {
                    goap.PlaceTravelCompanionsNear(_targetLandingPos, 0);
                }
            }
            catch { }

            try
            {
                var mm = MinimapPanel._instance;
                if (mm != null)
                {
                    mm.cachedMapId = "";
                    mm.RefreshChunkCells();
                    mm.RebindCellTextures();
                    mm.RefreshPlaceIcons();
                    mm.RefreshMarkers();
                }
            }
            catch { }

            if (DevCheatState.RevealFullMap)
            {
                try { DevBuildCraftWorldPatches.SetFullMapReveal(true); } catch { }
            }

            _saveTriggered = false;
            _saveTriggerFrame = Time.frameCount;
            EnterPhase(SwitchPhase.WaitFinalSave,
                $"正在跨岛传送至第 {_targetIsland + 1} 岛：同步落盘存档 (6/6)...");
            try
            {
                if (!igc.isSaveInProgress)
                {
                    igc.SaveCurrentGameData(gd.saveSlotIndex, true, null);
                    _saveTriggered = true;
                    _saveTriggerFrame = Time.frameCount;
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("切岛完成后同步存盘异常: " + ex.Message);
            }
        }

        private static bool IsFiniteVec2(Vector2 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                   !float.IsNaN(v.y) && !float.IsInfinity(v.y);
        }

        private static bool IsFiniteVec3(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                   !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                   !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }
    }
}
