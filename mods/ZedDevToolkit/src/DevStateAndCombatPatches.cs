using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ZedDevToolkit
{
    internal static class DevStateAndCombatPatches
    {
        [ThreadStatic]
        private static int _damageScalingDepth;

        [ThreadStatic]
        private static int _weaponTestModeDepth;

        // ==================== 一键回满全部状态 & 定时锁满 ====================

        public static void FullRestorePlayer()
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (player == null)
                {
                    DevCheatState.Notify("不在游戏世界内，无法恢复角色状态");
                    return;
                }

                try { player.FullyHealInjuries(); } catch { }
                try { player.HealAllBodyPartInjuries(); } catch { }
                try { player.StopAllBleeding(); } catch { }
                try { player.ClearDebuffs(false); } catch { }

                MaintainVitalsFull(player);

                var cd = player.characterData;
                if (cd != null && cd.bodypartsData != null && cd.bodypartsData.bodypartDataAry != null)
                {
                    var parts = cd.bodypartsData.bodypartDataAry;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        var part = parts[i];
                        if (part == null) continue;
                        part.hp = part.maxHP;
                        part.bandageData = null;
                        part.bleedingStopTime = -1f;
                        part.bandageExpireTime = -1f;
                    }
                }

                if (cd != null && cd.buffDataList != null)
                {
                    var bm = BuffManager.instance;
                    var toRemove = new List<int>();
                    for (int i = 0; i < cd.buffDataList.Count; i++)
                    {
                        var b = cd.buffDataList[i];
                        if (b == null) continue;
                        var attr = bm != null ? bm.GetBuffAttrByID(b.buffId) : null;
                        if (attr != null && attr.isDebuff)
                        {
                            toRemove.Add(b.buffId);
                        }
                    }
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        try { player.RemoveBuff(toRemove[i]); } catch { }
                    }
                }

                try
                {
                    var exo = player.exoskeleton;
                    if (exo != null && exo.HasThruster)
                    {
                        exo.SetFuel(exo.FuelCapacity);
                        exo.ClearThrusterCooldown();
                    }
                }
                catch { }

                try { player.RefreshProperties(); } catch { }
                try
                {
                    var hud = PlayerStatusPanel._instance;
                    if (hud != null && hud.gameObject != null && hud.gameObject.activeInHierarchy)
                    {
                        hud.UpdateStatus();
                    }
                }
                catch { }

                DevCheatState.Notify("已一键回满全部生命、部位伤势、饥饿水分精力理智并清除全部负面状态");
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogError("一键回满状态异常: " + ex);
            }
        }

        public static void MaintainVitalsFull(HumanCharacterController player)
        {
            if (player == null) return;
            var cd = player.characterData;
            if (cd == null) return;
            var st = cd.characterStatusData;
            if (st == null) return;

            st.hp = st.maxhp;
            st.energy = st.maxEnergy;
            st.fatigue = st.maxFatigue;
            st.hunger = st.maxHunger;
            st.thirst = st.maxThirst;
            st.sanity = st.maxSanity;
            st.bloodVolume = CharacterStatusData.maxBloodVolume;
            st.radiationDose = 0f;
            st.bodyTemperature = CharacterStatusData.standardBodyTemperature;
            if (st.casEnergy < 100f) st.casEnergy = 100f;
        }

        // ==================== 角色成长与测试资源 ====================

        public static void AddPlayerPoints(int attrDelta, int skillDelta, int perkDelta)
        {
            var player = GameController.instance?.playerCharacter;
            var cd = player != null ? player.characterData : null;
            if (cd == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            cd.characterAttrPoint += attrDelta;
            cd.characterSkillPoint += skillDelta;
            cd.characterPerkPoint += perkDelta;
            DevCheatState.Notify($"点数已增加: 属性+{attrDelta} 技能+{skillDelta} 专长+{perkDelta}");
        }

        public static void AddResearchPoints(float delta)
        {
            var gd = GameController.instance?.gameData;
            if (gd == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            gd.AddResearchPoint(delta);
            DevCheatState.Notify($"研究点 +{delta:F0}（当前剩余: {gd.researchPoint_remaining:F0}）");
        }

        public static void AddCurrency(float delta)
        {
            var player = GameController.instance?.playerCharacter;
            var cd = player != null ? player.characterData : null;
            if (cd == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            cd.currency += delta;
            DevCheatState.Notify($"资金 +{delta:F0}（当前: {cd.currency:F0}）");
        }

        public static void UnlockAllRecipesAndBuildings()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var cd = player != null ? player.characterData : null;
            var im = ItemManager.instance;
            if (gc == null || cd == null || im == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }

            int addedCrafts = 0;
            int addedBuilds = 0;

            if (cd.unlockedCraftItems != null && im.allRecipeList != null)
            {
                var known = new HashSet<int>();
                for (int i = 0; i < cd.unlockedCraftItems.Count; i++)
                {
                    known.Add(cd.unlockedCraftItems[i]);
                }
                for (int i = 0; i < im.allRecipeList.Count; i++)
                {
                    var r = im.allRecipeList[i];
                    if (r == null || r.itemId < 0) continue;
                    if (known.Add(r.itemId))
                    {
                        cd.unlockedCraftItems.Add(r.itemId);
                        addedCrafts++;
                    }
                }
            }

            if (cd.unlockedTerrainObjects != null && gc.terrainObjectAttrDic != null)
            {
                var knownB = new HashSet<int>();
                for (int i = 0; i < cd.unlockedTerrainObjects.Count; i++)
                {
                    knownB.Add(cd.unlockedTerrainObjects[i]);
                }
                foreach (var kv in gc.terrainObjectAttrDic)
                {
                    var ta = kv.Value;
                    if (ta == null || ta.id < 0) continue;
                    if (knownB.Add(ta.id))
                    {
                        cd.unlockedTerrainObjects.Add(ta.id);
                        addedBuilds++;
                    }
                }
            }

            DevCheatState.Notify($"已解锁全制作配方(+{addedCrafts}) 与全建筑蓝图(+{addedBuilds})");
        }

        public static void BoostAllSkillsExp()
        {
            var cd = GameController.instance?.playerCharacter?.characterData;
            var sm = CharacterSkillAttrManager.instance;
            if (cd == null || sm == null || sm.skillList == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }

            int count = 0;
            for (int i = 0; i < sm.skillList.Count; i++)
            {
                var sk = sm.skillList[i];
                if (sk == null) continue;
                for (int step = 0; step < 5; step++)
                {
                    if (!cd.CanGainSkillExp(sk.skillID)) break;
                    cd.AddSkillExp(sk.skillID, 5000f);
                }
                count++;
            }
            cd.RefreshSkillLevelCaches();
            DevCheatState.Notify($"已提升全部 {count} 项基础技能经验等级");
        }

        public static void EquipTestExoskeleton()
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            try
            {
                ExoskeletonQA.EquipAll(player);
                if (player.exoskeleton != null && player.exoskeleton.HasThruster)
                {
                    player.exoskeleton.SetFuel(player.exoskeleton.FuelCapacity);
                }
                GameController.instance.RefreshInventoryPanels();
                DevCheatState.Notify("已穿戴全套测试外骨骼并补满推进器燃料");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("穿戴外骨骼失败: " + ex.Message);
            }
        }

        public static void EquipTestLizardSuit()
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }
            try
            {
                LizardSuitEquipment.TryEquip(player, true, out string msg);
                GameController.instance.RefreshInventoryPanels();
                DevCheatState.Notify(string.IsNullOrEmpty(msg) ? "已穿戴全套巨蜥装备" : msg);
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("穿戴巨蜥套失败: " + ex.Message);
            }
        }

        // ==================== 清怪 / 清尸潮 / 清尸体 / 清地面物品 ====================

        public static void ClearNearbyHostileEnemies(float radius = 120f)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null)
            {
                DevCheatState.Notify("不在游戏世界内");
                return;
            }

            int killed = 0;
            if (gc.characterList != null)
            {
                var snapshot = new List<BasicCharacterController>(gc.characterList.Count);
                for (int i = 0; i < gc.characterList.Count; i++)
                {
                    snapshot.Add(gc.characterList[i]);
                }

                Vector2 pPos = player.transform.position;
                float rSq = radius * radius;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var ch = snapshot[i];
                    if (ch == null || ch.isPlayer || ch.deadFlag) continue;
                    if (BasicCharacterController.IsPlayerSideCharacter(ch)) continue;
                    bool isHostile = ch.monsterAttr != null || (ch.characterData != null && BasicCharacterController.IsHostileCamp(ch.characterData));
                    if (!isHostile) continue;

                    Vector2 cPos = ch.transform.position;
                    if ((cPos - pPos).sqrMagnitude <= rSq)
                    {
                        try
                        {
                            ch.CharacterDead(cPos, Vector2.zero, true);
                            killed++;
                        }
                        catch { }
                    }
                }
            }

            try
            {
                if (HordeZombieManager.exists)
                {
                    HordeZombieManager.ClearAllIfExists();
                }
            }
            catch { }

            DevCheatState.Notify($"已清理周围 {radius:F0}m 内敌对单位 {killed} 名（并清空尸潮池）");
        }

        public static void ClearHordeOnly()
        {
            try
            {
                HordeZombieManager.ClearAllIfExists();
                DevCheatState.Notify("已将场上全部尸潮丧尸回池清理");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("清理尸潮失败: " + ex.Message);
            }
        }

        public static void ClearAllGroundItems()
        {
            try
            {
                if (InGameController.instance == null)
                {
                    DevCheatState.Notify("不在游戏世界内");
                    return;
                }
                InGameController.instance.ClearAllGroundItems();
                DevCheatState.Notify("已清理全部地面散落物品");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("清理地面物品失败: " + ex.Message);
            }
        }

        public static void ClearAllCorpses()
        {
            try
            {
                if (InGameController.instance == null)
                {
                    DevCheatState.Notify("不在游戏世界内");
                    return;
                }
                InGameController.instance.ClearAllCorpse();
                DevCheatState.Notify("已清理全部地面尸体");
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("清理尸体失败: " + ex.Message);
            }
        }

        // ==================== 无敌与战斗伤害 Harmony 补丁 ====================

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyPrefix]
        public static bool OnHumanHitPrefix(HumanCharacterController __instance, ref float __0, ref bool __result, out bool __state)
        {
            __state = false;
            if (__instance == null) return true;
            if (DevCheatState.IsPlayerProtected(__instance))
            {
                __result = false;
                return false;
            }

            if (_damageScalingDepth == 0 && !__instance.isPlayer && !BasicCharacterController.IsPlayerSideCharacter(__instance))
            {
                if (DevCheatState.OneHitKill)
                {
                    __0 = Mathf.Max(__0, 999999f);
                }
                else if (DevCheatState.DamageMultiplier > 1.01f)
                {
                    __0 *= DevCheatState.DamageMultiplier;
                }
                _damageScalingDepth++;
                __state = true;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyFinalizer]
        public static void OnHumanHitFinalizer(bool __state)
        {
            if (__state && _damageScalingDepth > 0) _damageScalingDepth--;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnHit))]
        [HarmonyPrefix]
        public static bool OnBasicHitPrefix(BasicCharacterController __instance, ref float __0, ref bool __result, out bool __state)
        {
            __state = false;
            if (__instance == null) return true;
            if (DevCheatState.IsPlayerProtected(__instance))
            {
                __result = false;
                return false;
            }

            if (_damageScalingDepth == 0 && !__instance.isPlayer && !BasicCharacterController.IsPlayerSideCharacter(__instance))
            {
                if (DevCheatState.OneHitKill)
                {
                    __0 = Mathf.Max(__0, 999999f);
                }
                else if (DevCheatState.DamageMultiplier > 1.01f)
                {
                    __0 *= DevCheatState.DamageMultiplier;
                }
                _damageScalingDepth++;
                __state = true;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnHit))]
        [HarmonyFinalizer]
        public static void OnBasicHitFinalizer(bool __state)
        {
            if (__state && _damageScalingDepth > 0) _damageScalingDepth--;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnDirectedHit))]
        [HarmonyPrefix]
        public static bool OnDirectedHitPrefix(BasicCharacterController __instance, ref float __0, ref bool __result, out bool __state)
        {
            __state = false;
            if (__instance == null) return true;
            if (DevCheatState.IsPlayerProtected(__instance))
            {
                __result = false;
                return false;
            }

            if (_damageScalingDepth == 0 && !__instance.isPlayer && !BasicCharacterController.IsPlayerSideCharacter(__instance))
            {
                if (DevCheatState.OneHitKill)
                {
                    __0 = Mathf.Max(__0, 999999f);
                }
                else if (DevCheatState.DamageMultiplier > 1.01f)
                {
                    __0 *= DevCheatState.DamageMultiplier;
                }
                _damageScalingDepth++;
                __state = true;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnDirectedHit))]
        [HarmonyFinalizer]
        public static void OnDirectedHitFinalizer(bool __state)
        {
            if (__state && _damageScalingDepth > 0) _damageScalingDepth--;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnHitByVehicle))]
        [HarmonyPrefix]
        public static bool OnHitByVehiclePrefix(BasicCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.IsPlayerProtected(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHitByCharacter))]
        [HarmonyPrefix]
        public static bool OnHitByCharacterPrefix(HumanCharacterController __instance)
        {
            return !DevCheatState.IsPlayerProtected(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LossingBlood))]
        [HarmonyPrefix]
        public static bool OnLossingBloodPrefix(HumanCharacterController __instance)
        {
            return !DevCheatState.IsPlayerProtected(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.StartBleeding))]
        [HarmonyPrefix]
        public static bool OnStartBleedingPrefix(HumanCharacterController __instance)
        {
            return !DevCheatState.IsPlayerProtected(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CharacterDead))]
        [HarmonyPrefix]
        public static bool OnCharacterDeadPrefix(HumanCharacterController __instance)
        {
            return !DevCheatState.IsPlayerProtected(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnStandLanded))]
        [HarmonyPrefix]
        public static void OnStandLandedPrefix(HumanCharacterController __instance, ref float __0, ref float __1)
        {
            if (DevCheatState.IsPlayerProtected(__instance))
            {
                __0 = 0f;
                __1 = 0f;
            }
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.ApplyBuffStatusTick))]
        [HarmonyPrefix]
        public static bool OnApplyBuffStatusTickPrefix(BasicCharacterController __instance, BuffAttr __0)
        {
            if (DevCheatState.IsPlayerProtected(__instance) && __0 != null && __0.isDebuff)
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnHit))]
        [HarmonyPrefix]
        public static bool OnVehicleHitPrefix(BasicVehicle __instance)
        {
            if (__instance != null && (DevCheatState.VehicleGodMode || DevCheatState.GodMode))
            {
                var driver = __instance.driverCharacterController;
                if (driver != null && driver.isPlayer)
                {
                    return false;
                }
            }
            return true;
        }

        // ==================== 无限体力 / 零负重 / 移速 / 隐身 ====================

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CostEnergy))]
        [HarmonyPrefix]
        public static bool OnHumanCostEnergyPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.InfiniteStamina && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.CostEnergy))]
        [HarmonyPrefix]
        public static bool OnBasicCostEnergyPrefix(BasicCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.InfiniteStamina && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.CostFatigue))]
        [HarmonyPrefix]
        public static bool OnBasicCostFatiguePrefix(BasicCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.InfiniteStamina && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.PayDodgeEnergy))]
        [HarmonyPrefix]
        public static bool OnPayDodgeEnergyPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.InfiniteStamina && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.totalLoadWeight), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetTotalLoadWeightPostfix(HumanCharacterController __instance, ref float __result)
        {
            if (DevCheatState.NoOverweight && __instance != null && __instance.isPlayer)
            {
                __result = 0f;
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.realMoveSpeed), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetRealMoveSpeedPostfix(HumanCharacterController __instance, ref float __result)
        {
            if (DevCheatState.MoveSpeedMultiplier > 1.01f && __instance != null && __instance.isPlayer)
            {
                __result *= DevCheatState.MoveSpeedMultiplier;
            }
        }

        [HarmonyPatch(typeof(BasicAI), nameof(BasicAI.FindTargetCharacter))]
        [HarmonyPostfix]
        public static void OnAIFindTargetPostfix(BasicAI __instance, ref BasicCharacterController __result)
        {
            if (DevCheatState.StealthMode && __result != null && __result.isPlayer)
            {
                __result = null;
                if (__instance != null && __instance.targetCharacter != null && __instance.targetCharacter.isPlayer)
                {
                    __instance.targetCharacter = null;
                }
            }
        }

        [HarmonyPatch(typeof(BasicAI), nameof(BasicAI.FindTargetCharacterAround))]
        [HarmonyPostfix]
        public static void OnAIFindTargetAroundPostfix(BasicAI __instance, ref BasicCharacterController __result)
        {
            if (DevCheatState.StealthMode && __result != null && __result.isPlayer)
            {
                __result = null;
                if (__instance != null && __instance.targetCharacter != null && __instance.targetCharacter.isPlayer)
                {
                    __instance.targetCharacter = null;
                }
            }
        }

        [HarmonyPatch(typeof(BasicAI), nameof(BasicAI.ReceiveNoise))]
        [HarmonyPrefix]
        public static bool OnAIReceiveNoisePrefix(BasicCharacterController __3)
        {
            if (DevCheatState.StealthMode && __3 != null && __3.isPlayer)
            {
                return false;
            }
            return true;
        }

        // ==================== 无限弹药（官方 weaponTestMode 作用域保护） & 零耐久 ====================

        private static bool PushWeaponTestMode(BasicRangedWeapon weapon)
        {
            if (!DevCheatState.InfiniteAmmo || weapon == null) return false;
            var owner = weapon.character;
            if (owner == null || !owner.isPlayer) return false;

            _weaponTestModeDepth++;
            return true;
        }

        private static void PopWeaponTestMode(bool pushed)
        {
            if (!pushed) return;
            if (_weaponTestModeDepth > 0) _weaponTestModeDepth--;
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.weaponTestMode), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetWeaponTestModePostfix(ref bool __result)
        {
            if (!__result && _weaponTestModeDepth > 0)
                __result = true;
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CanFire))]
        [HarmonyPrefix]
        public static void OnWeaponCanFirePrefix(BasicRangedWeapon __instance, out bool __state)
        {
            __state = PushWeaponTestMode(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CanFire))]
        [HarmonyFinalizer]
        public static void OnWeaponCanFireFinalizer(bool __state)
        {
            PopWeaponTestMode(__state);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Cartridge))]
        [HarmonyPrefix]
        public static void OnFireCartridgePrefix(BasicRangedWeapon __instance, out bool __state)
        {
            __state = PushWeaponTestMode(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Cartridge))]
        [HarmonyFinalizer]
        public static void OnFireCartridgeFinalizer(bool __state)
        {
            PopWeaponTestMode(__state);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_EnergyWeapon))]
        [HarmonyPrefix]
        public static void OnFireEnergyPrefix(BasicRangedWeapon __instance, out bool __state)
        {
            __state = PushWeaponTestMode(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_EnergyWeapon))]
        [HarmonyFinalizer]
        public static void OnFireEnergyFinalizer(bool __state)
        {
            PopWeaponTestMode(__state);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Bow))]
        [HarmonyPrefix]
        public static void OnFireBowPrefix(BasicRangedWeapon __instance, out bool __state)
        {
            __state = PushWeaponTestMode(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Bow))]
        [HarmonyFinalizer]
        public static void OnFireBowFinalizer(bool __state)
        {
            PopWeaponTestMode(__state);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Crossbow))]
        [HarmonyPrefix]
        public static void OnFireCrossbowPrefix(BasicRangedWeapon __instance, out bool __state)
        {
            __state = PushWeaponTestMode(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire_Crossbow))]
        [HarmonyFinalizer]
        public static void OnFireCrossbowFinalizer(bool __state)
        {
            PopWeaponTestMode(__state);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.WeaponMalfunction))]
        [HarmonyPrefix]
        public static bool OnWeaponMalfunctionPrefix(BasicRangedWeapon __instance)
        {
            if (DevCheatState.InfiniteAmmo && __instance != null && __instance.character != null && __instance.character.isPlayer)
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CostItemDurability))]
        [HarmonyPrefix]
        public static bool OnCostItemDurabilityPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.NoDurabilityLoss && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CostItemWearDurability))]
        [HarmonyPrefix]
        public static bool OnCostItemWearDurabilityPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.NoDurabilityLoss && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CostItemDurabilityExecute))]
        [HarmonyPrefix]
        public static bool OnCostItemDurabilityExecutePrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (DevCheatState.NoDurabilityLoss && __instance != null && __instance.isPlayer)
            {
                __result = true;
                return false;
            }
            return true;
        }
    }
}
