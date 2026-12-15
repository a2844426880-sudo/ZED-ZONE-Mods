using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZedTitanMech
{
    public sealed class TitanMechManager : MonoBehaviour
    {
        internal static TitanMechManager Instance;
        internal static bool IsLocalPlayerPilotingTitan;

        private static TitanMechAttachment _pilotedMech;
        private static TitanMechAttachment _pendingBoardMech;
        private static float _pendingBoardExpireAt;
        private static readonly List<TitanMechAttachment> _scratchMechs = new List<TitanMechAttachment>(8);
        private static readonly HashSet<IntPtr> _disassembledVehiclePtrs = new HashSet<IntPtr>();
        private static int _cachedHostVehicleId = -1;

        private float _nextLiveScanTime = -1f;

        public TitanMechManager(IntPtr ptr) : base(ptr) { }

        public void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void OnDestroy()
        {
            _disassembledVehiclePtrs.Clear();
            TitanNetSync.ResetSessionState();
            TitanCockpitHud.Dispose();
            TitanReconRadarHud.RestoreAndDispose();
            TitanInspectionPanelUI.Dispose();
            Titan3DPaintStudio.Dispose();
            TitanFactoryManager.ResetSessionState();
            TitanMechVfx.ClearAll();
            TitanChainsawAudio.ResetSession();
            TitanAudioSettingsUI.Dispose();
        }

        private float _nextOnGuiErrLogAt;

        public void OnGUI()
        {
            try
            {
                TitanFactoryUI.DrawOnGUI();
                TitanAudioSettingsUI.DrawOnGUI();
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime >= _nextOnGuiErrLogAt)
                {
                    _nextOnGuiErrLogAt = Time.unscaledTime + 5.0f;
                    ZedTitanMechPlugin.LogError("OnGUI 异常: " + ex);
                }
            }
        }

        public void Update()
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null || !GameController.initFinishFlag || gc.playerCharacter == null)
                {
                    _disassembledVehiclePtrs.Clear();
                    TitanNetSync.ResetSessionState();
                    IsLocalPlayerPilotingTitan = false;
                    _pilotedMech = null;
                    TitanCockpitHud.SyncHud(false, null);
                    TitanReconRadarHud.SyncRadar(false, null);
                    TitanInspectionPanelUI.Dispose();
                    TitanChainsawAudio.StopImmediate();
                    TitanMechVfx.ClearAll();
                    if (TitanFactoryUI.IsOpen) TitanFactoryUI.Close();
                    if (Titan3DPaintStudio.IsOpen) Titan3DPaintStudio.Close(false);
                    if (TitanAudioSettingsUI.IsOpen) TitanAudioSettingsUI.Close();
                    return;
                }

                TitanL10n.RefreshAutoLanguageIfNeeded(false);
                TitanNetSync.TickUpdate();
                TitanAudioSettingsUI.HandleUpdateHotkeys();
                TitanAudioSettingsUI.TickPreviewAudio();
                TitanFactoryUI.HandleUpdateHotkeys();
                Titan3DPaintStudio.TickUpdate();
                TitanInspectionPanelUI.TickUpdate();
                if (_pendingBoardMech != null && !TitanFactoryUI.IsOpen)
                {
                    var pending = _pendingBoardMech;
                    float expAt = _pendingBoardExpireAt;
                    _pendingBoardMech = null;
                    if (Time.unscaledTime <= expAt)
                    {
                        TryBoardMechImmediate(pending);
                    }
                }
                TitanFactoryManager.UpdateAllFactories();
                if (Time.timeScale > 0.001f)
                    TitanMechVfx.TickAll(Time.deltaTime);

                var player = gc.playerCharacter;

                if (Time.unscaledTime >= _nextLiveScanTime)
                {
                    _nextLiveScanTime = Time.unscaledTime + 0.35f;
                    ScanAndAttachLiveMechs();
                }

                if (player.isDriving && player.drivingVehicle != null &&
                    TitanMechAttachment.TryGet(player.drivingVehicle, out var drivenMech))
                {
                    IsLocalPlayerPilotingTitan = true;
                    _pilotedMech = drivenMech;
                    try
                    {
                        var dp = DrivingPanel._instance;
                        if (dp != null && dp.gameObject != null && dp.gameObject.activeSelf)
                        {
                            dp.ClosePanel();
                        }
                    }
                    catch { }
                }
                else
                {
                    IsLocalPlayerPilotingTitan = false;
                    _pilotedMech = null;
                }

                bool blockingUi = IsBlockingUIOpen();
                bool showHud = IsLocalPlayerPilotingTitan && !blockingUi;
                TitanCockpitHud.SyncHud(showHud, _pilotedMech);
                bool reconRadar = showHud && _pilotedMech != null &&
                    string.Equals(_pilotedMech.Loadout?.TorsoId, "torso_recon", StringComparison.Ordinal);
                TitanReconRadarHud.SyncRadar(reconRadar, _pilotedMech);

                if (Time.timeScale <= 0.001f || blockingUi) return;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] Manager Update 异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static void ScanAndAttachLiveMechs()
        {
            try
            {
                var list = BasicVehicle.s_liveVehicles;
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var v = list[i];
                    if (v == null || TitanMechAttachment.TryGet(v, out _)) continue;
                    if (IsMechVehicleData(v.vehicleData))
                    {
                        EnsureMechAttached(v);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] ScanAndAttachLiveMechs 异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static bool IsMechVehicleData(VehicleData vd)
        {
            if (vd == null) return false;
            if (vd.inventoryData != null)
            {
                string pid = vd.inventoryData.inventoryId;
                if (!string.IsNullOrEmpty(pid) &&
                    pid.StartsWith(TitanMechAttachment.MechPersistPrefix, StringComparison.Ordinal))
                {
                    return true;
                }

                string title = vd.inventoryData.inventoryTitleName;
                if (!string.IsNullOrEmpty(title) &&
                    title.StartsWith("重装泰坦机甲", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            // Legacy migration for v1.0.0–v1.2.0 saves before inventoryId tagging (host car had autopilotOff + bodywork maxhp >= 18000)
            try
            {
                if (vd.autopilotOff)
                {
                    var bw = vd.GetPartDataByPartType(VehiclePartType.BodyWork);
                    if (bw != null && bw.maxhp >= 15000f)
                    {
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }

        [HideFromIl2Cpp]
        internal static bool TryGetMechFromInteractObject(GameObject go, out TitanMechAttachment mech)
        {
            mech = null;
            if (go == null) return false;
            var veh = go.GetComponentInParent<BasicVehicle>();
            if (veh == null)
            {
                try { veh = BasicVehicle.FindByInteractAnchor(go); } catch { }
            }
            if (veh == null) return false;
            if (TitanMechAttachment.TryGet(veh, out mech)) return true;
            if (IsMechVehicleData(veh.vehicleData))
            {
                mech = EnsureMechAttached(veh);
                return mech != null;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool TryGetMechFromInteractObject(Il2CppSystem.Object obj, out TitanMechAttachment mech)
        {
            mech = null;
            if (obj == null) return false;
            var bv = obj.TryCast<BasicVehicle>();
            if (bv != null) return TryGetMechFromInteractObject(bv.gameObject, out mech);
            var go = obj.TryCast<GameObject>();
            if (go != null) return TryGetMechFromInteractObject(go, out mech);
            var comp = obj.TryCast<Component>();
            if (comp != null) return TryGetMechFromInteractObject(comp.gameObject, out mech);
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsBlockingUIOpen()
        {
            try
            {
                if (TitanFactoryUI.IsOpen || Titan3DPaintStudio.IsOpen) return true;
                if (Time.timeScale <= 0.001f) return true;
                var gc = GameController.instance;
                if (gc != null && gc.isSoftPaused) return true;

                // Strictly read static ._instance fields only (NEVER .instance lazy singletons!)
                if (IsMonoActive(PauseMenuPanel._instance)) return true;
                if (IsMonoActive(GameOptionsPanel._instance)) return true;
                if (IsMonoActive(GameplaySettingsPanel._instance)) return true;
                if (IsMonoActive(KeyMappingPanel._instance)) return true;
                if (IsMonoActive(GamepadKeyMappingPanel._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameSave._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameLoad._instance)) return true;
                if (IsMonoActive(WeaponModifyPanel._instance)) return true;
                if (IsMonoActive(VehicleInspectionPanel._instance)) return true;
                if (IsMonoActive(VehicleSprayPanel._instance)) return true;
                if (IsMonoActive(TradePanel._instance)) return true;
                if (IsMonoActive(SkillTreePanel._instance)) return true;
                if (IsMonoActive(TechTreePanel._instance)) return true;
                if (IsMonoActive(NPCDialogPanel._instance)) return true;
                if (IsMonoActive(DialoguePanel._instance)) return true;
                if (IsMonoActive(SleepingPanel._instance)) return true;
                if (IsMonoActive(ComputerPanel._instance)) return true;
                if (IsMonoActive(DOSPanel._instance)) return true;

                var tip = TextInputPanel._instance;
                if (tip != null && !tip.closed && IsMonoActive(tip)) return true;
                if (InlineRenameField.IsOpen) return true;

                var invPanel = PlayerInventoryPanel._instance;
                if (IsMonoActive(invPanel) && IsCanvasVisible(invPanel)) return true;

                var lootPanel = LootInventoryPanel._instance;
                if (IsMonoActive(lootPanel) && IsCanvasVisible(lootPanel)) return true;

                var craftPanel = CraftPanel._instance;
                if (IsMonoActive(craftPanel) && IsCanvasVisible(craftPanel)) return true;

                var cons = ConstructionPanel._instance;
                if (cons != null && cons.built && IsMonoActive(cons)) return true;

                var codex = ItemCodexPanel._instance;
                if (codex != null && codex.built && ItemCodexPanel.IsOpen && IsMonoActive(codex)) return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsPointerOverBlockingUI()
        {
            try
            {
                if (TitanAudioSettingsUI.IsScreenPointOverUI(Input.mousePosition)) return true;
                if (TitanFactoryUI.IsOpen && TitanFactoryUI.IsScreenPointOverUI(Input.mousePosition)) return true;
                var es = EventSystem.current;
                if (es != null && es.IsPointerOverGameObject()) return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool IsMonoActive(MonoBehaviour mb)
        {
            return mb != null && mb.gameObject != null && mb.gameObject.activeInHierarchy;
        }

        [HideFromIl2Cpp]
        private static bool IsCanvasVisible(MonoBehaviour mb)
        {
            if (mb == null) return false;
            var cg = mb.GetComponentInParent<CanvasGroup>();
            return cg == null || cg.alpha > 0.05f;
        }

        [HideFromIl2Cpp]
        internal static void DevSummonOrRecall(bool forceNewSpawn)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null)
            {
                ShowToast("请先载入存档进入游戏后再召唤泰坦机甲！", false);
                return;
            }

            TitanAudioSynth.EnsureInitialized();
            if (!TitanBlueprintLoader.EnsureLoaded(ZedTitanMechPlugin.ModDirectory))
            {
                ShowToast("【泰坦机甲】找不到 3D 蓝图文件 (assets/mech_blueprint.json)，请检查模组文件完整度！", true);
                return;
            }

            if (!forceNewSpawn && !IsLocalPlayerPilotingTitan)
            {
                TitanMechAttachment existing = FindBestPlayerMech(player);
                if (existing != null && existing.GetVehicle() != null)
                {
                    Vector2 recallPos = PickClearSpawnPosition(player);
                    RecallMechToPosition(existing, recallPos, player);
                    ShowToast("【重装泰坦】机甲已战术空降召唤到你身旁！靠近按 [F] 即可登舱驾驶", true);
                    return;
                }
            }

            Vector2 spawnPos = PickClearSpawnPosition(player);
            if (SpawnNewTitanMech(gc, player, spawnPos, out var spawnedMech))
            {
                try { gc.SonarWaveEffect(spawnPos, 4.8f, 20f, 5f, 0.7f, 0.35f, true); } catch { }
                try
                {
                    float stompVol = Mathf.Clamp01(0.65f * ZedTitanMechPlugin.GetMovementVolumeScale());
                    if (stompVol > 0.001f && TitanAudioSynth.ClipShockwaveStomp != null)
                        AudioSource.PlayClipAtPoint(TitanAudioSynth.ClipShockwaveStomp, spawnPos, stompVol);
                }
                catch { }
                ShowToast("【重装泰坦机甲就绪】4.65m 泰坦已空投！走近按 [F] 登舱｜左键火神炮｜右键6联榴弹｜空格重踏", true);
            }
            else
            {
                ShowToast("【重装泰坦】当前区块暂未加载就绪或找不到合适载具底盘，请站到开阔地面再试！", true);
            }
        }

        [HideFromIl2Cpp]
        internal static void DevSwitchLivery()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null)
            {
                ShowToast("请先进入游戏后再切换涂装！", false);
                return;
            }

            TitanMechAttachment target = _pilotedMech;
            if (target == null) target = FindNearestMech(player.transform.position, 14f);
            if (target == null)
            {
                ShowToast("【重装泰坦】附近或当前没有已部署的泰坦机甲，请先空投或走近机甲！", false);
                return;
            }
            target.ToggleLivery();
            TitanNetSync.BroadcastMutation(target);
            string livId = target.GetLiveryId();
            string livName = livId == "obsidian_guard"
                ? TitanL10n.L2("黑曜禁卫", "Obsidian Guard")
                : (livId == "wasteland_olive"
                    ? TitanL10n.L2("废土绿甲", "Wasteland Olive")
                    : TitanPaintThemes.GetDisplayName(livId));
            ShowToast(TitanL10n.L2($"【重装泰坦】已切换写实军工涂装：{livName}", $"[Heavy Titan] Switched livery: {livName}"), true);
        }

        [HideFromIl2Cpp]
        private static TitanMechAttachment FindBestPlayerMech(HumanCharacterController player)
        {
            TitanMechAttachment.PruneAndCollect(_scratchMechs);
            if (_scratchMechs.Count == 0 && BasicVehicle.s_liveVehicles != null)
            {
                for (int i = 0; i < BasicVehicle.s_liveVehicles.Count; i++)
                {
                    var v = BasicVehicle.s_liveVehicles[i];
                    if (v != null && IsMechVehicleData(v.vehicleData))
                    {
                        EnsureMechAttached(v);
                    }
                }
                TitanMechAttachment.PruneAndCollect(_scratchMechs);
            }
            if (_scratchMechs.Count == 0) return null;

            TitanMechAttachment best = null;
            float bestDist = float.MaxValue;
            Vector2 pPos = player.transform.position;
            for (int i = 0; i < _scratchMechs.Count; i++)
            {
                var m = _scratchMechs[i];
                var v = m.GetVehicle();
                if (v == null) continue;
                float d = Vector2.Distance(pPos, (Vector2)v.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = m;
                }
            }
            return best;
        }

        [HideFromIl2Cpp]
        internal static TitanMechAttachment FindNearestMech(Vector2 pos, float maxDist)
        {
            TitanMechAttachment.PruneAndCollect(_scratchMechs);
            TitanMechAttachment best = null;
            float bestD = maxDist;
            for (int i = 0; i < _scratchMechs.Count; i++)
            {
                var m = _scratchMechs[i];
                var v = m.GetVehicle();
                if (v == null) continue;
                float d = Vector2.Distance(pos, (Vector2)v.transform.position);
                if (d <= bestD)
                {
                    bestD = d;
                    best = m;
                }
            }
            return best;
        }

        [HideFromIl2Cpp]
        private static void RecallMechToPosition(TitanMechAttachment mech, Vector2 pos, HumanCharacterController player)
        {
            var v = mech.GetVehicle();
            if (v == null) return;
            if (v.vehicleCollisionHandler != null)
            {
                var hTf = v.vehicleCollisionHandler.transform;
                hTf.position = new Vector3(pos.x, pos.y, hTf.position.z);
                v.vehicleCollisionHandler.m_lastTickPosValid = false;
            }
            if (v.m_rigidbody != null)
            {
                v.m_rigidbody.position = pos;
                v.m_rigidbody.rotation = 0f;
                v.m_rigidbody.velocity = Vector2.zero;
                v.m_rigidbody.angularVelocity = 0f;
            }
            v.transform.position = new Vector3(pos.x, pos.y, v.transform.position.z);
            if (v.vehicleQuadObj != null)
            {
                var qTf = v.vehicleQuadObj.transform;
                qTf.position = new Vector3(pos.x, pos.y, qTf.position.z);
            }
            v.lastSanePosition = v.transform.position;
            v.lastStepSpeed = 0f;
            v.physicsAnomalyStreak = 0;
            try { v.SetVehicleEularZ(0f); } catch { }
            if (v.vehicleData != null)
            {
                v.vehicleData.coordinateX = pos.x;
                v.vehicleData.coordinateY = pos.y;
                v.vehicleData.eularAngleZ = 0f;
                v.vehicleData.zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                var gdCheck = GameController.instance != null ? (GameController.instance.gameData ?? GameController.instance._gameData) : null;
                if (gdCheck == null || !ContainsVehicleDataByPointer(gdCheck.playersVehicles, v.vehicleData))
                {
                    v.vehicleData.isPlayersVehicle = false;
                }
            }
            try { v.SetVehicleChunk(); } catch { }
            try { v.ApplyLayerVisibility(); } catch { }
            var gcNow = GameController.instance;
            SyncSingleMechPersistence(
                v,
                mech,
                gcNow != null ? (gcNow.gameData ?? gcNow._gameData) : null,
                MapController.instance,
                ChunkDataManager.instance,
                GetMaxPlayersVehicleCount());
            mech.EnsureHostVehicleSystemsHealthy();
            v.MarkVehicleVisualDirty(4);

            try { GameController.instance?.SonarWaveEffect(pos, 4.8f, 20f, 5f, 0.7f, 0.35f, true); } catch { }
            try
            {
                float stompVol = Mathf.Clamp01(0.65f * ZedTitanMechPlugin.GetMovementVolumeScale());
                if (stompVol > 0.001f && TitanAudioSynth.ClipShockwaveStomp != null)
                    AudioSource.PlayClipAtPoint(TitanAudioSynth.ClipShockwaveStomp, pos, stompVol);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static bool SpawnNewTitanMech(GameController gc, HumanCharacterController player, Vector2 pos, out TitanMechAttachment mech)
        {
            mech = null;
            int hostId = PickClosedCabinHostVehicleId(gc);
            if (hostId < 0)
            {
                ZedTitanMechPlugin.LogSource?.LogError("[ZedTitanMech] 未找到任何可用的载具底盘 ID。");
                return false;
            }

            BasicChunk targetChunk = null;
            ChunkData chunkData = null;
            var mc = MapController.instance;
            if (mc != null)
            {
                try
                {
                    Vector2Int coord = mc.GetChunkCoordinateByPosition(pos);
                    targetChunk = mc.GetChunkByCoordinate(coord);
                    if (targetChunk == null)
                    {
                        Vector2Int pCoord = mc.GetChunkCoordinateByPosition((Vector2)player.transform.position);
                        targetChunk = mc.GetChunkByCoordinate(pCoord);
                        coord = pCoord;
                    }
                    if (targetChunk != null) chunkData = targetChunk.chunkData;
                    if (chunkData == null && mc.chunkDataCache != null)
                    {
                        mc.chunkDataCache.TryGetValue(coord, out chunkData);
                    }
                }
                catch (Exception ex)
                {
                    ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 查询区块异常: " + ex.Message);
                }
            }

            VehicleData vd = gc.GetPristineVehicleData(hostId, 0f) ?? gc.GetRandomVehicleDataById(hostId, 0f, false);
            if (vd == null)
            {
                ZedTitanMechPlugin.LogSource?.LogError($"[ZedTitanMech] 无法生成寄主载具数据: hostId={hostId}");
                return false;
            }

            vd.coordinateX = pos.x;
            vd.coordinateY = pos.y;
            vd.eularAngleZ = 0f;
            vd.zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            vd.isPlayersVehicle = false;
            vd.autopilotOff = true;
            vd.isHeadLightOn = false;
            if (vd.inventoryData != null)
            {
                vd.inventoryData.inventoryId = TitanMechAttachment.BuildPersistentId("wasteland_olive");
                vd.inventoryData.inventoryTitleName = TitanMechAttachment.BuildTitleForLivery("wasteland_olive");
            }
            vd.vehicleFuelTankSize = Mathf.Max(vd.vehicleFuelTankSize, 100f);

            if (chunkData != null && chunkData.vehicleDataList != null && !chunkData.vehicleDataList.Contains(vd))
            {
                chunkData.vehicleDataList.Add(vd);
                chunkData.pendingSaveFlag = true;
            }

            BasicVehicle spawned = null;
            var igc = InGameController.instance;
            if (igc != null)
            {
                try
                {
                    spawned = igc.AddVehicle(vd, targetChunk, false);
                    if (spawned == null)
                    {
                        spawned = igc.AddVehicle(vd, targetChunk, true);
                    }
                }
                catch (Exception ex) { ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] AddVehicle 异常: " + ex.Message); }
            }
            if (spawned == null && chunkData != null)
            {
                try
                {
                    spawned = chunkData.SpawnVehicleOnLayer(vd, false);
                    if (spawned == null)
                    {
                        spawned = chunkData.SpawnVehicleOnLayer(vd, true);
                    }
                }
                catch (Exception ex) { ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] SpawnVehicleOnLayer 异常: " + ex.Message); }
            }
            if (spawned == null)
            {
                ZedTitanMechPlugin.LogSource?.LogError(
                    $"[ZedTitanMech] 生成载具失败: hostId={hostId}, igc={(igc != null)}, targetChunk={(targetChunk != null)}, chunkData={(chunkData != null)}");
                return false;
            }

            try { spawned.SetPlayersVehicle(true); } catch { }
            try { spawned.SetVehicleChunk(); } catch { }
            try { spawned.ApplyLayerVisibility(); } catch { }

            mech = EnsureMechAttached(spawned);
            if (mech != null)
            {
                mech.TopUpVitalStats();
                SyncSingleMechPersistence(
                    spawned,
                    mech,
                    gc.gameData ?? gc._gameData,
                    mc,
                    ChunkDataManager.instance,
                    GetMaxPlayersVehicleCount());
            }
            return mech != null;
        }

        [HideFromIl2Cpp]
        internal static TitanMechAttachment SpawnTitanMechWithLoadout(
            Vector2 pos, int zLevel, TitanLoadoutState loadout, float hpRatio, float fuelAmount)
        {
            var gc = GameController.instance;
            if (gc == null) return null;
            int hostId = PickClosedCabinHostVehicleId(gc);
            if (hostId < 0) return null;

            BasicChunk targetChunk = null;
            ChunkData chunkData = null;
            var mc = MapController.instance;
            if (mc != null)
            {
                try
                {
                    Vector2Int coord = mc.GetChunkCoordinateByPosition(pos);
                    targetChunk = mc.GetChunkByCoordinate(coord);
                    if (targetChunk != null) chunkData = targetChunk.chunkData;
                    if (chunkData == null && mc.chunkDataCache != null)
                        mc.chunkDataCache.TryGetValue(coord, out chunkData);
                }
                catch { }
            }

            VehicleData vd = gc.GetPristineVehicleData(hostId, 0f) ?? gc.GetRandomVehicleDataById(hostId, 0f, false);
            if (vd == null) return null;

            TitanLoadoutState st = (loadout ?? new TitanLoadoutState()).Clone();
            float maxHp = TitanModularCatalog.GetTorsoMaxHp(st.TorsoId);
            float clampedHpRatio = Mathf.Clamp(hpRatio, 0.01f, 1f);

            vd.coordinateX = pos.x;
            vd.coordinateY = pos.y;
            vd.eularAngleZ = 0f;
            vd.zLevel = (sbyte)zLevel;
            vd.isPlayersVehicle = false;
            vd.autopilotOff = true;
            vd.isHeadLightOn = false;
            if (vd.inventoryData != null)
            {
                vd.inventoryData.inventoryId = TitanModularCatalog.SerializeInventoryId(st);
                vd.inventoryData.inventoryTitleName = TitanModularCatalog.BuildMechDisplayTitle(st);
            }
            vd.vehicleFuelTankSize = Mathf.Max(vd.vehicleFuelTankSize, 100f);

            if (chunkData != null && chunkData.vehicleDataList != null && !chunkData.vehicleDataList.Contains(vd))
            {
                chunkData.vehicleDataList.Add(vd);
                chunkData.pendingSaveFlag = true;
            }

            BasicVehicle spawned = null;
            var igc = InGameController.instance;
            if (igc != null)
            {
                try
                {
                    spawned = igc.AddVehicle(vd, targetChunk, false) ?? igc.AddVehicle(vd, targetChunk, true);
                }
                catch { }
            }
            if (spawned == null && chunkData != null)
            {
                try
                {
                    spawned = chunkData.SpawnVehicleOnLayer(vd, false) ?? chunkData.SpawnVehicleOnLayer(vd, true);
                }
                catch { }
            }
            if (spawned == null) return null;

            try { spawned.SetPlayersVehicle(true); } catch { }
            try { spawned.SetVehicleChunk(); } catch { }
            try { spawned.ApplyLayerVisibility(); } catch { }

            var mech = EnsureMechAttached(spawned);
            if (mech != null)
            {
                mech.ApplyLoadoutAndRebuild3D(st, clampedHpRatio, false);
                mech.SetHullHpAndPersist(maxHp * clampedHpRatio);
                if (spawned.fuelTankData != null && fuelAmount >= 0f)
                    spawned.fuelTankData.fuel = fuelAmount;
                if (spawned.batteryData != null)
                {
                    spawned.batteryData.hp = spawned.batteryData.maxhp;
                    if (spawned.batteryData.IsBatteryPowerManaged())
                        spawned.batteryData.SetBatteryPower(spawned.batteryData.GetBatteryCapacity());
                }
                TitanFactoryManager.IgnoreFactoryCollisionsForMech(spawned);
                SyncSingleMechPersistence(
                    spawned,
                    mech,
                    gc.gameData ?? gc._gameData,
                    mc,
                    ChunkDataManager.instance,
                    GetMaxPlayersVehicleCount());
                if (TitanNetSync.IsHost())
                {
                    int netId = 0;
                    try { netId = ZedZone.Net.NetVehicleSync.instance?.HostGetOrAssignNetId(spawned) ?? 0; } catch { }
                    if (netId > 0)
                    {
                        TitanNetSync.HostBroadcastSingleMechIdentity(netId, mech, force: true);
                        TitanNetSync.BroadcastAllAvailablePaintLayersForMech(mech);
                    }
                    else
                    {
                        TitanNetSync.HostBroadcastAllMechIdentities(false);
                    }
                }
            }
            return mech;
        }

        [HideFromIl2Cpp]
        internal static void TeleportMechCleanly(TitanMechAttachment mech, Vector2 pos, int zLevel)
        {
            if (mech == null) return;
            var v = mech.GetVehicle();
            if (v == null) return;
            if (v.vehicleCollisionHandler != null)
            {
                var hTf = v.vehicleCollisionHandler.transform;
                hTf.position = new Vector3(pos.x, pos.y, hTf.position.z);
                v.vehicleCollisionHandler.m_lastTickPosValid = false;
            }
            if (v.m_rigidbody != null)
            {
                v.m_rigidbody.position = pos;
                v.m_rigidbody.rotation = 0f;
                v.m_rigidbody.velocity = Vector2.zero;
                v.m_rigidbody.angularVelocity = 0f;
            }
            v.transform.position = new Vector3(pos.x, pos.y, v.transform.position.z);
            if (v.vehicleQuadObj != null)
            {
                var qTf = v.vehicleQuadObj.transform;
                qTf.position = new Vector3(pos.x, pos.y, qTf.position.z);
            }
            v.lastSanePosition = v.transform.position;
            v.lastStepSpeed = 0f;
            v.physicsAnomalyStreak = 0;
            try { v.SetVehicleEularZ(0f); } catch { }
            if (v.vehicleData != null)
            {
                v.vehicleData.coordinateX = pos.x;
                v.vehicleData.coordinateY = pos.y;
                v.vehicleData.eularAngleZ = 0f;
                v.vehicleData.zLevel = (sbyte)zLevel;
                var gdCheck = GameController.instance != null ? (GameController.instance.gameData ?? GameController.instance._gameData) : null;
                if (gdCheck == null || !ContainsVehicleDataByPointer(gdCheck.playersVehicles, v.vehicleData))
                {
                    v.vehicleData.isPlayersVehicle = false;
                }
            }
            try { v.SetVehicleChunk(); } catch { }
            try { v.ApplyLayerVisibility(); } catch { }
            var gcNow = GameController.instance;
            SyncSingleMechPersistence(
                v,
                mech,
                gcNow != null ? (gcNow.gameData ?? gcNow._gameData) : null,
                MapController.instance,
                ChunkDataManager.instance,
                GetMaxPlayersVehicleCount());
            v.MarkVehicleVisualDirty(4);
            TitanFactoryManager.IgnoreFactoryCollisionsForMech(v);
            if (TitanNetSync.IsHost())
            {
                TitanNetSync.BroadcastTeleport(mech, pos, zLevel);
                if (TitanNetSync.TryGetNetIdForVehicle(v, out int tpNetId) && tpNetId > 0)
                    TitanNetSync.HostBroadcastSingleMechIdentity(tpNetId, mech, force: true);
            }
        }

        [HideFromIl2Cpp]
        internal static void QueueBoardMechImmediate(TitanMechAttachment mech)
        {
            if (mech == null) return;
            _pendingBoardMech = mech;
            _pendingBoardExpireAt = Time.unscaledTime + 1.5f;
        }

        [HideFromIl2Cpp]
        internal static bool TryBoardMechImmediate(TitanMechAttachment mech)
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (gc == null || player == null || mech == null || mech.Vehicle == null) return false;
                if (player.isDriving)
                {
                    if (player.drivingVehicle == mech.Vehicle)
                    {
                        TitanFactoryUI.ClearWorldInputShield();
                        return true;
                    }
                    ShowToast("你已经在驾驶载具中，请先离舱再登机！", false);
                    return false;
                }
                if (mech.Vehicle.driverCharacterController != null && mech.Vehicle.driverCharacterController != player)
                {
                    ShowToast("该泰坦机甲已有驾驶员占用！", false);
                    return false;
                }
                if (mech.Loadout == null || !mech.Loadout.IsDriveReady())
                {
                    ShowToast("机甲核心模块（躯干/下肢/炉心）不完整，无法登舱驾驶！", false);
                    return false;
                }

                TitanFactoryUI.ClearWorldInputShield();
                TitanFactoryManager.IgnoreFactoryCollisionsForMech(mech.Vehicle);

                try
                {
                    var lp = LootInventoryPanel._instance;
                    if (lp != null && lp.gameObject != null && lp.gameObject.activeInHierarchy) lp.ClosePanel();
                }
                catch { }
                try
                {
                    var pp = PlayerInventoryPanel._instance;
                    if (pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
                }
                catch { }
                try
                {
                    var dp = DrivingPanel._instance;
                    if (dp != null && dp.gameObject != null && dp.gameObject.activeInHierarchy) dp.ClosePanel();
                }
                catch { }

                Vector2 mechPos = mech.Vehicle.transform.position;
                if (Vector2.Distance((Vector2)player.transform.position, mechPos) > 3.6f)
                {
                    Vector2 approach = mechPos + new Vector2(0f, -1.55f);
                    player.transform.position = new Vector3(approach.x, approach.y, player.transform.position.z);
                }

                try { mech.Vehicle.PlayerGetInVehicle(null); } catch { }
                if (!(player.isDriving && player.drivingVehicle == mech.Vehicle))
                {
                    try { player.GetInVehicle(mech.Vehicle); } catch { }
                }

                if (player.isDriving && player.drivingVehicle == mech.Vehicle)
                {
                    if (mech.Vehicle.driverCharacterController == null)
                    {
                        mech.Vehicle.driverCharacterController = player;
                        try { mech.Vehicle.OnCharacterGetInVehicle(player); } catch { }
                    }
                    try { DrivingPanel._instance?.ClosePanel(); } catch { }
                    if (!mech.IsEngineRunning) mech.SetEngineRunning(true, false);
                    IsLocalPlayerPilotingTitan = true;
                    _pilotedMech = mech;
                    TitanFactoryUI.ClearWorldInputShield();
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] TryBoardMechImmediate 异常: " + ex.Message);
                return false;
            }
        }

        [HideFromIl2Cpp]
        internal static bool IsVehicleDisassembled(BasicVehicle v)
        {
            return v != null && _disassembledVehiclePtrs.Contains(v.Pointer);
        }

        [HideFromIl2Cpp]
        internal static void RemoveVehicleCleanly(BasicVehicle v)
        {
            if (v == null) return;
            IntPtr vPtr = v.Pointer;
            _disassembledVehiclePtrs.Add(vPtr);

            try { v.OnPlayerExitRange(); } catch { }

            // 1. Remove ALL InteractManager entries bound to v.interactAnchor, v.gameObject, or this vehicle
            try
            {
                var im = InteractManager.instance;
                if (im != null)
                {
                    GameObject anchorGo = null;
                    try { anchorGo = v.interactAnchor; } catch { }
                    if (anchorGo != null)
                    {
                        try { im.RemoveInteract(anchorGo); } catch { }
                    }
                    try { im.RemoveInteract(v.gameObject); } catch { }

                    var list = im.interactObjectDataList;
                    if (list != null)
                    {
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var iod = list[i];
                            if (iod == null || iod.interactObject == null) continue;
                            var iGo = iod.interactObject.TryCast<GameObject>();
                            if (iGo == null) continue;
                            bool match = (v.gameObject != null && iGo.Pointer == v.gameObject.Pointer)
                                || (anchorGo != null && iGo.Pointer == anchorGo.Pointer);
                            if (!match)
                            {
                                try
                                {
                                    var owner = BasicVehicle.FindByInteractAnchor(iGo);
                                    if (owner != null && owner.Pointer == vPtr) match = true;
                                }
                                catch { }
                            }
                            if (match)
                            {
                                try { im.RemoveInteract(iGo); } catch { }
                                try
                                {
                                    if (i < list.Count && list[i] == iod) list.RemoveAt(i);
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. Disable & destroy detached Quad / Camera / Model / InteractAnchor BEFORE _quadMat/_mechRt disposal
            try
            {
                var cam = v.vehicleCamera;
                if (cam != null)
                {
                    try { cam.enabled = false; } catch { }
                    try { cam.targetTexture = null; } catch { }
                    try { BasicVehicle.s_vehicleCameraOwner?.Remove(cam); } catch { }
                }
            }
            catch { }

            try
            {
                if (v.vehicleQuadRenderer != null) v.vehicleQuadRenderer.enabled = false;
            }
            catch { }

            try
            {
                var qObj = v.vehicleQuadObj;
                if (qObj != null)
                {
                    try
                    {
                        var rs = qObj.GetComponentsInChildren<Renderer>(true);
                        if (rs != null)
                        {
                            for (int i = 0; i < rs.Length; i++)
                            {
                                if (rs[i] != null) rs[i].enabled = false;
                            }
                        }
                    }
                    catch { }
                    try { qObj.SetActive(false); } catch { }
                    if (v.gameObject == null || qObj.Pointer != v.gameObject.Pointer)
                    {
                        try { UnityEngine.Object.Destroy(qObj); } catch { }
                    }
                }
            }
            catch { }

            try
            {
                var modelGo = v.vehicleModel;
                if (modelGo != null && (v.gameObject == null || modelGo.Pointer != v.gameObject.Pointer) &&
                    (v.transform == null || !modelGo.transform.IsChildOf(v.transform)))
                {
                    try { modelGo.SetActive(false); } catch { }
                    try { UnityEngine.Object.Destroy(modelGo); } catch { }
                }
            }
            catch { }

            try
            {
                var anchorGo = v.interactAnchor;
                if (anchorGo != null && (v.gameObject == null || anchorGo.Pointer != v.gameObject.Pointer) &&
                    (v.transform == null || !anchorGo.transform.IsChildOf(v.transform)))
                {
                    try { anchorGo.SetActive(false); } catch { }
                    try { UnityEngine.Object.Destroy(anchorGo); } catch { }
                }
            }
            catch { }

            try
            {
                if (v.vehicleCollider2D != null) v.vehicleCollider2D.enabled = false;
                if (v.gameObject != null)
                {
                    var cols = v.gameObject.GetComponentsInChildren<Collider2D>(true);
                    if (cols != null)
                    {
                        for (int i = 0; i < cols.Length; i++)
                            if (cols[i] != null) cols[i].enabled = false;
                    }
                    var rs = v.gameObject.GetComponentsInChildren<Renderer>(true);
                    if (rs != null)
                    {
                        for (int i = 0; i < rs.Length; i++)
                            if (rs[i] != null) rs[i].enabled = false;
                    }
                }
            }
            catch { }

            // 3. Remove VehicleData from save data, chunk data (with live chunk sweep), and s_liveVehicles
            try
            {
                v.SetPlayersVehicle(false);
            }
            catch
            {
                try { v.isPlayersVehicle = false; } catch { }
            }

            try
            {
                var vd = v.vehicleData;
                if (vd != null)
                {
                    var gd = GameController.instance?.gameData ?? GameController.instance?._gameData;
                    if (gd != null && gd.playersVehicles != null)
                    {
                        RemoveVehicleDataByPointer(gd.playersVehicles, vd);
                    }
                    if (v.currentChunk != null && v.currentChunk.chunkData != null && v.currentChunk.chunkData.vehicleDataList != null)
                    {
                        if (RemoveVehicleDataByPointer(v.currentChunk.chunkData.vehicleDataList, vd))
                            v.currentChunk.chunkData.pendingSaveFlag = true;
                    }
                    try
                    {
                        var chunks = UnityEngine.Object.FindObjectsOfType<BasicChunk>();
                        if (chunks != null)
                        {
                            for (int i = 0; i < chunks.Length; i++)
                            {
                                var cd = chunks[i]?.chunkData;
                                var vlist = cd?.vehicleDataList;
                                if (vlist != null && RemoveVehicleDataByPointer(vlist, vd))
                                    cd.pendingSaveFlag = true;
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                if (BasicVehicle.s_liveVehicles != null) BasicVehicle.s_liveVehicles.Remove(v);
            }
            catch { }

            try { BasicVehicle.RestoreHiddenVehicleRenderers(); } catch { }

            try { v.vehicleBodyWorkHP = 0f; } catch { }
            try { if (v.gameObject != null) v.gameObject.SetActive(false); } catch { }
            try { if (v.gameObject != null) UnityEngine.Object.Destroy(v.gameObject); } catch { }
        }

        [HideFromIl2Cpp]
        internal static TitanMechAttachment EnsureMechAttached(BasicVehicle vehicle, TitanLoadoutState overrideLoadout = null)
        {
            if (vehicle == null) return null;
            if (!vehicle.initExecutedFlag)
            {
                try { vehicle.Init(); } catch { }
            }
            if (TitanMechAttachment.TryGet(vehicle, out var existing)) return existing;

            string livery = overrideLoadout != null
                ? overrideLoadout.LiveryId
                : TitanMechAttachment.ParseLiveryFromVehicleData(vehicle.vehicleData);

            var att = vehicle.gameObject.GetComponent<TitanMechAttachment>();
            if (att == null) att = vehicle.gameObject.AddComponent<TitanMechAttachment>();
            att.BindVehicle(vehicle, livery, overrideLoadout);
            TitanFactoryManager.IgnoreFactoryCollisionsForMech(vehicle);
            return att;
        }

        [HideFromIl2Cpp]
        private static int PickClosedCabinHostVehicleId(GameController gc)
        {
            if (_cachedHostVehicleId >= 0 && gc.IsValidVehicleId(_cachedHostVehicleId))
                return _cachedHostVehicleId;

            int fallbackAny = -1;
            int fallbackDoor = -1;
            int bestClosedId = -1;
            int bestCapacity = -1;
            int maxScan = Mathf.Max(48, GameController.vehiclePrefabCount + 8);

            for (int id = 0; id < maxScan; id++)
            {
                if (!gc.IsValidVehicleId(id)) continue;
                var pref = gc.GetVehiclePrefabConfig(id);
                if (pref == null) continue;
                if (fallbackAny < 0) fallbackAny = id;

                if (id == GameController.forkliftVehicleId ||
                    id == GameController.autoCarVehicleId ||
                    id == GameController.petrolKartVehicleId ||
                    id == GameController.electricKartVehicleId)
                {
                    continue;
                }

                if (pref.hasDoors && fallbackDoor < 0) fallbackDoor = id;

                bool closedFuelCar = pref.hasDoors && !pref.isOpenCabin && !gc.IsElectricVehicleId(id);
                if (!closedFuelCar) continue;

                int cap = Mathf.Max(1, pref.inventorySize.x) * Mathf.Max(1, pref.inventorySize.y);
                if (cap > bestCapacity)
                {
                    bestCapacity = cap;
                    bestClosedId = id;
                }
            }

            _cachedHostVehicleId = bestClosedId >= 0 ? bestClosedId : (fallbackDoor >= 0 ? fallbackDoor : fallbackAny);
            if (_cachedHostVehicleId >= 0)
            {
                var p = gc.GetVehiclePrefabConfig(_cachedHostVehicleId);
                ZedTitanMechPlugin.LogSource?.LogInfo(
                    $"[ZedTitanMech] 选定安全存档寄主底盘: id={_cachedHostVehicleId} ({p?.name}), trunk={p?.inventorySize.x}x{p?.inventorySize.y}");
            }
            return _cachedHostVehicleId;
        }

        [HideFromIl2Cpp]
        internal static Vector2 PickClearSpawnPosition(HumanCharacterController player)
        {
            Vector2 pPos = player.transform.position;
            Vector2[] offsets =
            {
                new Vector2(3.2f, -1.2f),
                new Vector2(-3.2f, -1.2f),
                new Vector2(0f, -3.4f),
                new Vector2(3.5f, 1.5f),
                new Vector2(-3.5f, 1.5f),
                new Vector2(0f, 3.6f),
                new Vector2(2.6f, -2.6f),
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 cand = pPos + offsets[i];
                try
                {
                    var cols = Physics2D.OverlapCircleAll(cand, 1.15f);
                    bool blocked = false;
                    if (cols != null)
                    {
                        for (int k = 0; k < cols.Length; k++)
                        {
                            var c = cols[k];
                            if (c == null || c.isTrigger) continue;
                            if (c.GetComponentInParent<TerrainObject>() != null || c.GetComponentInParent<BasicVehicle>() != null)
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (!blocked) return cand;
                }
                catch { return cand; }
            }
            return pPos + new Vector2(3.0f, -1.2f);
        }

        [HideFromIl2Cpp]
        internal static bool TryFindMechByInventory(InventoryData inv, out TitanMechAttachment mech)
        {
            mech = null;
            if (inv == null) return false;
            IntPtr targetPtr = inv.Pointer;
            TitanMechAttachment.PruneAndCollect(_scratchMechs);
            for (int i = 0; i < _scratchMechs.Count; i++)
            {
                var m = _scratchMechs[i];
                var mInv = m?.Vehicle?.vehicleData?.inventoryData;
                if (mInv != null && mInv.Pointer == targetPtr)
                {
                    mech = m;
                    return true;
                }
            }

            try
            {
                var list = BasicVehicle.s_liveVehicles;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var v = list[i];
                        if (v == null || v.vehicleData?.inventoryData == null) continue;
                        if (v.vehicleData.inventoryData.Pointer != targetPtr) continue;
                        if (IsMechVehicleData(v.vehicleData))
                        {
                            mech = EnsureMechAttached(v);
                            return mech != null;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static int GetMaxPlayersVehicleCount()
        {
            try
            {
                int vMax = BasicVehicle.maxPlayersVehicleCount;
                if (vMax > 0) return vMax;
            }
            catch { }
            return 5;
        }

        [HideFromIl2Cpp]
        private static bool ContainsVehicleDataByPointer(Il2CppSystem.Collections.Generic.List<VehicleData> list, VehicleData vd)
        {
            if (list == null || vd == null) return false;
            IntPtr targetPtr = vd.Pointer;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item != null && item.Pointer == targetPtr) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool RemoveVehicleDataByPointer(Il2CppSystem.Collections.Generic.List<VehicleData> list, VehicleData vd)
        {
            if (list == null || vd == null) return false;
            IntPtr targetPtr = vd.Pointer;
            bool removed = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var item = list[i];
                if (item != null && item.Pointer == targetPtr)
                {
                    list.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        [HideFromIl2Cpp]
        private static bool IsEquivalentMechData(VehicleData a, VehicleData b, float posTolerance)
        {
            if (a == null || b == null) return false;
            if (a.Pointer == b.Pointer) return true;
            if (!IsMechVehicleData(a) || !IsMechVehicleData(b)) return false;
            if (a.zLevel != b.zLevel) return false;
            string idA = a.inventoryData != null ? a.inventoryData.inventoryId : null;
            string idB = b.inventoryData != null ? b.inventoryData.inventoryId : null;
            if (string.IsNullOrEmpty(idA) || string.IsNullOrEmpty(idB)) return false;
            if (!string.Equals(idA, idB, StringComparison.Ordinal)) return false;
            return Mathf.Abs(a.coordinateX - b.coordinateX) <= posTolerance &&
                   Mathf.Abs(a.coordinateY - b.coordinateY) <= posTolerance;
        }

        [HideFromIl2Cpp]
        private static bool HasEquivalentMechInList(Il2CppSystem.Collections.Generic.List<VehicleData> list, VehicleData vd, float posTolerance)
        {
            if (list == null || vd == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (IsEquivalentMechData(list[i], vd, posTolerance)) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool HasEquivalentLiveMech(VehicleData vd, float posTolerance)
        {
            if (vd == null) return false;
            try
            {
                var live = BasicVehicle.s_liveVehicles;
                if (live == null) return false;
                IntPtr vdPtr = vd.Pointer;
                string vdInv = vd.inventoryData != null ? vd.inventoryData.inventoryId : null;
                for (int i = 0; i < live.Count; i++)
                {
                    var v = live[i];
                    if (v == null || IsVehicleDisassembled(v) || v.vehicleBodyWorkHP <= 0f) continue;
                    var lvd = v.vehicleData;
                    if (lvd == null) continue;
                    if (lvd.Pointer == vdPtr) return true;
                    if (!IsMechVehicleData(lvd) || !IsMechVehicleData(vd)) continue;
                    if (lvd.zLevel != vd.zLevel) continue;
                    string lInv = lvd.inventoryData != null ? lvd.inventoryData.inventoryId : null;
                    if (string.IsNullOrEmpty(vdInv) || string.IsNullOrEmpty(lInv)) continue;
                    if (!string.Equals(vdInv, lInv, StringComparison.Ordinal)) continue;
                    Vector3 p = v.transform.position;
                    bool nearTransform = Mathf.Abs(p.x - vd.coordinateX) <= posTolerance &&
                                         Mathf.Abs(p.y - vd.coordinateY) <= posTolerance;
                    bool nearData = Mathf.Abs(lvd.coordinateX - vd.coordinateX) <= posTolerance &&
                                    Mathf.Abs(lvd.coordinateY - vd.coordinateY) <= posTolerance;
                    if (nearTransform || nearData) return true;
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static ChunkData ResolveChunkDataForWorldPos(
            MapController mc, ChunkDataManager cdm, Vector2 worldPos, BasicVehicle bv, out BasicChunk targetBc)
        {
            targetBc = null;
            ChunkData chunkData = null;
            if (mc != null)
            {
                try
                {
                    Vector2Int coord = mc.GetChunkCoordinateByPosition(worldPos);
                    targetBc = mc.GetChunkByCoordinate(coord);
                    if (targetBc != null) chunkData = targetBc.chunkData;
                    if (chunkData == null && mc.chunkDataCache != null)
                        mc.chunkDataCache.TryGetValue(coord, out chunkData);
                    if (chunkData == null && cdm != null)
                    {
                        try { chunkData = cdm.LoadChunkDataFromCache(coord); } catch { }
                    }
                }
                catch { }
            }
            if (chunkData == null && bv != null && bv.currentChunk != null)
            {
                if (targetBc == null) targetBc = bv.currentChunk;
                chunkData = bv.currentChunk.chunkData;
            }
            if (chunkData == null && bv != null)
            {
                chunkData = bv.layerChunkData;
            }
            return chunkData;
        }

        [HideFromIl2Cpp]
        private static void RemoveFromOtherChunks(VehicleData vd, ChunkData keepChunk, BasicVehicle bv)
        {
            if (vd == null) return;
            IntPtr keepPtr = keepChunk != null ? keepChunk.Pointer : IntPtr.Zero;

            var candidates = new List<ChunkData>(16);
            var seenPtrs = new HashSet<IntPtr>();

            void TryAdd(ChunkData cd)
            {
                if (cd == null) return;
                IntPtr ptr = cd.Pointer;
                if (keepPtr != IntPtr.Zero && ptr == keepPtr) return;
                if (seenPtrs.Add(ptr)) candidates.Add(cd);
            }

            if (bv != null)
            {
                try { TryAdd(bv.currentChunk != null ? bv.currentChunk.chunkData : null); } catch { }
                try { TryAdd(bv.layerChunkData); } catch { }
            }

            try
            {
                var chunks = UnityEngine.Object.FindObjectsOfType<BasicChunk>();
                if (chunks != null)
                {
                    for (int i = 0; i < chunks.Length; i++)
                    {
                        if (chunks[i] != null) TryAdd(chunks[i].chunkData);
                    }
                }
            }
            catch { }

            for (int i = 0; i < candidates.Count; i++)
            {
                var cd = candidates[i];
                if (cd.vehicleDataList != null && RemoveVehicleDataByPointer(cd.vehicleDataList, vd))
                {
                    cd.pendingSaveFlag = true;
                }
            }
        }

        [HideFromIl2Cpp]
        private static void SyncSingleMechPersistence(
            BasicVehicle bv, TitanMechAttachment mech, GameData gd, MapController mc, ChunkDataManager cdm, int maxPlayerVehs)
        {
            if (bv == null || bv.vehicleData == null || IsVehicleDisassembled(bv) || bv.vehicleBodyWorkHP <= 0f)
                return;

            var vd = bv.vehicleData;
            if (mech != null)
            {
                if (mech.Loadout != null)
                    mech.Loadout.ReactorFuel = mech.ReactorFuel;
                mech.MarkLoadoutDirtyAndPersist();
                vd.isHeadLightOn = mech.IsHeadlightsOn();
            }

            Vector3 p = bv.transform.position;
            vd.coordinateX = p.x;
            vd.coordinateY = p.y;
            vd.eularAngleZ = bv.transform.eulerAngles.z;
            vd.zLevel = bv.ZLevel;

            bool inPlayerList = gd != null && ContainsVehicleDataByPointer(gd.playersVehicles, vd);
            if (!inPlayerList && vd.isPlayersVehicle &&
                gd != null && gd.playersVehicles != null && gd.playersVehicles.Count < maxPlayerVehs)
            {
                vd.isPlayersVehicle = false;
                try { bv.SetPlayersVehicle(true); } catch { }
                inPlayerList = ContainsVehicleDataByPointer(gd.playersVehicles, vd);
            }

            if (inPlayerList)
            {
                vd.isPlayersVehicle = true;
                RemoveFromOtherChunks(vd, null, bv);
            }
            else
            {
                vd.isPlayersVehicle = false;
                ChunkData targetCd = ResolveChunkDataForWorldPos(
                    mc, cdm, new Vector2(vd.coordinateX, vd.coordinateY), bv, out BasicChunk targetBc);
                RemoveFromOtherChunks(vd, targetCd, bv);
                if (targetCd != null && targetCd.vehicleDataList != null)
                {
                    if (!ContainsVehicleDataByPointer(targetCd.vehicleDataList, vd))
                        targetCd.vehicleDataList.Add(vd);
                    targetCd.pendingSaveFlag = true;
                }
                if (targetBc != null && bv.currentChunk != targetBc)
                {
                    try { bv.currentChunk = targetBc; } catch { }
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void EnsureAllLiveMechsPersistedInGameData()
        {
            try
            {
                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                if (gd == null) return;

                var mc = MapController.instance;
                var cdm = ChunkDataManager.instance;
                int maxPlayerVehs = GetMaxPlayersVehicleCount();
                var handledPtrs = new HashSet<IntPtr>();

                TitanMechAttachment.PruneAndCollect(_scratchMechs);
                for (int i = 0; i < _scratchMechs.Count; i++)
                {
                    var mech = _scratchMechs[i];
                    var bv = mech != null ? mech.Vehicle : null;
                    if (bv == null) continue;
                    handledPtrs.Add(bv.Pointer);
                    SyncSingleMechPersistence(bv, mech, gd, mc, cdm, maxPlayerVehs);
                }

                var live = BasicVehicle.s_liveVehicles;
                if (live != null)
                {
                    for (int i = 0; i < live.Count; i++)
                    {
                        var bv = live[i];
                        if (bv == null || handledPtrs.Contains(bv.Pointer)) continue;
                        if (!IsMechVehicleData(bv.vehicleData)) continue;
                        handledPtrs.Add(bv.Pointer);
                        SyncSingleMechPersistence(bv, null, gd, mc, cdm, maxPlayerVehs);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 存盘前机甲持久化校验异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static void RecoverStrandedChunkMechs(ChunkData chunkData)
        {
            try
            {
                if (chunkData == null || chunkData.vehicleDataList == null || chunkData.vehicleDataList.Count <= 0)
                    return;

                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;

                for (int i = 0; i < chunkData.vehicleDataList.Count; i++)
                {
                    var vd = chunkData.vehicleDataList[i];
                    if (vd == null || !vd.isPlayersVehicle || !IsMechVehicleData(vd))
                        continue;

                    if (gd != null && HasEquivalentMechInList(gd.playersVehicles, vd, 2.5f))
                        continue;
                    if (HasEquivalentLiveMech(vd, 2.5f))
                        continue;

                    vd.isPlayersVehicle = false;
                    chunkData.pendingSaveFlag = true;
                    ZedTitanMechPlugin.LogSource?.LogInfo(
                        $"[ZedTitanMech] 读档自愈：恢复区块 ({chunkData.coordinateX},{chunkData.coordinateY}) 中滞留隐身的泰坦机甲 pos=({vd.coordinateX:F1},{vd.coordinateY:F1})");
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] RecoverStrandedChunkMechs 异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static void ShowToast(string msg) => ShowToast(msg, false);

        [HideFromIl2Cpp]
        internal static void ShowToast(string msg, bool chime)
        {
            string loc = TitanL10n.Tr(msg);
            try { SystemNotificationPanel.ShowNotificationSafe(loc, chime); } catch { }
            ZedTitanMechPlugin.LogSource?.LogInfo(loc);
        }
    }
}
