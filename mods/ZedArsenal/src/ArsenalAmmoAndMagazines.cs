using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ZedArsenal
{
    internal static partial class Phase2PilotContent
    {
        internal static void FilterMagazineCompatibility(ItemAttr_Magazine magAttr, ItemAttr_RangedWeapon weaponAttr, ref bool result)
        {
            if (magAttr == null || weaponAttr == null)
            {
                return;
            }
            int magId = magAttr.itemId;
            int weaponId = weaponAttr.itemId;

            if (ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value)
            {
                if ((IsValidModRuntimeId(IdMagDeagle_7) && magId == IdMagDeagle_7 &&
                     IsValidModRuntimeId(IdGunDeagle50) && weaponId == IdGunDeagle50) ||
                    (IsValidModRuntimeId(IdMagFiveseven_20) && magId == IdMagFiveseven_20 &&
                     IsValidModRuntimeId(IdGunFiveseven) && weaponId == IdGunFiveseven))
                {
                    result = true;
                    return;
                }
            }

            if (!result)
            {
                return;
            }

            if (magId == 741 && (ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value || ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value))
            {
                result = (weaponId == 421);
                return;
            }
            if (!ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value)
            {
                return;
            }

            if (IsValidModRuntimeId(IdMagPkm_100) && magId == IdMagPkm_100)
            {
                result = IsValidModRuntimeId(IdGunPkm) && weaponId == IdGunPkm;
                return;
            }
            if (IsValidModRuntimeId(IdGunPkm) && weaponId == IdGunPkm)
            {
                result = IsValidModRuntimeId(IdMagPkm_100) && magId == IdMagPkm_100;
                return;
            }
            if (IsValidModRuntimeId(IdMagM240b_100) && magId == IdMagM240b_100)
            {
                result = IsValidModRuntimeId(IdGunM240b) && weaponId == IdGunM240b;
                return;
            }
            if (IsValidModRuntimeId(IdGunM240b) && weaponId == IdGunM240b)
            {
                result = IsValidModRuntimeId(IdMagM240b_100) && magId == IdMagM240b_100;
                return;
            }
            if (IsValidModRuntimeId(IdMagM82_10) && magId == IdMagM82_10)
            {
                result = IsValidModRuntimeId(IdGunM82a1) && weaponId == IdGunM82a1;
                return;
            }
            if (IsValidModRuntimeId(IdMagIndVulcan300) && magId == IdMagIndVulcan300)
            {
                result = IsValidModRuntimeId(IdGunIndMinigunVulcan) && weaponId == IdGunIndMinigunVulcan;
                return;
            }
            if (IsValidModRuntimeId(IdGunIndMinigunVulcan) && weaponId == IdGunIndMinigunVulcan)
            {
                result = IsValidModRuntimeId(IdMagIndVulcan300) && magId == IdMagIndVulcan300;
                return;
            }
            if (IsValidModRuntimeId(IdMagIndGauss8) && magId == IdMagIndGauss8)
            {
                result = IsValidModRuntimeId(IdGunIndGaussRail) && weaponId == IdGunIndGaussRail;
                return;
            }
            if (IsValidModRuntimeId(IdGunIndGaussRail) && weaponId == IdGunIndGaussRail)
            {
                result = IsValidModRuntimeId(IdMagIndGauss8) && magId == IdMagIndGauss8;
                return;
            }
            if (IsValidModRuntimeId(IdMagIndLaser40) && magId == IdMagIndLaser40)
            {
                result = IsValidModRuntimeId(IdGunIndPulseLaser) && weaponId == IdGunIndPulseLaser;
                return;
            }
            if (IsValidModRuntimeId(IdGunIndPulseLaser) && weaponId == IdGunIndPulseLaser)
            {
                result = IsValidModRuntimeId(IdMagIndLaser40) && magId == IdMagIndLaser40;
                return;
            }
            if (IsValidModRuntimeId(IdMagIndAcid25) && magId == IdMagIndAcid25)
            {
                result = IsValidModRuntimeId(IdGunIndAcidThrower) && weaponId == IdGunIndAcidThrower;
                return;
            }
            if (IsValidModRuntimeId(IdGunIndAcidThrower) && weaponId == IdGunIndAcidThrower)
            {
                result = IsValidModRuntimeId(IdMagIndAcid25) && magId == IdMagIndAcid25;
                return;
            }
            // Stage 2B 新增 8 个定制弹匣严格双向兼容
            if (IsValidModRuntimeId(IdMagDeagle_7) && magId == IdMagDeagle_7) { result = IsValidModRuntimeId(IdGunDeagle50) && weaponId == IdGunDeagle50; return; }
            if (IsValidModRuntimeId(IdGunDeagle50) && weaponId == IdGunDeagle50) { result = IsValidModRuntimeId(IdMagDeagle_7) && magId == IdMagDeagle_7; return; }
            if (IsValidModRuntimeId(IdMagFiveseven_20) && magId == IdMagFiveseven_20) { result = IsValidModRuntimeId(IdGunFiveseven) && weaponId == IdGunFiveseven; return; }
            if (IsValidModRuntimeId(IdGunFiveseven) && weaponId == IdGunFiveseven) { result = IsValidModRuntimeId(IdMagFiveseven_20) && magId == IdMagFiveseven_20; return; }
            if (IsValidModRuntimeId(IdMagQbz191_30) && magId == IdMagQbz191_30) { result = IsValidModRuntimeId(IdGunQbz191) && weaponId == IdGunQbz191; return; }
            if (IsValidModRuntimeId(IdGunQbz191) && weaponId == IdGunQbz191) { result = IsValidModRuntimeId(IdMagQbz191_30) && magId == IdMagQbz191_30; return; }
            if (IsValidModRuntimeId(IdMagUmp45_25) && magId == IdMagUmp45_25) { result = IsValidModRuntimeId(IdGunUmp45) && weaponId == IdGunUmp45; return; }
            if (IsValidModRuntimeId(IdGunUmp45) && weaponId == IdGunUmp45) { result = IsValidModRuntimeId(IdMagUmp45_25) && magId == IdMagUmp45_25; return; }
            if (IsValidModRuntimeId(IdMagNtw20_3) && magId == IdMagNtw20_3) { result = IsValidModRuntimeId(IdGunNtw20) && weaponId == IdGunNtw20; return; }
            if (IsValidModRuntimeId(IdGunNtw20) && weaponId == IdGunNtw20) { result = IsValidModRuntimeId(IdMagNtw20_3) && magId == IdMagNtw20_3; return; }
            if (IsValidModRuntimeId(IdMagIndPlasma12) && magId == IdMagIndPlasma12) { result = IsValidModRuntimeId(IdGunIndPlasmaPlx9) && weaponId == IdGunIndPlasmaPlx9; return; }
            if (IsValidModRuntimeId(IdGunIndPlasmaPlx9) && weaponId == IdGunIndPlasmaPlx9) { result = IsValidModRuntimeId(IdMagIndPlasma12) && magId == IdMagIndPlasma12; return; }
            if (IsValidModRuntimeId(IdMagIndArc24) && magId == IdMagIndArc24) { result = IsValidModRuntimeId(IdGunIndArcCannon) && weaponId == IdGunIndArcCannon; return; }
            if (IsValidModRuntimeId(IdGunIndArcCannon) && weaponId == IdGunIndArcCannon) { result = IsValidModRuntimeId(IdMagIndArc24) && magId == IdMagIndArc24; return; }
            if (IsValidModRuntimeId(IdMagIndThermite40) && magId == IdMagIndThermite40) { result = IsValidModRuntimeId(IdGunIndThermiteFlamer) && weaponId == IdGunIndThermiteFlamer; return; }
            if (IsValidModRuntimeId(IdGunIndThermiteFlamer) && weaponId == IdGunIndThermiteFlamer) { result = IsValidModRuntimeId(IdMagIndThermite40) && magId == IdMagIndThermite40; return; }
        }

        private static void EnsureAmmoShellReloadRecipe(ItemManager im, int ammoId, int shellId, int outputCount)
        {
            if (im == null || !IsValidModRuntimeId(ammoId) || !IsValidModRuntimeId(shellId)) return;
            var attr = ArsenalOverhaulCore.TryGetAttr(im, ammoId);
            if (attr == null) return;

            bool hasShellRecipe = false;
            var ary = attr.recipeDataAry;
            if (ary != null)
            {
                for (int i = 0; i < ary.Length; i++)
                {
                    var r = ary[i];
                    if (r == null || r.craftPlatform != CraftPlatform.reloader || r.recipeItems == null) continue;
                    for (int j = 0; j < r.recipeItems.Count; j++)
                    {
                        var ri = r.recipeItems[j];
                        if (ri != null && ri.itemId == shellId)
                        {
                            hasShellRecipe = true;
                            break;
                        }
                    }
                    if (hasShellRecipe) break;
                }
            }

            if (!hasShellRecipe)
            {
                var r = ArsenalOverhaulCore.CreateReloadingRecipe(ammoId, outputCount, (shellId, (float)outputCount), (7, 1f));
                ArsenalOverhaulCore.AppendCraftRecipeToAttr(attr, r);
                ArsenalOverhaulCore.AppendRecipeToGlobalList(im, r);
            }
            if (!attr.unlockByDefault)
            {
                attr.unlockByDefault = true;
            }
            ArsenalOverhaulCore.RegisterAutoUnlock(ammoId);
            ArsenalOverhaulCore.InvalidateDescCache(attr);
        }

        private static void PolishPhase2Items(ItemManager im)
        {
            int[] recipeIds = GetUnlockableRecipeItemIds();
            for (int i = 0; i < recipeIds.Length; i++)
            {
                int id = recipeIds[i];
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (attr == null) continue;
                if (!attr.unlockByDefault)
                {
                    attr.unlockByDefault = true;
                }
                if (attr.recipeDataAry == null || attr.recipeDataAry.Length == 0)
                {
                    try { im.RegisterModRecipes(attr); } catch { }
                }
                ArsenalOverhaulCore.RegisterAutoUnlock(id);
                ArsenalOverhaulCore.InvalidateDescCache(attr);
            }

            // 双保险补齐 .50 AE、5.8x42mm 与 20x82mm 弹壳低产复装配方（兼容旧缓存与独立模式）
            EnsureAmmoShellReloadRecipe(im, IdAmmo50Ae, IdShell50Ae, 5);
            EnsureAmmoShellReloadRecipe(im, IdAmmo58x42, IdShell58x42, 8);
            EnsureAmmoShellReloadRecipe(im, IdAmmo20x82mm, IdShell20x82, 3);

            // 同步全套弹药/弹匣数值、占格、拆解产物与搜刮权重（高阶狙击/弹鼓/弹链箱弹匣在独立模式下仅搜刮获取）
            SyncAmmoMagRuntimePolish(im, IdAmmo762x51, 1, 2, 0.014f, 6f, 0.58f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmo762x54r, 1, 2, 0.015f, 7f, 0.62f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmo545x39, 1, 2, 0.009f, 4f, 0.52f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmo57x28, 1, 1, 0.006f, 4f, 0.55f, null);
            SyncAmmoMagRuntimePolish(im, IdMagVector33, 1, 2, 0.34f, 85f, 0.84f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagScar20, 1, 2, 0.42f, 55f, 0.62f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagSvd10, 1, 2, 0.30f, 65f, 0.66f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagP90_50, 2, 1, 0.38f, 95f, 0.76f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagAa12_20, 2, 2, 0.85f, 145f, 0.78f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagAn94_30, 1, 2, 0.36f, 45f, 0.58f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagAwm_5, 1, 2, 0.28f, 60f, 0.68f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagPkm_100, 2, 2, 1.45f, 210f, 0.80f, new[] { (35, 1f), (59, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagM240b_100, 2, 2, 1.32f, 220f, 0.80f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagM82_10, 2, 2, 1.15f, 165f, 0.83f, new[] { (35, 1f), (59, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagHk416_30, 1, 2, 0.35f, 48f, 0.62f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdAmmoIndTungstenDart, 1, 2, 0.04f, 45f, 0.986f, new[] { (14, 1f) });
            SyncAmmoMagRuntimePolish(im, IdAmmoIndFusionCell, 1, 1, 0.02f, 38f, 0.985f, new[] { (80, 1f), (13, 1f) });
            SyncAmmoMagRuntimePolish(im, IdAmmoIndBioAcidCan, 1, 2, 0.05f, 32f, 0.984f, new[] { (1108, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndVulcan300, 2, 3, 2.8f, 1200f, 0.990f, new[] { (59, 4f), (61, 2f), (35, 2f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndGauss8, 1, 2, 0.65f, 680f, 0.988f, new[] { (59, 1f), (61, 1f), (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndLaser40, 1, 2, 0.48f, 620f, 0.986f, new[] { (28, 1f), (13, 1f), (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndAcid25, 2, 2, 0.95f, 580f, 0.985f, new[] { (59, 2f), (34, 2f) });
            SyncAmmoMagRuntimePolish(im, IdAmmo50Ae, 1, 1, 0.022f, 22f, 0.70f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmo58x42, 1, 1, 0.013f, 15f, 0.66f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmoPg7vRocket, 1, 3, 0.52f, 220f, 0.84f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmo20x82mm, 1, 2, 0.14f, 95f, 0.88f, null);
            SyncAmmoMagRuntimePolish(im, IdAmmoIndPlasmaCore, 1, 1, 0.03f, 48f, 0.986f, new[] { (80, 1f), (13, 1f) });
            SyncAmmoMagRuntimePolish(im, IdAmmoIndArcCap, 1, 1, 0.025f, 44f, 0.986f, new[] { (13, 1f), (28, 1f) });
            SyncAmmoMagRuntimePolish(im, IdAmmoIndThermiteFuel, 1, 2, 0.045f, 40f, 0.985f, new[] { (59, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagDeagle_7, 1, 1, 0.16f, 45f, 0.70f, new[] { (59, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagFiveseven_20, 1, 1, 0.14f, 42f, 0.66f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagQbz191_30, 1, 2, 0.34f, 52f, 0.64f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagUmp45_25, 1, 2, 0.28f, 44f, 0.60f, new[] { (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagNtw20_3, 2, 1, 0.92f, 185f, 0.88f, new[] { (59, 1f), (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndPlasma12, 1, 2, 0.72f, 760f, 0.988f, new[] { (59, 1f), (61, 1f), (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndArc24, 1, 2, 0.64f, 710f, 0.988f, new[] { (28, 1f), (13, 1f), (35, 1f) });
            SyncAmmoMagRuntimePolish(im, IdMagIndThermite40, 2, 2, 1.05f, 680f, 0.986f, new[] { (59, 2f), (34, 2f) });
            var vulcanMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndVulcan300)?.TryCast<ItemAttr_Magazine>();
            if (vulcanMag != null)
            {
                vulcanMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                vulcanMag.ammoId = IdAmmo762x51;
                vulcanMag.magazineSize = 300;
            }
            var gaussMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndGauss8)?.TryCast<ItemAttr_Magazine>();
            if (gaussMag != null)
            {
                gaussMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                gaussMag.ammoId = IdAmmoIndTungstenDart;
                gaussMag.magazineSize = 8;
            }
            var laserMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndLaser40)?.TryCast<ItemAttr_Magazine>();
            if (laserMag != null)
            {
                laserMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                laserMag.ammoId = IdAmmoIndFusionCell;
                laserMag.magazineSize = 40;
            }
            var acidMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndAcid25)?.TryCast<ItemAttr_Magazine>();
            if (acidMag != null)
            {
                acidMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                acidMag.ammoId = IdAmmoIndBioAcidCan;
                acidMag.magazineSize = 25;
            }
            var plxMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndPlasma12)?.TryCast<ItemAttr_Magazine>();
            if (plxMag != null)
            {
                plxMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                plxMag.ammoId = IdAmmoIndPlasmaCore;
                plxMag.magazineSize = 12;
            }
            var arcMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndArc24)?.TryCast<ItemAttr_Magazine>();
            if (arcMag != null)
            {
                arcMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                arcMag.ammoId = IdAmmoIndArcCap;
                arcMag.magazineSize = 24;
            }
            var flamerMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagIndThermite40)?.TryCast<ItemAttr_Magazine>();
            if (flamerMag != null)
            {
                flamerMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryOnly;
                flamerMag.ammoId = IdAmmoIndThermiteFuel;
                flamerMag.magazineSize = 40;
            }
            var umpMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagUmp45_25)?.TryCast<ItemAttr_Magazine>();
            if (umpMag != null)
            {
                umpMag.ammoId = 107;
                umpMag.magazineSize = 25;
            }
            var deagleMag = ArsenalOverhaulCore.TryGetAttr(im, IdMagDeagle_7)?.TryCast<ItemAttr_Magazine>();
            if (deagleMag != null)
            {
                deagleMag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryAndSecondary;
                deagleMag.ammoId = IdAmmo50Ae;
                deagleMag.magazineSize = 7;
            }
            var f57Mag = ArsenalOverhaulCore.TryGetAttr(im, IdMagFiveseven_20)?.TryCast<ItemAttr_Magazine>();
            if (f57Mag != null)
            {
                f57Mag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryAndSecondary;
                f57Mag.ammoId = IdAmmo57x28;
                f57Mag.magazineSize = 20;
            }

            if (!ArsenalIndustryBridge.IsCrossoverUnlocked(im))
            {
                int[] hiMags = GetHighTierMagazineIds();
                for (int i = 0; i < hiMags.Length; i++)
                {
                    var magAttr = ArsenalOverhaulCore.TryGetAttr(im, hiMags[i]);
                    if (magAttr != null)
                    {
                        ArsenalOverhaulCore.StripAllRecipesFromAttr(im, magAttr);
                    }
                }
            }

            float dmgScale = Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDamageScale.Value, 0.1f, 10.0f);
            float durScale = Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDurabilityScale.Value, 0.1f, 10.0f);

            (int customId, int templateId, int sizeX, int sizeY, float dmg, float hp, float intv, float rng, float noise, float ang, float rec, float rel, float mspd, float bspd, float temp, float wt, float price, float rarity, bool plusOne, (int id, float count)[] dis)[] weaponSpecs =
            {
                (IdGunVector45, 424, 5, 3, 190f, 580f, 0.052f, 24f, 36f, 3.5f, 0.14f, 1.9f, 0.97f, 295f, 1.0f, 2.7f, 1680f, 0.885f, true, new[] { (61, 1f), (34, 2f), (35, 2f) }),
                (IdGunBenelliM4, 400, 7, 3, 540f, 560f, 0.26f, 25f, 44f, 7.8f, 0.34f, 2.6f, 0.91f, 290f, 3.2f, 3.8f, 1580f, 0.885f, true, new[] { (61, 1f), (59, 2f), (35, 2f) }),
                (IdGunScarH, 430, 7, 3, 335f, 620f, 0.098f, 48f, 52f, 1.9f, 0.34f, 2.1f, 0.89f, 715f, 2.0f, 3.7f, 2180f, 0.905f, true, new[] { (61, 2f), (59, 2f), (35, 2f) }),
                (IdGunSvd, 440, 8, 3, 480f, 540f, 0.28f, 62f, 56f, 1.00f, 0.50f, 2.3f, 0.86f, 765f, 2.8f, 4.3f, 2450f, 0.915f, true, new[] { (61, 2f), (59, 2f), (35, 2f), (0, 1f) }),
                (IdGunP90, 402, 5, 3, 168f, 600f, 0.067f, 32f, 35f, 2.4f, 0.12f, 2.2f, 0.98f, 590f, 1.0f, 2.6f, 1820f, 0.895f, true, new[] { (61, 1f), (34, 3f), (35, 2f) }),
                (IdGunAa12, 464, 7, 3, 500f, 680f, 0.20f, 23f, 48f, 8.6f, 0.24f, 2.5f, 0.85f, 275f, 2.6f, 4.7f, 2380f, 0.920f, false, new[] { (61, 2f), (59, 2f), (34, 2f), (35, 2f) }),
                (IdGunAn94, 403, 7, 3, 232f, 560f, 0.10f, 44f, 44f, 2.0f, 0.18f, 2.1f, 0.90f, 710f, 1.5f, 3.85f, 2120f, 0.900f, true, new[] { (61, 2f), (59, 2f), (34, 1f), (35, 2f) }),
                (IdGunAwm, 440, 8, 3, 780f, 520f, 0.85f, 78f, 66f, 0.65f, 0.64f, 2.4f, 0.82f, 860f, 4.2f, 6.5f, 2880f, 0.930f, true, new[] { (61, 2f), (59, 3f), (34, 1f), (35, 2f) }),
                (IdGunPkm, 421, 8, 3, 345f, 1040f, 0.092f, 50f, 58f, 2.55f, 0.22f, 3.7f, 0.73f, 755f, 2.0f, 7.5f, 3680f, 0.940f, false, new[] { (61, 3f), (59, 3f), (35, 2f), (0, 1f) }),
                (IdGunM240b, 421, 8, 3, 330f, 1120f, 0.088f, 50f, 57f, 2.25f, 0.19f, 3.5f, 0.70f, 745f, 1.8f, 8.8f, 3820f, 0.942f, false, new[] { (61, 3f), (59, 4f), (34, 1f), (35, 2f) }),
                (IdGunM82a1, 445, 9, 3, 1680f, 520f, 0.55f, 102f, 94f, 0.68f, 0.70f, 3.0f, 0.68f, 890f, 5.0f, 13.5f, 8200f, 0.958f, true, new[] { (61, 3f), (59, 4f), (35, 3f) }),
                (IdGunHk416, 403, 7, 3, 232f, 640f, 0.070f, 43f, 40f, 1.95f, 0.14f, 1.9f, 0.93f, 705f, 1.2f, 3.5f, 2260f, 0.900f, true, new[] { (61, 2f), (59, 2f), (34, 1f), (35, 2f) }),
                (IdGunMosin, 441, 8, 3, 590f, 640f, 0.72f, 74f, 60f, 0.78f, 0.58f, 2.5f, 0.86f, 815f, 3.6f, 4.0f, 1650f, 0.800f, false, new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) }),
                (IdGunSks, 431, 7, 3, 315f, 620f, 0.15f, 48f, 47f, 1.55f, 0.21f, 3.5f, 0.91f, 640f, 1.6f, 3.85f, 1480f, 0.840f, false, new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) }),
                (IdGunIndGaussRail, 465, 9, 3, 1850f, 950f, 0.78f, 78f, 42f, 0.20f, 0.34f, 2.8f, 0.84f, 1350f, 2.8f, 6.8f, 6800f, 0.988f, false, new[] { (66, 2f), (61, 2f), (86, 1f) }),
                (IdGunIndMinigunVulcan, 421, 9, 4, 255f, 2400f, 0.040f, 44f, 72f, 3.6f, 0.14f, 5.2f, 0.70f, 680f, 0.55f, 11.5f, 7800f, 0.992f, false, new[] { (66, 3f), (61, 3f), (1082, 1f) }),
                (IdGunIndPulseLaser, 403, 7, 3, 385f, 1150f, 0.090f, 56f, 18f, 0.30f, 0.04f, 2.4f, 0.93f, 1600f, 1.3f, 4.2f, 6400f, 0.988f, false, new[] { (66, 2f), (28, 2f), (86, 1f) }),
                (IdGunIndAcidThrower, 400, 7, 3, 165f, 980f, 0.115f, 16.5f, 24f, 3.5f, 0.04f, 3.0f, 0.88f, 300f, 0.9f, 5.6f, 5800f, 0.985f, false, new[] { (59, 3f), (61, 2f), (1205, 1f) }),
                (IdGunDeagle50, 405, 3, 2, 295f, 520f, 0.24f, 30f, 44f, 1.85f, 0.42f, 1.85f, 1.02f, 540f, 2.2f, 1.95f, 1480f, 0.880f, true, new[] { (61, 1f), (59, 2f), (35, 1f) }),
                (IdGunFiveseven, 405, 3, 2, 155f, 560f, 0.12f, 34f, 32f, 1.45f, 0.14f, 1.65f, 1.04f, 680f, 1.2f, 0.78f, 1320f, 0.870f, true, new[] { (61, 1f), (34, 2f), (35, 1f) }),
                (IdGunKar98k, 441, 8, 3, 630f, 660f, 0.74f, 76f, 62f, 0.72f, 0.56f, 2.4f, 0.88f, 830f, 3.4f, 3.95f, 1520f, 0.820f, false, new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) }),
                (IdGunKsg12, 400, 5, 3, 590f, 640f, 0.56f, 24f, 46f, 7.2f, 0.38f, 3.1f, 0.95f, 295f, 2.8f, 3.15f, 1780f, 0.880f, true, new[] { (61, 1f), (34, 2f), (59, 2f) }),
                (IdGunQbz191, 403, 7, 3, 255f, 680f, 0.078f, 46f, 41f, 1.55f, 0.13f, 1.95f, 0.94f, 760f, 1.25f, 3.45f, 2340f, 0.905f, true, new[] { (61, 2f), (59, 2f), (34, 2f), (35, 2f) }),
                (IdGunUmp45, 424, 5, 3, 215f, 600f, 0.098f, 28f, 36f, 2.8f, 0.16f, 1.85f, 0.98f, 360f, 1.1f, 2.35f, 1560f, 0.865f, true, new[] { (61, 1f), (34, 2f), (35, 2f) }),
                (IdGunRpg7, 445, 8, 3, 2600f, 750f, 1.10f, 68f, 92f, 1.50f, 0.78f, 3.2f, 0.78f, 160f, 4.5f, 6.4f, 5400f, 0.952f, false, new[] { (61, 2f), (59, 4f), (35, 2f), (0, 1f) }),
                (IdGunNtw20, 445, 9, 4, 2450f, 680f, 0.92f, 110f, 98f, 0.50f, 0.85f, 3.4f, 0.64f, 960f, 5.5f, 16.5f, 9200f, 0.965f, true, new[] { (61, 4f), (59, 5f), (35, 3f) }),
                (IdGunIndPlasmaPlx9, 465, 9, 3, 1380f, 1080f, 0.72f, 66f, 48f, 0.45f, 0.36f, 3.0f, 0.80f, 720f, 3.0f, 7.6f, 7600f, 0.990f, false, new[] { (66, 2f), (61, 3f), (86, 1f) }),
                (IdGunIndArcCannon, 403, 7, 3, 420f, 1100f, 0.36f, 38f, 32f, 0.65f, 0.12f, 2.6f, 0.90f, 1200f, 1.5f, 4.8f, 6900f, 0.989f, false, new[] { (66, 2f), (28, 3f), (86, 1f) }),
                (IdGunIndThermiteFlamer, 400, 7, 3, 195f, 1020f, 0.095f, 18.5f, 30f, 3.0f, 0.04f, 3.1f, 0.86f, 320f, 1.4f, 5.9f, 6600f, 0.988f, false, new[] { (59, 3f), (61, 2f), (66, 1f) })
            };

            for (int i = 0; i < weaponSpecs.Length; i++)
            {
                var ws = weaponSpecs[i];
                var rw = ArsenalOverhaulCore.TryGetAttr(im, ws.customId)?.TryCast<ItemAttr_RangedWeapon>();
                if (rw == null) continue;

                rw.itemSize = new Vector2Int(ws.sizeX, ws.sizeY);

                var tpl = ArsenalOverhaulCore.TryGetAttr(im, ws.templateId)?.TryCast<ItemAttr_RangedWeapon>()
                       ?? (ws.templateId == 465 ? ArsenalOverhaulCore.TryGetAttr(im, 445)?.TryCast<ItemAttr_RangedWeapon>() : null);
                if (tpl != null)
                {
                    if (string.IsNullOrEmpty(rw.bulletPrefabName)) rw.bulletPrefabName = tpl.bulletPrefabName;
                    if (string.IsNullOrEmpty(rw.fireClip)) rw.fireClip = tpl.fireClip;
                    if (string.IsNullOrEmpty(rw.fillingClip)) rw.fillingClip = tpl.fillingClip;
                    if (string.IsNullOrEmpty(rw.reloadClip)) rw.reloadClip = tpl.reloadClip;
                    if (string.IsNullOrEmpty(rw.reloadFinishedClip)) rw.reloadFinishedClip = tpl.reloadFinishedClip;
                    if (string.IsNullOrEmpty(rw.boltActionClip)) rw.boltActionClip = tpl.boltActionClip;
                }

                // 强制覆盖 4 把联动枪的关键类型、供弹、子弹预制体与新近精修后的终局数值（彻底清除旧磁盘缓存与模板 fillingClip 遗留）
                if (ws.customId == IdGunIndGaussRail)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.SemiAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndTungstenDart;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndGauss8)) rw.defaultMagazineId = IdMagIndGauss8;
                    rw.magazineSize = 8;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "RailgunBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunIndMinigunVulcan)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmo762x51;
                    if (IsValidModRuntimeId(IdShell762x51)) rw.shellId = IdShell762x51;
                    if (IsValidModRuntimeId(IdMagIndVulcan300)) rw.defaultMagazineId = IdMagIndVulcan300;
                    rw.magazineSize = 300;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "7.62mmBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunIndPulseLaser)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndFusionCell;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndLaser40)) rw.defaultMagazineId = IdMagIndLaser40;
                    rw.magazineSize = 40;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "RailgunBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunIndAcidThrower)
                {
                    rw.weaponType = RangedWeaponType.ShotGun;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.FullAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndBioAcidCan;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndAcid25)) rw.defaultMagazineId = IdMagIndAcid25;
                    rw.magazineSize = 25;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "ShotgunBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunDeagle50)
                {
                    rw.weaponType = RangedWeaponType.Pistol;
                    rw.weaponSlotSize = WeaponSlotSize.SmallWeapon;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmo50Ae;
                    if (IsValidModRuntimeId(IdShell50Ae)) rw.shellId = IdShell50Ae;
                    if (IsValidModRuntimeId(IdMagDeagle_7)) rw.defaultMagazineId = IdMagDeagle_7;
                    rw.magazineSize = 7;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "45ACPBullet";
                }
                else if (ws.customId == IdGunFiveseven)
                {
                    rw.weaponType = RangedWeaponType.Pistol;
                    rw.weaponSlotSize = WeaponSlotSize.SmallWeapon;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmo57x28;
                    if (IsValidModRuntimeId(IdShell57x28)) rw.shellId = IdShell57x28;
                    if (IsValidModRuntimeId(IdMagFiveseven_20)) rw.defaultMagazineId = IdMagFiveseven_20;
                    rw.magazineSize = 20;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "5.56mmBullet";
                }
                else if (ws.customId == IdGunKar98k)
                {
                    rw.ammoId = IdAmmo762x51;
                    if (IsValidModRuntimeId(IdShell762x51)) rw.shellId = IdShell762x51;
                }
                else if (ws.customId == IdGunKsg12)
                {
                    rw.weaponType = RangedWeaponType.ShotGun;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.BoltAction;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.BuiltIn;
                    rw.ammoId = 100;
                    rw.shellId = 1000;
                    rw.defaultMagazineId = 0;
                    rw.magazineSize = 14;
                    rw.bulletNumber = 16;
                    rw.bulletPrefabName = "ShotgunBullet";
                }
                else if (ws.customId == IdGunQbz191)
                {
                    rw.ammoId = IdAmmo58x42;
                    if (IsValidModRuntimeId(IdShell58x42)) rw.shellId = IdShell58x42;
                }
                else if (ws.customId == IdGunUmp45)
                {
                    rw.ammoId = 107;
                    rw.shellId = 1007;
                    if (IsValidModRuntimeId(IdMagUmp45_25)) rw.defaultMagazineId = IdMagUmp45_25;
                    rw.magazineSize = 25;
                    rw.bulletPrefabName = "45ACPBullet";
                }
                else if (ws.customId == IdGunRpg7)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.BuiltIn;
                    rw.ammoId = IdAmmoPg7vRocket;
                    rw.shellId = -1;
                    rw.defaultMagazineId = 0;
                    rw.magazineSize = 1;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "50BMGBullet";
                }
                else if (ws.customId == IdGunNtw20)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.BoltAction;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmo20x82mm;
                    rw.shellId = IsValidModRuntimeId(IdShell20x82) ? IdShell20x82 : -1;
                    if (IsValidModRuntimeId(IdMagNtw20_3)) rw.defaultMagazineId = IdMagNtw20_3;
                    rw.magazineSize = 3;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "50BMGBullet";
                }
                else if (ws.customId == IdGunIndPlasmaPlx9)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.SemiAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndPlasmaCore;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndPlasma12)) rw.defaultMagazineId = IdMagIndPlasma12;
                    rw.magazineSize = 12;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "RailgunBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunIndArcCannon)
                {
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.SemiAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndArcCap;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndArc24)) rw.defaultMagazineId = IdMagIndArc24;
                    rw.magazineSize = 24;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "RailgunBullet";
                    rw.fillingClip = "";
                }
                else if (ws.customId == IdGunIndThermiteFlamer)
                {
                    rw.weaponType = RangedWeaponType.ShotGun;
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.FullAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.Magazine;
                    rw.ammoId = IdAmmoIndThermiteFuel;
                    rw.shellId = -1;
                    if (IsValidModRuntimeId(IdMagIndThermite40)) rw.defaultMagazineId = IdMagIndThermite40;
                    rw.magazineSize = 40;
                    rw.bulletNumber = 1;
                    rw.bulletPrefabName = "ShotgunBullet";
                    rw.fillingClip = "";
                }

                if (!_polishedWeaponPtrs.Contains(rw.Pointer))
                {
                    _polishedWeaponPtrs.Add(rw.Pointer);
                    rw.damage = ws.dmg * dmgScale;
                    rw.hp = ws.hp * durScale;
                    rw.fireInterval = ws.intv;
                    rw.fireRange = ws.rng;
                    rw.noiseRange = ws.noise;
                    rw.fireAngle = ws.ang;
                    rw.recoilIntensity = ws.rec;
                    rw.reloadTime = ws.rel;
                    rw.moveSpeedFloat = ws.mspd;
                    rw.bulletSpeed = ws.bspd;
                    rw.temperaturePerShot = ws.temp;
                    rw.weight = ws.wt;
                    rw.itemPrice = ws.price;
                    rw.itemRarity = ws.rarity;
                    rw.ammoPlusOne = ws.plusOne;
                }
                else if (ws.customId == IdGunIndGaussRail || ws.customId == IdGunIndMinigunVulcan ||
                         ws.customId == IdGunIndPulseLaser || ws.customId == IdGunIndAcidThrower)
                {
                    rw.damage = ws.dmg * dmgScale;
                    rw.hp = ws.hp * durScale;
                    rw.fireInterval = ws.intv;
                    rw.fireRange = ws.rng;
                    rw.noiseRange = ws.noise;
                    rw.fireAngle = ws.ang;
                    rw.recoilIntensity = ws.rec;
                    rw.reloadTime = ws.rel;
                    rw.moveSpeedFloat = ws.mspd;
                    rw.bulletSpeed = ws.bspd;
                    rw.temperaturePerShot = ws.temp;
                    rw.weight = ws.wt;
                    rw.itemPrice = ws.price;
                    rw.itemRarity = ws.rarity;
                    rw.ammoPlusOne = ws.plusOne;
                }
                EnsureDisassembleData(rw, ws.dis);
                if (ws.customId == IdGunScarH && IsValidModRuntimeId(IdShell762x51)) rw.shellId = IdShell762x51;
                if (ws.customId == IdGunM240b && IsValidModRuntimeId(IdShell762x51)) rw.shellId = IdShell762x51;
                if (ws.customId == IdGunSvd && IsValidModRuntimeId(IdShell762x54r)) rw.shellId = IdShell762x54r;
                if (ws.customId == IdGunPkm && IsValidModRuntimeId(IdShell762x54r)) rw.shellId = IdShell762x54r;
                if (ws.customId == IdGunMosin && IsValidModRuntimeId(IdShell762x54r)) rw.shellId = IdShell762x54r;
                if (ws.customId == IdGunAn94 && IsValidModRuntimeId(IdShell545x39)) rw.shellId = IdShell545x39;
                if (ws.customId == IdGunP90 && IsValidModRuntimeId(IdShell57x28)) rw.shellId = IdShell57x28;
                if (ws.customId == IdGunIndMinigunVulcan && IsValidModRuntimeId(IdShell762x51)) rw.shellId = IdShell762x51;
                if (rw.shellId == 0) rw.shellId = -1; // 永久防线：ZED ZONE 引擎中 shellId==0 会退木头（ID=0），无壳必须为 -1
                var modArr = rw.partModifiable;
                if (modArr == null || modArr.Length < 3)
                {
                    modArr = new Il2CppStructArray<bool>(3);
                    rw.partModifiable = modArr;
                }
                modArr[0] = ws.customId == IdGunVector45 ||
                            ws.customId == IdGunBenelliM4 ||
                            ws.customId == IdGunScarH ||
                            ws.customId == IdGunSvd ||
                            ws.customId == IdGunP90 ||
                            ws.customId == IdGunAa12 ||
                            ws.customId == IdGunAwm ||
                            ws.customId == IdGunHk416 ||
                            ws.customId == IdGunIndGaussRail ||
                            ws.customId == IdGunDeagle50 ||
                            ws.customId == IdGunFiveseven ||
                            ws.customId == IdGunKar98k ||
                            ws.customId == IdGunKsg12 ||
                            ws.customId == IdGunQbz191 ||
                            ws.customId == IdGunUmp45 ||
                            ws.customId == IdGunIndPlasmaPlx9 ||
                            ws.customId == IdGunIndArcCannon ||
                            ws.customId == IdGunIndThermiteFlamer;
                modArr[1] = ws.customId != IdGunIndMinigunVulcan && ws.customId != IdGunRpg7;
                modArr[2] = ws.customId == IdGunVector45 ||
                            ws.customId == IdGunBenelliM4 ||
                            ws.customId == IdGunScarH ||
                            ws.customId == IdGunAn94 ||
                            ws.customId == IdGunHk416 ||
                            ws.customId == IdGunIndGaussRail ||
                            ws.customId == IdGunIndPulseLaser ||
                            ws.customId == IdGunIndAcidThrower ||
                            ws.customId == IdGunQbz191 ||
                            ws.customId == IdGunUmp45 ||
                            ws.customId == IdGunIndPlasmaPlx9 ||
                            ws.customId == IdGunIndArcCannon ||
                            ws.customId == IdGunIndThermiteFlamer;
                ApplyCalibratedOffsetsToAttr(ws.customId, rw);
                ArsenalOverhaulCore.InvalidateDescCache(rw);
            }
            try { ItemManager.ClearItemDataSpriteCache(); } catch { }
        }


        internal static void SyncAmmoMagRuntimePolish(ItemManager im, int itemId, int sizeX, int sizeY, float weight, float price, float rarity, (int id, float count)[] dis)
        {
            var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
            if (attr == null) return;
            attr.itemSize = new Vector2Int(sizeX, sizeY);
            attr.weight = weight;
            attr.itemPrice = price;
            attr.itemRarity = rarity;
            if (dis != null && dis.Length > 0)
            {
                EnsureDisassembleData(attr, dis);
            }
            ArsenalOverhaulCore.InvalidateDescCache(attr);
        }

        internal static void EnsureDisassembleData(ItemAttr attr, params (int id, float count)[] items)
        {
            if (attr == null || items == null || items.Length == 0) return;
            if (attr.disassembleData != null && attr.disassembleData.disassembledItems != null && attr.disassembleData.disassembledItems.Count > 0)
            {
                return;
            }
            var dd = attr.disassembleData ?? new DisassembleData();
            var list = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            for (int i = 0; i < items.Length; i++)
            {
                int ingId = items[i].id;
                float cnt = items[i].count;
                if (ingId < 0 || cnt <= 0f) continue; // 木材 itemId == 0，严禁写 <= 0
                var entry = new RecipeItemData();
                entry.itemId = ingId;
                entry.itemNumber = cnt;
                list.Add(entry);
            }
            dd.disassembledItems = list;
            if (dd.requiredTools == null)
            {
                dd.requiredTools = new Il2CppSystem.Collections.Generic.List<int>();
            }
            dd.requareGrinder = false;
            attr.disassembleData = dd;
        }

        internal static Sprite LoadPngSprite(string pngPath, int ppu, Vector2 pivot)
        {
            if (!File.Exists(pngPath)) return null;
            byte[] rawBytes = File.ReadAllBytes(pngPath);
            var il2cppBytes = new Il2CppStructArray<byte>(rawBytes.Length);
            for (int b = 0; b < rawBytes.Length; b++)
            {
                il2cppBytes[b] = rawBytes[b];
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (!ImageConversion.LoadImage(tex, il2cppBytes, false))
            {
                return null;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, ppu);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedUnityObjects.Add(tex);
            _pinnedUnityObjects.Add(sp);
            return sp;
        }

        internal static void EnsureShellCasingsRegistered(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;
            if (!ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value) return;

            EnsureIdsComputed();
            if (!IsValidModRuntimeId(IdShell762x51) || !IsValidModRuntimeId(IdShell762x54r) ||
                !IsValidModRuntimeId(IdShell545x39) || !IsValidModRuntimeId(IdShell57x28) ||
                !IsValidModRuntimeId(IdShell50Ae) || !IsValidModRuntimeId(IdShell58x42) ||
                !IsValidModRuntimeId(IdShell20x82))
            {
                ZedArsenalPlugin.LogSource?.LogError("[ZedArsenal] 弹壳 runtimeId 计算非法，跳过注册。");
                return;
            }

            string assetsDir = ResolveAssetsDir();
            RegisterSingleShellCasing(
                im, assetsDir, IdShell762x51, GUID_SHELL_762X51,
                "shell_762x51.png", 48,
                "7.62x51mm 弹壳", "7.62x51mm Casing",
                "北约标准 7.62x51mm 无底缘瓶颈黄铜弹壳，收集后可在复装台重新压装为 7.62x51mm NATO 步枪弹，也可在熔炉回炉熔炼。",
                "Rimless bottleneck 7.62x51mm NATO brass casing. Can be reloaded into live 7.62x51mm rounds at a reloading bench or melted down.",
                0.003f, 1.0f, 6);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell762x54r, GUID_SHELL_762X54R,
                "shell_762x54r.png", 48,
                "7.62x54mmR 弹壳", "7.62x54mmR Casing",
                "俄制 7.62x54mmR 凸缘覆铜弹壳，收集后可在复装台重新压装为 7.62x54mmR 步枪弹，也可在熔炉回炉熔炼。",
                "Rimmed 7.62x54mmR copper-washed casing. Can be reloaded into live 7.62x54mmR rounds at a reloading bench or melted down.",
                0.0032f, 1.2f, 5);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell545x39, GUID_SHELL_545X39,
                "shell_545x39.png", 48,
                "5.45x39mm 弹壳", "5.45x39mm Casing",
                "俄制 5.45x39mm 漆钢无底缘瓶颈弹壳，收集后可在复装台重新压装为 5.45x39mm 突击步枪弹，也可在熔炉回炉熔炼。",
                "Lacquer-coated steel 5.45x39mm bottleneck casing. Can be reloaded into live 5.45x39mm rounds at a reloading bench or melted down.",
                0.002f, 0.4f, 8);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell57x28, GUID_SHELL_57X28,
                "shell_57x28.png", 48,
                "5.7x28mm 弹壳", "5.7x28mm Casing",
                "FN 5.7x28mm 细长瓶颈黄铜个人防卫弹壳，收集后可在复装台重新压装为 5.7x28mm 穿甲弹，也可在熔炉回炉熔炼。",
                "Slender bottleneck 5.7x28mm PDW brass casing. Can be reloaded into 5.7x28mm AP rounds at a reloading bench or melted down.",
                0.0015f, 0.4f, 10);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell50Ae, GUID_SHELL_50AE,
                "shell_50ae.png", 44,
                ".50 AE 弹壳", ".50 AE Casing",
                "大口径半凸缘重型 .50 AE 黄铜弹壳，收集后可在复装台重新压装为 .50 AE 大威力手枪弹，也可回炉熔炼。",
                "Heavy rebated-rim .50 Action Express brass casing. Can be reloaded at a reloading bench or melted down.",
                0.0045f, 1.4f, 5);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell58x42, GUID_SHELL_58X42,
                "shell_58x42.png", 48,
                "5.8×42mm 弹壳", "5.8x42mm Casing",
                "无底缘瓶颈制式 5.8×42mm 覆铜/漆钢单发步枪弹壳，收集后可在复装台重新压装为 5.8×42mm 钢芯弹。",
                "Bottleneck 5.8x42mm standard rifle casing. Can be reloaded into 5.8x42mm steel-core rounds at a reloading bench.",
                0.0022f, 0.6f, 8);

            RegisterSingleShellCasing(
                im, assetsDir, IdShell20x82, GUID_SHELL_20X82,
                "shell_20x82.png", 44,
                "20×82mm 炮弹壳", "20x82mm Cannon Casing",
                "专用于 NTW-20 反器材炮狙的厚壁 20×82mm 重型黄铜机炮弹壳，退壳铿锵清脆，也可在熔炉回炉熔炼高纯金属。",
                "Heavy-walled 20x82mm brass autocannon casing ejected by the NTW-20 anti-materiel cannon, suitable for brass salvage or smelting.",
                0.032f, 8.0f, 2);
        }

        private static void RegisterSingleShellCasing(
            ItemManager im, string assetsDir, int id, string guid,
            string pngFile, int ppu, string nameCn, string nameEn,
            string descCn, string descEn, float weight, float price, int craftOut)
        {
            if (!IsValidModRuntimeId(id)) return;

            ItemAttr attr = null;
            if (!_customShellAttrs.TryGetValue(id, out attr) || attr == null)
            {
                var tpl = ArsenalOverhaulCore.TryGetAttr(im, 1005) ?? ArsenalOverhaulCore.TryGetAttr(im, 1004);
                attr = tpl != null ? UnityEngine.Object.Instantiate(tpl) : ScriptableObject.CreateInstance<ItemAttr>();
                attr.hideFlags = HideFlags.HideAndDontSave;
                _pinnedUnityObjects.Add(attr);
                _customShellAttrs[id] = attr;
            }

            attr.name = id.ToString();
            attr.itemId = id;
            attr.modGuid = guid;
            attr.isMissingMod = false;
            attr.itemType = ItemType.Material;
            attr.itemName = nameCn;
            attr.itemDescription = descCn;
            attr.itemSize = new Vector2Int(1, 1);
            attr.stackNumber = 100;
            attr.weight = weight;
            attr.itemPrice = price;
            attr.itemRarity = 1.0f;
            attr.hiddenItem = false;
            attr.generateItemInRoom = false;
            attr.generateItemInField = false;
            attr.generateItemInCoastFloat = 0f;
            attr.unlockByDefault = true;

            var recipe = ArsenalOverhaulCore.CreateReloadingRecipe(id, craftOut, (9, 1f));
            var rArr = new Il2CppReferenceArray<RecipeData>(1);
            rArr[0] = recipe;
            attr.recipeDataAry = rArr;

            im.itemAttrDic[id] = attr;

            if (im.itemTypeAttrDic != null)
            {
                Il2CppSystem.Collections.Generic.List<ItemAttr> matList = null;
                if (im.itemTypeAttrDic.ContainsKey(ItemType.Material))
                {
                    matList = im.itemTypeAttrDic[ItemType.Material];
                }
                else
                {
                    matList = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
                    im.itemTypeAttrDic[ItemType.Material] = matList;
                }

                if (matList != null)
                {
                    bool found = false;
                    for (int i = 0; i < matList.Count; i++)
                    {
                        if (matList[i] != null && matList[i].itemId == id)
                        {
                            matList[i] = attr;
                            found = true;
                            break;
                        }
                    }
                    if (!found) matList.Add(attr);
                }
            }

            ArsenalOverhaulCore.AppendRecipeToGlobalList(im, recipe);
            ArsenalOverhaulCore.RegisterAutoUnlock(id);

            try
            {
                string cnCode = !string.IsNullOrEmpty(LanguageRegistry.CnCode) ? LanguageRegistry.CnCode : "zh-CN";
                string enCode = !string.IsNullOrEmpty(LanguageRegistry.EnCode) ? LanguageRegistry.EnCode : "en";

                var cnLocale = new ModLocaleData();
                cnLocale.langCode = cnCode;
                cnLocale.modGuid = guid;
                cnLocale.itemName = nameCn;
                cnLocale.itemDescription = descCn;
                ModLocaleManager.UpdateCache(guid, cnLocale);

                var enLocale = new ModLocaleData();
                enLocale.langCode = enCode;
                enLocale.modGuid = guid;
                enLocale.itemName = nameEn;
                enLocale.itemDescription = descEn;
                ModLocaleManager.UpdateCache(guid, enLocale);

                ModLocaleManager.ApplyLocaleToAttr(guid, id);
            }
            catch { }

            ArsenalOverhaulCore.InvalidateDescCache(attr);

            if (!_shellSprites.TryGetValue(id, out var sp) || sp == null)
            {
                sp = LoadPngSprite(Path.Combine(assetsDir, pngFile), ppu, new Vector2(0.5f, 0.5f));
                if (sp != null)
                {
                    _shellSprites[id] = sp;
                }
                else
                {
                    ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 缺少弹壳贴图资源: {Path.Combine(assetsDir, pngFile)}");
                }
            }

            if (sp != null)
            {
                ModSpriteRegistry.Register(id, "Main", sp);
                ModSpriteRegistry.RegisterPPU(id, ppu);
            }
        }


        private static void ApplyMagazineTopLipPivots(string assetsDir)
        {
            (int id, string file, int ppu, float px, float py)[] mags =
            {
                (IdMagVector33, "mag_vector33.png", 128, 0.50f, 0.88f),
                (IdMagScar20, "mag_scarh20.png", 96, 0.50f, 0.88f),
                (IdMagSvd10, "mag_svd10.png", 96, 0.50f, 0.88f),
                (IdMagP90_50, "mag_p90_50.png", 128, 0.50f, 0.50f),
                (IdMagAa12_20, "mag_aa12_20.png", 96, 0.38f, 0.88f),
                (IdMagAn94_30, "mag_an94_30.png", 112, 0.40f, 0.88f),
                (IdMagAwm_5, "mag_awm_5.png", 96, 0.46f, 0.86f),
                (IdMagPkm_100, "mag_pkm_100.png", 64, 0.46f, 0.72f),
                (IdMagM240b_100, "mag_m240b_100.png", 64, 0.48f, 0.72f),
                (IdMagM82_10, "mag_m82_10.png", 80, 0.48f, 0.84f),
                (IdMagHk416_30, "mag_hk416_30.png", 104, 0.44f, 0.88f),
                (IdMagIndVulcan300, "mag_ind_vulcan_300.png", 128, 0.50f, 0.80f),
                (IdMagIndGauss8, "mag_ind_gauss_8.png", 96, 0.50f, 0.88f),
                (IdMagIndLaser40, "mag_ind_laser_40.png", 104, 0.50f, 0.88f),
                (IdMagIndAcid25, "mag_ind_acid_25.png", 96, 0.50f, 0.90f),
                (IdMagDeagle_7, "mag_deagle_7.png", 128, 0.50f, 0.88f),
                (IdMagFiveseven_20, "mag_fiveseven_20.png", 128, 0.50f, 0.88f),
                (IdMagQbz191_30, "mag_qbz191_30.png", 104, 0.50f, 0.88f),
                (IdMagUmp45_25, "mag_ump45_25.png", 112, 0.50f, 0.88f),
                (IdMagNtw20_3, "mag_ntw20_3.png", 104, 0.50f, 0.88f),
                (IdMagIndPlasma12, "mag_ind_plasma_12.png", 96, 0.50f, 0.88f),
                (IdMagIndArc24, "mag_ind_arc_24.png", 96, 0.50f, 0.88f),
                (IdMagIndThermite40, "mag_ind_thermite_40.png", 96, 0.50f, 0.88f)
            };

            for (int i = 0; i < mags.Length; i++)
            {
                int id = mags[i].id;
                if (id < 0) continue;

                if (!_magPivotSprites.TryGetValue(id, out var sp) || sp == null)
                {
                    sp = LoadPngSprite(Path.Combine(assetsDir, mags[i].file), mags[i].ppu, new Vector2(mags[i].px, mags[i].py));
                    if (sp == null) continue;
                    _magPivotSprites[id] = sp;
                }

                ModSpriteRegistry.Register(id, "Main", sp);
                ModSpriteRegistry.RegisterPPU(id, mags[i].ppu);
            }
        }

        private static string BuildAmmoJson(
            string guid, int modRuntimeId, int w, int h, int ppu, int sizeX, int sizeY, string nameCn, string nameEn, string descCn, string descEn,
            float rarity, float weight, float price, int stack, int craftPlatform, int craftOut, (int id, float count)[] recipe,
            bool hiddenItem = false, bool generateInRoom = true)
        {
            if (!IsValidModRuntimeId(modRuntimeId))
                throw new InvalidOperationException($"[ZedArsenal] 非法 Ammo runtimeId={modRuntimeId} ({guid})");

            var sb = new StringBuilder(1024);
            sb.AppendLine("{");
            sb.AppendLine("  \"modType\": \"Ammo\",");
            sb.AppendLine($"  \"modGuid\": \"{EscapeJson(guid)}\",");
            sb.AppendLine($"  \"runtimeId\": {modRuntimeId},");
            sb.AppendLine("  \"publishMode\": 0,");
            sb.AppendLine("  \"targetNativeItemId\": 0,");
            sb.AppendLine("  \"primaryLangCode\": \"\",");
            sb.AppendLine("  \"spritePath\": \"sprite.png\",");
            sb.AppendLine($"  \"ppu\": {ppu},");
            sb.AppendLine("  \"spriteRegions\": [");
            sb.AppendLine($"    {{ \"slotName\": \"Main\", \"region\": {{ \"x\": 0, \"y\": 0, \"w\": {w}, \"h\": {h} }} }}");
            sb.AppendLine("  ],");
            sb.AppendLine($"  \"itemName\": \"{EscapeJson(nameCn)}\",");
            sb.AppendLine($"  \"itemName_EN\": \"{EscapeJson(nameEn)}\",");
            sb.AppendLine($"  \"itemDescription\": \"{EscapeJson(descCn)}\",");
            sb.AppendLine($"  \"itemDescription_EN\": \"{EscapeJson(descEn)}\",");
            sb.AppendLine($"  \"itemRarity\": {F(rarity)},");
            sb.AppendLine($"  \"hiddenItem\": {(hiddenItem ? "true" : "false")},");
            sb.AppendLine($"  \"itemInventorySizeX\": {sizeX},");
            sb.AppendLine($"  \"itemInventorySizeY\": {sizeY},");
            sb.AppendLine($"  \"generateItemInRoom\": {(generateInRoom ? "true" : "false")},");
            sb.AppendLine("  \"generateItemInField\": false,");
            sb.AppendLine("  \"generateItemInCoastFloat\": 0.0,");
            sb.AppendLine($"  \"weight\": {F(weight)},");
            sb.AppendLine($"  \"itemPrice\": {F(price)},");
            sb.AppendLine($"  \"stackNumber\": {stack},");
            int effectivePlat = (recipe != null && recipe.Length > 0) ? craftPlatform : 0;
            AppendRecipeArray(sb, "craftRecipeItems", recipe);
            sb.AppendLine($"  \"craftPlatform\": {effectivePlat},");
            sb.AppendLine("  \"craftAudioType\": 2,");
            sb.AppendLine($"  \"craftOutputNumber\": {craftOut},");
            sb.AppendLine("  \"repairRecipeItems\": [],");
            sb.AppendLine("  \"ammoNumber\": 1,");
            sb.AppendLine("  \"ammoBaseDamage\": 0.0");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string BuildMagazineJson(
            string guid, int modRuntimeId, int w, int h, int ppu, int sizeX, int sizeY, string nameCn, string nameEn, string descCn, string descEn,
            float rarity, float weight, float price, int ammoId, int magSize, float durCost, int magFit,
            int craftPlatform, (int id, float count)[] recipe,
            bool hiddenItem = false, bool generateInRoom = true)
        {
            if (!IsValidModRuntimeId(modRuntimeId))
                throw new InvalidOperationException($"[ZedArsenal] 非法 Magazine runtimeId={modRuntimeId} ({guid})");

            var sb = new StringBuilder(1200);
            sb.AppendLine("{");
            sb.AppendLine("  \"modType\": \"Magazine\",");
            sb.AppendLine($"  \"modGuid\": \"{EscapeJson(guid)}\",");
            sb.AppendLine($"  \"runtimeId\": {modRuntimeId},");
            sb.AppendLine("  \"publishMode\": 0,");
            sb.AppendLine("  \"targetNativeItemId\": 0,");
            sb.AppendLine("  \"primaryLangCode\": \"\",");
            sb.AppendLine("  \"spritePath\": \"sprite.png\",");
            sb.AppendLine($"  \"ppu\": {ppu},");
            sb.AppendLine("  \"spriteRegions\": [");
            sb.AppendLine($"    {{ \"slotName\": \"Main\", \"region\": {{ \"x\": 0, \"y\": 0, \"w\": {w}, \"h\": {h} }} }}");
            sb.AppendLine("  ],");
            sb.AppendLine($"  \"itemName\": \"{EscapeJson(nameCn)}\",");
            sb.AppendLine($"  \"itemName_EN\": \"{EscapeJson(nameEn)}\",");
            sb.AppendLine($"  \"itemDescription\": \"{EscapeJson(descCn)}\",");
            sb.AppendLine($"  \"itemDescription_EN\": \"{EscapeJson(descEn)}\",");
            sb.AppendLine($"  \"itemRarity\": {F(rarity)},");
            sb.AppendLine($"  \"hiddenItem\": {(hiddenItem ? "true" : "false")},");
            sb.AppendLine($"  \"itemInventorySizeX\": {sizeX},");
            sb.AppendLine($"  \"itemInventorySizeY\": {sizeY},");
            sb.AppendLine($"  \"generateItemInRoom\": {(generateInRoom ? "true" : "false")},");
            sb.AppendLine("  \"generateItemInField\": false,");
            sb.AppendLine("  \"generateItemInCoastFloat\": 0.0,");
            sb.AppendLine($"  \"weight\": {F(weight)},");
            sb.AppendLine($"  \"itemPrice\": {F(price)},");
            sb.AppendLine("  \"stackNumber\": 0,");
            int effectivePlat = (recipe != null && recipe.Length > 0) ? craftPlatform : 0;
            AppendRecipeArray(sb, "craftRecipeItems", recipe);
            sb.AppendLine($"  \"craftPlatform\": {effectivePlat},");
            sb.AppendLine("  \"craftAudioType\": 2,");
            sb.AppendLine("  \"craftOutputNumber\": 1,");
            AppendRecipeArray(sb, "repairRecipeItems", new[] { (35, 1f) });
            sb.AppendLine($"  \"ammoId\": {ammoId},");
            sb.AppendLine($"  \"magazineSize\": {magSize},");
            sb.AppendLine($"  \"durabilityCostPerShot\": {F(durCost)},");
            sb.AppendLine("  \"sizeFloat\": 1.0,");
            sb.AppendLine($"  \"magazineFit\": {magFit},");
            sb.AppendLine("  \"magazineOffset_x\": 0.0,");
            sb.AppendLine("  \"magazineOffset_y\": 0.0");
            sb.AppendLine("}");
            return sb.ToString();
        }


        private static string BuildAmmo762x51Json() => BuildAmmoJson(
            GUID_AMMO_762X51, IdAmmo762x51, 16, 32, 128, 1, 2,
            "7.62x51mm NATO 弹药", "7.62x51mm NATO Ammo",
            "北约标准全威力步枪弹，初速高、远距离存速与 3 级穿甲能力优异，适用于 SCAR-H 战斗步枪与 M240B 通用机枪，可在复装台用弹壳复装。",
            "Full-power 7.62x51mm NATO cartridge with high velocity and level-3 penetration for the SCAR-H and M240B; reloadable from spent casings.",
            0.58f, 0.014f, 6f, 60, 3, 6, new[] { (IdShell762x51, 6f), (7, 1f) });

        private static string BuildAmmo762x54rJson() => BuildAmmoJson(
            GUID_AMMO_762X54R, IdAmmo762x54r, 16, 32, 128, 1, 2,
            "7.62x54mmR 弹药", "7.62x54mmR Ammo",
            "经典的俄制凸缘全威力步枪/机枪弹，膛压充沛、3 级穿透力强悍，适用于 SVD、PKM 通用重机枪及莫辛-纳甘步枪，可在复装台回收弹壳压制。",
            "Classic rimmed 7.62x54mmR full-power cartridge prized for high velocity and level-3 penetration across the SVD, PKM, and Mosin-Nagant.",
            0.62f, 0.015f, 7f, 50, 3, 5, new[] { (IdShell762x54r, 5f), (7, 1f) });

        private static string BuildAmmo545x39Json() => BuildAmmoJson(
            GUID_AMMO_545X39, IdAmmo545x39, 16, 32, 128, 1, 2,
            "5.45x39mm 弹药", "5.45x39mm Ammo",
            "小口径高速空腔杀伤步枪弹，初速平直、后坐轻微且兼具 2 级穿甲性能，专为 AN-94 突击步枪设计，可在复装台回收弹壳复装。",
            "High-velocity 5.45x39mm cartridge combining flat trajectory, mild recoil, and level-2 armor penetration for the AN-94.",
            0.52f, 0.009f, 4f, 60, 3, 8, new[] { (IdShell545x39, 8f), (7, 1f) });

        private static string BuildAmmo57x28Json() => BuildAmmoJson(
            GUID_AMMO_57X28, IdAmmo57x28, 24, 24, 128, 1, 1,
            "5.7x28mm 穿甲弹", "5.7x28mm AP Ammo",
            "FN 研发的瓶颈小口径个人防卫穿甲弹，弹道平直迅疾、洞穿 2 级护甲，完美适配 FN P90 高容量顶置弹匣。",
            "High-velocity bottleneck 5.7x28mm personal defense AP round engineered for the FN P90.",
            0.55f, 0.006f, 4f, 60, 3, 10, new[] { (IdShell57x28, 10f), (7, 1f) });

        private static string BuildMagVector33Json() => BuildMagazineJson(
            GUID_MAG_VECTOR33, IdMagVector33, 22, 36, 128, 1, 2,
            ".45 Vector 加长弹匣", ".45 Vector 33-Round Mag",
            "专为 .45 ACP 短剑冲锋枪与兼容手枪/副武器打造的 33 发大容量聚合物加长弹匣，可在 3D 塑料打印机制作。",
            "Extended 33-round polymer magazine built for .45 ACP Vector submachine guns and compatible sidearms.",
            0.84f, 0.34f, 85f, 107, 33, 0.04f, 0, 12, new[] { (34, 3f), (35, 1f) });

        private static string BuildMagScar20Json() => BuildMagazineJson(
            GUID_MAG_SCARH20, IdMagScar20, 16, 26, 96, 1, 2,
            "SCAR-H 弹匣", "SCAR-H 20-Round Mag",
            "FN SCAR-H 专用的 20 发 7.62x51mm 重型直插盒式弹匣，可在 3D 塑料打印机制作。",
            "20-round straight box magazine chambered for 7.62x51mm NATO in the FN SCAR-H.",
            0.62f, 0.42f, 55f, IdAmmo762x51, 20, 0.05f, 1, 12, new[] { (34, 3f), (35, 1f) });

        private static string BuildMagSvd10Json() => BuildMagazineJson(
            GUID_MAG_SVD10, IdMagSvd10, 18, 24, 96, 1, 2,
            "SVD 狙击弹匣", "SVD 10-Round Sniper Mag",
            "冲压钢板加强筋结构的 10 发 7.62x54mmR 弧形狙击弹匣，专为 SVD 德拉贡诺夫精确射手步枪打造（商业枪店与军区搜刮）。",
            "10-round stamped steel curved magazine chambered for 7.62x54mmR in the SVD Dragunov (gun shop / military loot).",
            0.66f, 0.30f, 65f, IdAmmo762x54r, 10, 0.06f, 1, 0, null);

        private static string BuildMagP90_50Json() => BuildMagazineJson(
            GUID_MAG_P90_50, IdMagP90_50, 38, 14, 128, 2, 1,
            "FN P90 50发弹匣", "FN P90 50-Round Mag",
            "半透明琥珀色聚合物制成的 FN P90 专用 50 发顶置螺旋供弹弹匣，内部自带 90 度旋转供弹坡道（军事与特警区搜刮）。",
            "Translucent amber polymer 50-round top-mounted horizontal P90 magazine with spiral feed ramp (military / SWAT loot).",
            0.76f, 0.38f, 95f, IdAmmo57x28, 50, 0.04f, 1, 0, null);

        private static string BuildMagAa12_20Json() => BuildMagazineJson(
            GUID_MAG_AA12_20, IdMagAa12_20, 24, 32, 96, 2, 2,
            "AA-12 20发弹鼓", "AA-12 20-Round Drum",
            "为 AA-12 自动霰弹枪量身打造的 20 发大容量 12 号霰弹弹鼓，满足全自动倾泻供弹需求（高阶军警搜刮）。",
            "High-capacity 20-shell 12-gauge drum magazine engineered for sustained full-auto fire in the AA-12 (military loot).",
            0.78f, 0.85f, 145f, 100, 20, 0.06f, 1, 0, null);

        private static string BuildMagAn94_30Json() => BuildMagazineJson(
            GUID_MAG_AN94_30, IdMagAn94_30, 18, 32, 112, 1, 2,
            "AN-94 30发弹匣", "AN-94 30-Round Mag",
            "30 发黑梅色增强玻璃纤维 5.45x39mm 弧形突击步枪弹匣，适配 AN-94 斜置供弹井（可在 3D 塑料打印机制作）。",
            "30-round plum polymer 5.45x39mm curved magazine built for the AN-94 (3D Plastic Printer craftable).",
            0.58f, 0.36f, 45f, IdAmmo545x39, 30, 0.05f, 1, 12, new[] { (34, 3f), (35, 1f) });

        private static string BuildMagAwm_5Json() => BuildMagazineJson(
            GUID_MAG_AWM_5, IdMagAwm_5, 18, 22, 96, 1, 2,
            "AWM 5发狙击弹匣", "AWM 5-Round Sniper Mag",
            "精密钢制单排 5 发 .300 马格南军用狙击弹匣，专为高精度 AWM 狙击步枪配套（军事区搜刮）。",
            "Precision 5-round steel detachable box magazine chambered in .300 Winchester Magnum for the AWM sniper rifle (military loot).",
            0.68f, 0.28f, 60f, 105, 5, 0.07f, 1, 0, null);

        private static string BuildMagPkm100Json() => BuildMagazineJson(
            GUID_MAG_PKM_100, IdMagPkm_100, 32, 24, 64, 2, 2,
            "PKM 100发绿铁弹链箱", "PKM 100-Round Ammo Box",
            "俄军制式橄榄绿 X 筋冲压铁皮弹链箱，内盘 100 发 7.62x54mmR 弹链，专配 PKM 重机枪持久火力压制（军事禁区搜刮）。",
            "Russian olive-drab stamped steel 100-round 7.62x54mmR belt box exclusive to the PKM heavy machine gun (military loot).",
            0.80f, 1.45f, 210f, IdAmmo762x54r, 100, 0.03f, 1, 0, null);

        private static string BuildMagM240b100Json() => BuildMagazineJson(
            GUID_MAG_M240B_100, IdMagM240b_100, 30, 24, 64, 2, 2,
            "M240B 100发战术弹链袋", "M240B 100-Round Belt Pouch",
            "美军狼棕色考杜拉尼龙折叠弹链袋，内含 100 发 7.62x51mm 散链弹药，专配 M240B 机枪持久火力输出（军事禁区搜刮）。",
            "Coyote-tan cordura 100-round 7.62x51mm NATO disintegrating-belt assault pouch exclusive to the M240B (military loot).",
            0.80f, 1.32f, 220f, IdAmmo762x51, 100, 0.03f, 1, 0, null);

        private static string BuildMagM82_10Json() => BuildMagazineJson(
            GUID_MAG_M82_10, IdMagM82_10, 28, 26, 80, 2, 2,
            "巴雷特 10发 .50 重狙弹匣", "Barrett M82 10-Round .50 Mag",
            "斜底加强筋厚钢 10 发 .50 BMG 大容量重型弹匣，专配巴雷特 M82A1 提供反器材火力续航（军事禁区与金库搜刮）。",
            "Slanted heavy-gauge steel 10-round .50 BMG magazine exclusive to the Barrett M82A1 anti-materiel rifle (military / vault loot).",
            0.83f, 1.15f, 165f, 106, 10, 0.08f, 1, 0, null);

        private static string BuildMagHk416_30Json() => BuildMagazineJson(
            GUID_MAG_HK416_30, IdMagHk416_30, 18, 32, 104, 1, 2,
            "HK416 30发视窗弹匣", "HK416 30-Round Window Mag",
            "暗灰增强聚合物制 30 发 5.56x45mm 弧形战术弹匣，带烟熏余弹视窗，与 HK416 及原版 AR-15/ARX100/TAR-21/M249侧应急井双向通用（可在 3D 塑料打印机制作）。",
            "30-round polymer 5.56x45mm NATO windowed magazine interchangeable across HK416, AR-15, ARX100, TAR-21, and M249 side magwells (3D Plastic Printer craftable).",
            0.62f, 0.35f, 48f, 102, 30, 0.04f, 1, 12, new[] { (34, 3f), (35, 1f) });


        private static string BuildAmmoIndTungstenDartJson() => BuildAmmoJson(
            GUID_AMMO_IND_TUNGSTEN_DART, IdAmmoIndTungstenDart, 16, 32, 128, 1, 2,
            "钨芯尾翼穿甲弹", "Tungsten Sabot Dart",
            "【废土重工联动独占】为电磁高斯步枪特制的次口径高密度碳化钨长杆飞镖弹，动能惊人、极低风阻与极高穿甲（仅重工产线制造）。",
            "Saboted high-density tungsten-carbide flechette round manufactured exclusively for the Gauss Rail Sniper.",
            0.986f, 0.04f, 45f, 30, 3, 15, null, hiddenItem: true, generateInRoom: false);

        private static string BuildAmmoIndFusionCellJson() => BuildAmmoJson(
            GUID_AMMO_IND_FUSION_CELL, IdAmmoIndFusionCell, 24, 24, 128, 1, 1,
            "微型核聚变脉冲电池", "Micro Fusion Pulse Cell",
            "【废土重工联动独占】高能密度固态电容电池，可为 AER-12 脉冲激光步枪持续供能释放高能电弧脉冲（仅重工产线制造）。",
            "High-density solid-state energy cell powering the AER-12 Pulse Laser Rifle.",
            0.985f, 0.02f, 38f, 40, 2, 20, null, hiddenItem: true, generateInRoom: false);

        private static string BuildAmmoIndBioAcidCanJson() => BuildAmmoJson(
            GUID_AMMO_IND_BIO_ACID_CAN, IdAmmoIndBioAcidCan, 16, 32, 128, 1, 2,
            "强酸催化混合罐", "Pressurized Bio-Acid Canister",
            "【废土重工联动独占】将异变酸液腺体酶与工业强酸复配的加压混合罐，专供强酸喷射器高腐蚀扫射（仅重工产线制造）。",
            "Pressurized corrosive bio-acid mixture canister for the Bio-Acid Projector.",
            0.984f, 0.05f, 32f, 30, 9, 15, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndVulcan300Json() => BuildMagazineJson(
            GUID_MAG_IND_VULCAN_300, IdMagIndVulcan300, 32, 48, 128, 2, 3,
            "火神 300发电动供弹箱", "M134 300-Rd Powered Drum",
            "【废土重工联动独占】配备高精度伺服步进供弹机构的 300 发 7.62x51mm 重型电动供弹鼓，专为火神六管转管机枪打造。",
            "300-round motorized 7.62x51mm feed drum engineered exclusively for the M134 Vulcan Rotary HMG.",
            0.990f, 2.8f, 1200f, IdAmmo762x51, 300, 0.08f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndGauss8Json() => BuildMagazineJson(
            GUID_MAG_IND_GAUSS_8, IdMagIndGauss8, 24, 28, 96, 1, 2,
            "高斯 8发磁轨狙击弹匣", "Gauss 8-Rd Rail Mag",
            "【废土重工联动独占】暗钨钢铸造的高压电磁导流 8 发专属弹匣，侧面配幽蓝电导总线与观弹窗，专供 M-99 电磁高斯狙击步枪使用。",
            "Tungsten-steel 8-round electromagnetic rail magazine with bus bars and witness slot, exclusive to the M-99 Gauss Rail Sniper.",
            0.988f, 0.65f, 680f, IdAmmoIndTungstenDart, 8, 0.06f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndLaser40Json() => BuildMagazineJson(
            GUID_MAG_IND_LASER_40, IdMagIndLaser40, 20, 30, 104, 1, 2,
            "脉冲 40发聚变电池匣", "AER-12 40-Rd Fusion Battery Mag",
            "【废土重工联动独占】内置高密核聚变电容阵列与 4 格青蓝电量窗的 40 发快拆供能电池匣，专供 AER-12 高能脉冲激光步枪使用。",
            "Detachable 40-shot micro-fusion capacitor magazine with 4-bar cyan charge gauge, exclusive to the AER-12 Pulse Laser Rifle.",
            0.986f, 0.48f, 620f, IdAmmoIndFusionCell, 40, 0.04f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndAcid25Json() => BuildMagazineJson(
            GUID_MAG_IND_ACID_25, IdMagIndAcid25, 36, 20, 96, 2, 2,
            "强酸 25发高压储液罐", "Bio-Acid 25-Rd Pressurized Tank",
            "【废土重工联动独占】耐蚀钢笼保护的横置透明玻璃高压强酸罐（25 发容量），顶部带黄铜快拆压力接口阀，专供 BIOTECH 高压强酸喷射器下挂卡箍装载。",
            "Armored horizontal 25-shot pressurized bio-acid glass tank with top brass quick-lock coupler, exclusive to the Bio-Acid Projector.",
            0.985f, 0.95f, 580f, IdAmmoIndBioAcidCan, 25, 0.05f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        // ===================== Stage 2B 新增 7 弹药 + 8 专属弹匣 =====================

        private static string BuildAmmo50AeJson() => BuildAmmoJson(
            GUID_AMMO_50AE, IdAmmo50Ae, 24, 24, 128, 1, 1,
            ".50 AE 大威力手枪弹", ".50 Action Express",
            "12.7×33mm 平底重型半凸缘手枪子弹，沙漠之鹰专属口径；近中距动能与停止作用极强，可击破轻甲并制造严重创口，可在复装台用弹壳复装。",
            "Massive 12.7x33mm .50 Action Express magnum handgun round built for the Desert Eagle, delivering devastating stopping power; reloadable from spent casings.",
            0.70f, 0.022f, 22f, 25, 3, 5, new[] { (IdShell50Ae, 5f), (7, 1f) });

        private static string BuildAmmo58x42Json() => BuildAmmoJson(
            GUID_AMMO_58X42, IdAmmo58x42, 16, 32, 128, 1, 1,
            "5.8×42mm DBT95 钢芯弹", "5.8x42mm DBP10 Rifle Round",
            "高长径比尖头流线型制式步枪弹药，初速极高、低弹道下坠且具备优异中近距钢芯侵彻力，专供 QBZ-191 战术步枪配用，可在复装台回收弹壳复装。",
            "High-velocity 5.8x42mm steel-penetrator rifle cartridge offering flat trajectory and strong barrier penetration for the QBZ-191; reloadable from spent casings.",
            0.66f, 0.013f, 15f, 35, 3, 8, new[] { (IdShell58x42, 8f), (7, 1f) });

        private static string BuildAmmoPg7vRocketJson() => BuildAmmoJson(
            GUID_AMMO_PG7V_ROCKET, IdAmmoPg7vRocket, 16, 48, 128, 1, 3,
            "PG-7V 破甲高爆火箭弹", "PG-7V HEAT Rocket",
            "单兵反坦克空心装药破甲战斗部配合火箭助推引擎，命中瞬间炸碎重型护甲并制造大范围高爆杀伤，RPG-7 专用单装火箭弹。",
            "RPG-7 single-load HEAT rocket-propelled grenade featuring high armor-piercing jet and heavy blast fragmentation.",
            0.84f, 0.52f, 220f, 3, 2, 1, null);

        private static string BuildAmmo20x82mmJson() => BuildAmmoJson(
            GUID_AMMO_20X82MM, IdAmmo20x82mm, 16, 48, 128, 1, 2,
            "20×82mm 穿甲高爆炮弹", "20x82mm APHE Cannon Shell",
            "原本用于机炮的 20mm 反器材穿甲高爆炮弹：弹头穿透目标后引发内部高爆破片次生爆轰，专供 NTW-20 反器材炮狙配用（可在压弹台用铜、铁与火药直接压制，或回收炮弹壳复装）。",
            "20x82mm autocannon armor-piercing high-explosive shell for the NTW-20 anti-materiel rifle, shattering armor and triggering blast damage on impact (craftable or reloadable at a reloading bench).",
            0.88f, 0.14f, 95f, 12, 3, 4, new[] { (9, 2f), (8, 1f), (7, 2f) });

        private static string BuildAmmoIndPlasmaCoreJson() => BuildAmmoJson(
            GUID_AMMO_IND_PLASMA_CORE, IdAmmoIndPlasmaCore, 24, 24, 128, 1, 1,
            "微型磁约束等离子核心", "Magnetic Plasma Fuel Core",
            "【废土重工联动独占】高压缩惰性气体磁约束燃芯，击发后瞬间电离为数千度高能电浆炮团，专供 PLX-9 重型等离子电浆炮使用。",
            "Magnetically confined ionized fuel core powering the PLX-9 Heavy Plasma Cannon.",
            0.986f, 0.03f, 48f, 24, 2, 12, null, hiddenItem: true, generateInRoom: false);

        private static string BuildAmmoIndArcCapJson() => BuildAmmoJson(
            GUID_AMMO_IND_ARC_CAP, IdAmmoIndArcCap, 24, 24, 128, 1, 1,
            "高压磁暴脉冲电容芯", "Arc-Storm Pulse Capacitor",
            "【废土重工联动独占】超高比能瞬间放电固态电弧芯组，支持在目标群间释放 3~4 跳电弧连锁高压电击，专供 ARC-7 磁暴电弧枪使用。",
            "Ultra-high-density pulse capacitor cell driving multi-target chain lightning arcs in the ARC-7 Arc Thrower.",
            0.986f, 0.025f, 44f, 32, 2, 16, null, hiddenItem: true, generateInRoom: false);

        private static string BuildAmmoIndThermiteFuelJson() => BuildAmmoJson(
            GUID_AMMO_IND_THERMITE_FUEL, IdAmmoIndThermiteFuel, 16, 32, 128, 1, 2,
            "高压铝热燃烧凝胶芯", "Pressurized Thermite Gel Cell",
            "【废土重工联动独占】金属氧化物与镁粉铝热混合悬浮燃料凝胶罐，自供氧高温燃烧（暴雨亦无法扑灭），专供「炎狱」重型喷射器使用。",
            "Self-oxidizing pressurized thermite gel charge feeding the Hellfire Thermite Projector, burning intensely even through heavy rain.",
            0.985f, 0.045f, 40f, 36, 4, 18, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagDeagle7Json() => BuildMagazineJson(
            GUID_MAG_DEAGLE_7, IdMagDeagle_7, 14, 22, 128, 1, 1,
            "沙鹰 7发 .50 AE 钢匣", "Desert Eagle 7-Rd .50 Mag",
            "高精度单排钢制 7 发 .50 AE 手枪弹匣，底托带防滑握持冲压筋，专为沙漠之鹰打造（枪店与军事区搜刮）。",
            "Heavy-gauge 7-round steel magazine chambered in .50 AE for the Desert Eagle.",
            0.70f, 0.16f, 45f, IdAmmo50Ae, 7, 0.03f, 0, 0, null);

        private static string BuildMagFiveseven20Json() => BuildMagazineJson(
            GUID_MAG_FIVESEVEN_20, IdMagFiveseven_20, 14, 24, 128, 1, 1,
            "Five-seveN 20发手枪弹匣", "Five-seveN 20-Rd Pistol Mag",
            "轻量透明侧窗工程聚合物 20 发双排双进手枪匣，装填 5.7×28mm 高速穿甲弹（枪店/警备区或 3D 塑料打印机制作）。",
            "Lightweight 20-round translucent polymer double-stack pistol magazine in 5.7x28mm for the FN Five-seveN.",
            0.66f, 0.14f, 42f, IdAmmo57x28, 20, 0.02f, 0, 12, new[] { (34, 2f), (35, 1f) });

        private static string BuildMagQbz191_30Json() => BuildMagazineJson(
            GUID_MAG_QBZ191_30, IdMagQbz191_30, 18, 32, 104, 1, 2,
            "QBZ-191 30发华夫格弯匣", "QBZ-191 30-Rd Waffle Mag",
            "高强度消光黑华夫格防滑聚合物 30 发 5.8×42mm 步枪弹匣，配高可视余弹观测窗口与橙色托弹板（可在 3D 塑料打印机制作）。",
            "30-round polymer waffle-textured 5.8x42mm magazine with witness window and high-visibility follower for the QBZ-191.",
            0.64f, 0.34f, 52f, IdAmmo58x42, 30, 0.04f, 1, 12, new[] { (34, 3f), (35, 1f) });

        private static string BuildMagUmp45_25Json() => BuildMagazineJson(
            GUID_MAG_UMP45_25, IdMagUmp45_25, 16, 34, 112, 1, 2,
            "UMP45 25发 .45 ACP 直匣", "UMP45 25-Rd .45 Straight Mag",
            "工程塑料长直匣体配合 .45 ACP 大口径直排防卡供弹口，侧壁设余弹孔位，专配 HK UMP45 冲锋枪（可在 3D 塑料打印机制作）。",
            "25-round heavy-duty straight polymer .45 ACP magazine built for the HK UMP45 SMG.",
            0.60f, 0.28f, 44f, 107, 25, 0.03f, 1, 12, new[] { (34, 2f), (35, 1f) });

        private static string BuildMagNtw20_3Json() => BuildMagazineJson(
            GUID_MAG_NTW20_3, IdMagNtw20_3, 28, 26, 104, 2, 1,
            "NTW-20 3发 20mm 重炮弹匣", "NTW-20 3-Rd 20mm Mag",
            "厚壁军工钢铸造的 3 发 20×82mm 侧插式巨型弹匣，供弹弹簧极强，专为 NTW-20 反器材炮狙配套（军事禁区与金库搜刮）。",
            "Heavy-gauge 3-round steel side-feed magazine chambered in 20x82mm for the NTW-20 anti-materiel cannon.",
            0.88f, 0.92f, 185f, IdAmmo20x82mm, 3, 0.06f, 1, 0, null);

        private static string BuildMagIndPlasma12Json() => BuildMagazineJson(
            GUID_MAG_IND_PLASMA_12, IdMagIndPlasma12, 24, 28, 96, 1, 2,
            "PLX-9 12发蓄能电浆匣", "PLX-9 12-Rd Plasma Energy Mag",
            "【废土重工联动独占】带高导热硅钢散热筋与晶蓝充能监测管的 12 发重型核聚变电浆匣，专供 PLX-9 重型等离子电浆炮。",
            "12-round armored heavy plasma containment magazine engineered exclusively for the PLX-9 Heavy Plasma Cannon.",
            0.988f, 0.72f, 760f, IdAmmoIndPlasmaCore, 12, 0.05f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndArc24Json() => BuildMagazineJson(
            GUID_MAG_IND_ARC_24, IdMagIndArc24, 22, 28, 96, 1, 2,
            "ARC-7 24发磁暴电容匣", "ARC-7 24-Rd Arc Capacitor Mag",
            "【废土重工联动独占】集成铜质汇流排与多级储能电容器的 24 发高压脉冲供能匣，专供 ARC-7 磁暴电弧枪。",
            "24-round high-voltage arc capacitor magazine with copper bus bars exclusive to the ARC-7 Arc Thrower.",
            0.988f, 0.64f, 710f, IdAmmoIndArcCap, 24, 0.04f, 1, 6, null, hiddenItem: true, generateInRoom: false);

        private static string BuildMagIndThermite40Json() => BuildMagazineJson(
            GUID_MAG_IND_THERMITE_40, IdMagIndThermite40, 34, 22, 96, 2, 2,
            "炎狱 40发铝热双联罐组", "Hellfire 40-Rd Dual Thermite Pack",
            "【废土重工联动独占】并排高压耐高温合金钢笼与铝热剂双燃料罐，可维持长时间炽烈铝热熔岩火流喷射，专供「炎狱」重型喷射器。",
            "Twin-tank pressurized thermite gel pack (40 capacity) built exclusively for the Hellfire Thermite Projector.",
            0.986f, 1.05f, 680f, IdAmmoIndThermiteFuel, 40, 0.05f, 1, 6, null, hiddenItem: true, generateInRoom: false);

    }

    /// <summary>
    /// 35 款全弹匣/弹鼓/弹链箱差异化换弹速度与持枪机动手感系统：
    /// 1) 轻巧短匣更快换弹并微提移速，加长匣与重型弹鼓增加拔插耗时与持枪负重；
    /// 2) 按武器自身 defaultMagazineId 归一化，机枪/重鼓/重狙原厂基准保持 100%，应急改插轻匣时显著提速；
    /// 3) 兼容 R 键自动换弹 (Reload) 与背包拖拽指定换弹 (ReloadAssignMagazine)，同步驱动动画、音效、进度条与持枪移速。
    /// </summary>
    internal static class ArsenalMagazineHandling
    {
        private readonly struct MagHandlingSpec
        {
            public readonly float ReloadFactor;
            public readonly float MoveFactor;

            public MagHandlingSpec(float reloadFactor, float moveFactor)
            {
                ReloadFactor = reloadFactor;
                MoveFactor = moveFactor;
            }
        }

        private static readonly Dictionary<int, MagHandlingSpec> VANILLA_SPECS = new Dictionary<int, MagHandlingSpec>
        {
            // 9x19mm
            { 705, new MagHandlingSpec(0.86f, 1.02f) },
            { 700, new MagHandlingSpec(1.00f, 1.00f) },
            { 702, new MagHandlingSpec(1.12f, 0.98f) },
            { 701, new MagHandlingSpec(1.34f, 0.94f) },
            // .22 LR
            { 706, new MagHandlingSpec(0.85f, 1.02f) },
            { 710, new MagHandlingSpec(0.86f, 1.02f) },
            { 707, new MagHandlingSpec(0.93f, 1.00f) },
            { 708, new MagHandlingSpec(1.00f, 1.00f) },
            { 709, new MagHandlingSpec(1.28f, 0.95f) },
            { 711, new MagHandlingSpec(1.42f, 0.92f) },
            // .45 ACP
            { 720, new MagHandlingSpec(0.85f, 1.02f) },
            { 721, new MagHandlingSpec(0.93f, 1.00f) },
            { 722, new MagHandlingSpec(1.00f, 1.00f) },
            { 723, new MagHandlingSpec(1.36f, 0.94f) },
            // 5.56x45mm NATO
            { 704, new MagHandlingSpec(0.88f, 1.02f) },
            { 703, new MagHandlingSpec(1.00f, 1.00f) },
            { 740, new MagHandlingSpec(1.32f, 0.94f) },
            { 741, new MagHandlingSpec(1.85f, 0.90f) },
            // 7.62x39mm
            { 750, new MagHandlingSpec(1.00f, 1.00f) },
            { 751, new MagHandlingSpec(1.12f, 0.98f) },
            { 752, new MagHandlingSpec(1.35f, 0.94f) },
            // .300 WinMag & .50 BMG
            { 760, new MagHandlingSpec(1.00f, 1.00f) },
            { 770, new MagHandlingSpec(1.00f, 1.02f) }
        };

        private static readonly Dictionary<IntPtr, float> _postInitBaseMoveSpeed = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<int, MagHandlingSpec> _customSpecs = new Dictionary<int, MagHandlingSpec>();
        private static int _cachedHkId = -2;
        private static int _cachedVulcanId = -2;
        private static int _cachedAcidMagId = -2;
        private static int _cachedThermiteMagId = -2;

        private static void EnsureCustomSpecsSynced()
        {
            int hkId = Phase2PilotContent.IdMagHk416_30;
            int vulId = Phase2PilotContent.IdMagIndVulcan300;
            int acidMagId = Phase2PilotContent.IdMagIndAcid25;
            int thermiteMagId = Phase2PilotContent.IdMagIndThermite40;
            if (_cachedHkId == hkId && _cachedVulcanId == vulId && _cachedAcidMagId == acidMagId &&
                _cachedThermiteMagId == thermiteMagId && _customSpecs.Count > 0)
            {
                return;
            }

            _cachedHkId = hkId;
            _cachedVulcanId = vulId;
            _cachedAcidMagId = acidMagId;
            _cachedThermiteMagId = thermiteMagId;
            _customSpecs.Clear();

            void AddCustom(int id, float rel, float mov)
            {
                if (Phase2PilotContent.IsValidModRuntimeId(id))
                {
                    _customSpecs[id] = new MagHandlingSpec(rel, mov);
                }
            }

            AddCustom(Phase2PilotContent.IdMagVector33, 1.10f, 0.99f);
            AddCustom(Phase2PilotContent.IdMagScar20, 1.00f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagSvd10, 1.00f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagP90_50, 1.08f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagAa12_20, 1.25f, 0.96f);
            AddCustom(Phase2PilotContent.IdMagAn94_30, 1.00f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagAwm_5, 0.95f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagPkm_100, 1.75f, 0.90f);
            AddCustom(Phase2PilotContent.IdMagM240b_100, 1.70f, 0.91f);
            AddCustom(Phase2PilotContent.IdMagM82_10, 1.18f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagHk416_30, 0.95f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagIndVulcan300, 2.00f, 0.88f);
            AddCustom(Phase2PilotContent.IdMagIndGauss8, 1.08f, 0.99f);
            AddCustom(Phase2PilotContent.IdMagIndLaser40, 1.00f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagIndAcid25, 1.22f, 0.96f);
            AddCustom(Phase2PilotContent.IdMagDeagle_7, 0.96f, 1.01f);
            AddCustom(Phase2PilotContent.IdMagFiveseven_20, 0.90f, 1.02f);
            AddCustom(Phase2PilotContent.IdMagQbz191_30, 0.95f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagUmp45_25, 0.94f, 1.01f);
            AddCustom(Phase2PilotContent.IdMagNtw20_3, 1.12f, 1.00f);
            AddCustom(Phase2PilotContent.IdMagIndPlasma12, 1.15f, 0.98f);
            AddCustom(Phase2PilotContent.IdMagIndArc24, 1.08f, 0.99f);
            AddCustom(Phase2PilotContent.IdMagIndThermite40, 1.26f, 0.95f);
        }

        internal static bool TryGetMagSpec(int magId, out float reloadFactor, out float moveFactor)
        {
            if (magId <= 0)
            {
                reloadFactor = 1.00f;
                moveFactor = 1.00f;
                return false;
            }

            if (VANILLA_SPECS.TryGetValue(magId, out var spec))
            {
                reloadFactor = spec.ReloadFactor;
                moveFactor = spec.MoveFactor;
                return true;
            }

            EnsureCustomSpecsSynced();
            if (_customSpecs.TryGetValue(magId, out spec))
            {
                reloadFactor = spec.ReloadFactor;
                moveFactor = spec.MoveFactor;
                return true;
            }

            // 对未知第三方模组弹匣按真实弹容自动分级兜底
            var magAttr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, magId)?.TryCast<ItemAttr_Magazine>();
            if (magAttr != null)
            {
                int sz = magAttr.magazineSize;
                if (sz >= 100) { reloadFactor = 1.70f; moveFactor = 0.90f; }
                else if (sz >= 50) { reloadFactor = 1.30f; moveFactor = 0.94f; }
                else if (sz >= 38) { reloadFactor = 1.10f; moveFactor = 0.98f; }
                else if (sz <= 12) { reloadFactor = 0.88f; moveFactor = 1.02f; }
                else { reloadFactor = 1.00f; moveFactor = 1.00f; }
                return true;
            }

            reloadFactor = 1.00f;
            moveFactor = 1.00f;
            return false;
        }

        private static float GetReloadFactor(int magId)
        {
            TryGetMagSpec(magId, out float rel, out _);
            return rel;
        }

        private static float GetMoveFactor(int magId)
        {
            TryGetMagSpec(magId, out _, out float mov);
            return mov;
        }

        internal static int GetInstalledMagId(ItemData weaponData)
        {
            if (weaponData == null || weaponData.properties == null || weaponData.properties.Length <= 1) return 0;
            int magId = Mathf.RoundToInt(weaponData.properties[1]);
            return magId > 0 ? magId : 0;
        }

        private static bool IsMagazineWeaponApplicable(ItemAttr_RangedWeapon rw)
        {
            if (!ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value || rw == null) return false;
            if (rw.feedingType != ItemAttr_RangedWeapon.FeedingType.Magazine) return false;
            if (rw.defaultMagazineId <= 0) return false;
            int wid = rw.itemId;
            return wid != 480 && wid != 481 && wid != 482;
        }

        internal static void OnBeforeReloadAssignMagazine(BasicRangedWeapon weapon, ItemData magData)
        {
            BurstFireController.CancelBurst(weapon);
            if (weapon != null && magData != null)
            {
                weapon.reloadMagazineData = magData;
            }
        }

        internal static void OnAfterRefreshMagazineReloadTime(BasicRangedWeapon weapon)
        {
            if (weapon == null || !IsMagazineWeaponApplicable(weapon.weaponAttr)) return;

            float defaultFactor = Mathf.Max(0.50f, GetReloadFactor(weapon.weaponAttr.defaultMagazineId));
            int oldMagId = GetInstalledMagId(weapon.weaponData);
            int newMagId = weapon.reloadMagazineData != null ? weapon.reloadMagazineData.itemId : 0;

            float effectiveFactor;
            if (newMagId > 0)
            {
                float newFactor = GetReloadFactor(newMagId);
                effectiveFactor = oldMagId > 0
                    ? (0.25f * GetReloadFactor(oldMagId) + 0.75f * newFactor)
                    : newFactor;
            }
            else if (oldMagId > 0)
            {
                effectiveFactor = GetReloadFactor(oldMagId);
            }
            else
            {
                effectiveFactor = defaultFactor;
            }

            float ratio = Mathf.Clamp(effectiveFactor / defaultFactor, 0.45f, 2.20f);
            weapon.magazineReloadTime = Mathf.Max(0.25f, weapon.magazineReloadTime * ratio);
        }

        internal static void CaptureAndApplyInstalledMagMoveSpeed(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            if (_postInitBaseMoveSpeed.Count > 256) _postInitBaseMoveSpeed.Clear();
            _postInitBaseMoveSpeed[weapon.Pointer] = weapon.moveSpeedFloat;
            ApplyInstalledMagMoveSpeed(weapon);
        }

        internal static void ApplyInstalledMagMoveSpeed(BasicRangedWeapon weapon)
        {
            if (weapon == null || !IsMagazineWeaponApplicable(weapon.weaponAttr)) return;
            if (!_postInitBaseMoveSpeed.TryGetValue(weapon.Pointer, out float baseMove))
            {
                baseMove = weapon.moveSpeedFloat;
                if (_postInitBaseMoveSpeed.Count > 256) _postInitBaseMoveSpeed.Clear();
                _postInitBaseMoveSpeed[weapon.Pointer] = baseMove;
            }

            float defMove = Mathf.Max(0.50f, GetMoveFactor(weapon.weaponAttr.defaultMagazineId));
            int curMagId = GetInstalledMagId(weapon.weaponData);
            float ratio = curMagId > 0
                ? Mathf.Clamp(GetMoveFactor(curMagId) / defMove, 0.82f, 1.16f)
                : Mathf.Clamp(1.02f / defMove, 1.00f, 1.12f);
            weapon.moveSpeedFloat = Mathf.Clamp(baseMove * ratio, 0.35f, 1.35f);
        }

        internal static void OnAfterFinishReload(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            weapon.reloadMagazineData = null;
            ApplyInstalledMagMoveSpeed(weapon);
        }

        internal static void OnReloadEndedOrCancelled(BasicRangedWeapon weapon)
        {
            if (weapon != null)
            {
                weapon.reloadMagazineData = null;
            }
        }

        internal static void ClearWeaponCache(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            weapon.reloadMagazineData = null;
            _postInitBaseMoveSpeed.Remove(weapon.Pointer);
        }

        internal static void OnAfterSwapMagazineIntoWeapon(ItemData weaponData)
        {
            if (weaponData == null || !ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var rw = player != null ? player.rangedWeapon : null;
            if (rw != null && rw.weaponData != null && rw.weaponData.Pointer == weaponData.Pointer)
            {
                ApplyInstalledMagMoveSpeed(rw);
            }
        }

        internal static void AppendWeaponInstalledMagNote(ItemData weaponData, ref string detail)
        {
            if (!ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value || weaponData == null || string.IsNullOrEmpty(detail)) return;
            if (detail.IndexOf("[供弹修正]", StringComparison.Ordinal) >= 0 ||
                detail.IndexOf("[Feed Handling]", StringComparison.Ordinal) >= 0)
            {
                return;
            }

            var im = ItemManager.instance;
            var rw = ArsenalOverhaulCore.TryGetAttr(im, weaponData.itemId)?.TryCast<ItemAttr_RangedWeapon>();
            if (!IsMagazineWeaponApplicable(rw)) return;

            int curMagId = GetInstalledMagId(weaponData);
            if (curMagId <= 0 || curMagId == rw.defaultMagazineId) return;

            TryGetMagSpec(curMagId, out float curRel, out float curMove);
            TryGetMagSpec(rw.defaultMagazineId, out float defRel, out float defMove);
            float relRatio = Mathf.Clamp(curRel / Mathf.Max(0.50f, defRel), 0.45f, 2.20f);
            float moveRatio = Mathf.Clamp(curMove / Mathf.Max(0.50f, defMove), 0.82f, 1.16f);

            int relPct = Mathf.RoundToInt((relRatio - 1f) * 100f);
            int movePct = Mathf.RoundToInt((moveRatio - 1f) * 100f);
            if (Mathf.Abs(relPct) < 2 && Mathf.Abs(movePct) < 2) return;

            float fastMul = ArsenalWeaponAffixSystem.HasQuickLatchAffix(weaponData) ? 0.80f : 1.00f;
            float estSec = Mathf.Max(0.25f, rw.reloadTime * relRatio * fastMul);
            var magAttr = ArsenalOverhaulCore.TryGetAttr(im, curMagId);
            string magName = magAttr != null ? magAttr.ItemName : ("#" + curMagId.ToString(CultureInfo.InvariantCulture));
            bool zh = LanguageRegistry.IsCurrentChinese();

            string relText = relPct > 0 ? $"+{relPct}%" : (relPct < 0 ? $"{relPct}%" : "±0%");
            string moveText = movePct > 0 ? $"+{movePct}%" : (movePct < 0 ? $"{movePct}%" : "±0%");
            string colorHex = (relPct <= 0 && movePct >= 0) ? "#67C23A" : (relPct >= 20 ? "#E6A23C" : "#7DD3FC");

            string line = zh
                ? $"<color={colorHex}>[供弹修正] {magName}：换弹 {relText}（基础约 {estSec:0.00}秒）· 持枪移速 {moveText}</color>"
                : $"<color={colorHex}>[Feed Handling] {magName}: reload {relText} (~{estSec:0.00}s) · move {moveText}</color>";
            detail = detail + "\n" + line;
        }

        internal static void AppendMagazineHandlingNote(ItemAttr attr, ref string result)
        {
            if (!ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value || attr == null || string.IsNullOrEmpty(result)) return;

            if (attr.itemType == ItemType.RangedWeapon)
            {
                var rw = attr.TryCast<ItemAttr_RangedWeapon>();
                if (rw != null && rw.ammoId == 102 &&
                    rw.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine &&
                    attr.itemId != 421 &&
                    attr.itemId != Phase2PilotContent.IdGunHk416 &&
                    result.IndexOf("200 发弹链箱", StringComparison.Ordinal) < 0 &&
                    result.IndexOf("200-rd belt box", StringComparison.Ordinal) < 0)
                {
                    bool zhRifle = LanguageRegistry.IsCurrentChinese();
                    string note556 = zhRifle
                        ? "<color=#B8C8D8>【弹匣上限】支持标准 5.56 弹匣及最高 60 发弹鼓（200 发弹链箱仅限 M249 专用）。</color>"
                        : "<color=#B8C8D8>[Mag Limit] Compatible with standard 5.56 mags up to 60-rd drum (200-rd belt box is M249 only).</color>";
                    result = result.TrimEnd('\n', '\r') + "\n\n" + note556;
                }
                return;
            }

            if (attr.itemType != ItemType.Magazine && attr.TryCast<ItemAttr_Magazine>() == null) return;
            if (result.IndexOf("[供弹手感]", StringComparison.Ordinal) >= 0 ||
                result.IndexOf("[Mag Handling]", StringComparison.Ordinal) >= 0)
            {
                return;
            }

            int id = attr.itemId;
            if (!TryGetMagSpec(id, out float relFactor, out float moveFactor)) return;

            bool zh = LanguageRegistry.IsCurrentChinese();
            string note = BuildMagHandlingLine(id, relFactor, moveFactor, zh);
            if (!string.IsNullOrEmpty(note))
            {
                result = result.TrimEnd('\n', '\r') + "\n\n" + note;
            }
        }

        private static string BuildMagHandlingLine(int id, float relFactor, float moveFactor, bool zh)
        {
            if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagPkm_100) && id == Phase2PilotContent.IdMagPkm_100) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagM240b_100) && id == Phase2PilotContent.IdMagM240b_100) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndVulcan300) && id == Phase2PilotContent.IdMagIndVulcan300) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndGauss8) && id == Phase2PilotContent.IdMagIndGauss8) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndLaser40) && id == Phase2PilotContent.IdMagIndLaser40) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndAcid25) && id == Phase2PilotContent.IdMagIndAcid25) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagDeagle_7) && id == Phase2PilotContent.IdMagDeagle_7) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagFiveseven_20) && id == Phase2PilotContent.IdMagFiveseven_20) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagQbz191_30) && id == Phase2PilotContent.IdMagQbz191_30) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagUmp45_25) && id == Phase2PilotContent.IdMagUmp45_25) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagNtw20_3) && id == Phase2PilotContent.IdMagNtw20_3) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndPlasma12) && id == Phase2PilotContent.IdMagIndPlasma12) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndArc24) && id == Phase2PilotContent.IdMagIndArc24) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagIndThermite40) && id == Phase2PilotContent.IdMagIndThermite40))
            {
                return zh
                    ? "<color=#909399>[供弹手感] 专属重工供弹单元（匹配本武器专属插槽与原厂装填节拍 · 不可混装其他枪械）</color>"
                    : "<color=#909399>[Mag Handling] Exclusive industrial feed unit (matched to dedicated weapon slot · non-interchangeable)</color>";
            }

            if (id == 741)
            {
                return zh
                    ? "<color=#E6A23C>[供弹手感] M249 专属 200发弹链箱（原厂基准 4.80秒 · M249 侧插 30发步枪匣应急换弹可快至约 2.5~3.0秒 且持枪移速 +11%）</color>\n<color=#F0A830>【适配说明】弹链供弹盒仅限 M249 轻机枪使用，普通 5.56 突击步枪最高适配 60 发弹鼓。</color>"
                    : "<color=#E6A23C>[Mag Handling] M249 200-rd belt box (4.80s baseline; 30-rd STANAG speeds emergency reload to ~2.5-3.0s & +11% move speed)</color>\n<color=#F0A830>[Fit Note] Belt-fed 200-rd box is exclusive to the M249 SAW. Standard 5.56 rifles accept up to the 60-rd drum.</color>";
            }

            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdMagM82_10) && id == Phase2PilotContent.IdMagM82_10)
            {
                return zh
                    ? "<color=#E6A23C>[供弹手感] 巴雷特原厂 10发重狙钢匣（基准 3.00秒 · 改插 5发紧凑 .50弹匣可提速至约 2.54秒 且移速 +2%）</color>"
                    : "<color=#E6A23C>[Mag Handling] Barrett 10-rd steel mag (3.00s baseline; compact 5-rd .50 mag reloads in ~2.54s with +2% move speed)</color>";
            }

            if (id == 770)
            {
                return zh
                    ? "<color=#67C23A>[供弹手感] 紧凑 5发钢匣：GM6原厂基准 · 巴雷特 M82A1 改插本匣可提速至约 2.54秒（换弹 -15% · 持枪移速 +2%）</color>"
                    : "<color=#67C23A>[Mag Handling] Compact 5-rd .50 mag: GM6 baseline · speeds Barrett M82A1 reload up to ~2.54s (-15% reload / +2% move)</color>";
            }

            if (id == 711)
            {
                return zh
                    ? "<color=#E6A23C>[供弹手感] 110发顶置圆盘弹鼓：美洲180原厂基准 2.70秒（改用 10~30发轻匣可提速至约 1.6~1.9秒）；其余 .22枪装此鼓换弹 +42% · 移速 -8%</color>"
                    : "<color=#E6A23C>[Mag Handling] 110-rd top pan drum: AM-180 baseline 2.70s (box mags speed reload to ~1.6-1.9s); +42% reload & -8% move on other .22 guns</color>";
            }

            if (id == 752)
            {
                return zh
                    ? "<color=#E6A23C>[供弹手感] 重型 75发弹鼓：RPK原厂基准 3.20秒（改插 30发AK匣可提速至约 2.37秒）；AK/MK47加装换弹耗时 +35% · 持枪移速 -6%</color>"
                    : "<color=#E6A23C>[Mag Handling] Heavy 75-rd drum: RPK baseline 3.20s (30-rd box speeds to ~2.37s); +35% reload & -6% move on AK/MK47</color>";
            }

            if (id == 723)
            {
                return zh
                    ? "<color=#E6A23C>[供弹手感] 重型 50发弹鼓：汤普森原厂基准 2.50秒（改插 26发直匣可提速至约 1.84秒）；其余 .45枪加装换弹耗时 +36% · 持枪移速 -6%</color>"
                    : "<color=#E6A23C>[Mag Handling] Heavy 50-rd drum: Thompson baseline 2.50s (26-rd box speeds to ~1.84s); +36% reload & -6% move on other .45 guns</color>";
            }

            int relPct = Mathf.RoundToInt((relFactor - 1f) * 100f);
            int movePct = Mathf.RoundToInt((moveFactor - 1f) * 100f);
            string relStr = relPct > 0 ? $"+{relPct}%" : (relPct < 0 ? $"{relPct}%" : "±0%");
            string moveStr = movePct > 0 ? $"+{movePct}%" : (movePct < 0 ? $"{movePct}%" : "±0%");

            if (relFactor <= 0.90f)
            {
                return zh
                    ? $"<color=#67C23A>[供弹手感] 灵巧轻匣：换弹耗时 {relStr} · 持枪移速 {moveStr}（相对同口径标准盒匣，适合快速切枪与短促战术换弹）</color>"
                    : $"<color=#67C23A>[Mag Handling] Nimble Compact Mag: {relStr} reload · {moveStr} move speed</color>";
            }
            if (relFactor < 0.99f)
            {
                return zh
                    ? $"<color=#67C23A>[供弹手感] 快拔战术匣：换弹耗时 {relStr} · 持枪移速 {moveStr}（导角/聚合物顺滑供弹）</color>"
                    : $"<color=#67C23A>[Mag Handling] Fast-Handling Mag: {relStr} reload · {moveStr} move speed</color>";
            }
            if (relFactor <= 1.01f && moveFactor >= 0.995f)
            {
                bool boxEmergency = id == 703 || id == 750 || id == 708 || id == 722;
                return zh
                    ? (boxEmergency
                        ? "<color=#C0C4CC>[供弹手感] 标准盒式基准：换弹耗时 ±0% · 持枪移速 ±0%（机枪/重型弹鼓枪应急插用本匣可大幅缩短装填并减轻负重）</color>"
                        : "<color=#C0C4CC>[供弹手感] 标准供弹基准：换弹耗时 ±0% · 持枪移速 ±0%</color>")
                    : "<color=#C0C4CC>[Mag Handling] Standard Baseline Mag: +0% reload · +0% move speed</color>";
            }
            if (relFactor <= 1.15f)
            {
                return zh
                    ? $"<color=#E6A23C>[供弹手感] 加长扩容匣：换弹耗时 {relStr} · 持枪移速 {moveStr}（容量更大但插拔较长）</color>"
                    : $"<color=#E6A23C>[Mag Handling] Extended Mag: {relStr} reload · {moveStr} move speed</color>";
            }

            return zh
                ? $"<color=#F56C6C>[供弹手感] 重型扩容弹鼓：步/冲/手枪换弹耗时 {relStr} · 持枪移速 {moveStr}（大幅延长续航，但明显拖慢拔插与机动）</color>"
                : $"<color=#F56C6C>[Mag Handling] Heavy Drum Mag: {relStr} reload · {moveStr} move speed</color>";
        }

        // ======================================================================
        // 悬停高亮小绿框真实兼容性过滤（阻断内置弹仓与专属弹链/重狙跨枪误亮）
        // ======================================================================
        private static ItemAttr_RangedWeapon _activeHoverWeaponAttr;

        internal static void OnBeforeBasicItemHover(BasicItemUI ui, bool isHover)
        {
            _activeHoverWeaponAttr = null;
            if (!isHover || ui == null || ui.itemdata == null) return;
            _activeHoverWeaponAttr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, ui.itemdata.itemId)
                ?.TryCast<ItemAttr_RangedWeapon>();
        }

        internal static void OnBeforeWeaponSlotHover(CharacterWeaponSlotUI slotUi, bool isHover)
        {
            _activeHoverWeaponAttr = null;
            if (!isHover || slotUi == null) return;
            ItemData wData = slotUi.currentWeaponData;
            if (wData == null)
            {
                wData = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData
                    ?.GetWeaponData(slotUi.weaponSlotIndex);
            }
            if (wData == null) return;
            _activeHoverWeaponAttr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, wData.itemId)
                ?.TryCast<ItemAttr_RangedWeapon>();
        }

        internal static void ClearActiveHoverWeapon()
        {
            _activeHoverWeaponAttr = null;
        }

        internal static bool OnBeforeHighlightInventoryItemById(int itemId, bool highLightFlag)
        {
            // 取消高亮必须始终放行，防止绿框残留
            if (!highLightFlag) return true;
            var weaponAttr = _activeHoverWeaponAttr;
            if (weaponAttr == null) return true;
            var targetAttr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, itemId);
            if (targetAttr == null) return true;
            if (targetAttr.itemType == ItemType.Magazine)
            {
                var magAttr = targetAttr.TryCast<ItemAttr_Magazine>();
                if (magAttr != null && !magAttr.IsMagazineFit(weaponAttr))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
