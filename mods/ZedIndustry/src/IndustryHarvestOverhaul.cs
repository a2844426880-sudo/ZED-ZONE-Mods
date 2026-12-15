using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ZedIndustry
{
    internal static class IndustryHarvestOverhaul
    {
        private sealed class PendingMiningCharge
        {
            public Vector2 WorldPos;
            public int ZLayer;
            public float ExplodeAt;
            public float NextSparkAt;
        }

        [ThreadStatic] private static int _bulletHitDepth;
        [ThreadStatic] private static int _playerBulletHitDepth;
        [ThreadStatic] private static bool _suppressOreDropThisHit;
        [ThreadStatic] private static bool _oreWillBreakThisHit;
        [ThreadStatic] private static bool _suppressTreeDropThisHit;
        [ThreadStatic] private static int _activeMeleeItemId;
        [ThreadStatic] private static bool _meleeHitByLocalPlayer;
        [ThreadStatic] private static TerrainObject _pendingOreDropTarget;
        [ThreadStatic] private static bool _sawTickActive;
        [ThreadStatic] private static int _vehicleHitDepth;

        private const int MAX_TAPPED_RESIN = 6;
        private const double TAPPED_RESIN_STEP_DAYS = 4.0 / 24.0; // 1 resin per 4 in-game hours

        private static readonly Dictionary<IntPtr, float> _acidSoftenedUntil = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _treeMountActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _treeHarvestActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _treeUntapActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, string> _treeLastInteractLabel = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _oreChargeActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly List<PendingMiningCharge> _pendingCharges = new List<PendingMiningCharge>(8);

        private static float _lastBulletOreWarnAt = -10f;
        private static float _lastBulletTreeWarnAt = -10f;
        private static float _lastHardOreWarnAt = -10f;
        private static float _lastChainsawOreWarnAt = -10f;
        private static float _lastUraniumWarnAt = -10f;

        // Chainsaw continuous hold-forward sawing state (Ranged-Weapon Chassis)
        private const float CHAINSAW_DEFAULT_MAX_HP = 850f;
        private const string KEY_GUN_TEMPERATURE = "GunTemperature";
        private const string KEY_SAW_OVERHEAT = "ZIND_SAW_OVERHEAT";
        private const float SAW_HEAT_IDLE_REV_PER_SEC = 8.5f;
        private const float SAW_HEAT_CUTTING_PER_SEC = 13.5f;
        private const float SAW_COOL_NORMAL_PER_SEC = 18.0f;
        private const float SAW_COOL_OVERHEAT_PER_SEC = 16.0f;
        private const float SAW_OVERHEAT_UNLOCK_TEMP = 35f;
        private const float SAW_BASE_ENEMY_DMG = 68f; // Plan A: scales with full vanilla melee multipliers
        private const int SAW_ARMOR_PENETRATION = 3;
        private const float SAW_CRIT_MULTIPLIER = 1.8f; // Matches BasicCharacterController.OnMeleeWeaponHit
        private const float SAW_HEAD_SWEEP_DIST = 1.15f;
        private const float SAW_HEAD_SWEEP_CHANCE = 0.24f;

        private static bool _chainsawActive;
        private static float _nextSawTickAt;
        private static float _nextSawNoiseAt;
        private static int _sawHitCounter;
        private static float _sawCutLoadUntil;
        private static float _lastOverheatToastAt = -10f;
        private static float _nextOverheatSmokeAt;
        private static bool _hudCustomizedForSaw;
        private static readonly Dictionary<IntPtr, Vector3> _sawSpriteBaseLocalPos = new Dictionary<IntPtr, Vector3>();
        private static readonly List<ItemData> _trackedHotChainsaws = new List<ItemData>(4);
        private static readonly Dictionary<IntPtr, float> _sawTempMem = new Dictionary<IntPtr, float>();

        internal static void ResetSession()
        {
            _acidSoftenedUntil.Clear();
            _treeMountActions.Clear();
            _treeHarvestActions.Clear();
            _treeUntapActions.Clear();
            _treeLastInteractLabel.Clear();
            _oreChargeActions.Clear();
            _pendingCharges.Clear();
            _sawSpriteBaseLocalPos.Clear();
            _trackedHotChainsaws.Clear();
            _sawTempMem.Clear();
            _lastBulletOreWarnAt = -10f;
            _lastBulletTreeWarnAt = -10f;
            _lastHardOreWarnAt = -10f;
            _lastChainsawOreWarnAt = -10f;
            _lastUraniumWarnAt = -10f;
            _lastOverheatToastAt = -10f;
            _nextOverheatSmokeAt = 0f;
            _chainsawActive = false;
            _nextSawTickAt = 0f;
            _nextSawNoiseAt = 0f;
            _sawHitCounter = 0;
            _sawCutLoadUntil = 0f;
            _hudCustomizedForSaw = false;
            _bulletHitDepth = 0;
            _playerBulletHitDepth = 0;
            _vehicleHitDepth = 0;
            _meleeHitByLocalPlayer = false;
            IndustryChainsawAudio.ResetSession();
        }

        internal static void BeginVehicleTerrainHit() => _vehicleHitDepth++;

        internal static void EndVehicleTerrainHit()
        {
            if (_vehicleHitDepth > 0) _vehicleHitDepth--;
        }

        internal static void OnTerrainObjectRemoved(TerrainObject obj)
        {
            if (obj == null) return;
            IntPtr ptr = obj.Pointer;
            _acidSoftenedUntil.Remove(ptr);
            _treeMountActions.Remove(ptr);
            _treeHarvestActions.Remove(ptr);
            _treeUntapActions.Remove(ptr);
            _treeLastInteractLabel.Remove(ptr);
            _oreChargeActions.Remove(ptr);
        }

        private static bool IsLocalPlayerCharacter(BasicCharacterController ch)
        {
            if (ch == null) return false;
            var player = GameController.instance?.playerCharacter;
            return player != null && ch.Pointer == player.Pointer;
        }

        internal static bool BeginBulletTerrainHit(BasicBullet bullet)
        {
            _bulletHitDepth++;
            bool isPlayer = bullet != null && IsLocalPlayerCharacter(bullet.fireCharacter);
            if (isPlayer) _playerBulletHitDepth++;
            return isPlayer;
        }

        internal static void EndBulletTerrainHit(bool wasPlayer)
        {
            if (_bulletHitDepth > 0) _bulletHitDepth--;
            if (wasPlayer && _playerBulletHitDepth > 0) _playerBulletHitDepth--;
        }

        internal static void BeginMeleeTerrainHit(BasicMeleeWeapon weapon)
        {
            _activeMeleeItemId = weapon?.weaponData != null ? weapon.weaponData.itemId : -1;
            _meleeHitByLocalPlayer = weapon != null && IsLocalPlayerCharacter(weapon.character);
        }

        internal static void BeginToolTerrainHit(int itemId)
        {
            _activeMeleeItemId = itemId;
            _meleeHitByLocalPlayer = true;
        }

        internal static void EndMeleeTerrainHit()
        {
            _activeMeleeItemId = -1;
            _meleeHitByLocalPlayer = false;
        }

        private static bool IsGunOverhaulOn()
        {
            return ZedIndustryPlugin.CfgEnableGunVsOreOverhaul == null || ZedIndustryPlugin.CfgEnableGunVsOreOverhaul.Value;
        }

        internal static bool IsAnyOre(TerrainObject obj)
        {
            if (obj == null) return false;
            if (obj.objectData != null && IndustryCatalog.IsIndustryOreId(obj.objectData.objectAttrId))
                return true;
            try
            {
                if (obj.TryCast<TerrainObject_Ore>() != null || obj.GetComponent<TerrainObject_Ore>() != null)
                    return true;
            }
            catch { }
            return false;
        }

        internal static bool IsVanillaPlainRock(TerrainObject to)
        {
            if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) return false;
            int aid = to.objectData.objectAttrId;
            if (aid >= 800000) return false;
            // Vanilla 5 metal/chemical ore veins (Iron 50, Copper 51, Niter 52, Sulfur 650, Salt 651)
            if (aid == 50 || aid == 51 || aid == 52 || aid == 650 || aid == 651) return false;
            if (aid == 49) return true;

            TerrainObjectAttr attr = null;
            try
            {
                attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(aid);
                if (attr != null)
                {
                    if (attr.isProductionObject) return false;
                    string sp = attr.spriteName ?? "";
                    if (sp.StartsWith("Ore_", StringComparison.OrdinalIgnoreCase)) return false;
                    if (string.Equals(sp, "Rock", StringComparison.OrdinalIgnoreCase) ||
                        sp.StartsWith("Rock_", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (string.Equals(attr.chineseName, "石头", StringComparison.Ordinal) ||
                        string.Equals(attr.englishName, "rock", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }

            try
            {
                var ore = to.TryCast<TerrainObject_Ore>() ?? to.GetComponent<TerrainObject_Ore>();
                if (ore != null && ore.oreItemIdAry != null && ore.oreItemIdAry.Length > 0 &&
                    attr != null && !attr.isProductionObject)
                {
                    bool allStone = true;
                    for (int i = 0; i < ore.oreItemIdAry.Length; i++)
                    {
                        if (ore.oreItemIdAry[i] != 2) { allStone = false; break; }
                    }
                    if (allStone) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool HasTreeSpriteOrName(TerrainObjectAttr attr)
        {
            if (attr == null) return false;
            string sp = attr.spriteName ?? "";
            if (sp.Length > 0)
            {
                if (sp.IndexOf("Chair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Table", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Box", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Shelf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Bench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Cabinet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Stump", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Desk", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
                if (sp.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Pine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Birch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Oak", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Maple", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Willow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Palm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Spruce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Cedar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Woods", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            if (attr.efficientTool == ToolType.Chop)
            {
                string cn = attr.chineseName ?? "";
                string en = attr.englishName ?? "";
                if (cn.IndexOf("树", StringComparison.Ordinal) >= 0 ||
                    cn.IndexOf("松", StringComparison.Ordinal) >= 0 ||
                    cn.IndexOf("桦", StringComparison.Ordinal) >= 0 ||
                    cn.IndexOf("柏", StringComparison.Ordinal) >= 0 ||
                    en.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Pine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    en.IndexOf("Birch", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                try
                {
                    if (attr.outputItemList != null)
                    {
                        for (int i = 0; i < attr.outputItemList.Count; i++)
                        {
                            if (attr.outputItemList[i] == 0) return true; // Wood Log ID == 0 (Pitfall 3.1)
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        internal static bool IsNaturalTree(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null) return false;
            if (IndustryCatalog.IsIndustryTreeId(obj.objectData.objectAttrId)) return true;
            try
            {
                if (obj.TryCast<TerrainObject_Tree>() != null || obj.GetComponent<TerrainObject_Tree>() != null)
                    return true;
            }
            catch { }
            if (obj.objectData.isPlayerBuilt) return false;
            TerrainObjectAttr attr = obj.attr;
            if (attr == null)
            {
                try { attr = GameController.instance?.GetTerrainObjectAttrById(obj.objectData.objectAttrId); } catch { }
            }
            if (attr == null || attr.isProductionObject) return false;
            return HasTreeSpriteOrName(attr);
        }

        internal static bool OnTerrainProduceItemsPrefix(TerrainObject __instance)
        {
            if (_bulletHitDepth > 0 && IsGunOverhaulOn() && (IsNaturalTree(__instance) || IsAnyOre(__instance)))
                return false;
            return true;
        }

        internal static void OnOreHitPrefix(TerrainObject_Ore __instance, ref float m_damage, Vector3 hitPosition, int damageType)
        {
            _suppressOreDropThisHit = false;
            _oreWillBreakThisHit = false;
            _pendingOreDropTarget = __instance;
            if (__instance == null || __instance.objectData == null) return;

            float curHp = Mathf.Max(0f, __instance.objectData.hp);
            int attrId = __instance.objectData.objectAttrId;
            IndustryCatalog.OresById.TryGetValue(attrId, out var oreDef);
            int tier = oreDef != null ? oreDef.Tier : 1;

            if (_vehicleHitDepth > 0)
            {
                if (IsVanillaPlainRock(__instance))
                {
                    // 普通石头允许车辆/机甲撞碎，钳制至 curHp 防止负血量刷石块
                    m_damage = Mathf.Min(Mathf.Max(0f, m_damage), curHp);
                    _suppressOreDropThisHit = false;
                    _oreWillBreakThisHit = false;
                    return;
                }
                // 禁止车辆撞碎任何珍贵矿脉（避免白白撞没矿石亏材料）
                m_damage = 0f;
                _suppressOreDropThisHit = true;
                return;
            }

            bool isBullet = _bulletHitDepth > 0;
            bool isGunOverhaulOn = IsGunOverhaulOn();

            if (isBullet && isGunOverhaulOn)
            {
                // Gunshots ricochet off solid ore crystal structure: ~3% dmg, 0 intact ore
                m_damage = Mathf.Min(Mathf.Max(0.2f, m_damage * 0.03f), Mathf.Max(0f, curHp - 0.5f));
                _suppressOreDropThisHit = true;
                try { __instance.EmitOnHitParticles(m_damage, Vector2.up, hitPosition); } catch { }

                if (_playerBulletHitDepth > 0 && Time.unscaledTime - _lastBulletOreWarnAt > 4.0f)
                {
                    _lastBulletOreWarnAt = Time.unscaledTime;
                    ZedIndustryPlugin.ShowToast("实弹击中岩矿跳弹（无法产出完整矿石），请换用铁镐/气动风镐/采矿激光或定向采矿雷管！", false);
                }
                return;
            }

            int meleeId = _activeMeleeItemId;
            int idChainsaw = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_CHAINSAW);
            int idJackhammer = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_JACKHAMMER);
            int idLaser = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_LASER);
            int idAcidSprayer = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_ACID_SPRAYER);

            if (meleeId == idAcidSprayer && meleeId >= 0)
            {
                _acidSoftenedUntil[__instance.Pointer] = Time.unscaledTime + 45f;
                m_damage = Mathf.Min(6f, Mathf.Max(0f, curHp - 5f));
                if (_meleeHitByLocalPlayer)
                {
                    ZedIndustryPlugin.ShowToast("噬铁强酸酶已覆盖矿脉（45秒内软化，采矿效率 ×2 且暴击额外掉落）！", true);
                }
                return;
            }

            // Palworld-style chunked percentage mining rhythm (works proportionally for BOTH vanilla defaultHP & custom MaxHp)
            TerrainObjectAttr attr = null;
            try { attr = __instance.attr ?? GameController.instance?.GetTerrainObjectAttrById(attrId); } catch { }
            float maxHp = oreDef != null
                ? oreDef.MaxHp
                : ((attr != null && attr.defaultHP > 10f) ? attr.defaultHP : 240f);
            if (oreDef != null && attr != null && attr.defaultHP > 10f) maxHp = Mathf.Max(maxHp, attr.defaultHP);
            if (curHp > maxHp) maxHp = curHp;

            // Keep steady ore chip drops every 1-2 swings across full vein lifespan
            float desiredInterval = Mathf.Max(8f, maxHp / 7.2f);
            if (__instance.generateHPInterval <= 1f || __instance.generateHPInterval > desiredInterval * 1.15f)
                __instance.generateHPInterval = desiredInterval;

            float frac;
            if (meleeId == idChainsaw && idChainsaw >= 0)
            {
                frac = 0.005f;
                if (_meleeHitByLocalPlayer && Time.unscaledTime - _lastChainsawOreWarnAt > 4.0f)
                {
                    _lastChainsawOreWarnAt = Time.unscaledTime;
                    ZedIndustryPlugin.ShowToast("链锯锯片无法切割坚硬岩矿，请换用铁镐/气动风镐或采矿激光！", false);
                }
            }
            else if (tier <= 1)
            {
                if (meleeId == idLaser && idLaser >= 0) frac = 0.28f;          // ~3-4 hits
                else if (meleeId == idJackhammer && idJackhammer >= 0) frac = 0.18f; // ~5-6 hits
                else if (meleeId == 308) frac = 0.085f;                         // ~11-12 swings (Palworld pickaxe cadence)
                else if (meleeId == 304) frac = 0.052f;                         // ~19-20 swings
                else frac = 0.034f;
            }
            else if (tier == 2)
            {
                if (meleeId == idLaser && idLaser >= 0) frac = 0.22f;          // ~4-5 hits
                else if (meleeId == idJackhammer && idJackhammer >= 0) frac = 0.115f; // ~8-9 hits
                else if (meleeId == 308)
                {
                    frac = 0.042f;
                    if (_meleeHitByLocalPlayer && Time.unscaledTime - _lastHardOreWarnAt > 5.0f)
                    {
                        _lastHardOreWarnAt = Time.unscaledTime;
                        ZedIndustryPlugin.ShowToast("钛铁矿层坚硬（铁镐效率较低），升级【高压气动风镐】或喷洒【强酸软化】效率翻倍！", false);
                    }
                }
                else
                {
                    frac = 0.020f;
                    if (_meleeHitByLocalPlayer && Time.unscaledTime - _lastHardOreWarnAt > 5.0f)
                    {
                        _lastHardOreWarnAt = Time.unscaledTime;
                        ZedIndustryPlugin.ShowToast("岩层过硬（2阶矿脉），请换用铁镐/风镐或强酸软化！", false);
                    }
                }
            }
            else
            {
                if (meleeId == idLaser && idLaser >= 0) frac = 0.18f;          // ~5-6 hits
                else if (meleeId == idJackhammer && idJackhammer >= 0) frac = 0.080f; // ~12-13 hits
                else if (meleeId == 308)
                {
                    frac = 0.028f;
                    if (_meleeHitByLocalPlayer && Time.unscaledTime - _lastHardOreWarnAt > 5.0f)
                    {
                        _lastHardOreWarnAt = Time.unscaledTime;
                        ZedIndustryPlugin.ShowToast("3 阶超高硬岩矿：铁镐仅能刮痧，推荐【强酸软化 + 风镐】、【采矿激光】或【定向采矿雷管】！", false);
                    }
                }
                else
                {
                    frac = 0.015f;
                    if (_meleeHitByLocalPlayer && Time.unscaledTime - _lastHardOreWarnAt > 5.0f)
                    {
                        _lastHardOreWarnAt = Time.unscaledTime;
                        ZedIndustryPlugin.ShowToast("3 阶硬岩矿极难撬动，推荐【强酸软化 + 风镐】或【采矿激光】！", false);
                    }
                }
            }

            if (_acidSoftenedUntil.TryGetValue(__instance.Pointer, out float until) && Time.unscaledTime <= until)
                frac *= 2.0f;

            // Preserve zero-damage edge cases; clamp to remaining HP (Pitfall 6.1)
            if (m_damage <= 0.01f)
            {
                m_damage = 0f;
                return;
            }
            float targetDmg = Mathf.Max(2f, maxHp * frac * UnityEngine.Random.Range(0.92f, 1.08f));
            m_damage = Mathf.Min(targetDmg, curHp);
            _oreWillBreakThisHit = (curHp > 0.01f && m_damage >= curHp - 0.05f);
        }

        internal static bool OnOreProducePrefix(TerrainObject_Ore __instance, int procuceNumber, Vector3 hitPosition)
        {
            if (_suppressOreDropThisHit)
            {
                _suppressOreDropThisHit = false;
                _oreWillBreakThisHit = false;
                if (UnityEngine.Random.value < 0.10f)
                    SpawnLooseItem(2, 1, hitPosition, __instance != null ? __instance.objectData : null);
                return false;
            }

            if (__instance == null || __instance.objectData == null) return true;
            int attrId = __instance.objectData.objectAttrId;
            int meleeId = _activeMeleeItemId;
            bool isIronPick = meleeId == 308;
            bool isJackhammer = meleeId == IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_JACKHAMMER);
            bool isLaser = meleeId == IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_LASER);
            bool acidSoftened = _acidSoftenedUntil.TryGetValue(__instance.Pointer, out float until) && Time.unscaledTime <= until;
            bool isBreakFinale = _oreWillBreakThisHit;
            _oreWillBreakThisHit = false;

            if (!IndustryCatalog.OresById.TryGetValue(attrId, out var oreDef))
            {
                // Vanilla ore: Palworld break-finale burst (+2 intact ore) + fissure/laser crit bonus!
                if (isBreakFinale && __instance.oreItemIdAry != null && __instance.oreItemIdAry.Length > 0)
                {
                    SpawnLooseItem(__instance.oreItemIdAry[0], 2, hitPosition, __instance.objectData);
                    try { __instance.EmitOnHitParticles(35f, Vector2.up, hitPosition); } catch { }
                }
                if (isIronPick && UnityEngine.Random.value < 0.22f && procuceNumber > 0)
                {
                    if (__instance.oreItemIdAry != null && __instance.oreItemIdAry.Length > 0)
                        SpawnLooseItem(__instance.oreItemIdAry[0], 1, hitPosition, __instance.objectData);
                }
                else if (isLaser && UnityEngine.Random.value < 0.35f)
                {
                    SpawnLooseItem(IndustryCatalog.IdOf(IndustryCatalog.G_DUST_IRON), 1, hitPosition, __instance.objectData);
                }
                return true;
            }

            // Custom 6 Ore Veins drop catalog primary + secondary items (+2 on vein shatter finale!)
            int priId = IndustryCatalog.IdOf(oreDef.PrimaryDropGuid);
            int baseCount = Math.Max(1, procuceNumber);
            if ((isIronPick && UnityEngine.Random.value < 0.22f) ||
                (isJackhammer && UnityEngine.Random.value < 0.32f) ||
                (acidSoftened && UnityEngine.Random.value < 0.45f))
            {
                baseCount += 1;
            }
            if (isBreakFinale)
            {
                baseCount += 2;
                try { __instance.EmitOnHitParticles(40f, Vector2.up, hitPosition); } catch { }
            }
            SpawnLooseItem(priId, baseCount, hitPosition, __instance.objectData);

            if (oreDef.SecondaryVanillaId >= 0 && (isBreakFinale || UnityEngine.Random.value < 0.35f))
                SpawnLooseItem(oreDef.SecondaryVanillaId, 1, hitPosition, __instance.objectData);

            if (isLaser && UnityEngine.Random.value < 0.35f)
            {
                int bonusDust = GetCorrespondingDustId(priId);
                if (bonusDust >= 0) SpawnLooseItem(bonusDust, 1, hitPosition, __instance.objectData);
            }

            if ((_meleeHitByLocalPlayer || _sawTickActive) && attrId == IndustryCatalog.ID_ORE_URANIUM && Time.unscaledTime - _lastUraniumWarnAt > 8f)
            {
                _lastUraniumWarnAt = Time.unscaledTime;
                ZedIndustryPlugin.ShowToast("警告：正在采掘放射性【沥青铀矿簇】，请尽量佩戴防护或快采快撤！", false);
            }
            return false;
        }

        private static int GetCorrespondingDustId(int oreItemId)
        {
            if (oreItemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_BAUXITE)) return IndustryCatalog.IdOf(IndustryCatalog.G_DUST_ALUMINUM);
            if (oreItemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_LEAD_ZINC)) return IndustryCatalog.IdOf(IndustryCatalog.G_DUST_LEAD);
            if (oreItemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TITANIUM)) return IndustryCatalog.IdOf(IndustryCatalog.G_DUST_TITANIUM);
            if (oreItemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TUNGSTEN)) return IndustryCatalog.IdOf(IndustryCatalog.G_DUST_TUNGSTEN);
            if (oreItemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_QUARTZ)) return IndustryCatalog.IdOf(IndustryCatalog.G_DUST_SILICON);
            return -1;
        }

        internal static void OnTreeHitPrefix(TerrainObject __instance, ref float m_damage, Vector3 hitPosition, ref float m_destroyMultiplier)
        {
            _suppressTreeDropThisHit = false;
            if (!IsNaturalTree(__instance)) return;

            float curHp = Mathf.Max(0f, __instance.objectData.hp);
            int attrId = __instance.objectData.objectAttrId;
            if (_vehicleHitDepth > 0 && !IndustryCatalog.TreesById.ContainsKey(attrId))
            {
                // 载具撞击原版自然树时完整放行车辆撞击伤害
                return;
            }
            bool isBullet = _bulletHitDepth > 0;
            if (isBullet && IsGunOverhaulOn())
            {
                m_destroyMultiplier = 0.05f;
                m_damage = Mathf.Min(Mathf.Max(0.2f, m_damage * 0.03f), Mathf.Max(0f, curHp - 0.5f));
                _suppressTreeDropThisHit = true;
                try { __instance.EmitOnHitParticles(m_damage, Vector2.up, hitPosition); } catch { }
                if (_playerBulletHitDepth > 0 && Time.unscaledTime - _lastBulletTreeWarnAt > 4.0f)
                {
                    _lastBulletTreeWarnAt = Time.unscaledTime;
                    ZedIndustryPlugin.ShowToast("实弹无法有效伐木（仅击碎树皮，不产出完整原木），请换用斧头或【重型燃油链锯】！", false);
                }
                return;
            }

            if (m_damage <= 0.01f)
            {
                m_damage = 0f;
                return;
            }

            // Continuous chainsaw tick already scales to per-0.11s cadence
            if (_sawTickActive)
            {
                m_damage = Mathf.Min(m_damage, curHp);
                return;
            }

            float maxHp = 180f;
            if (IndustryCatalog.TreesById.TryGetValue(attrId, out var treeDef))
            {
                maxHp = treeDef.MaxHp;
            }
            else
            {
                try
                {
                    var attr = __instance.attr ?? GameController.instance?.GetTerrainObjectAttrById(attrId);
                    if (attr != null && attr.defaultHP > 10f) maxHp = attr.defaultHP;
                }
                catch { }
            }
            if (curHp > maxHp) maxHp = curHp;

            int meleeId = _activeMeleeItemId;
            float frac;
            if (meleeId == IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_LASER))
                frac = 0.28f;
            else if (meleeId == 306 || meleeId == 312 || meleeId == 323)
                frac = (attrId == IndustryCatalog.ID_TREE_IRONWOOD) ? 0.085f : 0.145f; // ~7-12 chops
            else
                frac = (attrId == IndustryCatalog.ID_TREE_IRONWOOD) ? 0.035f : 0.065f;

            m_damage = Mathf.Min(Mathf.Max(2f, maxHp * frac * UnityEngine.Random.Range(0.92f, 1.08f)), curHp);
        }

        internal static bool OnTreeDestroyDropPrefix(TerrainObject __instance)
        {
            if (__instance == null || __instance.objectData == null) return true;
            int attrId = __instance.objectData.objectAttrId;
            bool isCustomTree = IndustryCatalog.TreesById.TryGetValue(attrId, out var treeDef);
            bool isNatTree = isCustomTree || IsNaturalTree(__instance);
            if (!isNatTree) return true;

            Vector3 pos = __instance.transform != null ? __instance.transform.position : Vector3.zero;
            if (_suppressTreeDropThisHit)
            {
                _suppressTreeDropThisHit = false;
                // Shot down trees only shred into 1 kindling stick (never spray full wood stacks!)
                SpawnLooseItem(1, 1, pos, __instance.objectData);
                RefundTapperIfTreeFelled(__instance, pos);
                return false;
            }

            if (!isCustomTree) return true;

            int priId = IndustryCatalog.IdOf(treeDef.PrimaryDropGuid);
            bool isChainsaw = _activeMeleeItemId == IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_CHAINSAW);
            bool isLaser = _activeMeleeItemId == IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_LASER);

            int priCount = UnityEngine.Random.Range(treeDef.PrimaryMin, treeDef.PrimaryMax + 1);
            if (isChainsaw || isLaser) priCount += 1;
            SpawnLooseItem(priId, priCount, pos, __instance.objectData);

            if (treeDef.SecondaryVanillaId >= 0) // includes Wood Log ID == 0!
            {
                int secCount = UnityEngine.Random.Range(treeDef.SecondaryMin, treeDef.SecondaryMax + 1);
                SpawnLooseItem(treeDef.SecondaryVanillaId, secCount, pos, __instance.objectData);
            }

            RefundTapperIfTreeFelled(__instance, pos);
            return false;
        }

        private static void RefundTapperIfTreeFelled(TerrainObject treeObj, Vector3 pos)
        {
            if (IndustryNetSync.IsClientOnly) return;
            if (treeObj?.objectData == null || treeObj.objectData.objectAttrId != IndustryCatalog.ID_TREE_LATEX_PINE) return;
            var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
            if (rec != null && rec.IsTapped)
            {
                UpdateTappedTreeAccumulation(rec);
                if (rec.AccumulatedResin > 0)
                {
                    SpawnLooseItem(IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX), rec.AccumulatedResin, pos, treeObj.objectData);
                    rec.AccumulatedResin = 0;
                }
                rec.IsTapped = false;
                rec.LastUpdateGameDays = 0.0;
                _treeLastInteractLabel.Remove(treeObj.Pointer);
                SpawnLooseItem(IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER), 1, pos, treeObj.objectData);
                IndustryPersistence.Dirty = true;
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
            }
        }

        private static double GetCurrentGameDays()
        {
            var gd = GameController.instance?.gameData ?? GameController.instance?._gameData;
            return gd != null ? gd.inGameTime : Time.unscaledTime / 300.0;
        }

        private static string BuildTappedTreeInteractLabel(TappedTreeRecord rec)
        {
            if (rec == null || !rec.IsTapped)
            {
                string baseLbl = "加装【树液割胶器】(每 4 游戏小时产 1 份生胶，不砍树)";
                if (ZedIndustryDevBridge.IsDevFreeBuildEnabled())
                {
                    int idTapper = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER);
                    var p = GameController.instance?.playerCharacter;
                    if (idTapper >= 0 && (p == null || !p.HasItem(idTapper, 1f)))
                        return baseLbl + " [免费]";
                }
                return baseLbl;
            }
            if (rec.AccumulatedResin > 0)
                return $"收集天然生胶桶（可收取 {rec.AccumulatedResin}/{MAX_TAPPED_RESIN}）";
            double nowDays = GetCurrentGameDays();
            double elapsed = Math.Max(0.0, nowDays - rec.LastUpdateGameDays);
            double remHours = Math.Max(0.1, Math.Max(0.0, TAPPED_RESIN_STEP_DAYS - elapsed) * 24.0);
            return $"查看生胶桶（0/{MAX_TAPPED_RESIN}，约 {remHours:0.0}h 后产出）";
        }

        internal static void InjectNaturalObjectInteracts(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return;

            int attrId = to.objectData.objectAttrId;
            var player = GameController.instance?.playerCharacter;
            if (player == null) return;
            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();

            // 1. Sustainable Rubber Pine Sap Tapping
            if (attrId == IndustryCatalog.ID_TREE_LATEX_PINE)
            {
                var rec = IndustryPersistence.GetOrCreateTappedTree(to);
                UpdateTappedTreeAccumulation(rec);
                string label = BuildTappedTreeInteractLabel(rec);

                if (rec != null && rec.IsTapped)
                {
                    if (!_treeHarvestActions.TryGetValue(to.Pointer, out var harvestAct))
                    {
                        var captured = to;
                        harvestAct = (Action<Il2CppSystem.Object>)(_ => HarvestTappedPine(captured));
                        _treeHarvestActions[to.Pointer] = harvestAct;
                    }
                    if (!_treeUntapActions.TryGetValue(to.Pointer, out var untapAct))
                    {
                        var captured = to;
                        untapAct = (Action<Il2CppSystem.Object>)(_ => RemoveSapTapper(captured));
                        _treeUntapActions[to.Pointer] = untapAct;
                    }

                    ReplaceOrInsertInteract(iod, go,
                        label,
                        GetInteractBtnName(), 0f, harvestAct);
                    AddSecondaryInteract(iod, go,
                        "拆回【树液割胶器】",
                        GetDismantleBtnName(), 0.4f, untapAct);
                    _treeLastInteractLabel[to.Pointer] = label;
                }
                else
                {
                    int idTapper = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER);
                    if (idTapper >= 0 && (freeBuild || player.HasItem(idTapper, 1f)))
                    {
                        if (!_treeMountActions.TryGetValue(to.Pointer, out var mountAct))
                        {
                            var captured = to;
                            mountAct = (Action<Il2CppSystem.Object>)(_ => MountSapTapper(captured));
                            _treeMountActions[to.Pointer] = mountAct;
                        }
                        ReplaceOrInsertInteract(iod, go,
                            label,
                            GetInteractBtnName(), 0f, mountAct);
                        _treeLastInteractLabel[to.Pointer] = label;
                    }
                }
                return;
            }

            // 2. Shaped Mining Charge placement near any ore vein
            bool isOre = to.GetComponent<TerrainObject_Ore>() != null || IndustryCatalog.IsIndustryOreId(attrId);
            if (isOre)
            {
                int idCharge = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_CHARGE);
                if (idCharge >= 0 && (freeBuild || player.HasItem(idCharge, 1f)))
                {
                    if (!_oreChargeActions.TryGetValue(to.Pointer, out var blastAct))
                    {
                        var captured = to;
                        blastAct = (Action<Il2CppSystem.Object>)(_ => PlaceMiningCharge(captured));
                        _oreChargeActions[to.Pointer] = blastAct;
                    }
                    string blastLbl = (freeBuild && !player.HasItem(idCharge, 1f))
                        ? "安放【定向采矿雷管】爆破采掘 [免费]"
                        : "安放【定向采矿雷管】爆破采掘";
                    AddSecondaryInteract(iod, go, blastLbl, GetInteractBtnName(), 0.3f, blastAct);
                }
            }
        }

        private static void UpdateTappedTreeAccumulation(TappedTreeRecord rec)
        {
            if (rec == null || !rec.IsTapped) return;
            rec.AccumulatedResin = Mathf.Clamp(rec.AccumulatedResin, 0, MAX_TAPPED_RESIN);
            double nowDays = GetCurrentGameDays();
            if (rec.LastUpdateGameDays <= 0.0 || rec.LastUpdateGameDays > nowDays)
            {
                rec.LastUpdateGameDays = nowDays;
                if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;
                return;
            }
            // Anti-banking: stop accruing time once bucket is full (MAX_TAPPED_RESIN)
            if (rec.AccumulatedResin >= MAX_TAPPED_RESIN)
            {
                if (rec.LastUpdateGameDays < nowDays)
                {
                    rec.LastUpdateGameDays = nowDays;
                    if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;
                }
                return;
            }
            double elapsed = nowDays - rec.LastUpdateGameDays;
            if (elapsed >= TAPPED_RESIN_STEP_DAYS)
            {
                int steps = (int)Math.Floor(elapsed / TAPPED_RESIN_STEP_DAYS);
                int add = Math.Min(MAX_TAPPED_RESIN - rec.AccumulatedResin, steps);
                if (add > 0)
                {
                    rec.AccumulatedResin += add;
                    if (rec.AccumulatedResin >= MAX_TAPPED_RESIN)
                        rec.LastUpdateGameDays = nowDays;
                    else
                        rec.LastUpdateGameDays += add * TAPPED_RESIN_STEP_DAYS;
                    if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;
                }
            }
        }

        private static void ApplyTappedTreeSceneVisual(TerrainObject treeObj, bool isTapped, HumanCharacterController player)
        {
            if (treeObj == null || treeObj.objectData == null) return;
            try { treeObj.objectData.SetProperty(0, isTapped ? "ZIND_TAPPED=1" : ""); } catch { }
            if (treeObj.spriteRenderer != null && IndustryCatalog.TreesById.TryGetValue(IndustryCatalog.ID_TREE_LATEX_PINE, out var td))
            {
                var targetSprite = isTapped ? td.TappedSprite : td.Sprite;
                if (targetSprite != null) treeObj.spriteRenderer.sprite = targetSprite;
            }
            RefreshLatexPineInteractImmediate(treeObj, player);
        }

        private static void MountSapTapper(TerrainObject treeObj)
        {
            var player = GameController.instance?.playerCharacter;
            int idTapper = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER);
            if (treeObj == null || treeObj.objectData == null || player == null || idTapper < 0) return;

            var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
            if (rec == null || rec.IsTapped) return;

            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            if (!freeBuild)
            {
                if (!player.HasItem(idTapper, 1f))
                {
                    ZedIndustryPlugin.ShowToast("背包内缺少【树液割胶器】！", false);
                    return;
                }
                player.RemoveItemsFromCharacter(idTapper, 1f);
            }
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendTreeOp(0, treeObj, freeBuild, idTapper);
                return;
            }
            rec.IsTapped = true;
            rec.AccumulatedResin = 0; // Start at 0/6 so mount+unmount cannot dupe free resin
            rec.LastUpdateGameDays = GetCurrentGameDays();
            IndustryPersistence.Dirty = true;

            ApplyTappedTreeSceneVisual(treeObj, true, player);
            if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
            ZedIndustryPlugin.ShowToast($"已在橡胶脂松挂装【树液割胶器】！开始滴胶蓄积（0/{MAX_TAPPED_RESIN}，每 4 游戏小时产出 1 份天然生胶树脂）。", true);
        }

        private static void RefreshLatexPineInteractImmediate(TerrainObject treeObj, HumanCharacterController player)
        {
            if (treeObj == null || treeObj.gameObject == null) return;
            _treeLastInteractLabel.Remove(treeObj.Pointer);
            try { InteractManager.instance?.RemoveInteract(treeObj.gameObject); } catch { }
            EnsureLatexPineInteractRegistered(treeObj, player ?? GameController.instance?.playerCharacter);
        }

        internal static void EnsureLatexPineInteractRegistered(TerrainObject treeObj, HumanCharacterController player)
        {
            try
            {
                if (treeObj == null || treeObj.objectData == null || treeObj.gameObject == null) return;
                if (!treeObj.gameObject.activeInHierarchy || !treeObj.isInUse || treeObj.isDestroyed || treeObj.destroyedFlag)
                    return;
                if (treeObj.objectData.objectAttrId != IndustryCatalog.ID_TREE_LATEX_PINE) return;

                var im = InteractManager.instance;
                if (im == null) return;

                var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
                UpdateTappedTreeAccumulation(rec);

                int idTapper = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER);
                bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
                bool shouldExpose = (rec != null && rec.IsTapped) || (idTapper >= 0 && player != null && (freeBuild || player.HasItem(idTapper, 1f)));
                var go = treeObj.gameObject;
                if (!shouldExpose)
                {
                    if (im.HasInteractData(go))
                    {
                        im.RemoveInteract(go);
                        _treeLastInteractLabel.Remove(treeObj.Pointer);
                    }
                    return;
                }

                if (treeObj.interactSqrRange < 12f) treeObj.interactSqrRange = 12f;
                if (treeObj.activeRange < 14f) treeObj.activeRange = 14f;

                string desiredLabel = BuildTappedTreeInteractLabel(rec);
                bool hasData = im.HasInteractData(go);
                bool labelChanged = !_treeLastInteractLabel.TryGetValue(treeObj.Pointer, out string prevLabel) ||
                                    !string.Equals(prevLabel, desiredLabel, StringComparison.Ordinal);

                // Force RemoveInteract + AddInteractObjectData when label changes because InteractUI caches rowLabels unless header changes
                if (!hasData || labelChanged)
                {
                    if (hasData) im.RemoveInteract(go);
                    var iod = new InteractObjectData
                    {
                        interactObject = go,
                        interactType = InteractType.TerrainObject,
                        interactRange = 3.2f,
                        maxPlayerInteractRange = 3.8f,
                        mouseInteractRange = 3.5f,
                        inSightInteractFlag = false,
                        outOfRangeHint = false,
                        interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>(),
                    };
                    InjectNaturalObjectInteracts(iod);
                    if (iod.interactDataList.Count > 0)
                    {
                        im.AddInteractObjectData(iod);
                        _treeLastInteractLabel[treeObj.Pointer] = desiredLabel;
                    }
                }
            }
            catch { }
        }

        private static void HarvestTappedPine(TerrainObject treeObj)
        {
            if (treeObj == null || treeObj.objectData == null) return;
            var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
            var player = GameController.instance?.playerCharacter;
            if (rec == null || !rec.IsTapped)
            {
                RefreshLatexPineInteractImmediate(treeObj, player);
                return;
            }
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendTreeOp(1, treeObj, false, -1);
                return;
            }

            UpdateTappedTreeAccumulation(rec);
            if (rec.AccumulatedResin <= 0)
            {
                double elapsed = Math.Max(0.0, GetCurrentGameDays() - rec.LastUpdateGameDays);
                double remHours = Math.Max(0.1, Math.Max(0.0, TAPPED_RESIN_STEP_DAYS - elapsed) * 24.0);
                RefreshLatexPineInteractImmediate(treeObj, player);
                ZedIndustryPlugin.ShowToast($"生胶桶当前为空（0/{MAX_TAPPED_RESIN}），还需约 {remHours:0.0} 游戏小时滴出下一份生胶！", false);
                return;
            }

            bool wasFull = rec.AccumulatedResin >= MAX_TAPPED_RESIN;
            int take = rec.AccumulatedResin;
            rec.AccumulatedResin = 0;
            double nowDays = GetCurrentGameDays();
            if (wasFull || rec.LastUpdateGameDays < nowDays - TAPPED_RESIN_STEP_DAYS || rec.LastUpdateGameDays > nowDays)
                rec.LastUpdateGameDays = nowDays;
            IndustryPersistence.Dirty = true;

            GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX), take, treeObj.transform.position);
            RefreshLatexPineInteractImmediate(treeObj, player);
            if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
            ZedIndustryPlugin.ShowToast($"已从橡胶树挂桶收获【天然生胶树脂】 ×{take}（桶内剩余 0/{MAX_TAPPED_RESIN}）！", true);
        }

        private static void RemoveSapTapper(TerrainObject treeObj)
        {
            if (treeObj == null || treeObj.objectData == null) return;
            var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
            var player = GameController.instance?.playerCharacter;
            if (rec == null || !rec.IsTapped)
            {
                RefreshLatexPineInteractImmediate(treeObj, player);
                return;
            }
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendTreeOp(2, treeObj, false, -1);
                return;
            }

            UpdateTappedTreeAccumulation(rec);
            if (rec.AccumulatedResin > 0)
            {
                GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX), rec.AccumulatedResin, treeObj.transform.position);
                rec.AccumulatedResin = 0;
            }
            rec.IsTapped = false;
            rec.LastUpdateGameDays = 0.0;
            IndustryPersistence.Dirty = true;

            ApplyTappedTreeSceneVisual(treeObj, false, player);
            GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER), 1, treeObj.transform.position);
            if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
            ZedIndustryPlugin.ShowToast("已拆回【树液割胶器】！", true);
        }

        private static void PlaceMiningCharge(TerrainObject oreObj)
        {
            var player = GameController.instance?.playerCharacter;
            int idCharge = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_MINING_CHARGE);
            if (oreObj == null || player == null || idCharge < 0) return;

            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            if (!freeBuild)
            {
                if (!player.HasItem(idCharge, 1f)) return;
                player.RemoveItemsFromCharacter(idCharge, 1f);
            }
            int z = oreObj.objectData != null ? oreObj.objectData.zLayer : 0;
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendMiningCharge(oreObj.transform.position, z, freeBuild, idCharge);
                ZedIndustryPlugin.ShowToast("已安放【定向采矿雷管】！2.5 秒后聚能爆破，请注意退后！", true);
                return;
            }
            HostQueueMiningCharge(oreObj.transform.position.x, oreObj.transform.position.y, z);
            ZedIndustryPlugin.ShowToast("已安放【定向采矿雷管】！2.5 秒后聚能爆破，请注意退后！", true);
        }

        internal static void HostQueueMiningCharge(float wx, float wy, int z)
        {
            _pendingCharges.Add(new PendingMiningCharge
            {
                WorldPos = new Vector2(wx, wy),
                ZLayer = z,
                ExplodeAt = Time.unscaledTime + 2.5f,
                NextSparkAt = Time.unscaledTime,
            });
        }

        internal static bool HostApplyTreeOp(int op, TerrainObject treeObj, LiteNetLib.NetPeer requesterPeer, bool freeBuild, out string rejectZh, out string rejectEn)
        {
            rejectZh = "";
            rejectEn = "";
            if (treeObj?.objectData == null)
            {
                rejectZh = "目标橡胶脂松不存在或已砍倒。";
                rejectEn = "Target rubber pine missing.";
                return false;
            }
            var rec = IndustryPersistence.GetOrCreateTappedTree(treeObj);
            var hostPlayer = GameController.instance?.playerCharacter;

            if (op == 0)
            {
                if (rec == null || rec.IsTapped)
                {
                    rejectZh = "该橡胶脂松已挂装【树液割胶器】！";
                    rejectEn = "Rubber pine already has a Sap Tapper.";
                    return false;
                }
                rec.IsTapped = true;
                rec.AccumulatedResin = 0;
                rec.LastUpdateGameDays = GetCurrentGameDays();
                if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;

                ApplyTappedTreeSceneVisual(treeObj, true, hostPlayer);
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
                if (requesterPeer != null)
                {
                    IndustryNetSync.HostSendGrantBundle(requesterPeer, null,
                        $"已在橡胶脂松挂装【树液割胶器】！开始滴胶蓄积（0/{MAX_TAPPED_RESIN}，每 4 游戏小时产出 1 份天然生胶树脂）。",
                        $"Mounted Sap Tapper (0/{MAX_TAPPED_RESIN}, 1 resin per 4h).");
                }
                return true;
            }

            if (op == 1)
            {
                if (rec == null || !rec.IsTapped)
                {
                    RefreshLatexPineInteractImmediate(treeObj, hostPlayer);
                    rejectZh = "该橡胶树尚未挂装【树液割胶器】！";
                    rejectEn = "No Sap Tapper mounted.";
                    return false;
                }
                UpdateTappedTreeAccumulation(rec);
                if (rec.AccumulatedResin <= 0)
                {
                    double elapsed = Math.Max(0.0, GetCurrentGameDays() - rec.LastUpdateGameDays);
                    double remHours = Math.Max(0.1, Math.Max(0.0, TAPPED_RESIN_STEP_DAYS - elapsed) * 24.0);
                    RefreshLatexPineInteractImmediate(treeObj, hostPlayer);
                    rejectZh = $"生胶桶当前为空（0/{MAX_TAPPED_RESIN}），还需约 {remHours:0.0} 游戏小时滴出下一份生胶！";
                    rejectEn = $"Tapper bucket empty (0/{MAX_TAPPED_RESIN}), ~{remHours:0.0}h until next drop.";
                    return false;
                }

                bool wasFull = rec.AccumulatedResin >= MAX_TAPPED_RESIN;
                int take = rec.AccumulatedResin;
                rec.AccumulatedResin = 0;
                double nowDays = GetCurrentGameDays();
                if (wasFull || rec.LastUpdateGameDays < nowDays - TAPPED_RESIN_STEP_DAYS || rec.LastUpdateGameDays > nowDays)
                    rec.LastUpdateGameDays = nowDays;
                if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;

                RefreshLatexPineInteractImmediate(treeObj, hostPlayer);
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);

                var grantList = new List<ItemData>();
                BuildStackedItemDataList(IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX), take, grantList);
                if (requesterPeer != null)
                {
                    IndustryNetSync.HostSendGrantBundle(requesterPeer, grantList,
                        $"已从橡胶树挂桶收获【天然生胶树脂】 ×{take}（桶内剩余 0/{MAX_TAPPED_RESIN}）！",
                        $"Harvested Raw Latex Resin x{take} (0/{MAX_TAPPED_RESIN}).");
                }
                return true;
            }

            if (op == 2)
            {
                if (rec == null || !rec.IsTapped)
                {
                    RefreshLatexPineInteractImmediate(treeObj, hostPlayer);
                    rejectZh = "该橡胶树上的【树液割胶器】已被拆走！";
                    rejectEn = "Sap Tapper already removed.";
                    return false;
                }
                UpdateTappedTreeAccumulation(rec);
                var grantList = new List<ItemData>();
                if (rec.AccumulatedResin > 0)
                {
                    BuildStackedItemDataList(IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX), rec.AccumulatedResin, grantList);
                    rec.AccumulatedResin = 0;
                }
                rec.IsTapped = false;
                rec.LastUpdateGameDays = 0.0;
                if (IndustryNetSync.IsAuthority) IndustryPersistence.Dirty = true;

                ApplyTappedTreeSceneVisual(treeObj, false, hostPlayer);
                BuildStackedItemDataList(IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_SAP_TAPPER), 1, grantList);
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyTappedTreeChanged(rec);
                if (requesterPeer != null)
                {
                    IndustryNetSync.HostSendGrantBundle(requesterPeer, grantList,
                        "已拆回【树液割胶器】！",
                        "Sap Tapper removed.");
                }
                return true;
            }

            rejectZh = "未知树木操作。";
            rejectEn = "Unknown tree op.";
            return false;
        }

        internal static void ApplyClientTappedTreeVisual(string treeKey, bool isTapped, float wx, float wy, int z)
        {
            var treeObj = IndustryNetSync.FindLiveLatexPine(treeKey, wx, wy, z);
            if (treeObj?.objectData == null) return;
            if (!string.IsNullOrEmpty(treeKey) &&
                !string.Equals(treeObj.objectData.terrainObejctGUID, treeKey, StringComparison.Ordinal))
            {
                treeObj.objectData.terrainObejctGUID = treeKey;
            }
            ApplyTappedTreeSceneVisual(treeObj, isTapped, GameController.instance?.playerCharacter);
        }

        internal static void TickPendingCharges()
        {
            if (_pendingCharges.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = _pendingCharges.Count - 1; i >= 0; i--)
            {
                var ch = _pendingCharges[i];
                if (now < ch.ExplodeAt) continue;
                _pendingCharges.RemoveAt(i);
                DetonateMiningCharge(ch);
            }
        }

        private static void DetonateMiningCharge(PendingMiningCharge ch)
        {
            try
            {
                var cols = Physics2D.OverlapCircleAll(ch.WorldPos, 3.6f);
                var hitSet = new HashSet<IntPtr>();
                int blastedCount = 0;

                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var to = col.GetComponentInParent<TerrainObject>();
                        if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) continue;
                        if (!hitSet.Add(to.Pointer)) continue;

                        int aid = to.objectData.objectAttrId;
                        bool isOre = to.GetComponent<TerrainObject_Ore>() != null || IndustryCatalog.IsIndustryOreId(aid);
                        if (!isOre) continue;

                        Vector3 op = to.transform.position;
                        if (IndustryCatalog.OresById.TryGetValue(aid, out var oreDef))
                        {
                            int amt = UnityEngine.Random.Range(oreDef.PrimaryMin, oreDef.PrimaryMax + 1) + 1;
                            SpawnLooseItem(IndustryCatalog.IdOf(oreDef.PrimaryDropGuid), amt, op, to.objectData);
                            if (oreDef.SecondaryVanillaId >= 0)
                                SpawnLooseItem(oreDef.SecondaryVanillaId, Math.Max(1, oreDef.SecondaryMax), op, to.objectData);
                        }
                        else
                        {
                            var vo = to.GetComponent<TerrainObject_Ore>();
                            if (vo?.oreItemIdAry != null && vo.oreItemIdAry.Length > 0)
                                SpawnLooseItem(vo.oreItemIdAry[0], 4, op, to.objectData);
                        }
                        try { to.EmitOnHitParticles(999f, Vector2.up, op); } catch { }
                        if (IndustryNetSync.IsHost)
                        {
                            try { ZedZone.Net.NetTerrainSync.ReportRemoved(to); } catch { }
                        }
                        try { to.RemoveSilently(); } catch { }
                        blastedCount++;
                    }
                }
                ZedIndustryPlugin.ShowToast($"定向采矿爆破完成：完整采掘 {blastedCount} 处矿脉！", true);
            }
            catch { }
        }

        internal static void SpawnLooseItem(int itemId, int count, Vector3 pos, TerrainObjectData refObj)
        {
            if (itemId < 0 || count <= 0) return; // Wood ID 0 allowed!
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || im == null) return;
            var attr = im.FindItemAttrById(itemId);
            if (attr == null) return;

            var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
            item.itemId = itemId;
            item.itemNumberFloat = count;
            if (attr.itemType == ItemType.RangedWeapon)
            {
                if (IsChainsawItemId(item.itemId))
                {
                    EnsureChainsawItemReady(item);
                    float maxHp = GetChainsawMaxHp(item.itemId);
                    if (item.properties != null && item.properties.Length > 0)
                        item.properties[0] = maxHp;
                    item.durability = 100f;
                    try { item.SetProperty("ZIND_SAW_INIT", "1"); } catch { }
                }
                else
                {
                    try { ItemManager.EnsureRangedWeaponProperties(item); } catch { }
                    float rMax = attr.TryCast<ItemAttr_RangedWeapon>()?.hp ?? 100f;
                    if (item.properties != null && item.properties.Length > 0 && item.properties[0] <= 0.01f)
                        item.properties[0] = rMax;
                    if (item.durability <= 0.01f)
                        item.durability = 100f;
                }
            }
            int standVz = refObj != null ? refObj.standVz : 0;
            sbyte dropZ = (sbyte)0;
            try
            {
                if (refObj != null) dropZ = ZedZone.Net.NetZLayers.DropLayerOf(refObj.zLayer);
                else if (gc.playerCharacter?.characterData != null) dropZ = gc.playerCharacter.characterData.zLevel;
            }
            catch { }
            Vector2 dropPos = new Vector2(pos.x + UnityEngine.Random.Range(-0.28f, 0.28f), pos.y + UnityEngine.Random.Range(-0.28f, 0.28f));
            // CRITICAL: destroyedItem MUST be false so dropped ore/timber is pickupable in vanilla & AETerminal (Pitfall 15.15)!
            try { gc.DropItem(item, dropPos, UnityEngine.Random.Range(-1.0f, 1.0f), UnityEngine.Random.Range(0.9f, 2.0f), false, 0f, dropZ, standVz); } catch { }
        }

        internal static void GivePreparedItemDataToPlayerOrDrop(ItemData item, Vector2 fallbackPos)
        {
            if (item == null || item.itemId < 0) return;
            var gc = GameController.instance;
            if (gc == null) return;
            sbyte pZ = gc.playerCharacter?.characterData != null ? gc.playerCharacter.characterData.zLevel : (sbyte)0;
            int pStand = gc.playerCharacter != null ? gc.playerCharacter.standVz : 0;
            try
            {
                if (IndustryNetSync.IsClientOnly)
                {
                    if (!gc.AddItemToPlayer(item, false))
                        gc.DropItemByPlayer(item, fallbackPos, 0f, 0f, pStand, pZ);
                }
                else
                {
                    if (!gc.AddItemToPlayer(item, true))
                        gc.DropItem(item, fallbackPos, 0f, 0f, false, 0f, pZ, pStand);
                }
            }
            catch { }
        }

        internal static void BuildStackedItemDataList(int itemId, int count, List<ItemData> outItems)
        {
            if (itemId < 0 || count <= 0 || outItems == null) return; // Wood ID 0 allowed!
            var im = ItemManager.instance;
            if (im == null) return;
            var attr = im.FindItemAttrById(itemId);
            if (attr == null) return;

            int maxStack = Math.Max(1, attr.stackNumber);
            int rem = count;
            while (rem > 0)
            {
                int take = Math.Min(rem, maxStack);
                rem -= take;
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = itemId;
                item.itemNumberFloat = take;
                if (attr.itemType == ItemType.RangedWeapon)
                {
                    if (IsChainsawItemId(item.itemId))
                    {
                        EnsureChainsawItemReady(item);
                        float maxHp = GetChainsawMaxHp(item.itemId);
                        if (item.properties != null && item.properties.Length > 0)
                            item.properties[0] = maxHp;
                        item.durability = 100f;
                        try { item.SetProperty("ZIND_SAW_INIT", "1"); } catch { }
                    }
                    else
                    {
                        try { ItemManager.EnsureRangedWeaponProperties(item); } catch { }
                        float rMax = attr.TryCast<ItemAttr_RangedWeapon>()?.hp ?? 100f;
                        if (item.properties != null && item.properties.Length > 0 && item.properties[0] <= 0.01f)
                            item.properties[0] = rMax;
                        if (item.durability <= 0.01f)
                            item.durability = 100f;
                    }
                }
                outItems.Add(item);
            }
        }

        internal static void GiveItemToPlayerOrDrop(int itemId, int count, Vector2 fallbackPos)
        {
            if (itemId < 0 || count <= 0 || GameController.instance == null) return;
            var list = new List<ItemData>();
            BuildStackedItemDataList(itemId, count, list);
            for (int i = 0; i < list.Count; i++)
                GivePreparedItemDataToPlayerOrDrop(list[i], fallbackPos);
        }

        // =========================================================================
        // Heavy Fuel Chainsaw: Ranged-Weapon Chassis (Hold-LMB Forward Continuous Sawing)
        // =========================================================================

        internal static bool IsChainsawItemId(int itemId)
        {
            int sawId = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_CHAINSAW);
            return sawId >= 0 && itemId == sawId;
        }

        internal static bool IsChainsawWeapon(BasicRangedWeapon rw)
        {
            return rw != null && rw.weaponData != null && IsChainsawItemId(rw.weaponData.itemId);
        }

        internal static bool IsHoldingChainsaw(HumanCharacterController h)
        {
            if (h == null || !h.isPlayer || h.deadFlag || h.isDriving || h.holsterWeapon) return false;
            var rw = h.rangedWeapon;
            if (rw == null || rw.gameObject == null || !rw.gameObject.activeInHierarchy || rw.weaponData == null) return false;
            if (!IsChainsawItemId(rw.weaponData.itemId)) return false;
            return GetChainsawCurrentHp(rw.weaponData) > 0.05f;
        }

        internal static bool IsChainsawSawing(HumanCharacterController h) => _chainsawActive && IsHoldingChainsaw(h);

        private static void ResetChainsawSpriteVibration(BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponSpriteRenderer == null) return;
            try
            {
                var srTr = rw.weaponSpriteRenderer.transform;
                if (srTr == null || srTr.Pointer == rw.transform.Pointer) return;
                if (_sawSpriteBaseLocalPos.TryGetValue(srTr.Pointer, out var basePos))
                    srTr.localPosition = basePos;
                srTr.localRotation = Quaternion.identity;
            }
            catch { }
        }

        internal static void StopChainsaw(BasicRangedWeapon rw = null, bool immediateAudio = false)
        {
            _chainsawActive = false;
            ResetChainsawSpriteVibration(rw);
            if (immediateAudio)
                IndustryChainsawAudio.StopImmediate();
        }

        private static float GetChainsawMaxHp(int itemId)
        {
            try
            {
                var attr = ItemManager.instance?.FindItemAttrById(itemId)?.TryCast<ItemAttr_RangedWeapon>();
                if (attr != null && attr.hp > 1f) return attr.hp;
            }
            catch { }
            return CHAINSAW_DEFAULT_MAX_HP;
        }

        internal static void EnsureChainsawItemReady(ItemData itemData)
        {
            if (itemData == null || !IsChainsawItemId(itemData.itemId)) return;
            float maxHp = GetChainsawMaxHp(itemData.itemId);
            bool alreadyInited = false;
            try { alreadyInited = itemData.GetProperty("ZIND_SAW_INIT") == "1"; } catch { }

            if (alreadyInited && itemData.properties != null && itemData.properties.Length > 0)
            {
                float fastProp = itemData.properties[0];
                if (fastProp >= 0f && fastProp <= maxHp + 0.01f)
                {
                    float expectedDur = Mathf.Clamp((fastProp / maxHp) * 100f, 0f, 100f);
                    if (Mathf.Abs(itemData.durability - expectedDur) < 0.05f)
                        return;
                }
            }

            try { ItemManager.EnsureRangedWeaponProperties(itemData); } catch { }

            if (itemData.properties != null && itemData.properties.Length > 0)
            {
                float curProp = itemData.properties[0];
                if (curProp <= 0.01f)
                {
                    if (itemData.durability > 100.5f)
                    {
                        // Old v1.0.5~v1.0.10 saved raw 0..850 inside itemData.durability
                        curProp = Mathf.Clamp(itemData.durability, 1f, maxHp);
                    }
                    else if (itemData.durability > 0.01f)
                    {
                        curProp = Mathf.Clamp((itemData.durability / 100f) * maxHp, 1f, maxHp);
                    }
                    else if (!alreadyInited)
                    {
                        curProp = maxHp;
                    }
                }
                curProp = Mathf.Clamp(curProp, 0f, maxHp);
                itemData.properties[0] = curProp;
                itemData.durability = Mathf.Clamp((curProp / maxHp) * 100f, 0f, 100f);
                if (!alreadyInited)
                {
                    try { itemData.SetProperty("ZIND_SAW_INIT", "1"); } catch { }
                }
            }
            else if (!alreadyInited || itemData.durability > 100.5f)
            {
                float curProp = itemData.durability > 100.5f ? Mathf.Clamp(itemData.durability, 1f, maxHp) : maxHp;
                itemData.durability = Mathf.Clamp((curProp / maxHp) * 100f, 0f, 100f);
                if (!alreadyInited)
                {
                    try { itemData.SetProperty("ZIND_SAW_INIT", "1"); } catch { }
                }
            }
        }

        private static float GetChainsawCurrentHp(ItemData itemData)
        {
            if (itemData == null || !IsChainsawItemId(itemData.itemId)) return 0f;
            EnsureChainsawItemReady(itemData);
            if (itemData.properties != null && itemData.properties.Length > 0)
                return Mathf.Max(0f, itemData.properties[0]);
            float maxHp = GetChainsawMaxHp(itemData.itemId);
            return Mathf.Clamp((itemData.durability / 100f) * maxHp, 0f, maxHp);
        }

        private static void ConsumeChainsawDurability(ItemData itemData, float delta)
        {
            if (itemData == null || !IsChainsawItemId(itemData.itemId) || delta <= 0f) return;
            EnsureChainsawItemReady(itemData);
            float maxHp = GetChainsawMaxHp(itemData.itemId);
            if (itemData.properties != null && itemData.properties.Length > 0)
            {
                float next = Mathf.Clamp(itemData.properties[0] - delta, 0f, maxHp);
                itemData.properties[0] = next;
                itemData.durability = Mathf.Clamp((next / maxHp) * 100f, 0f, 100f);
            }
            else
            {
                float curHp = Mathf.Clamp((itemData.durability / 100f) * maxHp - delta, 0f, maxHp);
                itemData.durability = Mathf.Clamp((curHp / maxHp) * 100f, 0f, 100f);
            }
            try { RangedWeaponInfoPanel._instance?.RefreshWeaponDurability(); } catch { }
        }

        private static float GetChainsawTemperature(ItemData item)
        {
            if (item == null) return 0f;
            if (_sawTempMem.TryGetValue(item.Pointer, out float mem))
                return Mathf.Clamp(mem, 0f, 100f);
            float parsed = 0f;
            try
            {
                parsed = BasicRangedWeapon.GetGunTemperature(item);
            }
            catch
            {
                try
                {
                    string s = item.GetProperty(KEY_GUN_TEMPERATURE);
                    if (!string.IsNullOrEmpty(s))
                        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed);
                }
                catch { }
            }
            parsed = Mathf.Clamp(parsed, 0f, 100f);
            _sawTempMem[item.Pointer] = parsed;
            return parsed;
        }

        private static void SetChainsawTemperature(ItemData item, float temp)
        {
            if (item == null) return;
            float clamped = Mathf.Clamp(temp, 0f, 100f);
            float prev = -1f;
            _sawTempMem.TryGetValue(item.Pointer, out prev);
            _sawTempMem[item.Pointer] = clamped;
            if (clamped > 0.001f || prev > 0.001f || prev < 0f)
            {
                try { item.SetProperty(KEY_GUN_TEMPERATURE, clamped.ToString("0.##", CultureInfo.InvariantCulture)); } catch { }
            }
        }

        private static bool IsChainsawOverheated(ItemData item)
        {
            if (item == null) return false;
            bool flag = false;
            try { flag = item.GetProperty(KEY_SAW_OVERHEAT) == "1"; } catch { }
            if (flag && GetChainsawTemperature(item) <= SAW_OVERHEAT_UNLOCK_TEMP)
            {
                SetChainsawOverheated(item, false);
                return false;
            }
            return flag;
        }

        private static void SetChainsawOverheated(ItemData item, bool overheated)
        {
            if (item == null) return;
            try { item.SetProperty(KEY_SAW_OVERHEAT, overheated ? "1" : "0"); } catch { }
        }

        private static void TrackHotChainsaw(ItemData item)
        {
            if (item == null || !IsChainsawItemId(item.itemId)) return;
            IntPtr ptr = item.Pointer;
            for (int i = 0; i < _trackedHotChainsaws.Count; i++)
            {
                if (_trackedHotChainsaws[i] != null && _trackedHotChainsaws[i].Pointer == ptr)
                    return;
            }
            _trackedHotChainsaws.Add(item);
        }

        private static void RefreshSawPanelBarsIfShowing(ItemData sawData)
        {
            try
            {
                var panel = RangedWeaponInfoPanel._instance;
                if (panel != null && panel.weapon != null && panel.weapon.weaponData != null &&
                    (sawData == null || panel.weapon.weaponData.Pointer == sawData.Pointer))
                {
                    panel.RefreshGunTemperatureBar();
                }
            }
            catch { }
        }

        internal static void TickTrackedHotChainsaws(HumanCharacterController player)
        {
            if (Time.timeScale <= 0.001f || _trackedHotChainsaws.Count == 0) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            if (dt <= 0.0001f) return;

            ItemData activeSaw = (player != null && IsHoldingChainsaw(player)) ? player.rangedWeapon?.weaponData : null;
            IntPtr activePtr = activeSaw != null ? activeSaw.Pointer : IntPtr.Zero;

            for (int i = _trackedHotChainsaws.Count - 1; i >= 0; i--)
            {
                var it = _trackedHotChainsaws[i];
                if (it == null || !IsChainsawItemId(it.itemId))
                {
                    _trackedHotChainsaws.RemoveAt(i);
                    continue;
                }
                if (activePtr != IntPtr.Zero && it.Pointer == activePtr)
                    continue; // Active held chainsaw is updated smoothly inside TickChainsaw

                bool overheated = IsChainsawOverheated(it);
                float temp = GetChainsawTemperature(it);
                float coolRate = overheated ? SAW_COOL_OVERHEAT_PER_SEC : SAW_COOL_NORMAL_PER_SEC;
                float next = Mathf.Max(0f, temp - coolRate * dt);
                if (Mathf.Abs(next - temp) > 0.0001f)
                {
                    SetChainsawTemperature(it, next);
                    RefreshSawPanelBarsIfShowing(it);
                }

                if (overheated && next <= SAW_OVERHEAT_UNLOCK_TEMP)
                {
                    SetChainsawOverheated(it, false);
                    overheated = false;
                    ZedIndustryPlugin.ShowToast("重型燃油链锯已冷却就绪！", true);
                }

                if (!overheated && next <= 0.01f)
                {
                    SetChainsawTemperature(it, 0f);
                    _trackedHotChainsaws.RemoveAt(i);
                }
            }
        }

        internal static void LateSyncChainsawTemperature(HumanCharacterController player)
        {
            if (Time.timeScale <= 0.001f) return;
            try
            {
                bool touchedActive = false;
                var activeRw = (player != null && IsHoldingChainsaw(player)) ? player.rangedWeapon : null;
                ItemData activeSaw = activeRw != null ? activeRw.weaponData : null;
                IntPtr activePtr = activeSaw != null ? activeSaw.Pointer : IntPtr.Zero;

                for (int i = _trackedHotChainsaws.Count - 1; i >= 0; i--)
                {
                    var it = _trackedHotChainsaws[i];
                    if (it == null || !IsChainsawItemId(it.itemId)) continue;
                    if (_sawTempMem.TryGetValue(it.Pointer, out float authTemp))
                    {
                        string s = Mathf.Clamp(authTemp, 0f, 100f).ToString("0.##", CultureInfo.InvariantCulture);
                        try { it.SetProperty(KEY_GUN_TEMPERATURE, s); } catch { }
                        if (activePtr != IntPtr.Zero && it.Pointer == activePtr)
                            touchedActive = true;
                    }
                }

                if (activeSaw != null && !touchedActive && _sawTempMem.TryGetValue(activePtr, out float activeAuthTemp))
                {
                    string s = Mathf.Clamp(activeAuthTemp, 0f, 100f).ToString("0.##", CultureInfo.InvariantCulture);
                    try { activeSaw.SetProperty(KEY_GUN_TEMPERATURE, s); } catch { }
                    touchedActive = true;
                }

                if (activeSaw != null && touchedActive)
                {
                    var panel = RangedWeaponInfoPanel._instance;
                    if (panel != null && panel.weapon != null && panel.weapon.weaponData != null &&
                        panel.weapon.weaponData.Pointer == activePtr)
                    {
                        panel.RefreshGunTemperatureBar();
                    }
                }
            }
            catch { }
        }

        internal static void ApplyChainsawHudLayout(RangedWeaponInfoPanel panel)
        {
            if (panel == null) return;
            try
            {
                bool isSaw = panel.weapon != null && IsChainsawWeapon(panel.weapon);
                if (isSaw)
                {
                    _hudCustomizedForSaw = true;
                    EnsureChainsawItemReady(panel.weapon.weaponData);

                    if (panel.gunPropertyParent != null) panel.gunPropertyParent.SetActive(true);
                    if (panel.gunTemperatureBar?.transform?.parent?.gameObject != null) panel.gunTemperatureBar.transform.parent.gameObject.SetActive(true);

                    if (panel.autofirePropertyParent != null) panel.autofirePropertyParent.SetActive(false);
                    if (panel.autofireImage?.gameObject != null) panel.autofireImage.gameObject.SetActive(false);
                    if (panel.gunAmmoIconImage?.gameObject != null) panel.gunAmmoIconImage.gameObject.SetActive(false);
                    if (panel.gunAmmoText?.gameObject != null) panel.gunAmmoText.gameObject.SetActive(false);
                    if (panel.bulletUIGrid?.gameObject != null) panel.bulletUIGrid.gameObject.SetActive(false);
                    if (panel.weaponAmmoPlusOneImage?.gameObject != null) panel.weaponAmmoPlusOneImage.gameObject.SetActive(false);
                    if (panel.magazineDurabilityBarImage?.gameObject != null) panel.magazineDurabilityBarImage.gameObject.SetActive(false);
                    if (panel.weaponJamImage?.gameObject != null) panel.weaponJamImage.gameObject.SetActive(false);

                    if (panel.gunTemperatureBar?.gameObject != null) panel.gunTemperatureBar.gameObject.SetActive(true);
                    if (panel.weaponDurabilityBarImage?.gameObject != null) panel.weaponDurabilityBarImage.gameObject.SetActive(true);

                    try { panel.RefreshGunTemperatureBar(); } catch { }
                    try { panel.RefreshWeaponDurability(); } catch { }
                }
                else if (_hudCustomizedForSaw)
                {
                    _hudCustomizedForSaw = false;
                    if (panel.gunAmmoIconImage?.gameObject != null) panel.gunAmmoIconImage.gameObject.SetActive(true);
                    if (panel.gunAmmoText?.gameObject != null) panel.gunAmmoText.gameObject.SetActive(true);
                    if (panel.bulletUIGrid?.gameObject != null) panel.bulletUIGrid.gameObject.SetActive(true);
                    if (panel.autofireImage?.gameObject != null) panel.autofireImage.gameObject.SetActive(true);
                    if (panel.weaponAmmoPlusOneImage?.gameObject != null) panel.weaponAmmoPlusOneImage.gameObject.SetActive(true);
                    if (panel.weaponJamImage?.gameObject != null) panel.weaponJamImage.gameObject.SetActive(true);
                }
            }
            catch { }
        }

        internal static bool ShouldBlockAutoFireClick(RangedWeaponInfoPanel panel)
        {
            return panel != null && panel.weapon != null && IsChainsawWeapon(panel.weapon);
        }

        internal static void EnforceChainsawVisuals(BasicRangedWeapon rw)
        {
            if (!IsChainsawWeapon(rw)) return;
            try
            {
                EnsureChainsawItemReady(rw.weaponData);
                var def = IndustryCatalog.GetItemDef(rw.weaponData.itemId);
                if (def?.Sprite != null)
                {
                    rw.weaponSprite = def.Sprite;
                    if (rw.weaponSpriteRenderer != null)
                        rw.weaponSpriteRenderer.sprite = def.Sprite;
                }
                if (rw.magazineSpriteRenderer != null) rw.magazineSpriteRenderer.enabled = false;
                if (rw.movingPartSpriteRenderer != null) rw.movingPartSpriteRenderer.enabled = false;
                if (rw.breakBarrelSpriteRenderer != null) rw.breakBarrelSpriteRenderer.enabled = false;
                if (rw.gunPoint != null && rw.weaponAttr != null)
                {
                    rw.gunPoint.localPosition = new Vector3(rw.weaponAttr.gunPointOffset.x, rw.weaponAttr.gunPointOffset.y, rw.gunPoint.localPosition.z);
                }
                if (rw.weaponSpriteRenderer != null)
                {
                    var srTr = rw.weaponSpriteRenderer.transform;
                    if (srTr != null && srTr.Pointer != rw.transform.Pointer)
                    {
                        _sawSpriteBaseLocalPos.Remove(srTr.Pointer);
                        srTr.localRotation = Quaternion.identity;
                    }
                }
            }
            catch { }
        }

        internal static bool OnChainsawFireButtonDown(BasicRangedWeapon rw)
        {
            if (!IsChainsawWeapon(rw)) return false;
            var h = rw.character?.TryCast<HumanCharacterController>();
            if (h != null && h.isPlayer)
            {
                EnsureChainsawItemReady(rw.weaponData);
                if (GetChainsawCurrentHp(rw.weaponData) <= 0.05f) return true;

                if (IsChainsawOverheated(rw.weaponData))
                {
                    float now = Time.unscaledTime;
                    if (now - _lastOverheatToastAt > 2.2f)
                    {
                        _lastOverheatToastAt = now;
                        float curTemp = GetChainsawTemperature(rw.weaponData);
                        ZedIndustryPlugin.ShowToast($"链锯引擎过热冷却中（当前 {curTemp:0}%，需降至 {SAW_OVERHEAT_UNLOCK_TEMP:0}% 以下）！", false);
                    }
                    return true;
                }

                bool wasActive = _chainsawActive;
                _chainsawActive = true;
                _nextSawTickAt = Mathf.Min(_nextSawTickAt, Time.unscaledTime + 0.02f);
                if (!wasActive)
                    IndustryChainsawAudio.NotifyStartRev(h);
                try { h.OnRangedWeaponAiming(); } catch { }
            }
            return true;
        }

        internal static bool OnChainsawFireHold(BasicRangedWeapon rw)
        {
            if (!IsChainsawWeapon(rw)) return false;
            var h = rw.character?.TryCast<HumanCharacterController>();
            if (h != null && h.isPlayer)
            {
                EnsureChainsawItemReady(rw.weaponData);
                if (GetChainsawCurrentHp(rw.weaponData) <= 0.05f) return true;
                if (IsChainsawOverheated(rw.weaponData))
                {
                    StopChainsaw(rw, true);
                    return true;
                }
                _chainsawActive = true;
                try { h.OnRangedWeaponAiming(); } catch { }
            }
            return true;
        }

        internal static bool OnChainsawFireRelease(BasicRangedWeapon rw)
        {
            if (!IsChainsawWeapon(rw)) return false;
            StopChainsaw(rw);
            return true;
        }

        private static Vector2 GetChainsawAimDir(HumanCharacterController h)
        {
            if (h == null) return Vector2.right;
            Vector2 shoulder = (Vector2)h.transform.position + new Vector2(0f, 0.36f);
            try
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 mp = Input.mousePosition;
                    mp.z = Mathf.Abs(cam.transform.position.z - h.transform.position.z);
                    Vector3 wp = cam.ScreenToWorldPoint(mp);
                    Vector2 delta = (Vector2)wp - shoulder;
                    if (delta.sqrMagnitude > 0.0025f) return delta.normalized;
                }
            }
            catch { }
            if (h.lookDirection.sqrMagnitude > 0.01f) return h.lookDirection.normalized;
            return Vector2.right;
        }

        internal static void ApplyChainsawRangedVibration(HumanCharacterController h)
        {
            if (!IsHoldingChainsaw(h)) return;
            var rw = h.rangedWeapon;
            if (rw == null || rw.weaponSpriteRenderer == null) return;
            try
            {
                var srTr = rw.weaponSpriteRenderer.transform;
                if (srTr == null || srTr.Pointer == rw.transform.Pointer) return;

                if (!_sawSpriteBaseLocalPos.TryGetValue(srTr.Pointer, out var basePos))
                {
                    basePos = srTr.localPosition;
                    _sawSpriteBaseLocalPos[srTr.Pointer] = basePos;
                }

                if (IsChainsawSawing(h))
                {
                    float t = Time.time;
                    float surge = Mathf.Sin(t * 54f) * 0.020f;
                    float buzz = Mathf.Sin(t * 98f) * 0.014f;
                    srTr.localPosition = new Vector3(basePos.x + surge, basePos.y + buzz, basePos.z);
                    srTr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 112f) * 2.0f);
                }
                else
                {
                    srTr.localPosition = basePos;
                    srTr.localRotation = Quaternion.identity;
                }
            }
            catch { }
        }

        private static CharacterBodyPart PickChainsawBodyPart(BasicCharacterController ch, float dist)
        {
            if (ch == null) return null;
            try
            {
                var all = ch.characterBodyParts;
                if (all == null || all.Length == 0) return null;

                IntPtr headPtr = ch.headTransform != null ? ch.headTransform.Pointer : IntPtr.Zero;
                IntPtr torsePtr = ch.torseTransform != null ? ch.torseTransform.Pointer : IntPtr.Zero;

                CharacterBodyPart headPart = null;
                CharacterBodyPart torsoPart = null;
                CharacterBodyPart bestBodyPart = null;
                CharacterBodyPart fallback = null;
                float bestScore = -1f;

                for (int i = 0; i < all.Length; i++)
                {
                    var bp = all[i];
                    if (bp == null || bp.IsClothingBodyPart) continue;
                    if (fallback == null) fallback = bp;

                    IntPtr trPtr = IntPtr.Zero;
                    try { if (bp.transform != null) trPtr = bp.transform.Pointer; } catch { }

                    float dmgMult = 1f;
                    try { dmgMult = bp.damageFloat; } catch { }

                    bool isHead = (headPtr != IntPtr.Zero && trPtr == headPtr) || (headPart == null && dmgMult >= 1.45f);
                    if (isHead)
                    {
                        if (headPart == null) headPart = bp;
                        continue;
                    }

                    if (torsePtr != IntPtr.Zero && trPtr == torsePtr && torsoPart == null)
                        torsoPart = bp;

                    float score = dmgMult >= 0.95f ? dmgMult + 10f : dmgMult;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestBodyPart = bp;
                    }
                }

                if (headPart != null && dist <= SAW_HEAD_SWEEP_DIST && UnityEngine.Random.Range(0f, 1f) < SAW_HEAD_SWEEP_CHANCE)
                    return headPart;

                return torsoPart ?? bestBodyPart ?? fallback ?? all[0];
            }
            catch { }
            return null;
        }

        private static float ComputeChainsawEnemyDamage(HumanCharacterController h, out bool isCrit)
        {
            isCrit = false;
            float dmg = SAW_BASE_ENEMY_DMG;

            var cd = h != null ? h.characterData : null;
            if (cd != null)
            {
                try { dmg *= Mathf.Clamp(1f + cd.perk_meleeWeaponDamageGain, 0.5f, 4.0f); } catch { }
                try
                {
                    if (cd.skillProperty_meleeDamageFloat > 0.05f)
                        dmg *= Mathf.Clamp(cd.skillProperty_meleeDamageFloat, 0.5f, 5.0f);
                }
                catch { }
                try
                {
                    if (cd.meleeAttackDamageGain > 0.05f)
                        dmg *= Mathf.Clamp(cd.meleeAttackDamageGain, 0.5f, 5.0f);
                }
                catch { }
            }

            if (h != null)
            {
                try
                {
                    if (h.buffMeleeAttackMultiplier > 0.05f)
                        dmg *= Mathf.Clamp(h.buffMeleeAttackMultiplier, 0.5f, 4.0f);
                }
                catch { }
            }

            float globalMelee = 1.25f;
            try
            {
                if (GameConfigs.playerMeleeWeaponDamageFloat > 0.1f)
                    globalMelee = Mathf.Clamp(GameConfigs.playerMeleeWeaponDamageFloat, 0.5f, 3.0f);
            }
            catch { }
            dmg *= globalMelee;

            try { isCrit = h != null && h.RollMeleeCrit(); } catch { isCrit = false; }
            if (isCrit) dmg *= SAW_CRIT_MULTIPLIER;

            return Mathf.Max(10f, dmg);
        }

        private static void ProcessChainsawColliderList(
            Collider2D[] cols,
            HumanCharacterController h,
            BasicRangedWeapon rw,
            Vector2 aimDir,
            Vector2 chest,
            Vector2 bladeTip,
            Vector2 bladeCenter,
            sbyte playerZ,
            int sawId,
            HashSet<IntPtr> hitChars,
            HashSet<IntPtr> hitTreesAndProps,
            ref bool hitWood,
            ref bool hitEnemy,
            ref bool killedEnemy)
        {
            if (cols == null) return;
            for (int i = 0; i < cols.Length; i++)
            {
                var col = cols[i];
                if (col == null) continue;

                var ch = col.GetComponentInParent<BasicCharacterController>();
                if (ch != null && ch.Pointer != h.Pointer && !ch.isPlayer && !ch.deadFlag && hitChars.Add(ch.Pointer))
                {
                    bool sameFloor = ch.characterData == null || ch.characterData.zLevel == playerZ;
                    bool sameCamp = h.characterData != null && ch.characterData != null && h.characterData.camp == ch.characterData.camp;
                    if (sameFloor && !sameCamp)
                    {
                        Vector2 delta = (Vector2)ch.transform.position - chest;
                        float dist = delta.magnitude;
                        if (dist <= 0.70f || Vector2.Dot(delta / Mathf.Max(dist, 0.001f), aimDir) >= -0.05f)
                        {
                            var part = PickChainsawBodyPart(ch, dist);
                            Vector3 hp = col.ClosestPoint(bladeCenter);
                            // Keep zombies pinned right at blade teeth instead of launching them out of reach
                            float pushMag = dist < 0.80f
                                ? 26f
                                : Mathf.Lerp(22f, 12f, Mathf.InverseLerp(0.80f, 1.55f, dist));
                            Vector2 pushForce = aimDir * pushMag;
                            float hitDmg = ComputeChainsawEnemyDamage(h, out bool isCrit);
                            bool showPanel = isCrit || ((_sawHitCounter % 4) == 0);
                            bool wasDead = ch.deadFlag;
                            bool dealt = false;
                            try
                            {
                                ch.OnDirectedHit(hitDmg, hp, pushForce, part, 1.0f, true, showPanel, true, true, SAW_ARMOR_PENETRATION);
                                dealt = true;
                            }
                            catch
                            {
                                try
                                {
                                    ch.OnHit(hitDmg, hp, pushForce, part, 1.0f, true, showPanel, true, true);
                                    dealt = true;
                                }
                                catch { }
                            }
                            if (dealt)
                            {
                                hitEnemy = true;
                                bool diedThisTick = !wasDead && ch.deadFlag;
                                if (!showPanel)
                                {
                                    try { ch.EmitBloodMistBurst(hp, 2); } catch { }
                                }
                                try { ch.OnHitByCharacter(h, hitDmg, pushForce); } catch { }
                                try { HitMarkerFX.OnCharacterHit(h, ch, (Vector2)hp, isCrit, diedThisTick, hitDmg); } catch { }
                                if (diedThisTick)
                                {
                                    killedEnemy = true;
                                    try { h.OnMeleeVictimHit(ch, isCrit, true); } catch { }
                                }
                                else if (isCrit)
                                {
                                    try { h.OnMeleeVictimHit(ch, true, false); } catch { }
                                }
                            }
                        }
                    }
                    continue;
                }

                var to = col.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || !to.isInUse || to.isDestroyed || to.destroyedFlag) continue;
                if (!hitTreesAndProps.Add(to.Pointer)) continue;
                if (to.objectData.zLayer != playerZ) continue;
                int aid = to.objectData.objectAttrId;
                if (IndustryCatalog.IsIndustryMachineId(aid)) continue;

                Vector2 toDelta = (Vector2)to.transform.position - chest;
                if (toDelta.sqrMagnitude > 0.49f && Vector2.Dot(toDelta.normalized, aimDir) < -0.05f) continue;

                TerrainObjectAttr attr = to.attr;
                if (attr == null)
                {
                    try { attr = GameController.instance?.GetTerrainObjectAttrById(aid); } catch { }
                }
                if (attr != null && !attr.destructible) continue;

                Vector3 hitPos = (Vector3)bladeTip;
                if (IsNaturalTree(to))
                {
                    float maxHp = 180f;
                    if (IndustryCatalog.TreesById.TryGetValue(aid, out var treeDef)) maxHp = treeDef.MaxHp;
                    else if (attr != null && attr.defaultHP > 10f) maxHp = Mathf.Max(maxHp, attr.defaultHP);
                    float curHp = Mathf.Max(0f, to.objectData.hp);
                    if (curHp > maxHp) maxHp = curHp;

                    float frac = (aid == IndustryCatalog.ID_TREE_IRONWOOD) ? 0.062f : 0.092f; // ~1.0s T1 / ~1.5s Ironwood
                    float sawDmg = Mathf.Max(12f, maxHp * frac);

                    BeginToolTerrainHit(sawId);
                    _sawTickActive = true;
                    try
                    {
                        to.OnHit(sawDmg, aimDir * 35f, hitPos, 1f, 0);
                        hitWood = true;
                    }
                    catch { }
                    finally
                    {
                        _sawTickActive = false;
                        EndMeleeTerrainHit();
                    }
                }
                else if (IsAnyOre(to))
                {
                    BeginToolTerrainHit(sawId);
                    try
                    {
                        to.OnHit(2f, aimDir * 8f, hitPos, 0.15f, 0);
                    }
                    catch { }
                    finally { EndMeleeTerrainHit(); }
                }
                else if (!to.objectData.isPlayerBuilt)
                {
                    BeginToolTerrainHit(sawId);
                    _sawTickActive = true;
                    try
                    {
                        to.OnHit(36f, aimDir * 25f, hitPos, 0.85f, 0);
                        hitWood = true;
                    }
                    catch { }
                    finally
                    {
                        _sawTickActive = false;
                        EndMeleeTerrainHit();
                    }
                }
            }
        }

        internal static void TickChainsaw(HumanCharacterController h, bool uiBlocked)
        {
            bool holding = IsHoldingChainsaw(h);
            bool paused = uiBlocked || Time.timeScale <= 0.001f;
            float dt = paused ? 0f : Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            var rw = holding ? h.rangedWeapon : null;
            var sawData = rw != null ? rw.weaponData : null;

            if (holding && sawData != null)
            {
                EnsureChainsawItemReady(sawData);
                if (IsChainsawOverheated(sawData))
                {
                    if (_chainsawActive)
                        StopChainsaw(rw, true);
                    IndustryChainsawAudio.UpdateAudio(h, false, false, paused);

                    if (!paused)
                    {
                        float temp = GetChainsawTemperature(sawData);
                        float next = Mathf.Max(0f, temp - SAW_COOL_OVERHEAT_PER_SEC * dt);
                        SetChainsawTemperature(sawData, next);
                        TrackHotChainsaw(sawData);

                        float nowUnscaled = Time.unscaledTime;
                        if (nowUnscaled >= _nextOverheatSmokeAt)
                        {
                            _nextOverheatSmokeAt = nowUnscaled + 0.25f;
                            try { rw.smokeParticle?.Emit(1); } catch { }
                        }

                        if (Input.GetMouseButton(0) && nowUnscaled - _lastOverheatToastAt > 2.2f)
                        {
                            _lastOverheatToastAt = nowUnscaled;
                            ZedIndustryPlugin.ShowToast($"链锯引擎过热冷却中（当前 {next:0}%，需降至 {SAW_OVERHEAT_UNLOCK_TEMP:0}% 以下）！", false);
                        }

                        if (next <= SAW_OVERHEAT_UNLOCK_TEMP)
                        {
                            SetChainsawOverheated(sawData, false);
                            ZedIndustryPlugin.ShowToast("重型燃油链锯已冷却就绪！", true);
                        }
                        RefreshSawPanelBarsIfShowing(sawData);
                    }
                    return;
                }
            }

            bool wantSaw = holding && !paused && Input.GetMouseButton(0);

            if (!wantSaw)
            {
                if (_chainsawActive)
                    StopChainsaw(rw);
                if (holding && !paused && sawData != null)
                {
                    float temp = GetChainsawTemperature(sawData);
                    if (temp > 0.001f)
                    {
                        float next = Mathf.Max(0f, temp - SAW_COOL_NORMAL_PER_SEC * dt);
                        SetChainsawTemperature(sawData, next);
                        if (next > 0.01f) TrackHotChainsaw(sawData);
                        RefreshSawPanelBarsIfShowing(sawData);
                    }
                }
                IndustryChainsawAudio.UpdateAudio(h, holding, false, paused);
                return;
            }

            float now = Time.unscaledTime;
            if (sawData != null && dt > 0.0001f)
            {
                float heatRate = now <= _sawCutLoadUntil ? SAW_HEAT_CUTTING_PER_SEC : SAW_HEAT_IDLE_REV_PER_SEC;
                float curTemp = GetChainsawTemperature(sawData);
                float nextTemp = Mathf.Min(100f, curTemp + heatRate * dt);
                SetChainsawTemperature(sawData, nextTemp);
                TrackHotChainsaw(sawData);
                RefreshSawPanelBarsIfShowing(sawData);

                if (nextTemp >= 100f)
                {
                    SetChainsawTemperature(sawData, 100f);
                    SetChainsawOverheated(sawData, true);
                    StopChainsaw(rw, true);
                    IndustryChainsawAudio.UpdateAudio(h, false, false, false);
                    try { rw.smokeParticle?.Emit(6); } catch { }
                    _lastOverheatToastAt = now;
                    ZedIndustryPlugin.ShowToast($"重型燃油链锯过热停机！请等待引擎冷却至 {SAW_OVERHEAT_UNLOCK_TEMP:0}% 以下后再启动。", false);
                    RefreshSawPanelBarsIfShowing(sawData);
                    return;
                }
            }

            bool justStarted = !_chainsawActive;
            _chainsawActive = true;
            if (justStarted)
                IndustryChainsawAudio.NotifyStartRev(h);
            try { h.OnRangedWeaponAiming(); } catch { }
            IndustryChainsawAudio.UpdateAudio(h, true, true, false);

            if (now < _nextSawTickAt) return;
            _nextSawTickAt = now + 0.090f;

            if (rw == null || sawData == null) return;
            int sawId = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_CHAINSAW);

            Vector2 aimDir = GetChainsawAimDir(h);
            Vector2 chest = (Vector2)h.transform.position + new Vector2(0f, 0.36f);
            Vector2 bladeTip = rw.gunPoint != null ? (Vector2)rw.gunPoint.position : (chest + aimDir * 1.45f);
            Vector2 bladeCenter = Vector2.Lerp(chest + aimDir * 0.72f, bladeTip, 0.72f);
            const float bladeRadius = 0.82f;
            Vector2 nearCenter = chest + aimDir * 0.52f;
            const float nearRadius = 0.62f;
            sbyte playerZ = h.characterData != null ? h.characterData.zLevel : (sbyte)0;

            try { h.CostEnergy(0.55f); } catch { }

            Collider2D[] farCols = null;
            Collider2D[] nearCols = null;
            try
            {
                farCols = Physics2D.OverlapCircleAll(bladeCenter, bladeRadius);
                nearCols = Physics2D.OverlapCircleAll(nearCenter, nearRadius);
            }
            catch { return; }

            var hitTreesAndProps = new HashSet<IntPtr>();
            var hitChars = new HashSet<IntPtr>();
            bool hitWood = false;
            bool hitEnemy = false;
            bool killedEnemy = false;

            ProcessChainsawColliderList(farCols, h, rw, aimDir, chest, bladeTip, bladeCenter, playerZ, sawId, hitChars, hitTreesAndProps, ref hitWood, ref hitEnemy, ref killedEnemy);
            ProcessChainsawColliderList(nearCols, h, rw, aimDir, chest, bladeTip, bladeCenter, playerZ, sawId, hitChars, hitTreesAndProps, ref hitWood, ref hitEnemy, ref killedEnemy);

            if (hitEnemy || hitWood)
            {
                _sawCutLoadUntil = now + 0.25f;
                IndustryChainsawAudio.NotifyCutContact(hitEnemy, hitWood);
                IndustryChainsawAudio.UpdateAudio(h, true, true, false);
                _sawHitCounter++;
                if ((_sawHitCounter % 4) == 0)
                {
                    ConsumeChainsawDurability(sawData, 0.25f);
                }
            }

            if (now >= _nextSawNoiseAt)
            {
                _nextSawNoiseAt = now + 0.45f;
                try
                {
                    GameController.instance?.PlayerNoise(
                        h.transform.position,
                        (hitEnemy || hitWood) ? 26f : 20f,
                        false,
                        true,
                        playerZ,
                        h);
                }
                catch { }
            }

            float shake = killedEnemy ? 0.085f : (hitEnemy ? 0.065f : (hitWood ? 0.050f : 0.015f));
            try { CameraControl.instance?.SetCameraShake(shake); } catch { }
        }

        internal static void FormatChainsawDetailString(ItemData item, ref string result)
        {
            if (item == null || !IsChainsawItemId(item.itemId)) return;
            EnsureChainsawItemReady(item);
            float maxHp = GetChainsawMaxHp(item.itemId);
            float curHp = GetChainsawCurrentHp(item);
            int cur = Mathf.RoundToInt(Mathf.Clamp(curHp, 0f, maxHp));
            int max = Mathf.RoundToInt(maxHp);
            int pct = Mathf.Clamp(Mathf.RoundToInt((curHp / maxHp) * 100f), 0, 100);
            int tempPct = Mathf.Clamp(Mathf.RoundToInt(GetChainsawTemperature(item)), 0, 100);
            string heatNote = IsChainsawOverheated(item)
                ? $"引擎温度：{tempPct}%（过热冷却中，需降至 {SAW_OVERHEAT_UNLOCK_TEMP:0}% 以下解锁）"
                : $"引擎温度：{tempPct}%（过热满 100% 将停机冷却至 {SAW_OVERHEAT_UNLOCK_TEMP:0}% 后解锁）";
            result =
                "高转速二冲程双手破甲链锯（枪械前持架构，无需弹药）。\n" +
                "操作：按住鼠标左键点火轰鸣并伸手前锯持续切割，松手即停。\n" +
                "用途：约 1~1.5 秒极速锯倒树木/铁桦硬木（+1 额外木料），并以 68 基础单跳（完整吃人物力量/近战技能/天赋/暴击×1.8，3 级破甲，贴脸可扫头）持续切割丧尸，伴随引擎声噪与多轨实录音效。\n" +
                "限制：不可切割坚硬岩矿（遇岩脉仅冒火花）。\n" +
                heatNote + "\n" +
                $"耐久度：{cur} / {max}（{pct}%）";
        }

        private static string GetInteractBtnName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey)) return GameConfigs.terrainObjectInteractKey; } catch { }
            return "Interact";
        }

        private static string GetDismantleBtnName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.dismantleInteractKey)) return GameConfigs.dismantleInteractKey; } catch { }
            return "DismantleTerrainObject";
        }

        private static void ReplaceOrInsertInteract(
            InteractObjectData iod, GameObject go, string label, string btnName, float holdSec,
            InteractManager.InteractDelegate action)
        {
            for (int i = 0; i < iod.interactDataList.Count; i++)
            {
                var d = iod.interactDataList[i];
                if (d == null) continue;
                string s = d.interactStr ?? "";
                if (s.IndexOf("拆除", StringComparison.Ordinal) >= 0 || s.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                d.interactStr = label;
                d.interactButtonName = btnName;
                d.holdingTime = holdSec;
                d.interactObjectTemp = go;
                d.interactAction = action;
                return;
            }
            var entry = new InteractData
            {
                interactStr = label,
                interactButtonName = btnName,
                holdingTime = holdSec,
                interactObjectTemp = go,
                interactAction = action,
            };
            iod.interactDataList.Insert(0, entry);
        }

        private static void AddSecondaryInteract(
            InteractObjectData iod, GameObject go, string label, string btnName, float holdSec,
            InteractManager.InteractDelegate action)
        {
            for (int i = 0; i < iod.interactDataList.Count; i++)
            {
                var d = iod.interactDataList[i];
                if (d != null && d.interactStr != null && d.interactStr.IndexOf(label, StringComparison.Ordinal) >= 0)
                    return;
            }
            iod.interactDataList.Add(new InteractData
            {
                interactStr = label,
                interactButtonName = btnName,
                holdingTime = holdSec,
                interactObjectTemp = go,
                interactAction = action,
            });
        }

        internal static void OnVehicleHitTerrainPostfix(VehicleCollisionHandler __instance, Collision2D __0, Vector2 __1, float __2)
        {
            try
            {
                if (__instance?.vehicle == null || __0?.collider == null) return;
                var to = __0.collider.GetComponent<TerrainObject>() ?? __0.collider.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return;
                if (!IsVanillaPlainRock(to)) return;

                float vehSpeed = __instance.vehicle.realVelocity.magnitude;
                if (__2 < 1.5f && vehSpeed < 1.8f) return;

                float curHp = to.objectData.hp > 0f ? to.objectData.hp : 1600f;
                if (curHp <= 0.01f) return;

                Vector3 hitPos = to.transform != null ? to.transform.position : __instance.vehicle.transform.position;
                Vector2 dirNorm = __instance.vehicle.realVelocity.sqrMagnitude > 0.05f
                    ? ((Vector2)__instance.vehicle.realVelocity).normalized
                    : (__1.sqrMagnitude > 0.05f ? __1.normalized : Vector2.up);
                to.OnHit(curHp, dirNorm * 7.5f, hitPos, 1f, 0);
            }
            catch { }
        }
    }
}
