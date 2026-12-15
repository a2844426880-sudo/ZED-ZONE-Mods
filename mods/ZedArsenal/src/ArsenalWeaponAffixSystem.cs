using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ZedArsenal
{
    /// <summary>
    /// 武器词条系统全面大修 & 改装台词条重铸 / 精校打磨：
    /// 1. 枪种智能筛选词条（霰弹屏蔽穿透、超高速连射封顶射速词条、狙击强化伤害/射程/精度/穿甲）；
    /// 2. 区域品质阶梯缩放（T1/T2/T3 词条数量与浮动上限随地图等级递增）；
    /// 3. 工作台/车床手搓成品枪必带 1~2 条高品质常规词条 + 30% 概率附带特技词条；
    /// 4. 5 款专属特技词条（钨芯破甲/冷锻重管/快拆供弹/强酸蚀甲/高压电弧）；
    /// 5. WeaponModifyPanel 原生废土暗金按钮：[重铸词条] 与 [精校打磨]。
    /// </summary>
    internal static class ArsenalWeaponAffixSystem
    {
        private const string PROP_AFFIXES = "affixes";
        private const string PROP_ZA_AFFIXES = "za_affixes";
        private const string PROP_ZA_POLISH = "za_polish";

        private static readonly string[] CUSTOM_AFFIX_KEYS =
        {
            "ap_boost", "cold_forged", "fast_reload", "bio_corrode", "volt_arc"
        };

        private static readonly Dictionary<IntPtr, (float preDur, float preTemp)> _preFireColdState =
            new Dictionary<IntPtr, (float, float)>();

        private static IntPtr _builtPanelPtr = IntPtr.Zero;
        private static GameObject _btnReforgeGO;
        private static GameObject _btnPolishGO;
        private static RectTransform _btnReforgeRT;
        private static RectTransform _btnPolishRT;
        private static Image _btnReforgeBg;
        private static Image _btnPolishBg;
        private static Text _btnReforgeText;
        private static Text _btnPolishText;
        private static bool _wasHoveringReforge;
        private static bool _wasHoveringPolish;
        private static float _lastActionTime = -10f;

        private static readonly Color BgIdle = new Color(0.11f, 0.11f, 0.13f, 0.96f);
        private static readonly Color BgHover = new Color(0.22f, 0.16f, 0.10f, 0.98f);
        private static readonly Color BorderAmber = new Color(0.85f, 0.50f, 0.16f, 1.0f);
        private static readonly Color BorderDim = new Color(0.35f, 0.35f, 0.39f, 1.0f);

        private static bool IsEnabled => ZedArsenalPlugin.CfgEnableWeaponAffixOverhaul != null && ZedArsenalPlugin.CfgEnableWeaponAffixOverhaul.Value;

        // ======================================================================
        // 1. 枪种过滤 + 区域缩放 + 智能词条生成
        // ======================================================================
        internal static bool OnBeforeGetRandomAffixes(ItemAttr_RangedWeapon attr, float intensity, ref string result)
        {
            if (!IsEnabled || attr == null) return true;
            if (attr.weaponType == RangedWeaponType.Bow || attr.weaponType == RangedWeaponType.Crossbow || attr.isFlareGun)
                return true;

            int tier = ArsenalZoneLootSystem.IsActiveLootRoll ? ArsenalZoneLootSystem.CurrentTier : 2;
            result = RollSmartVanillaAffixes(attr, tier, forceMinCount: -1, floorBoost: 0f);
            return false;
        }

        private static string RollSmartVanillaAffixes(ItemAttr_RangedWeapon rw, int tier, int forceMinCount, float floorBoost)
        {
            if (rw == null) return "";
            bool isShotgunOrAcid = rw.bulletNumber > 1 || rw.ammoId == 100 ||
                                   (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndBioAcidCan) &&
                                    rw.ammoId == Phase2PilotContent.IdAmmoIndBioAcidCan) ||
                                   (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndThermiteFuel) &&
                                    rw.ammoId == Phase2PilotContent.IdAmmoIndThermiteFuel);
            bool isUltraFast = rw.fireInterval <= 0.068f;
            bool isLaserOrQuiet = (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndFusionCell) &&
                                   rw.ammoId == Phase2PilotContent.IdAmmoIndFusionCell) ||
                                  (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndArcCap) &&
                                   rw.ammoId == Phase2PilotContent.IdAmmoIndArcCap) ||
                                  rw.noiseRange <= 18f;
            bool isExplosive = rw.ammoId == 120 || rw.ammoId == 121 || rw.ammoId == 122 || rw.ammoId == 123 ||
                               (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoPg7vRocket) &&
                                rw.ammoId == Phase2PilotContent.IdAmmoPg7vRocket) ||
                               (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmo20x82mm) &&
                                rw.ammoId == Phase2PilotContent.IdAmmo20x82mm) ||
                               (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndPlasmaCore) &&
                                rw.ammoId == Phase2PilotContent.IdAmmoIndPlasmaCore) ||
                               rw.itemId == 468 || rw.itemId == 469 || rw.itemId == 485 || rw.itemId == 486 ||
                               rw.itemId == 487 || rw.itemId == 488 || rw.itemId == 499;
            bool isSniperOrDmr = rw.ammoId == 105 || rw.ammoId == 106 ||
                                 (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmo20x82mm) &&
                                  rw.ammoId == Phase2PilotContent.IdAmmo20x82mm) ||
                                 (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndTungstenDart) &&
                                  rw.ammoId == Phase2PilotContent.IdAmmoIndTungstenDart) ||
                                 (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndPlasmaCore) &&
                                  rw.ammoId == Phase2PilotContent.IdAmmoIndPlasmaCore) ||
                                 rw.fireInterval >= 0.45f;

            int minC, maxC;
            float minVal, maxVal, penChance;
            if (tier >= 3)
            {
                minC = 2; maxC = 4;
                minVal = 0.46f; maxVal = 0.96f;
                penChance = 0.48f;
            }
            else if (tier == 2)
            {
                minC = 1; maxC = 3;
                minVal = 0.28f; maxVal = 0.78f;
                penChance = 0.24f;
            }
            else
            {
                minC = 0; maxC = 2;
                minVal = 0.14f; maxVal = 0.52f;
                penChance = 0.08f;
            }

            if (forceMinCount >= 0) minC = Math.Max(minC, forceMinCount);
            if (floorBoost > 0f) minVal = Mathf.Clamp(minVal + floorBoost, 0.10f, maxVal);

            int count = UnityEngine.Random.Range(minC, maxC + 1);
            if (count <= 0) return "";

            var pool = new List<(string key, float w)>(8)
            {
                ("damage", isSniperOrDmr ? 3.8f : 3.0f),
                ("fireAngle", isSniperOrDmr ? 3.0f : 2.5f),
                ("moveSpeed", isShotgunOrAcid ? 2.4f : 1.5f),
                ("fireRange", isSniperOrDmr ? 3.2f : (isShotgunOrAcid ? 1.1f : 1.8f))
            };

            if (rw.recoilIntensity > 0.05f)
                pool.Add(("recoilIntensity", isShotgunOrAcid ? 2.6f : 2.3f));

            if (rw.fireInterval < 0.70f)
                pool.Add(("fireInterval", isSniperOrDmr ? 1.1f : (isUltraFast ? 0.65f : 2.2f)));

            if (!isLaserOrQuiet)
                pool.Add(("noiseRange", 1.1f));

            bool allowPenetrate = !isShotgunOrAcid && !isExplosive;

            var sb = new StringBuilder(96);
            bool addedPen = false;
            if (allowPenetrate && UnityEngine.Random.value < penChance)
            {
                int penLv = (tier >= 3 && (isSniperOrDmr || UnityEngine.Random.value < 0.35f)) ? 2 : 1;
                sb.Append(",penetrate:").Append(penLv);
                addedPen = true;
            }

            int remain = Math.Max(0, count - (addedPen ? 1 : 0));
            for (int r = 0; r < remain && pool.Count > 0; r++)
            {
                int pickIdx = PickWeightedPoolIndex(pool);
                string key = pool[pickIdx].key;
                pool.RemoveAt(pickIdx);

                float t = Mathf.Lerp(minVal, maxVal, Mathf.Pow(UnityEngine.Random.value, tier >= 3 ? 0.78f : 1.0f));
                if (key == "fireInterval" && isUltraFast)
                {
                    t = Mathf.Min(t, 0.35f);
                }
                t = ClampSafeAffixValue(t);
                sb.Append(',').Append(key).Append(':').Append(t.ToString("0.####", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        private static float ClampSafeAffixValue(float val)
        {
            try { val = ItemAttr_RangedWeapon.ClampAffixValue(val); } catch { }
            return Mathf.Clamp(val, 0.05f, 0.98f);
        }

        private static int PickWeightedPoolIndex(List<(string key, float w)> pool)
        {
            float sum = 0f;
            for (int i = 0; i < pool.Count; i++) sum += pool[i].w;
            float roll = UnityEngine.Random.value * sum;
            float acc = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                acc += pool[i].w;
                if (roll <= acc) return i;
            }
            return pool.Count - 1;
        }

        // ======================================================================
        // 2. 搜刮 / 手搓成品保底词条与 5 大专属特技词条生成
        // ======================================================================
        internal static void OnAfterLootItemCreated(ItemManager im, ItemData item)
        {
            if (!IsEnabled || im == null || item == null) return;
            var attr = ArsenalOverhaulCore.TryGetAttr(im, item.itemId)?.TryCast<ItemAttr_RangedWeapon>();
            if (attr == null || attr.weaponType == RangedWeaponType.Bow || attr.weaponType == RangedWeaponType.Crossbow || attr.isFlareGun)
                return;

            int tier = ArsenalZoneLootSystem.IsActiveLootRoll ? ArsenalZoneLootSystem.CurrentTier : 2;
            string existingZa = SafeGetProperty(item, PROP_ZA_AFFIXES);
            if (!string.IsNullOrEmpty(existingZa)) return;

            float customChance = tier >= 3 ? 0.25f : (tier == 2 ? 0.08f : 0f);
            if (customChance > 0f && UnityEngine.Random.value < customChance)
            {
                string key = RollCustomAffixKey(attr, null);
                if (!string.IsNullOrEmpty(key)) SafeSetProperty(item, PROP_ZA_AFFIXES, key);
            }
        }

        internal static void OnWorkFinished(WorkSequenceData seq)
        {
            if (!IsEnabled || seq == null || seq.outputItemList == null) return;
            var im = ItemManager.instance;
            if (im == null) return;

            for (int i = 0; i < seq.outputItemList.Count; i++)
            {
                var item = seq.outputItemList[i];
                if (item == null) continue;
                var rw = ArsenalOverhaulCore.TryGetAttr(im, item.itemId)?.TryCast<ItemAttr_RangedWeapon>();
                if (rw == null || rw.weaponType == RangedWeaponType.Bow || rw.weaponType == RangedWeaponType.Crossbow || rw.isFlareGun)
                    continue;

                string curAffix = SafeGetProperty(item, PROP_AFFIXES);
                if (string.IsNullOrEmpty(curAffix))
                {
                    int tier = Phase2PilotContent.IsCrossoverItemId(item.itemId) || rw.itemRarity >= 0.95f ? 3 : 2;
                    string crafted = RollSmartVanillaAffixes(rw, tier, forceMinCount: 1, floorBoost: 0.10f);
                    if (!string.IsNullOrEmpty(crafted)) SafeSetProperty(item, PROP_AFFIXES, crafted);
                }

                if (string.IsNullOrEmpty(SafeGetProperty(item, PROP_ZA_AFFIXES)) && UnityEngine.Random.value < 0.30f)
                {
                    string key = RollCustomAffixKey(rw, null);
                    if (!string.IsNullOrEmpty(key)) SafeSetProperty(item, PROP_ZA_AFFIXES, key);
                }
            }
        }

        private static string RollCustomAffixKey(ItemAttr_RangedWeapon rw, string excludeKey)
        {
            var cands = new List<string>(5);
            bool isShotgun = rw != null && rw.bulletNumber > 1;
            for (int i = 0; i < CUSTOM_AFFIX_KEYS.Length; i++)
            {
                string k = CUSTOM_AFFIX_KEYS[i];
                if (k == excludeKey) continue;
                if (k == "ap_boost" && isShotgun) continue;
                if (k == "fast_reload" && rw != null && rw.isAirPowerd) continue;
                cands.Add(k);
            }
            if (cands.Count == 0) return "cold_forged";
            return cands[UnityEngine.Random.Range(0, cands.Count)];
        }

        private static bool HasCustomAffix(ItemData wd, string key)
        {
            if (wd == null || string.IsNullOrEmpty(key)) return false;
            string s = SafeGetProperty(wd, PROP_ZA_AFFIXES);
            return !string.IsNullOrEmpty(s) && s.IndexOf(key, StringComparison.Ordinal) >= 0;
        }

        internal static bool HasQuickLatchAffix(ItemData wd) => IsEnabled && HasCustomAffix(wd, "fast_reload");
        internal static bool HasApBoostAffix(ItemData wd) => IsEnabled && HasCustomAffix(wd, "ap_boost");

        // ======================================================================
        // 3. 5 大特技词条实战性能生效（零每帧轮询负担）
        // ======================================================================
        internal static void OnAfterInitWeaponAttrs(BasicRangedWeapon weapon)
        {
            if (!IsEnabled || weapon == null) return;
            var wd = weapon.weaponData;
            if (wd == null) return;

            if (HasCustomAffix(wd, "volt_arc"))
            {
                weapon.fireIntervalFloat = Mathf.Max(0.02f, weapon.fireIntervalFloat * 0.92f);
            }
        }

        internal static void OnAfterRefreshReloadTime(BasicRangedWeapon weapon, bool isMagazine)
        {
            if (!IsEnabled || weapon == null || weapon.weaponData == null) return;
            if (!HasCustomAffix(weapon.weaponData, "fast_reload")) return;

            if (isMagazine)
                weapon.magazineReloadTime = Mathf.Max(0.25f, weapon.magazineReloadTime * 0.80f);
            else
                weapon.eachBulletReloadTime = Mathf.Max(0.08f, weapon.eachBulletReloadTime * 0.80f);
        }

        internal static void OnBeforeFire(BasicRangedWeapon weapon)
        {
            if (!IsEnabled || weapon == null || weapon.weaponData == null) return;
            var wd = weapon.weaponData;
            if (!HasCustomAffix(wd, "cold_forged")) return;

            float preTemp = 0f;
            try { preTemp = BasicRangedWeapon.GetGunTemperature(wd); } catch { }
            _preFireColdState[weapon.Pointer] = (wd.durability, preTemp);
            if (_preFireColdState.Count > 128) _preFireColdState.Clear();
        }

        internal static void OnAfterFire(BasicRangedWeapon weapon)
        {
            if (!IsEnabled || weapon == null || weapon.weaponData == null) return;
            if (!_preFireColdState.TryGetValue(weapon.Pointer, out var state)) return;
            _preFireColdState.Remove(weapon.Pointer);

            var wd = weapon.weaponData;
            float durLoss = state.preDur - wd.durability;
            if (durLoss > 0f && durLoss < 50f)
            {
                wd.durability = state.preDur - durLoss * 0.50f;
            }

            try
            {
                float postTemp = BasicRangedWeapon.GetGunTemperature(wd);
                float tempGain = postTemp - state.preTemp;
                if (tempGain > 0f)
                {
                    float refundedTemp = state.preTemp + tempGain * 0.50f;
                    wd.SetProperty("GunTemperature", refundedTemp.ToString("0.###", CultureInfo.InvariantCulture));
                }
            }
            catch { }
        }

        internal static void OnBulletInit(BasicBullet bullet)
        {
            if (bullet == null) return;
            var fw = bullet.fireWeapon;
            if (fw == null) return;
            var wd = fw.weaponData;
            var attr = fw.weaponAttr;

            // 联动独占与 Stage 2B 重武内建弹道增益
            if (attr != null)
            {
                if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndGaussRail) &&
                     attr.itemId == Phase2PilotContent.IdGunIndGaussRail) ||
                    (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunNtw20) &&
                     attr.itemId == Phase2PilotContent.IdGunNtw20))
                {
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 4 + fw.affixPenetrateInt);
                }
                else if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPlasmaPlx9) &&
                         attr.itemId == Phase2PilotContent.IdGunIndPlasmaPlx9)
                {
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 3 + fw.affixPenetrateInt);
                }
                else if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndArcCannon) &&
                         attr.itemId == Phase2PilotContent.IdGunIndArcCannon)
                {
                    bullet.penetrateTime = Math.Max(bullet.penetrateTime, 2 + fw.affixPenetrateInt);
                    if (UnityEngine.Random.value < 0.22f) bullet.critHitFlag = true;
                }
                else if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndAcidThrower) &&
                          attr.itemId == Phase2PilotContent.IdGunIndAcidThrower) ||
                         (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndThermiteFlamer) &&
                          attr.itemId == Phase2PilotContent.IdGunIndThermiteFlamer))
                {
                    if (UnityEngine.Random.value < 0.25f) bullet.critHitFlag = true;
                }
            }

            if (!IsEnabled || wd == null) return;

            if (HasCustomAffix(wd, "ap_boost"))
            {
                bullet.penetrateTime += 1;
                bullet.bulletDamage *= 1.14f;
                bullet.bulletSpeed *= 1.10f;
            }
            if (HasCustomAffix(wd, "bio_corrode"))
            {
                bullet.bulletDamage *= 1.20f;
                if (UnityEngine.Random.value < 0.20f) bullet.critHitFlag = true;
            }
            if (HasCustomAffix(wd, "volt_arc"))
            {
                bullet.bulletDamage *= 1.14f;
                bullet.bulletForce *= 1.65f;
                bullet.bulletSpeed *= 1.15f;
            }
        }

        // ======================================================================
        // 4. 详情悬浮窗 & 改装面板词条显示
        // ======================================================================
        internal static void OnAfterGetItemDetailString(ItemData item, ref string detail)
        {
            if (item == null || string.IsNullOrEmpty(detail)) return;
            string extra = BuildCustomAffixSummary(item, compact: false);
            if (!string.IsNullOrEmpty(extra) && detail.IndexOf("[特技词条]", StringComparison.Ordinal) < 0 &&
                detail.IndexOf("[Special Affix]", StringComparison.Ordinal) < 0)
            {
                detail = detail + "\n" + extra;
            }
        }

        private static string BuildCustomAffixSummary(ItemData item, bool compact)
        {
            if (item == null) return "";
            bool zh = LanguageRegistry.IsCurrentChinese();
            var sb = new StringBuilder(128);

            string polish = SafeGetProperty(item, PROP_ZA_POLISH);
            if (int.TryParse(polish, out int pLv) && pLv > 0)
            {
                sb.Append("<color=#67C23A>[")
                  .Append(zh ? $"精校打磨 +{pLv}/3" : $"Polished +{pLv}/3")
                  .Append("]</color>");
            }

            string za = SafeGetProperty(item, PROP_ZA_AFFIXES);
            if (!string.IsNullOrEmpty(za))
            {
                string[] parts = za.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string k = parts[i].Trim();
                    if (string.IsNullOrEmpty(k)) continue;
                    string desc = GetCustomAffixLabel(k, zh, compact);
                    if (string.IsNullOrEmpty(desc)) continue;
                    if (sb.Length > 0) sb.Append(compact ? "  " : "\n");
                    sb.Append(desc);
                }
            }
            return sb.ToString();
        }

        private static string GetCustomAffixLabel(string key, bool zh, bool compact)
        {
            switch (key)
            {
                case "ap_boost":
                    return zh
                        ? (compact ? "<color=#E6A23C>[特技: 钨芯破甲(穿甲+1/伤害+14%)]</color>" : "<color=#E6A23C>[特技词条] 钨芯破甲</color>: 穿甲等级 +1，弹头伤害 +14%，初速 +10%")
                        : (compact ? "<color=#E6A23C>[Tungsten Core (AP+1/+14% DMG)]</color>" : "<color=#E6A23C>[Special Affix] Tungsten Core</color>: +1 Penetration, +14% Bullet Damage, +10% Velocity");
                case "cold_forged":
                    return zh
                        ? (compact ? "<color=#E6A23C>[特技: 冷锻重管(磨损/发热-50%)]</color>" : "<color=#E6A23C>[特技词条] 冷锻重管</color>: 射击耐久损耗 -50%，枪管发热 -50%")
                        : (compact ? "<color=#E6A23C>[Cold-Forged (-50% Wear/Heat)]</color>" : "<color=#E6A23C>[Special Affix] Cold-Forged Barrel</color>: -50% Durability Wear & Heat Gain");
                case "fast_reload":
                    return zh
                        ? (compact ? "<color=#E6A23C>[特技: 快拆供弹(换弹-20%)]</color>" : "<color=#E6A23C>[特技词条] 快拆供弹</color>: 换弹匣与逐发装填耗时减少 20%")
                        : (compact ? "<color=#E6A23C>[Quick-Latch (-20% Reload Time)]</color>" : "<color=#E6A23C>[Special Affix] Quick-Latch Feed</color>: -20% Reload & Shell Loading Time");
                case "bio_corrode":
                    return zh
                        ? (compact ? "<color=#E6A23C>[特技: 强酸蚀甲(伤害+20%/20%暴击)]</color>" : "<color=#E6A23C>[特技词条] 强酸蚀甲</color>: 蚀穿伤 +20%，附带 20% 概率触发酸蚀弱点暴击")
                        : (compact ? "<color=#E6A23C>[Bio-Corrode (+20% DMG/Crit)]</color>" : "<color=#E6A23C>[Special Affix] Bio-Corrode</color>: +20% Damage & 20% Weakspot Crit Chance");
                case "volt_arc":
                    return zh
                        ? (compact ? "<color=#E6A23C>[特技: 高压电弧(射速+8%/击退+65%)]</color>" : "<color=#E6A23C>[特技词条] 高压电弧</color>: 伤害 +14%，射速 +8%，冲击击退 +65%，弹速 +15%")
                        : (compact ? "<color=#E6A23C>[Volt-Arc (+8% ROF/+65% Knock)]</color>" : "<color=#E6A23C>[Special Affix] Volt-Arc</color>: +14% DMG, +8% ROF, +65% Knockback, +15% Velocity");
                default:
                    return "";
            }
        }

        // ======================================================================
        // 5. WeaponModifyPanel 原生 UI 注入：[重铸词条] 与 [精校打磨]
        // ======================================================================
        internal static void OnAfterModifyPanelOpenOrRefresh(WeaponModifyPanel panel)
        {
            if (panel == null) return;
            try
            {
                EnsureWorkbenchButtons(panel);

                bool showBtns = IsEnabled && panel.weaponData != null;
                if (_btnReforgeGO != null) _btnReforgeGO.SetActive(showBtns);
                if (_btnPolishGO != null) _btnPolishGO.SetActive(showBtns);

                if (panel.affixText != null && panel.weaponData != null)
                {
                    string extra = BuildCustomAffixSummary(panel.weaponData, compact: true);
                    if (!string.IsNullOrEmpty(extra))
                    {
                        string cur = panel.affixText.text ?? "";
                        if (cur.IndexOf("[特技", StringComparison.Ordinal) < 0 &&
                            cur.IndexOf("[精校", StringComparison.Ordinal) < 0 &&
                            cur.IndexOf("[Polished", StringComparison.Ordinal) < 0)
                        {
                            panel.affixText.text = string.IsNullOrEmpty(cur) ? extra : (cur + "\n" + extra);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 刷新改装台词条按钮异常: " + ex.Message);
            }
        }

        internal static void OnAfterModifyPanelUpdate(WeaponModifyPanel panel)
        {
            if (!IsEnabled || panel == null || panel.gameObject == null || !panel.gameObject.activeInHierarchy || panel.weaponData == null) return;
            if (_btnReforgeRT == null || _btnPolishRT == null) return;

            try
            {
                var canvas = panel.GetComponentInParent<Canvas>();
                Camera uiCam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
                Vector2 mousePos = Input.mousePosition;

                bool hoverReforge = _btnReforgeGO != null && _btnReforgeGO.activeInHierarchy &&
                                    RectTransformUtility.RectangleContainsScreenPoint(_btnReforgeRT, mousePos, uiCam);
                bool hoverPolish = _btnPolishGO != null && _btnPolishGO.activeInHierarchy &&
                                   RectTransformUtility.RectangleContainsScreenPoint(_btnPolishRT, mousePos, uiCam);

                if (hoverReforge != _wasHoveringReforge)
                {
                    _wasHoveringReforge = hoverReforge;
                    if (_btnReforgeBg != null) _btnReforgeBg.color = hoverReforge ? BgHover : BgIdle;
                }
                if (hoverPolish != _wasHoveringPolish)
                {
                    _wasHoveringPolish = hoverPolish;
                    if (_btnPolishBg != null) _btnPolishBg.color = hoverPolish ? BgHover : BgIdle;
                }

                if (Input.GetMouseButtonDown(0) && Time.unscaledTime - _lastActionTime >= 0.20f)
                {
                    if (hoverReforge)
                    {
                        _lastActionTime = Time.unscaledTime;
                        TryReforgeWeaponAffixes(panel);
                    }
                    else if (hoverPolish)
                    {
                        _lastActionTime = Time.unscaledTime;
                        TryPolishWeaponAffixes(panel);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 更新改装台词条按钮异常: " + ex.Message);
            }
        }

        private static void EnsureWorkbenchButtons(WeaponModifyPanel panel)
        {
            if (panel == null || panel.windowRT == null) return;
            if (_builtPanelPtr == panel.Pointer && _btnReforgeGO != null && _btnPolishGO != null) return;

            _builtPanelPtr = panel.Pointer;
            Font font = panel.titleText != null ? panel.titleText.font : Resources.GetBuiltinResource<Font>("Arial.ttf");
            bool zh = LanguageRegistry.IsCurrentChinese();

            (_btnReforgeGO, _btnReforgeRT, _btnReforgeBg, _btnReforgeText) = CreateHeaderButton(
                panel.windowRT, "ZA_BtnReforge", font,
                zh ? "重铸词条 (零件x4+弹簧x2)" : "Reforge (Parts x4+Spring x2)",
                new Vector2(-248f, -7f), 192f, 26f);

            (_btnPolishGO, _btnPolishRT, _btnPolishBg, _btnPolishText) = CreateHeaderButton(
                panel.windowRT, "ZA_BtnPolish", font,
                zh ? "精校打磨 (工具/合金x2)" : "Polish (Repair/Alloy x2)",
                new Vector2(-44f, -7f), 192f, 26f);
        }

        private static (GameObject go, RectTransform rt, Image bg, Text txt) CreateHeaderButton(
            RectTransform parent, string name, Font font, string label, Vector2 topRightPos, float width, float height)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = topRightPos;
            rt.sizeDelta = new Vector2(width, height);

            var bg = go.AddComponent<Image>();
            bg.color = BgIdle;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = BorderAmber;
            outline.effectDistance = new Vector2(1f, -1f);

            var textGo = new GameObject("Label");
            var trt = textGo.AddComponent<RectTransform>();
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4f, 0f);
            trt.offsetMax = new Vector2(-4f, 0f);

            var txt = textGo.AddComponent<Text>();
            if (font != null) txt.font = font;
            txt.fontSize = 12;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.95f, 0.80f, 0.45f, 1f);
            txt.text = label;
            txt.raycastTarget = false;

            return (go, rt, bg, txt);
        }

        private static void TryReforgeWeaponAffixes(WeaponModifyPanel panel)
        {
            var wd = panel.weaponData;
            var im = ItemManager.instance;
            if (wd == null || im == null) return;
            var rw = ArsenalOverhaulCore.TryGetAttr(im, wd.itemId)?.TryCast<ItemAttr_RangedWeapon>();
            if (rw == null) return;

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var invs = GatherAccessibleInventories(out int carriedCount);
            int indSpringSteel = BaseModData.ComputeRuntimeId(ArsenalIndustryBridge.GUID_IND_SPRING_STEEL);
            int indBrass = BaseModData.ComputeRuntimeId(ArsenalIndustryBridge.GUID_IND_BRASS);

            bool paid = false;
            if (indSpringSteel > 10000 && indBrass > 10000 &&
                im.itemAttrDic != null && im.itemAttrDic.ContainsKey(indSpringSteel) && im.itemAttrDic.ContainsKey(indBrass) &&
                HasAccessibleMaterial(player, invs, carriedCount, indSpringSteel, 1f) &&
                HasAccessibleMaterial(player, invs, carriedCount, indBrass, 1f))
            {
                ConsumeAccessibleMaterial(player, invs, carriedCount, indSpringSteel, 1f);
                ConsumeAccessibleMaterial(player, invs, carriedCount, indBrass, 1f);
                paid = true;
            }
            else if (HasAccessibleMaterial(player, invs, carriedCount, 29, 4f) &&
                     HasAccessibleMaterial(player, invs, carriedCount, 35, 2f))
            {
                ConsumeAccessibleMaterial(player, invs, carriedCount, 29, 4f);
                ConsumeAccessibleMaterial(player, invs, carriedCount, 35, 2f);
                paid = true;
            }

            if (!paid)
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                bool hasIndustry = ArsenalIndustryBridge.IsIndustryModPresent(im);
                string msg;
                if (hasIndustry)
                {
                    msg = zh
                        ? "【重铸失败】需要：精密零件x4 + 弹簧x2（或重工材料：特种弹簧钢锭x1 + 军工黄铜锭x1），请放置于随身背包、附近箱子或智能仓储终端网内。"
                        : "[Reforge Failed] Requires: Precision Parts x4 + Spring x2 (or Industry Spring Steel x1 + Brass Ingot x1) in backpack, nearby chest, or Smart Storage Terminal.";
                }
                else
                {
                    msg = zh
                        ? "【重铸失败】需要：精密零件x4 + 弹簧x2，请放置于随身背包、附近箱子或智能仓储终端网内。"
                        : "[Reforge Failed] Requires: Precision Parts x4 + Spring x2 in backpack, nearby chest, or Smart Storage Terminal.";
                }
                SystemNotificationPanel.ShowNotificationSafe(msg, true);
                return;
            }

            int rollTier = Phase2PilotContent.IsCrossoverItemId(wd.itemId) || rw.itemRarity >= 0.95f ? 3 : 2;
            string newAffix = RollSmartVanillaAffixes(rw, rollTier, forceMinCount: 2, floorBoost: 0.08f);
            SafeSetProperty(wd, PROP_AFFIXES, newAffix);

            string curZa = SafeGetProperty(wd, PROP_ZA_AFFIXES);
            if (UnityEngine.Random.value < 0.35f)
            {
                string nextZa = RollCustomAffixKey(rw, curZa);
                SafeSetProperty(wd, PROP_ZA_AFFIXES, nextZa);
            }
            else
            {
                SafeSetProperty(wd, PROP_ZA_AFFIXES, "");
            }

            RefreshAfterAffixChange(panel, wd);
            string bonusTxt = string.IsNullOrEmpty(SafeGetProperty(wd, PROP_ZA_AFFIXES)) ? "（普通词条刷新）" : "（附带特技词条！）";
            SystemNotificationPanel.ShowNotificationSafe($"【词条重铸成功】已重新锻造武器词条{bonusTxt}", true);
        }

        private static void TryPolishWeaponAffixes(WeaponModifyPanel panel)
        {
            var wd = panel.weaponData;
            var im = ItemManager.instance;
            if (wd == null || im == null) return;
            var rw = ArsenalOverhaulCore.TryGetAttr(im, wd.itemId)?.TryCast<ItemAttr_RangedWeapon>();
            if (rw == null) return;

            int.TryParse(SafeGetProperty(wd, PROP_ZA_POLISH), out int polishLv);
            if (polishLv >= 3)
            {
                SystemNotificationPanel.ShowNotificationSafe("【精校已满级】该武器已完成全部 3 次精校打磨（+3/3），如需重抽请使用【重铸词条】。", true);
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var invs = GatherAccessibleInventories(out int carriedCount);
            bool paid = false;
            if (TryCostRepairKitDurability(invs, carriedCount, 25f))
            {
                paid = true;
            }
            else if (HasAccessibleMaterial(player, invs, carriedCount, 64, 2f) &&
                     HasAccessibleMaterial(player, invs, carriedCount, 29, 2f))
            {
                ConsumeAccessibleMaterial(player, invs, carriedCount, 64, 2f);
                ConsumeAccessibleMaterial(player, invs, carriedCount, 29, 2f);
                paid = true;
            }

            if (!paid)
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                SystemNotificationPanel.ShowNotificationSafe(
                    zh
                        ? "【精校失败】需要：消耗 枪械维修工具包耐久25 或 合金零件x2 + 精密零件x2（支持背包、附近箱子与智能仓储终端）。"
                        : "[Polish Failed] Requires: Gun Repair Kit durability 25 or Alloy Parts x2 + Precision Parts x2 (backpack, nearby chest, or Smart Storage Terminal).",
                    true);
                return;
            }

            string raw = SafeGetProperty(wd, PROP_AFFIXES);
            string boosted;
            if (string.IsNullOrEmpty(raw))
            {
                boosted = RollSmartVanillaAffixes(rw, 2, forceMinCount: 2, floorBoost: 0.12f);
            }
            else
            {
                boosted = BoostExistingVanillaAffixes(rw, raw, 0.10f);
            }
            SafeSetProperty(wd, PROP_AFFIXES, boosted);
            SafeSetProperty(wd, PROP_ZA_POLISH, (polishLv + 1).ToString(CultureInfo.InvariantCulture));

            bool awakened = false;
            if (string.IsNullOrEmpty(SafeGetProperty(wd, PROP_ZA_AFFIXES)) && UnityEngine.Random.value < 0.25f)
            {
                SafeSetProperty(wd, PROP_ZA_AFFIXES, RollCustomAffixKey(rw, null));
                awakened = true;
            }

            RefreshAfterAffixChange(panel, wd);
            SystemNotificationPanel.ShowNotificationSafe(
                awakened
                    ? $"【精校打磨 +{polishLv + 1}/3】全词条数值提升并成功觉醒【特技词条】！"
                    : $"【精校打磨 +{polishLv + 1}/3】全词条强度已精密上调（+10%）！",
                true);
        }

        private static string BoostExistingVanillaAffixes(ItemAttr_RangedWeapon rw, string raw, float delta)
        {
            bool isUltraFast = rw != null && rw.fireInterval <= 0.068f;
            string[] tokens = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder(raw.Length + 16);
            for (int i = 0; i < tokens.Length; i++)
            {
                int colon = tokens[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = tokens[i].Substring(0, colon).Trim();
                string vStr = tokens[i].Substring(colon + 1).Trim();
                sb.Append(',').Append(k).Append(':');
                if (k == "penetrate")
                {
                    if (int.TryParse(vStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pv))
                    {
                        sb.Append(Math.Min(2, Math.Max(1, pv + (polishRollChance() ? 1 : 0))));
                    }
                    else sb.Append(vStr);
                }
                else if (float.TryParse(vStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv))
                {
                    float next = ClampSafeAffixValue(fv + delta);
                    if (k == "fireInterval" && isUltraFast) next = Mathf.Min(next, 0.35f);
                    sb.Append(next.ToString("0.####", CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.Append(vStr);
                }
            }
            return sb.ToString();
        }

        private static bool polishRollChance() => UnityEngine.Random.value < 0.35f;

        private static void RefreshAfterAffixChange(WeaponModifyPanel panel, ItemData wd)
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                var rwComp = player != null ? player.GetComponentInChildren<BasicRangedWeapon>(true) : null;
                if (rwComp != null && rwComp.weaponData != null && rwComp.weaponData.Pointer == wd.Pointer)
                {
                    rwComp.InitWepaonAttrs();
                }
            }
            catch { }

            try { panel.Refresh(); } catch { }
            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
        }

        internal static Il2CppSystem.Collections.Generic.List<InventoryData> GatherAccessibleInventories(out int carriedCount)
        {
            var list = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            var seen = new HashSet<IntPtr>();

            void AddWithOneLevelNested(InventoryData rootInv, bool checkLock)
            {
                if (rootInv == null || (checkLock && rootInv.isLocked) || !seen.Add(rootInv.Pointer)) return;
                list.Add(rootInv);
                var items = rootInv.itemList;
                if (items == null) return;
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item != null && item.inventoryData != null && !item.inventoryData.isLocked &&
                        seen.Add(item.inventoryData.Pointer))
                    {
                        list.Add(item.inventoryData);
                    }
                }
            }

            var gc = GameController.instance;
            var cd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
            if (cd != null)
            {
                AddWithOneLevelNested(cd.inventoryData, checkLock: false);
                var eq = cd.characterEquipmentData;
                if (eq != null)
                {
                    if (eq.backpackItemData != null) AddWithOneLevelNested(eq.backpackItemData.inventoryData, checkLock: false);
                    if (eq.exoskeletonItemData != null) AddWithOneLevelNested(eq.exoskeletonItemData.inventoryData, checkLock: false);
                    if (eq.thrusterItemData != null) AddWithOneLevelNested(eq.thrusterItemData.inventoryData, checkLock: false);
                    if (eq.torseItemData != null) AddWithOneLevelNested(eq.torseItemData.inventoryData, checkLock: false);
                    if (eq.legItemData != null) AddWithOneLevelNested(eq.legItemData.inventoryData, checkLock: false);
                    if (eq.torseItemList != null)
                    {
                        for (int i = 0; i < eq.torseItemList.Count; i++)
                        {
                            var ti = eq.torseItemList[i];
                            if (ti != null) AddWithOneLevelNested(ti.inventoryData, checkLock: false);
                        }
                    }
                    if (eq.legItemList != null)
                    {
                        for (int i = 0; i < eq.legItemList.Count; i++)
                        {
                            var li = eq.legItemList[i];
                            if (li != null) AddWithOneLevelNested(li.inventoryData, checkLock: false);
                        }
                    }
                }
            }
            carriedCount = list.Count;

            try
            {
                // 会自动触发 AETerminal.InjectTerminalInventoriesAroundPlayer 接入基地箱子与14米车辆
                var nearbyInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(nearbyInvs);
                for (int i = 0; i < nearbyInvs.Count; i++)
                {
                    AddWithOneLevelNested(nearbyInvs[i], checkLock: true);
                }
            }
            catch { }

            try
            {
                var cp = CraftPanel._instance;
                if (cp != null && cp.nearbyInventories != null)
                {
                    for (int i = 0; i < cp.nearbyInventories.Count; i++)
                    {
                        AddWithOneLevelNested(cp.nearbyInventories[i], checkLock: true);
                    }
                }
            }
            catch { }

            try
            {
                var lp = LootInventoryPanel._instance;
                if (lp != null && lp.inventoryDataLinkedList != null)
                {
                    var node = lp.inventoryDataLinkedList.First;
                    while (node != null)
                    {
                        AddWithOneLevelNested(node.Value, checkLock: true);
                        node = node.Next;
                    }
                }
            }
            catch { }

            return list;
        }

        internal static bool HasAccessibleMaterial(
            HumanCharacterController player,
            Il2CppSystem.Collections.Generic.List<InventoryData> invs,
            int carriedCount,
            int itemId,
            float count)
        {
            if (itemId < 0 || count <= 0f) return false;
            if (player != null)
            {
                try
                {
                    if (player.HasItem(itemId, count)) return true;
                }
                catch { }
            }
            if (invs == null) return false;

            float total = 0f;
            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null) continue;
                bool skipLocked = i >= carriedCount;
                if (skipLocked && inv.isLocked) continue;

                for (int j = 0; j < inv.itemList.Count; j++)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId != itemId) continue;
                    if (skipLocked && SafeGetProperty(it, "AE_ITEM_LOCK") == "1") continue;
                    total += (it.itemNumberFloat > 0.0001f ? it.itemNumberFloat : 1f);
                    if (total >= count - 0.0001f) return true;
                }
            }
            return false;
        }

        internal static void ConsumeAccessibleMaterial(
            HumanCharacterController player,
            Il2CppSystem.Collections.Generic.List<InventoryData> invs,
            int carriedCount,
            int itemId,
            float count)
        {
            if (itemId < 0 || count <= 0f) return;
            if (player != null)
            {
                try
                {
                    if (player.HasItem(itemId, count))
                    {
                        player.RemoveItemsFromCharacter(itemId, count);
                        return;
                    }
                }
                catch { }
            }
            if (invs == null) return;

            float remain = count;
            for (int i = 0; i < invs.Count && remain > 0.0001f; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null) continue;
                bool skipLocked = i >= carriedCount;
                if (skipLocked && inv.isLocked) continue;

                bool dirty = false;
                for (int j = inv.itemList.Count - 1; j >= 0 && remain > 0.0001f; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId != itemId) continue;
                    if (skipLocked && SafeGetProperty(it, "AE_ITEM_LOCK") == "1") continue;

                    float num = it.itemNumberFloat > 0.0001f ? it.itemNumberFloat : 1f;
                    if (num > remain + 0.0001f)
                    {
                        it.itemNumberFloat = num - remain;
                        remain = 0f;
                        dirty = true;
                        try { inv.NotifyDataChanged(true, it, false); } catch { }
                    }
                    else
                    {
                        remain -= num;
                        dirty = true;
                        try { inv.RemoveItem(it, true); }
                        catch
                        {
                            try { inv.itemList.RemoveAt(j); } catch { }
                        }
                    }
                }

                if (dirty)
                {
                    try { inv.SetOccupyDataDirty(); } catch { }
                    try { inv.RefreshTotalItemWeight(); } catch { }
                }
            }
        }

        private static bool TryCostRepairKitDurability(
            Il2CppSystem.Collections.Generic.List<InventoryData> invs,
            int carriedCount,
            float costDur)
        {
            if (invs == null || costDur <= 0f) return false;
            float factor = 1f;
            try
            {
                float cfgLoss = GameConfigData.CurrentDurabilityLossFloat;
                if (cfgLoss > 0.0001f) factor = cfgLoss;
            }
            catch { }
            float actualCost = costDur * factor;
            if (actualCost <= 0f) return false;

            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null) continue;
                bool skipLocked = i >= carriedCount;
                if (skipLocked && inv.isLocked) continue;

                for (int j = inv.itemList.Count - 1; j >= 0; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId != 53 || it.durability <= 0.01f) continue;
                    if (skipLocked && SafeGetProperty(it, "AE_ITEM_LOCK") == "1") continue;

                    float beforeDur = it.durability;
                    bool broken = false;
                    try { broken = inv.CostItemDurability(it, actualCost); }
                    catch { broken = false; }
                    if (broken || it.durability < beforeDur - 0.001f)
                    {
                        try { inv.SetOccupyDataDirty(); } catch { }
                        try { inv.RefreshTotalItemWeight(); } catch { }
                        if (!broken)
                        {
                            try { inv.NotifyDataChanged(true, it, false); } catch { }
                        }
                        return true;
                    }
                }
            }
            return false;
        }

        private static string SafeGetProperty(ItemData item, string key)
        {
            if (item == null || string.IsNullOrEmpty(key)) return "";
            try { return item.GetProperty(key) ?? ""; } catch { return ""; }
        }

        private static void SafeSetProperty(ItemData item, string key, string val)
        {
            if (item == null || string.IsNullOrEmpty(key)) return;
            try { item.SetProperty(key, val ?? ""); } catch { }
        }
    }
}
