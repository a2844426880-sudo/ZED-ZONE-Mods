using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZedDevToolkit
{
    internal static class DevMapTeleportPatches
    {
        public static bool TeleportToWorldPosition(Vector2 worldPos, bool closeMapAfter = false, MapPanel activePanel = null)
        {
            try
            {
                var gc = GameController.instance;
                var mc = MapController.instance;
                if (gc == null || mc == null)
                {
                    DevCheatState.Notify("当前不在游戏世界内，无法传送");
                    return false;
                }

                var player = gc.playerCharacter;
                if (player == null)
                {
                    DevCheatState.Notify("未找到玩家角色，无法传送");
                    return false;
                }

                if (mc.IsChangingFloor)
                {
                    DevCheatState.Notify("正在切换楼层中，请稍候再传送");
                    return false;
                }

                Vector2 clamped = worldPos;
                try { clamped = MapMarkerStore.ClampToMap(worldPos); } catch { }

                if (DevCheatState.TeleportAvoidWater && mc.currentZLevel == 0)
                {
                    try
                    {
                        Vector3 land = mc.FindNearestLandPosition(new Vector3(clamped.x, clamped.y, 0f), 16f);
                        if (!float.IsNaN(land.x) && !float.IsInfinity(land.x) &&
                            !float.IsNaN(land.y) && !float.IsInfinity(land.y))
                        {
                            float dist = Vector2.Distance(new Vector2(land.x, land.y), clamped);
                            if (dist <= 18f)
                            {
                                clamped = new Vector2(land.x, land.y);
                            }
                        }
                    }
                    catch { }
                }

                DevCheatState.RecordPreTeleportPosition(player.transform.position, mc.currentZLevel);
                DevCheatState.ArmTeleportGrace(1.8f);

                float tx = clamped.x;
                float ty = clamped.y;

                bool droveVeh = player.isDriving && player.drivingVehicle != null;
                if (droveVeh)
                {
                    if (DevCheatState.TeleportWithVehicle)
                    {
                        var veh = player.drivingVehicle;
                        if (veh.m_rigidbody != null)
                        {
                            veh.m_rigidbody.velocity = Vector2.zero;
                            veh.m_rigidbody.angularVelocity = 0f;
                            veh.m_rigidbody.position = new Vector2(tx, ty);
                        }
                        veh.transform.position = new Vector3(tx, ty, veh.transform.position.z);
                        veh.lastSanePosition = veh.transform.position;
                        veh.lastSanePositionInit = true;
                        if (veh.vehicleData != null)
                        {
                            veh.vehicleData.worldCoordinate = new Vector2(tx, ty);
                        }
                        try { veh.MoveLayerChunkData(); } catch { }
                    }
                    else
                    {
                        try { player.GetOutVehicle(); } catch { }
                    }
                }

                if (player.m_rigidbody != null)
                {
                    player.m_rigidbody.velocity = Vector2.zero;
                    player.m_rigidbody.position = new Vector2(tx, ty);
                }

                player.transform.position = new Vector3(tx, ty, player.transform.position.z);
                if (player.characterData != null)
                {
                    player.characterData.SetCharacterPosition(new Vector3(tx, ty, 0f));
                }
                gc.playerWorldPosition = new Vector3(tx, ty, 0f);

                if (!droveVeh || !DevCheatState.TeleportWithVehicle)
                {
                    try
                    {
                        player.ForceResetStandHeight();
                        player.SnapStandVisual();
                    }
                    catch { }
                }

                try
                {
                    var cam = CameraControl.instance;
                    if (cam != null)
                    {
                        cam.MoveToNoLimit(new Vector3(tx, ty, cam.targetPosition.z));
                    }
                }
                catch { }

                try
                {
                    mc.RefreshChunks(true);
                }
                catch { }

                if (closeMapAfter)
                {
                    try
                    {
                        if (activePanel != null)
                        {
                            activePanel.HideWaypointPopup();
                            activePanel.CloseMarkerCard();
                        }
                    }
                    catch { }
                    try
                    {
                        var pda = PDAPanel._instance;
                        if (pda != null && pda.gameObject != null && pda.gameObject.activeInHierarchy)
                        {
                            pda.ClosePanel();
                        }
                    }
                    catch { }
                }

                string suffix = (droveVeh && DevCheatState.TeleportWithVehicle) ? " (连同载具)" : "";
                DevCheatState.Notify($"已传送至 ({tx:F0}, {ty:F0}){suffix}");
                return true;
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogError("传送执行失败: " + ex);
                DevCheatState.Notify("传送失败: " + ex.Message);
                return false;
            }
        }

        public static bool TeleportBackToPrevious()
        {
            if (!DevCheatState.TryPopPreTeleportPosition(out var prev) || prev == null)
            {
                DevCheatState.Notify("没有可返回的传送记录");
                return false;
            }

            bool ok = TeleportToWorldPosition(new Vector2(prev.X, prev.Y), false, null);
            if (ok)
            {
                try
                {
                    var mc = MapController.instance;
                    var player = GameController.instance?.playerCharacter;
                    if (mc != null && mc.currentZLevel != prev.ZLevel && (player == null || !player.isDriving) && !mc.IsChangingFloor)
                    {
                        mc.ChangeMapZLevel(prev.ZLevel);
                    }
                }
                catch { }
            }
            return ok;
        }

        // ==================== Harmony 补丁（Shift + 左键地图秒传） ====================

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.OnPointerClick))]
        [HarmonyPrefix]
        public static bool OnMapPanelPointerClickPrefix(MapPanel __instance, PointerEventData __0)
        {
            try
            {
                if (!DevCheatState.EnableShiftClickMapTeleport || __instance == null || __0 == null) return true;
                if (__0.dragging || __0.button != PointerEventData.InputButton.Left) return true;
                if (!(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) return true;

                var hitGo = __0.pointerPressRaycast.gameObject ?? __0.pointerCurrentRaycast.gameObject;
                if (hitGo != null)
                {
                    if (__instance.IsMarkerWidget(hitGo)) return true;
                    if (__instance.filterPanel != null && __instance.IsFilterPanelOpen && hitGo.transform.IsChildOf(__instance.filterPanel)) return true;
                    if (__instance.filterButton != null && hitGo.transform.IsChildOf(__instance.filterButton)) return true;
                    if (__instance.recenterButton != null && hitGo.transform.IsChildOf(__instance.recenterButton)) return true;
                }

                if (__instance.mapParent == null) return true;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(__instance.mapParent, __0.position, __instance.MapEventCamera, out Vector2 local))
                {
                    Vector2 world = __instance.MapLocalToWorld(local);
                    TeleportToWorldPosition(world, DevCheatState.CloseMapAfterTeleport, __instance);
                    return false;
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("Shift+左键地图传送异常: " + ex.Message);
            }
            return true;
        }
    }
}
