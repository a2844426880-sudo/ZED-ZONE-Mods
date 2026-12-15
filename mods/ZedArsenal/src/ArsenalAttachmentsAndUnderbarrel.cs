using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
        private static void PolishTacticalAttachments(ItemManager im)
        {
            if (im == null || !ZedArsenalPlugin.CfgEnableTacticalAttachments.Value) return;

            var gunPartList = im.gunPartList;
            var existingPartPtrs = new HashSet<IntPtr>();
            var existingPartIds = new HashSet<int>();
            if (gunPartList != null)
            {
                for (int i = 0; i < gunPartList.Count; i++)
                {
                    var existing = gunPartList[i];
                    if (existing != null)
                    {
                        existingPartPtrs.Add(existing.Pointer);
                        existingPartIds.Add(existing.itemId);
                    }
                }
            }

            (int id, (int ingId, float cnt)[] dis)[] tacSpecs =
            {
                (IdPartRmrMicro, new[] { (29, 1f), (28, 1f) }),
                (IdPartHoloG33, new[] { (29, 1f), (28, 2f), (64, 1f) }),
                (IdPartLpvo1_6x, new[] { (29, 2f), (28, 2f), (64, 1f) }),
                (IdPartSniper12x, new[] { (29, 2f), (28, 2f), (64, 2f) }),
                (IdPartThermalNvg, new[] { (29, 2f), (28, 2f), (64, 2f) }),
                (IdPartPeq15Laser, new[] { (29, 1f), (34, 1f), (65, 1f) }),
                (IdPartBrake50Heavy, new[] { (59, 2f), (64, 1f) }),
                (IdPartSuppHeavyWrap, new[] { (59, 2f), (64, 1f), (30, 1f) }),
                (IdPartSuppSocomRc2, new[] { (59, 2f), (64, 1f) }),
                (IdPartCompTactical, new[] { (59, 1f), (64, 1f) }),
                (IdPartSuppSalvo12, new[] { (59, 2f), (64, 1f) }),
                (IdPartGripVertical, new[] { (34, 2f), (61, 1f) }),
                (IdPartGripAngled, new[] { (34, 1f), (64, 1f) }),
                (IdPartLightX300Laser, new[] { (29, 1f), (65, 1f), (64, 1f) }),
                (IdPartBipodHeavy, new[] { (59, 1f), (64, 1f), (35, 1f) }),
                (IdPartStockPrs, new[] { (34, 2f), (64, 1f), (35, 1f) }),
                (IdPartStockCtrFde, new[] { (34, 1f), (64, 1f) }),
                (IdPartStockUbrHeavy, new[] { (59, 1f), (34, 2f), (35, 1f) }),
                (IdPartStockPt1Zenit, new[] { (59, 2f), (64, 1f), (35, 1f) }),
                (IdPartStockSkeletonTi, new[] { (64, 1f), (35, 1f) }),
                (IdPartOpticAcog4x, new[] { (29, 1f), (28, 2f), (64, 1f) }),
                (IdPartOpticPso1_4x, new[] { (29, 1f), (28, 2f), (64, 1f) }),
                (IdPartOpticOkp7Reflex, new[] { (29, 1f), (28, 1f) }),
                (IdPartSuppOspreySmg, new[] { (59, 1f), (64, 1f) }),
                (IdPartSuppDtk4Zenit, new[] { (59, 2f), (64, 2f) }),
                (IdPartMuzzleNoveskeKx3, new[] { (59, 1f), (64, 1f) }),
                (IdPartGripRk1Zenit, new[] { (34, 1f), (64, 1f) }),
                (IdPartLightPerst4Green, new[] { (29, 1f), (65, 1f), (64, 1f) }),
                (IdPartIndOpticSmartFc, new[] { (29, 2f), (28, 2f), (64, 2f) }),
                (IdPartIndMuzzleMagCoil, new[] { (66, 2f), (13, 4f), (64, 2f) }),
                (IdPartIndGripServoGyro, new[] { (61, 2f), (64, 2f), (35, 2f) }),
                (IdPartIndStockHydraulic, new[] { (66, 2f), (64, 2f), (35, 2f) }),
                (IdPartOpticVudu1_10x, new[] { (29, 2f), (28, 2f), (64, 2f) }),
                (IdPartOpticRangefinderDot, new[] { (29, 2f), (28, 1f), (64, 1f) }),
                (IdPartMuzzleFullChoke, new[] { (59, 1f), (64, 1f) }),
                (IdPartMuzzle3ProngFlash, new[] { (59, 1f), (64, 1f) }),
                (IdPartStockMcxFold, new[] { (59, 1f), (64, 2f), (35, 1f) }),
                (IdPartUbM203Gl, new[] { (59, 2f), (64, 2f), (35, 2f) }),
                (IdPartUbMasterkey, new[] { (59, 2f), (64, 2f), (35, 2f) }),
                (IdPartUbM9Bayonet, new[] { (59, 1f), (64, 1f), (35, 1f) })
            };

            for (int i = 0; i < tacSpecs.Length; i++)
            {
                int id = tacSpecs[i].id;
                if (!IsValidModRuntimeId(id)) continue;

                var gp = ArsenalOverhaulCore.TryGetAttr(im, id)?.TryCast<ItemAttr_GunPart>();
                if (gp == null) continue;

                if (IsCustomUnderbarrelPartId(id))
                {
                    gp.gunPartType = UnderbarrelSystem.SlotUnderbarrel;
                }
                if (id == IdPartThermalNvg || id == IdPartIndOpticSmartFc)
                {
                    gp.nightVisionEffect = true;
                    gp.nightVisionTint = id == IdPartIndOpticSmartFc
                        ? new Color(0.45f, 0.96f, 0.78f, 1f)
                        : new Color(0.55f, 1.0f, 0.72f, 1f);
                }

                if (!IsCrossoverItemId(id))
                {
                    if (IsStandaloneCraftableAttachmentId(id))
                    {
                        if (!gp.unlockByDefault)
                        {
                            gp.unlockByDefault = true;
                        }
                        if (gp.recipeDataAry == null || gp.recipeDataAry.Length == 0)
                        {
                            try { im.RegisterModRecipes(gp); } catch { }
                        }
                        ArsenalOverhaulCore.RegisterAutoUnlock(id);
                    }
                    else if (!ArsenalIndustryBridge.IsCrossoverUnlocked(im))
                    {
                        ArsenalOverhaulCore.StripAllRecipesFromAttr(im, gp);
                    }
                }
                EnsureDisassembleData(gp, tacSpecs[i].dis);

                if (gp.repairData == null || gp.repairData.recipeItems == null || gp.repairData.recipeItems.Count == 0)
                {
                    var rd = gp.repairData ?? new RecipeData();
                    var rl = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                    var ri = new RecipeItemData();
                    ri.itemId = 53;
                    ri.itemNumber = 1f;
                    rl.Add(ri);
                    rd.recipeItems = rl;
                    gp.repairData = rd;
                }

                if (id == IdPartPeq15Laser || id == IdPartLightX300Laser || id == IdPartLightPerst4Green)
                {
                    if (id == IdPartPeq15Laser)
                    {
                        gp.worldOffset = new Vector2(0.2188f, 0.1781f);
                    }
                    else if (id == IdPartLightX300Laser)
                    {
                        gp.worldOffset = new Vector2(0.0391f, 0.0547f);
                    }
                    else if (id == IdPartLightPerst4Green)
                    {
                        gp.worldOffset = new Vector2(0.0312f, 0.0547f);
                    }

                    var curPartSp = ModSpriteRegistry.GetMain(id);
                    if (curPartSp != null && Mathf.Abs(curPartSp.pixelsPerUnit - 96f) > 0.5f && curPartSp.texture != null)
                    {
                        var resizedSp = Sprite.Create(curPartSp.texture, curPartSp.rect, new Vector2(0.5f, 0.5f), 96f, 0u, SpriteMeshType.FullRect);
                        resizedSp.hideFlags = HideFlags.HideAndDontSave;
                        _pinnedUnityObjects.Add(resizedSp);
                        ModSpriteRegistry.Register(id, "Main", resizedSp);
                    }
                    ModSpriteRegistry.RegisterPPU(id, 96);
                }

                if (gunPartList != null && !existingPartPtrs.Contains(gp.Pointer) && !existingPartIds.Contains(id))
                {
                    gunPartList.Add(gp);
                    existingPartPtrs.Add(gp.Pointer);
                    existingPartIds.Add(id);
                }

                ArsenalOverhaulCore.InvalidateDescCache(gp);
            }

            SyncCustomAttachmentAmmoIds(im, ArsenalIndustryBridge.IsCrossoverUnlocked(im));
        }

        private static void SetPartAmmoIds(ItemAttr_GunPart gp, int[] desiredAmmos)
        {
            if (gp == null || desiredAmmos == null) return;
            var ilAmmos = new Il2CppStructArray<int>(desiredAmmos.Length);
            for (int a = 0; a < desiredAmmos.Length; a++) ilAmmos[a] = desiredAmmos[a];
            gp.ammoIds = ilAmmos;
        }

        internal static void SyncCustomAttachmentAmmoIds(ItemManager im, bool includeCrossover)
        {
            if (im == null || im.itemAttrDic == null) return;
            EnsureIdsComputed();

            int[] universalOptic = AllBallisticAmmoIds(includeCrossover);
            int[] midOpticOrLight = includeCrossover
                ? AppendValidIds(AllBallisticAmmoIds(false), IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndPlasmaCore, IdAmmoIndArcCap, IdAmmoIndThermiteFuel)
                : AllBallisticAmmoIds(false);
            int[] foregripAmmos = includeCrossover
                ? AppendValidIds(AllBallisticAmmoIds(false), IdAmmoIndFusionCell, IdAmmoIndPlasmaCore, IdAmmoIndArcCap)
                : AllBallisticAmmoIds(false);
            int[] precisionOptic = PrecisionRifleAmmoIds(includeCrossover);
            int[] precisionNoCrossover = PrecisionRifleAmmoIds(false);
            int[] bipodAmmos = LongGunBipodAmmoIds(includeCrossover);
            int[] stockAmmos = ButtstockAmmoIds(includeCrossover);
            int[] heavyMuzzles = HeavyPrecisionMuzzleAmmoIds();
            int[] stdMuzzles = StandardRifleSmgAmmoIds();
            int[] smgMuzzles = SmgPistolPdwAmmoIds();
            int[] psoEastAmmos = { 104, IdAmmo762x54r, IdAmmo545x39, IdAmmo58x42, IdAmmo762x51 };
            int[] dtk4Ammos = { 102, 104, IdAmmo762x51, IdAmmo762x54r, IdAmmo58x42 };
            int[] pt1EastAmmos = { 104, IdAmmo545x39, IdAmmo58x42 };

            (int id, int[] ammos)[] map =
            {
                (IdPartRmrMicro, universalOptic),
                (IdPartHoloG33, midOpticOrLight),
                (IdPartLpvo1_6x, midOpticOrLight),
                (IdPartSniper12x, precisionOptic),
                (IdPartThermalNvg, universalOptic),
                (IdPartPeq15Laser, universalOptic),
                (IdPartBrake50Heavy, heavyMuzzles),
                (IdPartSuppHeavyWrap, heavyMuzzles),
                (IdPartSuppSocomRc2, stdMuzzles),
                (IdPartCompTactical, includeCrossover ? AppendValidIds(stdMuzzles, IdAmmo50Ae, IdAmmoIndThermiteFuel) : AppendValidIds(stdMuzzles, IdAmmo50Ae)),
                (IdPartSuppSalvo12, new[] { 100 }),
                (IdPartGripVertical, foregripAmmos),
                (IdPartGripAngled, foregripAmmos),
                (IdPartLightX300Laser, midOpticOrLight),
                (IdPartBipodHeavy, bipodAmmos),
                (IdPartStockPrs, stockAmmos),
                (IdPartStockCtrFde, stockAmmos),
                (IdPartStockUbrHeavy, stockAmmos),
                (IdPartStockPt1Zenit, pt1EastAmmos),
                (IdPartStockSkeletonTi, stockAmmos),
                (IdPartOpticAcog4x, midOpticOrLight),
                (IdPartOpticPso1_4x, psoEastAmmos),
                (IdPartOpticOkp7Reflex, universalOptic),
                (IdPartSuppOspreySmg, smgMuzzles),
                (IdPartSuppDtk4Zenit, dtk4Ammos),
                (IdPartMuzzleNoveskeKx3, stdMuzzles),
                (IdPartGripRk1Zenit, foregripAmmos),
                (IdPartLightPerst4Green, midOpticOrLight),
                (IdPartIndOpticSmartFc, AllBallisticAmmoIds(true)),
                (IdPartIndMuzzleMagCoil, AppendValidIds(heavyMuzzles, IdAmmoIndTungstenDart, IdAmmoIndPlasmaCore, IdAmmoIndArcCap)),
                (IdPartIndGripServoGyro, includeCrossover ? AppendValidIds(AllBallisticAmmoIds(false), IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndPlasmaCore, IdAmmoIndArcCap) : AllBallisticAmmoIds(false)),
                (IdPartIndStockHydraulic, ButtstockAmmoIds(true)),
                (IdPartOpticVudu1_10x, AllBallisticAmmoIds(includeCrossover)),
                (IdPartOpticRangefinderDot, AllBallisticAmmoIds(includeCrossover)),
                (IdPartMuzzleFullChoke, new[] { 100 }),
                (IdPartMuzzle3ProngFlash, AppendValidIds(stdMuzzles, 105)),
                (IdPartStockMcxFold, ButtstockAmmoIds(includeCrossover)),
                (IdPartUbM203Gl, stdMuzzles),
                (IdPartUbMasterkey, stdMuzzles),
                (IdPartUbM9Bayonet, AllBallisticAmmoIds(includeCrossover))
            };

            for (int i = 0; i < map.Length; i++)
            {
                int id = map[i].id;
                if (!IsValidModRuntimeId(id)) continue;
                var gp = ArsenalOverhaulCore.TryGetAttr(im, id)?.TryCast<ItemAttr_GunPart>();
                if (gp == null) continue;
                SetPartAmmoIds(gp, map[i].ammos);
                ArsenalOverhaulCore.InvalidateDescCache(gp);
            }
        }

        private static int[] AppendValidIds(int[] baseIds, params int[] extraIds)
        {
            var list = new List<int>(baseIds.Length + (extraIds != null ? extraIds.Length : 0));
            for (int i = 0; i < baseIds.Length; i++)
            {
                if (baseIds[i] >= 0 && !list.Contains(baseIds[i])) list.Add(baseIds[i]);
            }
            if (extraIds != null)
            {
                for (int i = 0; i < extraIds.Length; i++)
                {
                    if (extraIds[i] > 10000 && IsValidModRuntimeId(extraIds[i]) && !list.Contains(extraIds[i]))
                    {
                        list.Add(extraIds[i]);
                    }
                }
            }
            return list.ToArray();
        }


        private static string BuildGunPartJson(
            string guid, int modRuntimeId, int w, int h, int invX, int invY,
            int jsonPartType, float worldOffX, float worldOffY,
            string nameCn, string nameEn, string descCn, string descEn,
            float rarity, float weight, float price,
            int[] ammoIds,
            float dmg, float fireIntv, float speed, float acc, float recoil, float noise, float sightRng, float sightAng,
            float firingDurability,
            bool laser, float lR, float lG, float lB, float lA,
            bool thermal, bool scope, float scopeMag, float scopeView,
            (int id, float count)[] craftRecipe,
            bool hiddenItem = false, bool generateInRoom = true, int craftPlatform = 12, int ppu = 64)
        {
            if (!IsValidModRuntimeId(modRuntimeId))
                throw new InvalidOperationException($"[ZedArsenal] 非法 GunPart runtimeId={modRuntimeId} ({guid})");

            int effectiveCraftPlatform = (craftRecipe != null && craftRecipe.Length > 0) ? craftPlatform : 0;

            var sb = new StringBuilder(2200);
            sb.AppendLine("{");
            sb.AppendLine("  \"modType\": \"GunPart\",");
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
            sb.AppendLine($"  \"itemInventorySizeX\": {invX},");
            sb.AppendLine($"  \"itemInventorySizeY\": {invY},");
            sb.AppendLine($"  \"generateItemInRoom\": {(generateInRoom ? "true" : "false")},");
            sb.AppendLine("  \"generateItemInField\": false,");
            sb.AppendLine("  \"generateItemInCoastFloat\": 0.0,");
            sb.AppendLine($"  \"weight\": {F(weight)},");
            sb.AppendLine($"  \"itemPrice\": {F(price)},");
            sb.AppendLine("  \"stackNumber\": 0,");
            AppendRecipeArray(sb, "craftRecipeItems", craftRecipe);
            sb.AppendLine($"  \"craftPlatform\": {effectiveCraftPlatform},");
            sb.AppendLine("  \"craftAudioType\": 2,");
            sb.AppendLine("  \"craftOutputNumber\": 1,");
            AppendRecipeArray(sb, "repairRecipeItems", new[] { (53, 1f) });
            sb.AppendLine($"  \"gunPartType\": {jsonPartType},");
            sb.AppendLine($"  \"worldOffset_x\": {F(worldOffX)},");
            sb.AppendLine($"  \"worldOffset_y\": {F(worldOffY)},");
            sb.Append("  \"ammoIds\": [");
            if (ammoIds != null && ammoIds.Length > 0)
            {
                for (int i = 0; i < ammoIds.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(ammoIds[i].ToString(CultureInfo.InvariantCulture));
                }
            }
            sb.AppendLine("],");
            sb.AppendLine($"  \"damageFloat\": {F(dmg)},");
            sb.AppendLine($"  \"fireIntervalFloat\": {F(fireIntv)},");
            sb.AppendLine($"  \"speedFloat\": {F(speed)},");
            sb.AppendLine($"  \"accuracyFloat\": {F(acc)},");
            sb.AppendLine($"  \"recoilIntensityFloat\": {F(recoil)},");
            sb.AppendLine($"  \"noiseFloat\": {F(noise)},");
            sb.AppendLine($"  \"sightRangeFloat\": {F(sightRng)},");
            sb.AppendLine($"  \"sightAngleFloat\": {F(sightAng)},");
            sb.AppendLine($"  \"laserEffect\": {(laser ? "true" : "false")},");
            sb.AppendLine($"  \"laserColor_r\": {F(lR)},");
            sb.AppendLine($"  \"laserColor_g\": {F(lG)},");
            sb.AppendLine($"  \"laserColor_b\": {F(lB)},");
            sb.AppendLine($"  \"laserColor_a\": {F(lA)},");
            sb.AppendLine($"  \"firingDurability\": {F(firingDurability)},");
            sb.AppendLine("  \"airPressurePerSec\": 0.0,");
            sb.AppendLine("  \"airPressureGreenZone\": 0.0,");
            sb.AppendLine("  \"airPressureChargeZone\": 0.0,");
            sb.AppendLine("  \"fitsAllAirPoweredWeapons\": false,");
            sb.AppendLine($"  \"thermalVision\": {(thermal ? "true" : "false")},");
            sb.AppendLine($"  \"sniperScopeEffect\": {(scope ? "true" : "false")},");
            sb.AppendLine($"  \"sniperScopeMagnification\": {F(scopeMag)},");
            sb.AppendLine($"  \"sniperScopeViewSize\": {F(scopeView)}");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static int[] AllBallisticAmmoIds(bool includeCrossover = false)
        {
            var baseIds = new[]
            {
                100, 101, 102, 103, 104, 105, 106, 107,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo57x28,
                IdAmmo50Ae, IdAmmo58x42, IdAmmo20x82mm
            };
            return includeCrossover
                ? AppendValidIds(baseIds, IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndBioAcidCan,
                    IdAmmoIndPlasmaCore, IdAmmoIndArcCap, IdAmmoIndThermiteFuel)
                : baseIds;
        }

        private static int[] PrecisionRifleAmmoIds(bool includeCrossover = false)
        {
            var baseIds = new[]
            {
                102, 104, 105, 106,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo58x42, IdAmmo20x82mm
            };
            return includeCrossover
                ? AppendValidIds(baseIds, IdAmmoIndTungstenDart, IdAmmoIndPlasmaCore)
                : baseIds;
        }

        private static int[] StandardRifleSmgAmmoIds() => new[]
        {
            101, 102, 103, 104, 107,
            IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo57x28, IdAmmo58x42
        };

        private static int[] HeavyPrecisionMuzzleAmmoIds() => new[]
        {
            105, IdAmmo762x51, IdAmmo762x54r
        };

        private static int[] LongGunBipodAmmoIds(bool includeCrossover = false)
        {
            var baseIds = new[]
            {
                102, 104, 105, 106,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo58x42, IdAmmo20x82mm
            };
            return includeCrossover
                ? AppendValidIds(baseIds, IdAmmoIndTungstenDart, IdAmmoIndPlasmaCore)
                : baseIds;
        }

        private static int[] ButtstockAmmoIds(bool includeCrossover = false)
        {
            var baseIds = new[]
            {
                100, 101, 102, 103, 104, 105, 106, 107,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo58x42
            };
            return includeCrossover
                ? AppendValidIds(baseIds, IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndBioAcidCan,
                    IdAmmoIndPlasmaCore, IdAmmoIndArcCap, IdAmmoIndThermiteFuel)
                : baseIds;
        }

        private static int[] SmgPistolPdwAmmoIds() => new[]
        {
            101, 103, 107, IdAmmo57x28, IdAmmo50Ae
        };

        private static string BuildPartRmrMicroJson() => BuildGunPartJson(
            GUID_PART_RMR_MICRO, IdPartRmrMicro, 12, 12, 1, 1,
            1, 0.2f, 0.1625f,
            "Trijicon RMR 微型红点", "Trijicon RMR Micro Red Dot",
            "极轻开放式微型红点：缩小散布、缓和后坐并加快开镜指向，可稳固装于带瞄具槽的手枪、微冲、现代步枪与战术霰弹枪（莫辛/SKS 除外；枪店与警用/军事区搜刮）。",
            "Ultralight open-reflex micro red dot that tightens spread and speeds acquisition on handguns, SMGs, modern rifles, and combat shotguns (gun shop / LEO / military loot).",
            0.84f, 0.14f, 460f, AllBallisticAmmoIds(),
            1.00f, 0.96f, 1.00f, 0.72f, 0.88f, 1.00f, 1.18f, 1.12f,
            1800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartHoloG33Json() => BuildGunPartJson(
            GUID_PART_HOLO_G33, IdPartHoloG33, 24, 12, 2, 1,
            1, 0.1063f, 0.1781f,
            "EXPS3 全息+3X 翻转镜组", "EXPS3 Holo + G33 3X Magnifier",
            "近中通吃：全息快速捕捉搭配 3X 侧翻倍率镜，增远视野并压低散布；适配主流步枪、微冲、机枪与战术霰弹枪（手枪与莫辛/SKS 无法安装；高阶军用搜刮）。",
            "Holographic sight paired with a 3X flip magnifier for CQB speed and mid-range clarity on rifles, SMGs, machine guns, and combat shotguns (high-tier military loot).",
            0.89f, 0.48f, 780f, AllBallisticAmmoIds(),
            1.00f, 1.00f, 1.02f, 0.65f, 0.86f, 1.00f, 1.35f, 1.06f,
            1600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartLpvo1_6xJson() => BuildGunPartJson(
            GUID_PART_LPVO_1_6X, IdPartLpvo1_6x, 24, 12, 2, 1,
            1, 0.1063f, 0.1781f,
            "Razor 1-6X LPVO 战术镜", "Vortex Razor 1-6X LPVO Scope",
            "全距离精度核心：低倍可变焦精射镜配一体悬臂架，大幅拓展射程并稳固控枪；适配长短步枪、微冲、狙击枪（含莫辛/SKS）与机枪（手枪不可安装；枪店与军警区搜刮）。",
            "1-6X low-power variable optic in a rigid cantilever mount offering crisp magnification and low dispersion across rifles, SMGs, LMGs, and sniper platforms.",
            0.92f, 0.62f, 960f, AllBallisticAmmoIds(),
            1.03f, 1.00f, 1.04f, 0.56f, 0.82f, 1.00f, 1.52f, 0.92f,
            1500f, false, 0f, 0f, 0f, 0f, false, true, 1.45f, 0.85f,
            null);

        private static string BuildPartSniper12xJson() => BuildGunPartJson(
            GUID_PART_SNIPER_12X, IdPartSniper12x, 28, 12, 2, 1,
            1, 0.075f, 0.1781f,
            "PM II 12X 重型测距狙击镜", "PM II 12X Heavy Rangefinder Scope",
            "顶配反器材高倍镜：配备测距模组与 50mm 遮光罩，极限远程精准锁点；专为栓动/反器材重狙、精密步枪与莫辛-纳甘打造（手枪、霰弹枪与 SKS 无法安装；军事区稀有搜刮）。",
            "Heavy precision 12X scope with rangefinder and 50mm sunshade engineered for sniper, anti-materiel, and designated marksman rifles (rare military-zone loot).",
            0.96f, 0.95f, 1480f, PrecisionRifleAmmoIds(),
            1.08f, 1.05f, 1.08f, 0.45f, 0.84f, 1.00f, 1.82f, 0.75f,
            1400f, false, 0f, 0f, 0f, 0f, false, true, 2.0f, 0.92f,
            null);

        private static string BuildPartThermalNvgJson() => BuildGunPartJson(
            GUID_PART_THERMAL_NVG, IdPartThermalNvg, 24, 12, 2, 1,
            1, 0.1063f, 0.1781f,
            "双光谱热感夜视融合镜", "Dual-Spectrum Thermal/NVG Sight",
            "全天候猎杀镜：融合热成像高对比轮廓与微光夜视视野，夜战与浓雾无所遁形；兼容各类现代步枪、狙击枪、冲锋枪、机枪与战术霰弹枪（手枪与莫辛/SKS 除外；军事禁区稀有搜刮）。",
            "Dual-spectrum clip-on sight fusing thermal signatures with green night vision; fits modern rifles, snipers, SMGs, LMGs, and combat shotguns (rare military loot).",
            0.975f, 0.78f, 1850f, AllBallisticAmmoIds(),
            1.05f, 1.00f, 1.04f, 0.58f, 0.86f, 1.00f, 1.65f, 1.00f,
            1200f, false, 0f, 0f, 0f, 0f, true, true, 1.6f, 0.88f,
            null);

        private static string BuildPartPeq15LaserJson() => BuildGunPartJson(
            GUID_PART_PEQ15_LASER, IdPartPeq15Laser, 16, 12, 1, 1,
            1, 0.2188f, 0.1781f,
            "AN/PEQ-15 沙色战术激光盒", "AN/PEQ-15 FDE Tactical Laser",
            "顶部导轨激光校准盒：强力压低连续扫射散布并抑制枪口上跳；兼容现代手枪及步/微/霰/狙顶部导轨，且可与下挂红/绿枪灯激光同时点亮（军事/军警区搜刮）。",
            "FDE top-rail aiming laser module that tightens hipfire dispersion and tames climb on pistols, SMGs, rifles, and shotguns; stacks with underbarrel lasers (military loot).",
            0.87f, 0.22f, 620f, AllBallisticAmmoIds(),
            1.00f, 0.95f, 1.00f, 0.62f, 0.76f, 1.00f, 1.10f, 1.18f,
            2000f, true, 0.20f, 1.00f, 0.35f, 0.90f, false, false, 1.0f, 0.8f,
            null, ppu: 96);

        private static string BuildPartBrake50HeavyJson() => BuildGunPartJson(
            GUID_PART_BRAKE_50_HEAVY, IdPartBrake50Heavy, 28, 12, 1, 1,
            0, 0.3906f, 0.0766f,
            "巴雷特双室箭头重制退器", "Barrett Dual-Chevron Heavy Brake",
            "全威力精密枪口重制退器：大幅削减 .300 马格南与 7.62×51/54R 步/狙击枪（如 AWM、SVD、SCAR-H）的剧烈后坐，连点稳如泰山（.50 反器材枪与机枪锁定枪口除外；军用搜刮）。",
            "Heavy dual-chamber tank-style muzzle brake that cuts recoil dramatically on .300 WinMag and full-power 7.62mm rifles (excludes locked-muzzle .50 BMG & LMGs).",
            0.88f, 0.45f, 540f, HeavyPrecisionMuzzleAmmoIds(),
            1.04f, 0.94f, 1.04f, 0.78f, 0.52f, 1.22f, 1.00f, 1.00f,
            2200f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartSuppHeavyWrapJson() => BuildGunPartJson(
            GUID_PART_SUPP_HEAVY_WRAP, IdPartSuppHeavyWrap, 40, 12, 2, 1,
            0, 0.3906f, 0.0766f,
            "QDL 防烫包布重型消音器", "QDL Wrapped Heavy Suppressor",
            "大口径潜行消音器：隔热包布抑制枪管蜃景，专为 .300 马格南与 7.62 全威力步/狙（AWM、SVD、SCAR-H）打造（.50 BMG 短后坐反器材枪与机枪禁止加装；军事区搜刮）。",
            "Mirage-wrapped heavy suppressor for .300 WinMag and full-power 7.62mm precision rifles such as the AWM, SVD, and SCAR-H (military loot).",
            0.95f, 0.72f, 1180f, HeavyPrecisionMuzzleAmmoIds(),
            0.98f, 1.02f, 1.05f, 0.74f, 0.72f, 0.30f, 1.04f, 1.00f,
            1200f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartSuppSocomRc2Json() => BuildGunPartJson(
            GUID_PART_SUPP_SOCOM_RC2, IdPartSuppSocomRc2, 28, 12, 2, 1,
            0, 0.3906f, 0.0766f,
            "SOCOM RC2 快拆战术消音", "SOCOM556 RC2 QD Suppressor",
            "军规快拆特战消音：耐烧高耐久且初速损失极微，显著静音并稳固后坐；适配可改装枪口的现代步枪与微冲（手枪、左轮、霰弹与 AN-94 除外；军事区搜刮）。",
            "Quick-detach Inconel tactical suppressor combining high durability, deep suppression, and minimal velocity loss on threaded rifles and SMGs (military loot).",
            0.91f, 0.46f, 890f, StandardRifleSmgAmmoIds(),
            0.98f, 0.98f, 1.04f, 0.78f, 0.76f, 0.28f, 1.02f, 1.00f,
            1600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartCompTacticalJson() => BuildGunPartJson(
            GUID_PART_COMP_TACTICAL, IdPartCompTactical, 26, 12, 1, 1,
            0, 0.3906f, 0.0766f,
            "多室竞技枪口补偿器", "Multi-Port Tactical Compensator",
            "连射控枪神器：双向抑制垂直上跳与横向晃动，连发弹道紧成一点；兼容螺纹口步枪、微冲与半自动手枪（左轮、霰弹枪与 AN-94 等锁定枪口除外；枪店/警/军用搜刮）。",
            "Multi-port muzzle compensator that flattens climb and tightens follow-up bursts on threaded rifles, SMGs, and semi-auto pistols.",
            0.86f, 0.26f, 510f, StandardRifleSmgAmmoIds(),
            1.02f, 0.92f, 1.05f, 0.72f, 0.58f, 1.15f, 1.00f, 1.00f,
            2400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartSuppSalvo12Json() => BuildGunPartJson(
            GUID_PART_SUPP_SALVO12, IdPartSuppSalvo12, 36, 12, 2, 1,
            0, 0.3906f, 0.061f,
            "Salvo 12 偏心霰弹消音器", "Salvo 12 Eccentric Shotgun Suppressor",
            "潜行喷子救星：适配贝纳利 M4、AA-12、雷明顿 870 等具备枪口槽的 12 号霰弹枪，强力消音并收束弹丸散布（双管/转轮老霰弹除外；高阶军警搜刮）。",
            "Eccentric modular 12-gauge suppressor that slashes report while tightening buckshot spread on muzzle-threaded tactical shotguns.",
            0.90f, 0.68f, 820f, new[] { 100 },
            1.06f, 0.96f, 1.08f, 0.68f, 0.72f, 0.34f, 1.10f, 1.00f,
            1350f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartGripVerticalJson() => BuildGunPartJson(
            GUID_PART_GRIP_VERTICAL, IdPartGripVertical, 12, 16, 1, 1,
            2, 0.0391f, -0.0625f,
            "RVG 战术垂直前握把", "Magpul RVG Vertical Foregrip",
            "扫射控枪核心（3D塑料打印机可造）：安装于第 4 槽【下挂导轨】，大幅抑制连发上跳与散射积累；适配带下挂导轨的步枪、冲锋枪与战术霰弹枪（手枪、狙击步枪与一体握把/脚架枪型除外）。",
            "Lightweight polymer vertical foregrip for the 4th underbarrel rail on assault rifles, SMGs, and tactical shotguns (3D Plastic Printer craftable).",
            0.82f, 0.16f, 420f, AllBallisticAmmoIds(),
            1.00f, 0.95f, 1.00f, 0.80f, 0.66f, 1.00f, 1.00f, 1.06f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            new[] { (34, 3f), (35, 1f) });

        private static string BuildPartGripAngledJson() => BuildGunPartJson(
            GUID_PART_GRIP_ANGLED, IdPartGripAngled, 18, 12, 1, 1,
            2, -0.0078f, 0.0f,
            "AFG 镂空斜角前握把", "Magpul AFG Angled Foregrip",
            "人机工程指向握把（3D塑料打印机可造）：安装于第 4 槽【下挂导轨】，加快点射节奏并提升首发精度；适配带下挂导轨的步枪、冲锋枪与战术霰弹枪（手枪与狙击步枪不可安装）。",
            "Ergonomic angled foregrip for the 4th underbarrel rail, speeding burst cadence and precision on railed rifles, SMGs, and tactical shotguns (3D Plastic Printer craftable).",
            0.83f, 0.14f, 440f, AllBallisticAmmoIds(),
            1.00f, 0.92f, 1.04f, 0.72f, 0.78f, 1.00f, 1.05f, 1.10f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            new[] { (34, 3f), (35, 1f) });

        private static string BuildPartLightX300LaserJson() => BuildGunPartJson(
            GUID_PART_LIGHT_X300_LASER, IdPartLightX300Laser, 16, 12, 1, 1,
            2, 0.0391f, 0.0547f,
            "X400 强光枪灯激光一体机", "X400 Weaponlight & Laser Combo",
            "暗区夜战搭档：安装于第 4 槽【下挂导轨】，下挂暖白枪灯+红激光给顶部让出倍镜位（装上默认点亮，持枪按 [L] 照明键开关；戴随身手电/夜视仪时按 Shift+L 单独开关头灯）；适配现代手枪、步冲、战术霰弹与精密栓动狙击（M82A1/GM6 与自带脚架机枪除外；警/军区搜刮）。",
            "Underbarrel weaponlight with integral red laser for pistols, SMGs, rifles, combat shotguns, and precision rifles (defaults ON; press [L] Lights key to toggle, or Shift+L for body light; LEO / military loot).",
            0.88f, 0.20f, 680f, AllBallisticAmmoIds(),
            1.00f, 0.97f, 1.00f, 0.68f, 0.82f, 1.00f, 1.16f, 1.12f,
            2000f, true, 1.00f, 0.16f, 0.12f, 0.90f, false, false, 1.0f, 0.8f,
            null, ppu: 96);

        private static string BuildPartBipodHeavyJson() => BuildGunPartJson(
            GUID_PART_BIPOD_HEAVY, IdPartBipodHeavy, 22, 12, 2, 1,
            2, 0.0547f, 0.0f,
            "Harris 重型折叠两脚架", "Harris Folding Heavy Bipod",
            "炮台级架枪稳定：安装于第 4 槽【下挂导轨】，极致压缩精确点射散布与后坐；专为 M82A1、AWM、SVD、GM6 等重狙及 SCAR-H/HK416 等步枪打造（PKM/M240B/M249/RPK 已自带原厂脚架且手枪/微冲/霰弹除外；军区搜刮）。",
            "Heavy folding steel bipod for the 4th underbarrel rail on sniper/anti-materiel rifles and bare-forend battle rifles (integral-bipod LMGs & SMGs/shotguns excluded; military loot).",
            0.89f, 0.55f, 740f, LongGunBipodAmmoIds(),
            1.03f, 0.96f, 1.05f, 0.58f, 0.54f, 1.00f, 1.12f, 1.00f,
            2400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartStockPrsJson() => BuildGunPartJson(
            GUID_PART_STOCK_PRS, IdPartStockPrs, 24, 14, 2, 1,
            2, -0.12f, 0.0488f,
            "PRS 精密可调狙击枪托", "Magpul PRS Precision Buttstock",
            "精密贴腮尾托：具备高低可调贴腮与减震底托，大幅压制后坐与散布；适配 HK416、SCAR-H、贝纳利 M4、Vector 与原版可换托步/狙击枪械（高阶军警搜刮）。",
            "Adjustable precision marksman stock with cheek riser and rubber buttpad for modular rifles, carbines, and combat shotguns (military/LEO loot).",
            0.90f, 0.64f, 790f, ButtstockAmmoIds(),
            1.00f, 0.98f, 1.03f, 0.66f, 0.58f, 1.00f, 1.10f, 1.00f,
            2400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartStockCtrFdeJson() => BuildGunPartJson(
            GUID_PART_STOCK_CTR_FDE, IdPartStockCtrFde, 24, 14, 2, 1,
            2, -0.12f, 0.0488f,
            "CTR 沙色紧凑战术枪托", "Magpul CTR FDE Carbine Stock",
            "轻量化机动尾托（3D塑料打印机可造）：保持敏捷跑射与快速响应，摩擦锁紧稳固吸收后坐；通用各类可拆卸枪托的突击步枪、冲锋枪与战术霰弹枪。",
            "Lightweight FDE carbine stock with friction lock delivering crisp mobility and balanced recoil control on modular detachable-stock firearms (3D Plastic Printer craftable).",
            0.84f, 0.34f, 580f, ButtstockAmmoIds(),
            1.00f, 0.96f, 1.00f, 0.84f, 0.78f, 1.00f, 1.02f, 1.04f,
            2200f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            new[] { (34, 4f), (35, 1f) });

        private static string BuildPartStockUbrHeavyJson() => BuildGunPartJson(
            GUID_PART_STOCK_UBR_HEAVY, IdPartStockUbrHeavy, 24, 14, 2, 1,
            2, -0.12f, 0.0488f,
            "UBR 固定贴腮配重枪托", "Magpul UBR Heavy Duty Stock",
            "全自动控枪重托：配重均衡消除全自动连续上跳并具极高耐久，适配 HK416、SCAR-H、AR-15 与可换托班用轻机枪等全自动可拆托平台（PKM/M240B 固定托除外；高阶军警搜刮）。",
            "Heavy-duty fixed cheek-weld stock counterbalancing front-heavy modular assault rifles, battle rifles, and M249 SAW carbines (high-tier military/LEO loot).",
            0.91f, 0.76f, 860f, ButtstockAmmoIds(),
            1.00f, 1.00f, 1.00f, 0.72f, 0.52f, 1.00f, 1.06f, 1.00f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartStockPt1ZenitJson() => BuildGunPartJson(
            GUID_PART_STOCK_PT1_ZENIT, IdPartStockPt1Zenit, 24, 14, 2, 1,
            2, -0.12f, 0.0488f,
            "PT-1 泽宁特铝合金枪托", "Zenitco PT-1 Telescoping Stock",
            "俄系折托接口专属：泽宁特 CNC 铝合金伸缩托配合高调贴腮，强力压低连发后坐，支持一键折叠收紧枪身；仅适配俄系接口枪械（AN-94、AK-47、MK47 与 VSS；枪店/军区搜刮）。",
            "Machined Zenitco aluminum telescoping stock with elevated cheek riser and folding hinge exclusive to Eastern platforms (AN-94, AK-47, MK47, VSS).",
            0.92f, 0.58f, 920f, ButtstockAmmoIds(),
            1.00f, 0.97f, 1.02f, 0.68f, 0.56f, 1.00f, 1.08f, 1.02f,
            2600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartStockSkeletonTiJson() => BuildGunPartJson(
            GUID_PART_STOCK_SKELETON_TI, IdPartStockSkeletonTi, 22, 14, 2, 1,
            2, -0.0888f, 0.0488f,
            "钛合金极简镂空枪托", "Titanium Skeletonized Stock",
            "极速突击尾托：CNC 钛合金极低重量大幅提升跑射手感与补枪节拍，适合各类支持拆换尾托的突击步枪、冲锋枪与近战霰弹枪（军事区搜刮）。",
            "Minimalist CNC titanium skeleton stock engineered for maximum agility, crisp follow-up shots, and featherweight handling on modular firearms (military loot).",
            0.88f, 0.22f, 740f, ButtstockAmmoIds(),
            1.00f, 0.91f, 1.00f, 0.82f, 0.74f, 1.00f, 1.00f, 1.10f,
            2400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartOpticAcog4xJson() => BuildGunPartJson(
            GUID_PART_OPTIC_ACOG_4X, IdPartOpticAcog4x, 20, 12, 2, 1,
            1, 0.1375f, 0.1781f,
            "TA31 ACOG 4X 战斗光学镜", "Trijicon TA31 ACOG 4X Optic",
            "免电池氚光战斗镜：坚固耐用的 4X 棱镜狙击视角与极高耐久，中远步枪、微冲、机枪与战术霰弹枪常备（手枪与莫辛/SKS 除外；军警搜刮）。",
            "Battery-free tritium fiber-optic 4x32 prism combat scope offering rugged durability and crisp mid-range magnification on rifles, SMGs, LMGs, and shotguns.",
            0.91f, 0.45f, 1120f, AllBallisticAmmoIds(),
            1.02f, 1.02f, 1.04f, 0.58f, 0.88f, 1.00f, 1.55f, 0.90f,
            2200f, false, 0f, 0f, 0f, 0f, false, true, 1.55f, 0.86f,
            null);

        private static string BuildPartOpticPso1_4xJson() => BuildGunPartJson(
            GUID_PART_OPTIC_PSO1_4X, IdPartOpticPso1_4x, 26, 12, 2, 1,
            1, 0.0906f, 0.1781f,
            "PSO-1M2 俄制 4X 精射镜", "PSO-1M2 4X Marksman Scope",
            "华约/俄系专属经典 4X 精射镜：带橡胶眼罩防杂光与极低散布；专配俄系燕尾槽及经典长枪（SVD、AN-94、PKM、莫辛-纳甘、SKS、AK-47、MK47、RPK 与 VSS；军警搜刮）。",
            "Classic Eastern 4x24 scope with rubber eyecup exclusive to Russian/Eastern platforms (SVD, AN-94, PKM, Mosin, SKS, AK-47, MK47, RPK, VSS).",
            0.90f, 0.58f, 1050f, PrecisionRifleAmmoIds(),
            1.04f, 1.03f, 1.05f, 0.52f, 0.86f, 1.00f, 1.62f, 0.84f,
            1800f, false, 0f, 0f, 0f, 0f, false, true, 1.65f, 0.88f,
            null);

        private static string BuildPartOpticOkp7ReflexJson() => BuildGunPartJson(
            GUID_PART_OPTIC_OKP7_REFLEX, IdPartOpticOkp7Reflex, 16, 12, 1, 1,
            1, 0.1688f, 0.1781f,
            "OKP-7 燕尾绿标反射镜", "OKP-7 Low-Profile Reflex Sight",
            "超大净空视场：无框低矮绿标倒V分划显著加宽视野并加快点射指向；兼容现代手枪、微冲、步枪、机枪、霰弹枪及 SKS 导轨（枪店/军警区搜刮）。",
            "Ultra-open low-profile reflex sight with a glowing emerald reticle that widens awareness on handguns, SMGs, rifles, LMGs, shotguns, and the SKS.",
            0.86f, 0.20f, 580f, AllBallisticAmmoIds(),
            1.00f, 0.94f, 1.00f, 0.68f, 0.86f, 1.00f, 1.24f, 1.20f,
            1900f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartSuppOspreySmgJson() => BuildGunPartJson(
            GUID_PART_SUPP_OSPREY_SMG, IdPartSuppOspreySmg, 28, 12, 2, 1,
            0, 0.3906f, 0.061f,
            "Osprey 多边形偏心冲锋消音器", "SilencerCo Osprey SMG Suppressor",
            "手枪微冲静谧之王：下挂偏心多边形筒身不挡准星，强力消音并稳固连射；适配 9mm/.45/.22/5.7mm 冲锋枪与半自动手枪（左轮因转轮间隙漏气不可安装；枪店/警/军用搜刮）。",
            "Polygonal eccentric suppressor suspended below the sightline to silence 9mm, .45 ACP, .22 LR, and 5.7mm SMGs and semi-auto pistols (no revolvers).",
            0.89f, 0.32f, 760f, SmgPistolPdwAmmoIds(),
            0.99f, 0.97f, 1.02f, 0.76f, 0.74f, 0.25f, 1.02f, 1.02f,
            1800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartSuppDtk4ZenitJson() => BuildGunPartJson(
            GUID_PART_SUPP_DTK4_ZENIT, IdPartSuppDtk4Zenit, 32, 12, 2, 1,
            0, 0.3906f, 0.0766f,
            "DTK-4 钛合金重型消音器", "Zenitco DTK-4 Titanium Suppressor",
            "重型连射钛消音：纵向散热槽赋予超高耐久与优秀降噪增稳性能；专为现代突击/精确步枪与班用机枪螺纹口打造（适配 SVD、SCAR-H、HK416、AR-15、ARX100、TAR-21、AK-47、MK47、M249 与鲁格 M77；军事区搜刮）。",
            "Fluted titanium heavy rifle suppressor built for sustained auto fire with deep noise reduction; fits standard threaded assault/marksman rifles and M249/M77 (military loot).",
            0.93f, 0.52f, 1080f, PrecisionRifleAmmoIds(),
            1.00f, 0.99f, 1.06f, 0.74f, 0.70f, 0.28f, 1.03f, 1.00f,
            2100f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartMuzzleNoveskeKx3Json() => BuildGunPartJson(
            GUID_PART_MUZZLE_NOVESKE_KX3, IdPartMuzzleNoveskeKx3, 20, 12, 1, 1,
            0, 0.3906f, 0.0766f,
            "KX3 火焰猪前导增压制退器", "Noveske KX3 Blast Forward Brake",
            "CQB 短管增压利器：单室前导聚能略增枪口动能并大幅加快近战连发节拍；适配可改装枪口的步枪与冲锋枪（手枪、重狙与锁定枪口枪型除外；枪店/警用区搜刮）。",
            "Flaming Pig single-chamber blast-forwarding muzzle brake that boosts muzzle velocity and auto cadence on threaded rifles and SMGs (no handguns).",
            0.85f, 0.22f, 480f, StandardRifleSmgAmmoIds(),
            1.04f, 0.91f, 1.06f, 0.76f, 0.62f, 1.18f, 1.00f, 1.00f,
            2600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartGripRk1ZenitJson() => BuildGunPartJson(
            GUID_PART_GRIP_RK1_ZENIT, IdPartGripRk1Zenit, 14, 16, 1, 1,
            2, 0.0234f, -0.0625f,
            "RK-1 泽宁特斜装战术前握把", "Zenitco RK-1 B-25U Foregrip",
            "特战斜握把：安装于第 4 槽【下挂导轨】，B-25U 侧倾基座兼顾切枪手感与重型直握抑跳；适配带下挂导轨的步枪、微冲与战术霰弹枪（手枪、狙击枪与一体脚架/握把枪型除外；高阶军警搜刮）。",
            "Cant-mounted CNC Zenitco B-25U foregrip for the 4th underbarrel rail, blending wrist ergonomics with heavy recoil control on rifles, SMGs, and shotguns (military/LEO loot).",
            0.86f, 0.18f, 520f, AllBallisticAmmoIds(),
            1.00f, 0.93f, 1.00f, 0.72f, 0.64f, 1.00f, 1.02f, 1.08f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartLightPerst4GreenJson() => BuildGunPartJson(
            GUID_PART_LIGHT_PERST4_GREEN, IdPartLightPerst4Green, 18, 12, 1, 1,
            2, 0.0312f, 0.0547f,
            "Perst-4 远射绿光枪灯一体机", "Perst-4 Green Laser & Spotlight",
            "聚光绿激夜战利器：安装于第 4 槽【下挂导轨】，投射醒目绿激光并配远射冷白战术聚光灯（装上默认点亮，持枪按 [L] 照明键开关；戴随身手电/夜视仪时按 Shift+L 单独开关头灯）；适配带下挂导轨的手枪、步冲、战术霰弹与精密步/狙（M82A1/GM6 与自带脚架机枪除外；军事区搜刮）。",
            "Russian underbarrel unit combining a crisp green laser with a cool-white spotlight (defaults ON; press [L] Lights key to toggle, or Shift+L for body light); fits pistols, SMGs, rifles, shotguns, and precision rifles (military loot).",
            0.91f, 0.24f, 780f, AllBallisticAmmoIds(),
            1.00f, 0.96f, 1.00f, 0.62f, 0.80f, 1.00f, 1.24f, 1.08f,
            2200f, true, 0.20f, 1.00f, 0.42f, 0.92f, false, false, 1.0f, 0.8f,
            null, ppu: 96);

        private static string BuildPartIndOpticSmartFcJson() => BuildGunPartJson(
            GUID_PART_IND_OPTIC_SMART_FC, IdPartIndOpticSmartFc, 26, 12, 2, 1,
            1, 0.0906f, 0.1781f,
            "智能火控弹道瞄具", "Smart Fire-Control Optic",
            "【废土重工联动独占】集成单晶硅光学镜片与神经弹道测算 PCB 的军规智能火控瞄具，融合热成像、微光夜视与激光指示；兼容高斯狙、脉冲激光、强酸喷射器及全系主流长枪。",
            "Military smart fire-control optic combining thermal/NVG overlay, aiming laser, and ballistic tracking across advanced and modern long guns.",
            0.986f, 0.72f, 2400f, AllBallisticAmmoIds(true),
            1.06f, 0.96f, 1.06f, 0.42f, 0.88f, 1.00f, 2.05f, 0.85f,
            2600f, true, 0.25f, 0.92f, 0.40f, 0.88f, true, true, 1.85f, 0.90f,
            null, hiddenItem: true, generateInRoom: false);

        private static string BuildPartIndMuzzleMagCoilJson() => BuildGunPartJson(
            GUID_PART_IND_MUZZLE_MAG_COIL, IdPartIndMuzzleMagCoil, 28, 12, 2, 1,
            0, 0.3906f, 0.0844f,
            "磁轨助推枪口线圈", "Mag-Coil Accelerator Muzzle",
            "【废土重工联动独占】仅限电磁高斯狙击步枪与原版磁轨步枪前端串联的电磁二次助推线圈，大幅提高钨芯弹丸毁伤与初速，无法安装于火药枪械。",
            "Dual-stage electromagnetic accelerator muzzle coil exclusive to Gauss/rail rifles, boosting penetrator velocity and damage (incompatible with gunpowder guns).",
            0.986f, 0.85f, 2100f, new[] { IdAmmoIndTungstenDart },
            1.18f, 1.00f, 1.25f, 0.72f, 0.86f, 1.05f, 1.00f, 1.00f,
            2200f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null, hiddenItem: true, generateInRoom: false);

        private static string BuildPartIndGripServoGyroJson() => BuildGunPartJson(
            GUID_PART_IND_GRIP_SERVO_GYRO, IdPartIndGripServoGyro, 18, 16, 1, 1,
            1, 0.0078f, -0.0625f,
            "伺服陀螺稳定握把", "Servo-Gyro Stabilizer Grip",
            "【废土重工联动独占】安装于第 4 槽【下挂导轨】，内置双轴伺服陀螺仪动态抵消枪口上跳，扫射散布与后坐锐减；兼容高斯狙、脉冲激光及各类带下挂导轨的现代化长枪。",
            "Underbarrel twin-axis servo gyro stabilizer grip that cancels full-auto climb and recoil on railed modern long guns, Gauss sniper, and pulse laser rifles.",
            0.984f, 0.65f, 1950f, AllBallisticAmmoIds(true),
            1.00f, 0.95f, 1.00f, 0.68f, 0.52f, 1.00f, 1.00f, 1.05f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null, hiddenItem: true, generateInRoom: false);

        private static string BuildPartIndStockHydraulicJson() => BuildGunPartJson(
            GUID_PART_IND_STOCK_HYDRAULIC, IdPartIndStockHydraulic, 24, 14, 2, 1,
            2, -0.1200f, 0.0488f,
            "军工液压缓冲枪托", "Hydraulic Buffer Gunstock",
            "【废土重工联动独占】重工特种弹簧钢与液压双活塞复进缓冲托，大幅吸收重火力后坐冲击并保持高机动手感；适配各类可拆托枪械及高斯/激光/强酸重武（固定托枪械与火神机枪除外）。",
            "Industrial spring-steel hydraulic recoil buffer stock absorbing extreme weapon kick across detachable-stock firearms including Gauss, Pulse Laser, and Acid Projector.",
            0.984f, 0.78f, 1750f, ButtstockAmmoIds(true),
            1.00f, 0.96f, 1.00f, 0.74f, 0.48f, 1.00f, 1.00f, 1.04f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null, hiddenItem: true, generateInRoom: false);

        private static string BuildPartOpticVudu1_10xJson() => BuildGunPartJson(
            GUID_PART_OPTIC_VUDU_1_10X, IdPartOpticVudu1_10x, 28, 12, 2, 1,
            1, 0.075f, 0.1781f,
            "EOTECH Vudu 1-10X 精密变焦镜", "EOTECH Vudu 1-10X FFP Scope",
            "旗舰级多段变倍战术狙击镜：支持真倍率实景切换（1X 近战宽景 / 4X 中距精射 / 10X 超远狙杀），精准锁点且兼顾全距离压枪稳定；兼容步枪、精确射手步枪、狙击枪与机枪（手枪、霰弹与 SKS 除外；军事禁区搜刮）。",
            "First-focal-plane 1-10X variable precision optic with live magnification switching (1X / 4X / 10X); fits rifles, DMRs, snipers, and LMGs (rare military loot).",
            0.96f, 0.72f, 1620f, AllBallisticAmmoIds(),
            1.05f, 1.00f, 1.06f, 0.50f, 0.84f, 1.00f, 1.78f, 0.82f,
            1800f, false, 0f, 0f, 0f, 0f, false, true, 1.95f, 0.92f,
            null);

        private static string BuildPartOpticRangefinderDotJson() => BuildGunPartJson(
            GUID_PART_OPTIC_RANGEFINDER_DOT, IdPartOpticRangefinderDot, 18, 12, 1, 1,
            1, 0.1531f, 0.1781f,
            "智能激光测距标定红点镜", "Smart Laser Rangefinder Red Dot",
            "智能光电反射瞄具：在瞄准方向实时投射极细激光测距束并在战术微 HUD 显示准确米数与有效射程状态提示（最佳毁伤/轻度衰减/超距衰减）；适配手枪、冲锋枪、现代步枪、战术霰弹与狙击枪（莫辛除外；军警/军事区搜刮）。",
            "Smart reflex dot with integrated live laser rangefinder displaying exact target distance and effective ballistic zone on the tactical HUD (military/LEO loot).",
            0.92f, 0.34f, 1150f, AllBallisticAmmoIds(),
            1.02f, 0.95f, 1.02f, 0.62f, 0.84f, 1.00f, 1.32f, 1.14f,
            2000f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartMuzzleFullChokeJson() => BuildGunPartJson(
            GUID_PART_MUZZLE_FULL_CHOKE, IdPartMuzzleFullChoke, 18, 12, 1, 1,
            0, 0.3906f, 0.0688f,
            "Full Choke 战术霰弹收束喉管", "Full Choke Tactical Shotgun Choke",
            "12 号霰弹枪专属收束喉管：显著收窄弹丸散射锥角、提升出膛初速与单粒弹丸中距集中穿甲能力（适配贝纳利 M4、AA-12、雷明顿 870 等可换枪口霰弹枪；枪店与军警区搜刮）。",
            "Precision 12-gauge full choke tube that tightens buckshot spread, raises velocity, and concentrates mid-range pellet penetration (gun shop / LEO loot).",
            0.87f, 0.16f, 580f, new[] { 100 },
            1.08f, 1.00f, 1.12f, 0.68f, 0.90f, 1.04f, 1.08f, 1.00f,
            2600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartMuzzle3ProngFlashJson() => BuildGunPartJson(
            GUID_PART_MUZZLE_3PRONG_FLASH, IdPartMuzzle3ProngFlash, 20, 12, 1, 1,
            0, 0.3906f, 0.0688f,
            "SureFire 3-Prong 三叉消焰器", "SureFire 3-Prong Flash Hider",
            "全黑钢制开叉消焰器：大幅抹除枪口可见火光闪焰与夜间炫光，夜战偷袭几乎无焰曝位，同时温和抑跳并兼顾极高耐用；适配步枪、冲锋枪与精确射手步枪（枪店与军警区搜刮）。",
            "Blackened 3-prong open-tine flash hider that virtually eliminates visible muzzle flash in dark firefights with mild recoil smoothing (gun shop / LEO loot).",
            0.86f, 0.14f, 540f, AppendValidIds(StandardRifleSmgAmmoIds(), 105),
            1.00f, 0.97f, 1.02f, 0.86f, 0.82f, 0.92f, 1.04f, 1.04f,
            2800f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartStockMcxFoldJson() => BuildGunPartJson(
            GUID_PART_STOCK_MCX_FOLD, IdPartStockMcxFold, 22, 14, 2, 1,
            2, -0.0888f, 0.0488f,
            "SIG MCX 可折叠骨架枪托", "SIG MCX Folding Skeleton Stock",
            "轻量化折托机构：兼顾稳定控枪与快速侧折收拢，持枪按下折叠热键（或背包右键折叠）后可见收折贴靠机匣、近墙不易压枪并提升持枪移速，代价比是后坐/散布略升，展开即恢复稳态；适配可换托步/冲/霰（军警区搜刮）。",
            "Side-folding skeletonized stock toggleable on the fly: folded posture increases mobility and CQB wall clearance at the cost of higher recoil; unfolds instantly for full stability.",
            0.89f, 0.36f, 780f, ButtstockAmmoIds(),
            1.00f, 0.95f, 1.00f, 0.80f, 0.72f, 1.00f, 1.02f, 1.06f,
            2600f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartUbM203GlJson() => BuildGunPartJson(
            GUID_PART_UB_M203_GL, IdPartUbM203Gl, 28, 12, 2, 1,
            2, -0.0625f, 0.0f,
            "M203 下挂 40mm 榴弹发射器", "M203 40mm Underbarrel Launcher",
            "第 4 槽【下挂导轨】单发 40mm 榴弹发射器（使用 40mm 高爆榴弹）：管内有弹时按鼠标侧键直接发射高爆榴弹轰炸目标区域；打空后继续按同一侧键执行 1.8 秒手动塞弹装填（拆枪或换配件自动退弹防丢失；高危军区搜刮）。",
            "4th-slot underbarrel single-shot 40mm grenade launcher: press Side Mouse Button to fire an arcing HE grenade; press the same button when empty to manually reload (rare military loot).",
            0.95f, 1.36f, 1680f, StandardRifleSmgAmmoIds(),
            1.00f, 1.02f, 1.00f, 0.96f, 0.88f, 1.00f, 1.00f, 1.00f,
            1200f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartUbMasterkeyJson() => BuildGunPartJson(
            GUID_PART_UB_MASTERKEY, IdPartUbMasterkey, 30, 12, 2, 1,
            2, -0.0781f, 0.0f,
            "Masterkey 下挂短管霰弹枪", "KAC Masterkey Underbarrel Shotgun",
            "第 4 槽【下挂导轨】3 发管式短霰弹（使用 12 号霰弹）：近战应急连打 3 响轰门防扑，按鼠标侧键即可激发；打空后继续按同一侧键逐发手动塞弹（拆下配件自动退还余弹；军事区搜刮）。",
            "4th-slot 3-round underbarrel 12-gauge breaching shotgun: press Side Mouse Button to blast targets or breach doors; press the same button when empty to hand-load shells (military loot).",
            0.94f, 1.28f, 1520f, StandardRifleSmgAmmoIds(),
            1.00f, 1.01f, 1.00f, 0.95f, 0.86f, 1.00f, 1.00f, 1.00f,
            1400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

        private static string BuildPartUbM9BayonetJson() => BuildGunPartJson(
            GUID_PART_UB_M9_BAYONET, IdPartUbM9Bayonet, 28, 12, 2, 1,
            2, -0.0469f, 0.0f,
            "M9 军用战术刺刀", "M9 Tactical Bayonet",
            "第 4 槽【下挂导轨】近战刺刀（挂装于枪口前端刺刀座，刀刃直探枪口外）：无需切换武器，按鼠标侧键直接疾速突刺出刀，造成重创流血与短暂击退硬直，节省弹药防扑杀；适配主流步枪、战术霰弹与精射长枪（军警区搜刮）。",
            "Mounted at the forward muzzle lug via the 4th underbarrel slot: press Side Mouse Button for an instant bayonet thrust inflicting bleed and brief stagger without switching weapons (military/LEO loot).",
            0.88f, 0.42f, 660f, AllBallisticAmmoIds(),
            1.00f, 0.99f, 1.00f, 0.96f, 0.94f, 1.00f, 1.00f, 1.02f,
            2400f, false, 0f, 0f, 0f, 0f, false, false, 1.0f, 0.8f,
            null);

    }

    internal static class UnderbarrelSystem
    {
        internal const GunPartType SlotUnderbarrel = (GunPartType)4;
        private const string PROP_UB_ID = "za_ub_id";
        private const string PROP_UB_SHOTS = "za_ub_shots";
        private const string PROP_UB_DUR = "za_ub_dur";
        private const string PROP_UB_PAINT = "za_ub_paint";
        private const string PROP_UB_LIGHT = "za_ub_light";
        private const float DEFAULT_PART_DURABILITY = 100f;
        private const float DEFAULT_PART_MAX_SHOTS = 1800f;

        private static readonly Dictionary<int, Vector2> VanillaUnderbarrelOffsets = new Dictionary<int, Vector2>
        {
            // 7 把经 GunRigEditor v3 人工逐像素锁定的原版主战枪械（M249 自带折叠两脚架，已锁下挂）
            { 400, new Vector2(0.7344f, 0.0938f) },
            { 401, new Vector2(0.5781f, 0.0938f) },
            { 403, new Vector2(0.7812f, 0.0938f) },
            { 430, new Vector2(0.7656f, 0.0938f) },
            { 440, new Vector2(0.7500f, 0.1094f) },
            { 441, new Vector2(0.7656f, 0.1094f) },
            { 445, new Vector2(0.8438f, 0.0625f) },
            // 带现代下挂战术导轨的原版手枪与微/步/狙（去除左轮、实木老式枪身及自带一体前握把/脚架枪型；9 处坐标经逐像素护木对齐）
            { 404, new Vector2(0.4844f, 0.0781f) },
            { 405, new Vector2(0.3906f, 0.1250f) },
            { 407, new Vector2(0.8125f, 0.0938f) },
            { 408, new Vector2(0.5938f, 0.0469f) },
            { 409, new Vector2(0.4844f, 0.1562f) },
            { 412, new Vector2(0.4062f, 0.1406f) },
            { 413, new Vector2(0.5312f, 0.1875f) },
            { 414, new Vector2(0.4375f, 0.1250f) },
            { 415, new Vector2(0.6562f, 0.1250f) },
            { 417, new Vector2(1.1250f, 0.1406f) },
            { 419, new Vector2(0.5312f, 0.1875f) },
            { 420, new Vector2(0.5625f, 0.0625f) },
            { 422, new Vector2(0.4062f, 0.1250f) },
            { 431, new Vector2(0.7188f, 0.0938f) },
            { 432, new Vector2(0.5000f, 0.0938f) },
            { 434, new Vector2(1.0312f, 0.1094f) }
        };

        private static readonly Il2CppSystem.Collections.Generic.HashSet<InventoryData> _copyVisitedScratch =
            new Il2CppSystem.Collections.Generic.HashSet<InventoryData>();
        private static readonly List<int> _preFireAmmoStack = new List<int>(4);
        private static readonly List<int> _preFireFrameStack = new List<int>(4);
        private static int _previewDurabilityDepth;
        private static bool _showGunpartDurabilityFlag;
        private static int _repairCallbackDepth;
        private static bool _inHoverEnter;
        private static int _hoverComputeIndex;
        private static ItemData _hoveredCandidate;
        private static bool _skipRemoveCarriedInChangeGunPart;
        private static int _openPanelDepth;
        private static WeaponModifyPanel _activeModifyPanel;
        private static ItemData _activeModifyWeapon;
        private static ItemData _activeOptionsWeapon;
        private static bool _bypassLegacySlotUnlock;
        private static readonly Dictionary<System.IntPtr, Vector2> _generatedMainBodyOrigins =
            new Dictionary<System.IntPtr, Vector2>();
        private static readonly Dictionary<System.IntPtr, Sprite> _trimmedVanillaMainBodyCache =
            new Dictionary<System.IntPtr, Sprite>();

        internal static void OnBeforeOpenPanel(WeaponModifyPanel panel, ItemData weaponData)
        {
            _openPanelDepth++;
            _activeModifyPanel = panel;
            _activeModifyWeapon = weaponData;
        }

        internal static Exception OnOpenPanelFinalizer(WeaponModifyPanel panel, Exception ex)
        {
            if (_openPanelDepth > 0) _openPanelDepth--;
            if (_openPanelDepth == 0) _activeModifyWeapon = null;
            if (ex == null) return null;

            _activeModifyPanel = null;
            ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 打开武器改装面板发生异常，已执行防卡死恢复并安全关闭改装界面: " + ex);
            try { panel?.RestorePausedTimeScale(); } catch { }
            try { ZedZone.Net.NetContainerSync.ClientEndSuppressLootClose(); } catch { }
            try
            {
                if (panel != null && panel.gameObject != null)
                {
                    panel.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(panel.gameObject);
                }
            }
            catch { }
            return null;
        }

        internal static void OnBeforeShowItemOptions(BasicItemUI ui)
        {
            _activeOptionsWeapon = ui != null ? ui.itemdata : null;
        }

        internal static void OnFinallyShowItemOptions()
        {
            _activeOptionsWeapon = null;
        }

        private static ItemData GetActiveModifyPanelWeaponData()
        {
            if (_openPanelDepth > 0 && _activeModifyWeapon != null)
            {
                return _activeModifyWeapon;
            }
            if (_activeModifyPanel != null)
            {
                try
                {
                    if (_activeModifyPanel.gameObject != null &&
                        _activeModifyPanel.gameObject.activeInHierarchy &&
                        _activeModifyPanel.weaponData != null)
                    {
                        return _activeModifyPanel.weaponData;
                    }
                }
                catch { }
            }
            return null;
        }

        internal static bool HasInstalledPartInVanillaSlot(ItemData wd, GunPartType slot)
        {
            if (wd == null || wd.properties == null) return false;
            try
            {
                var props = wd.properties;
                switch (slot)
                {
                    case GunPartType.Barrel:
                        return props.Length > 8 && (int)props[8] > 0;
                    case GunPartType.Aimer:
                        return props.Length > 10 && (int)props[10] > 0;
                    case GunPartType.Gunstock:
                        return props.Length > 12 && (int)props[12] > 0;
                    default:
                        return false;
                }
            }
            catch
            {
                return false;
            }
        }

        internal static bool HasAnyInstalledVanillaPart(ItemData wd)
        {
            return HasInstalledPartInVanillaSlot(wd, GunPartType.Barrel) ||
                   HasInstalledPartInVanillaSlot(wd, GunPartType.Aimer) ||
                   HasInstalledPartInVanillaSlot(wd, GunPartType.Gunstock);
        }

        internal static bool IsNormallySlotModifiable(ItemAttr_RangedWeapon weapon, GunPartType slot)
        {
            if (weapon == null) return false;
            bool prev = _bypassLegacySlotUnlock;
            _bypassLegacySlotUnlock = true;
            try
            {
                return weapon.IsSlotModifiable(slot);
            }
            finally
            {
                _bypassLegacySlotUnlock = prev;
            }
        }

        internal static void ClosePanelIfNoModifiableSlotsRemain(WeaponModifyPanel panel)
        {
            if (_openPanelDepth > 0 || panel == null) return;
            try
            {
                if (panel.gameObject == null || !panel.gameObject.activeInHierarchy) return;
                var wd = panel.weaponData;
                if (wd == null) return;
                var im = ItemManager.instance;
                var rw = (im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(wd.itemId))
                    ? im.itemAttrDic[wd.itemId]?.TryCast<ItemAttr_RangedWeapon>()
                    : null;
                if (rw != null && !rw.HasModifyEntry())
                {
                    panel.ClosePanel();
                }
            }
            catch { }
        }

        internal static Exception OnRefreshFinalizer(Exception ex)
        {
            if (ex == null) return null;
            if (_openPanelDepth > 0) return ex;

            ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 刷新武器改装面板发生异常，已拦截保护以防界面卡死: " + ex);
            return null;
        }

        internal static void OnAfterGunPartBuildItemAttr(GunPartModData data, ItemAttr_GunPart attr)
        {
            if (data == null || attr == null) return;
            if (Phase2PilotContent.IsUnderbarrelPartGuid(data.modGuid))
            {
                attr.gunPartType = SlotUnderbarrel;
            }
        }

        internal static void OnAfterGetGunPartTypeStr(GunPartType partType, ref string result)
        {
            if (partType == SlotUnderbarrel)
            {
                result = LanguageRegistry.IsCurrentChinese() ? "下挂导轨" : "Underbarrel";
            }
        }

        internal static bool IsWeaponUnderbarrelCompatible(ItemAttr_RangedWeapon weaponAttr)
        {
            if (weaponAttr == null || !ZedArsenalPlugin.CfgEnableTacticalAttachments.Value) return false;
            return TryGetWeaponUnderbarrelOffset(weaponAttr.itemId, out _);
        }

        internal static bool TryGetWeaponUnderbarrelOffset(int weaponId, out Vector2 offset)
        {
            if (Phase2PilotContent.TryGetCustomWeaponUnderbarrelOffset(weaponId, out offset))
            {
                return true;
            }
            if (VanillaUnderbarrelOffsets.TryGetValue(weaponId, out offset))
            {
                return true;
            }
            offset = Vector2.zero;
            return false;
        }

        internal static void OnAfterIsSlotModifiable(GunPartType slotType, ItemAttr_RangedWeapon weaponAttr, ref bool result)
        {
            if (slotType == SlotUnderbarrel)
            {
                result = IsWeaponUnderbarrelCompatible(weaponAttr);
                return;
            }
            if (!result && !_bypassLegacySlotUnlock && weaponAttr != null)
            {
                var wd = GetActiveModifyPanelWeaponData();
                if (wd != null && wd.itemId == weaponAttr.itemId && HasInstalledPartInVanillaSlot(wd, slotType))
                {
                    result = true;
                }
            }
        }

        internal static void OnAfterHasModifyEntry(ItemAttr_RangedWeapon weaponAttr, ref bool result)
        {
            if (!result && IsWeaponUnderbarrelCompatible(weaponAttr))
            {
                result = true;
                return;
            }
            if (!result && weaponAttr != null)
            {
                var wd = _activeOptionsWeapon ?? GetActiveModifyPanelWeaponData();
                if (wd != null && wd.itemId == weaponAttr.itemId && HasAnyInstalledVanillaPart(wd))
                {
                    result = true;
                }
            }
        }

        internal static void EnsureSlotOrderHasUnderbarrel()
        {
            if (!ZedArsenalPlugin.CfgEnableTacticalAttachments.Value) return;
            try
            {
                var cur = WeaponModifyPanel.SLOT_ORDER;
                if (cur != null)
                {
                    for (int i = 0; i < cur.Length; i++)
                    {
                        if (cur[i] == SlotUnderbarrel) return;
                    }
                    var next = new Il2CppStructArray<GunPartType>(cur.Length + 1);
                    for (int i = 0; i < cur.Length; i++) next[i] = cur[i];
                    next[cur.Length] = SlotUnderbarrel;
                    WeaponModifyPanel.SLOT_ORDER = next;
                }
            }
            catch { }
        }

        internal static void OnAfterBuildSlotMarkers(WeaponModifyPanel panel)
        {
            if (panel == null || panel.slotMarkers == null) return;
            try
            {
                string label = LanguageRegistry.IsCurrentChinese() ? "下挂导轨" : "Underbarrel";
                for (int i = 0; i < panel.slotMarkers.Count; i++)
                {
                    var m = panel.slotMarkers[i];
                    if (m != null && m.type == SlotUnderbarrel)
                    {
                        m.topLane = false;
                        if (m.typeText != null) m.typeText.text = label;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 构建改装槽位标记异常: " + ex.Message);
            }
        }

        internal static int GetInstalledUnderbarrelId(ItemData weaponData)
        {
            if (weaponData == null) return 0;
            try
            {
                string raw = weaponData.GetProperty(PROP_UB_ID);
                if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int partId) && partId > 0)
                {
                    return partId;
                }
            }
            catch { }
            return 0;
        }

        private static float GetMaxFiringShots(int partId)
        {
            if (partId <= 0) return DEFAULT_PART_MAX_SHOTS;
            try
            {
                var im = ItemManager.instance;
                var gp = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(partId)
                    ? im.itemAttrDic[partId]?.TryCast<ItemAttr_GunPart>()
                    : null;
                if (gp != null && gp.firingDurability > 1f)
                {
                    return gp.firingDurability;
                }
            }
            catch { }
            return DEFAULT_PART_MAX_SHOTS;
        }

        private static float GetPartItemShots(ItemData partData, int partId)
        {
            float maxShots = GetMaxFiringShots(partId);
            if (partData == null) return maxShots;
            try
            {
                if (partData.properties != null && partData.properties.Length > 0)
                {
                    return Mathf.Clamp(ItemAttr_RangedWeapon.GetGunPartDurability(partData), 0f, maxShots);
                }
                float pct = Mathf.Clamp(partData.durability, 0f, DEFAULT_PART_DURABILITY);
                return Mathf.Clamp((pct / DEFAULT_PART_DURABILITY) * maxShots, 0f, maxShots);
            }
            catch { }
            return maxShots;
        }

        internal static float GetInstalledUnderbarrelShots(ItemData weaponData, int partId)
        {
            float maxShots = GetMaxFiringShots(partId);
            if (weaponData == null) return maxShots;
            try
            {
                string rawShots = weaponData.GetProperty(PROP_UB_SHOTS);
                if (!string.IsNullOrEmpty(rawShots) && float.TryParse(rawShots, NumberStyles.Float, CultureInfo.InvariantCulture, out float shots))
                {
                    return Mathf.Clamp(shots, 0f, maxShots);
                }
                string rawLegacyPct = weaponData.GetProperty(PROP_UB_DUR);
                if (!string.IsNullOrEmpty(rawLegacyPct) && float.TryParse(rawLegacyPct, NumberStyles.Float, CultureInfo.InvariantCulture, out float legacyPct))
                {
                    return Mathf.Clamp((Mathf.Clamp(legacyPct, 0f, DEFAULT_PART_DURABILITY) / DEFAULT_PART_DURABILITY) * maxShots, 0f, maxShots);
                }
            }
            catch { }
            return maxShots;
        }

        internal static float GetInstalledUnderbarrelRatio(ItemData weaponData, int partId)
        {
            float maxShots = Mathf.Max(1f, GetMaxFiringShots(partId));
            return Mathf.Clamp01(GetInstalledUnderbarrelShots(weaponData, partId) / maxShots);
        }

        internal static string GetInstalledUnderbarrelPaint(ItemData weaponData)
        {
            if (weaponData == null) return "";
            try { return weaponData.GetProperty(PROP_UB_PAINT) ?? ""; } catch { return ""; }
        }

        internal static void SetUnderbarrelState(ItemData weaponData, int partId, float shots, string paintId, string lightState = null)
        {
            if (weaponData == null) return;
            try
            {
                if (partId > 0)
                {
                    float maxShots = GetMaxFiringShots(partId);
                    weaponData.SetProperty(PROP_UB_ID, partId.ToString(CultureInfo.InvariantCulture));
                    weaponData.SetProperty(PROP_UB_SHOTS, Mathf.Clamp(shots, 0f, maxShots).ToString("0.###", CultureInfo.InvariantCulture));
                    weaponData.SetProperty(PROP_UB_DUR, "");
                    weaponData.SetProperty(PROP_UB_PAINT, paintId ?? "");
                    if (lightState != null) weaponData.SetProperty(PROP_UB_LIGHT, lightState);
                }
                else
                {
                    ClearUnderbarrelOnWeapon(weaponData);
                }
            }
            catch { }
        }

        internal static void ClearUnderbarrelOnWeapon(ItemData weaponData)
        {
            if (weaponData == null) return;
            try
            {
                weaponData.SetProperty(PROP_UB_ID, "");
                weaponData.SetProperty(PROP_UB_SHOTS, "");
                weaponData.SetProperty(PROP_UB_DUR, "");
                weaponData.SetProperty(PROP_UB_PAINT, "");
                weaponData.SetProperty(PROP_UB_LIGHT, "");
                ArsenalTacticalV2Controller.ClearUnderbarrelAmmoProperties(weaponData);
            }
            catch { }
        }

        internal static ItemData CreateDetachedUnderbarrelItemData(ItemData weaponData)
        {
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return null;

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null || !im.itemAttrDic.ContainsKey(ubPartId)) return null;
            var attr = im.itemAttrDic[ubPartId];
            if (attr == null) return null;

            var partData = im.GetRandomDataByAttr(attr, false, false);
            if (partData == null) return null;

            float shots = GetInstalledUnderbarrelShots(weaponData, ubPartId);
            float ratio = GetInstalledUnderbarrelRatio(weaponData, ubPartId);
            var origProps = partData.properties;
            var nextProps = new Il2CppStructArray<float>(Math.Max(1, origProps != null ? origProps.Length : 1));
            if (origProps != null)
            {
                for (int i = 0; i < origProps.Length; i++) nextProps[i] = origProps[i];
            }
            nextProps[0] = shots;
            partData.properties = nextProps;
            partData.durability = ratio * DEFAULT_PART_DURABILITY;
            partData.itemNumberFloat = 1f;
            string paint = GetInstalledUnderbarrelPaint(weaponData);
            if (!string.IsNullOrEmpty(paint)) partData.paintTextureDataID = paint;
            return partData;
        }

        internal static void TryAutoDetachIncompatibleUnderbarrel(ItemData weaponData, bool allowReturnToPlayer = true)
        {
            if (weaponData == null) return;
            if (GetInstalledUnderbarrelId(weaponData) <= 0) return;
            if (TryGetWeaponUnderbarrelOffset(weaponData.itemId, out _)) return;

            if (!allowReturnToPlayer)
            {
                try { ClearUnderbarrelOnWeapon(weaponData); } catch { }
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var cd = player != null ? player.characterData : null;
            if (player == null || cd == null) return;

            try
            {
                var oldPart = CreateDetachedUnderbarrelItemData(weaponData);
                ClearUnderbarrelOnWeapon(weaponData);
                if (oldPart != null)
                {
                    bool returned = false;
                    try { returned = player.AddItemToCharacter(oldPart, true); } catch { returned = false; }
                    if (!returned && gc != null)
                    {
                        Vector2 dropPos = new Vector2(player.transform.position.x, player.transform.position.y);
                        gc.DropItem(oldPart, dropPos, 0f, 0f, false, 0f, cd.zLevel, player.standVz);
                    }
                }
                try { ItemManager.ClearItemDataSpriteCache(); } catch { }
                try { gc?.RefreshInventoryPanels(); } catch { }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 自动退回旧存档不兼容下挂配件异常: " + ex.Message);
            }
        }

        internal static void OnAfterGetInstalledPartData(ItemData weaponData, GunPartType partType, ref ItemData result)
        {
            if (partType == SlotUnderbarrel)
            {
                result = CreateDetachedUnderbarrelItemData(weaponData);
            }
        }

        internal static void OnAfterRefreshSlotMarkers(WeaponModifyPanel panel, ItemAttr_RangedWeapon weaponAttr)
        {
            if (panel == null || panel.slotMarkers == null) return;
            try
            {
                var wd = panel.weaponData;
                TryAutoDetachIncompatibleUnderbarrel(wd);
                int ubPartId = GetInstalledUnderbarrelId(wd);
                bool compat = IsWeaponUnderbarrelCompatible(weaponAttr);
                var im = ItemManager.instance;
                string label = LanguageRegistry.IsCurrentChinese() ? "下挂导轨" : "Underbarrel";

                for (int i = 0; i < panel.slotMarkers.Count; i++)
                {
                    var m = panel.slotMarkers[i];
                    if (m == null || m.type != SlotUnderbarrel) continue;

                    m.topLane = false;
                    if (m.typeText != null) m.typeText.text = label;
                    m.modifiable = compat;
                    m.hasInstalledPart = compat && ubPartId > 0;
                    if (m.group != null)
                    {
                        m.group.alpha = compat ? 1f : 0.35f;
                        m.group.blocksRaycasts = compat;
                        m.group.interactable = compat;
                    }

                    if (m.hasInstalledPart && im != null)
                    {
                        Sprite iconSp = null;
                        try
                        {
                            string paint = GetInstalledUnderbarrelPaint(wd);
                            iconSp = !string.IsNullOrEmpty(paint)
                                ? im.GetPaintedPartSprite(ubPartId, paint, null)
                                : im.GetItemSprite(ubPartId);
                        }
                        catch
                        {
                            try { iconSp = im.GetItemSprite(ubPartId); } catch { }
                        }
                        if (m.icon != null)
                        {
                            m.icon.sprite = iconSp;
                            m.icon.enabled = iconSp != null;
                            if (iconSp != null) m.icon.color = Color.white;
                        }
                        if (m.duraBG != null) m.duraBG.gameObject.SetActive(true);
                        if (m.duraFill != null)
                        {
                            float ratio = GetInstalledUnderbarrelRatio(wd, ubPartId);
                            m.duraFill.sizeDelta = new Vector2(ratio * 34f, 0f);
                            if (m.duraFillImage != null)
                            {
                                m.duraFillImage.raycastTarget = false;
                                m.duraFillImage.color = ratio > 0.5f
                                    ? new Color(0.28f, 0.85f, 0.36f, 1f)
                                    : (ratio > 0.2f ? new Color(0.95f, 0.72f, 0.20f, 1f) : new Color(0.90f, 0.24f, 0.22f, 1f));
                            }
                        }
                    }
                    else
                    {
                        if (m.icon != null)
                        {
                            m.icon.sprite = null;
                            m.icon.enabled = false;
                        }
                        if (m.duraBG != null) m.duraBG.gameObject.SetActive(false);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 刷新下挂槽位标记异常: " + ex.Message);
            }
        }

        internal static void OnAfterRefreshMarkerPositions(
            WeaponModifyPanel panel,
            Sprite sprite,
            Il2CppSystem.Collections.Generic.Dictionary<GunPartType, Rect> partRects)
        {
            if (panel == null || panel.slotMarkers == null || sprite == null) return;
            float sw = sprite.rect.width;
            float sh = sprite.rect.height;
            if (sw <= 1f || sh <= 1f) return;

            try
            {
                var weaponData = panel.weaponData;
                int weaponId = weaponData != null ? weaponData.itemId : 0;
                var im = ItemManager.instance;
                ItemAttr_RangedWeapon rw = (im != null && weaponId > 0 && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(weaponId))
                    ? im.itemAttrDic[weaponId]?.TryCast<ItemAttr_RangedWeapon>()
                    : null;

                Sprite baseSp = weaponId > 0
                    ? (ModSpriteRegistry.TryGet(weaponId, "MainBody")
                       ?? ModSpriteRegistry.GetMain(weaponId)
                       ?? (im != null ? im.GetItemSprite(weaponId) : null))
                    : null;
                int regPpu = weaponId > 0 ? ModSpriteRegistry.GetPPU(weaponId) : 0;
                float ppu = (baseSp != null && baseSp.pixelsPerUnit > 1f)
                    ? baseSp.pixelsPerUnit
                    : (regPpu > 1 ? regPpu : (sprite.pixelsPerUnit > 1f ? sprite.pixelsPerUnit : 64f));
                float gw = (baseSp != null && baseSp.rect.width > 1f) ? baseSp.rect.width : sw;
                float gh = (baseSp != null && baseSp.rect.height > 1f) ? baseSp.rect.height : sh;

                Vector2 mbOrigin = Vector2.zero;
                _generatedMainBodyOrigins.TryGetValue(sprite.Pointer, out mbOrigin);

                float gripX = rw != null ? (gw * 0.5f - rw.spriteOffset.x * ppu) : (gw * 0.35f);
                float gripY = rw != null ? (gh * 0.5f - rw.spriteOffset.y * ppu) : (gh * 0.35f);
                float scale = Mathf.Min(512f / sw, 146f / sh);

                var topList = new List<WeaponModifyPanel.SlotMarker>(4);
                var botList = new List<WeaponModifyPanel.SlotMarker>(4);

                for (int i = 0; i < panel.slotMarkers.Count; i++)
                {
                    var m = panel.slotMarkers[i];
                    if (m == null) continue;
                    if (m.root != null && !m.root.gameObject.activeSelf) continue;

                    m.topLane = (m.type == GunPartType.Aimer || m.type == GunPartType.Barrel);
                    if (m.line != null) m.line.gameObject.SetActive(m.modifiable);
                    if (m.anchorDot != null) m.anchorDot.gameObject.SetActive(m.modifiable);

                    if (partRects == null || !partRects.ContainsKey(m.type))
                    {
                        float px;
                        float py;
                        if (m.type == GunPartType.Barrel)
                        {
                            float rawBx = (rw != null && rw.gunPointOffset.sqrMagnitude > 0.0001f)
                                ? (gripX + rw.gunPointOffset.x * ppu - 4f)
                                : ((rw != null && rw.barrelOffset.sqrMagnitude > 0.0001f)
                                    ? (rw.barrelOffset.x * ppu + 16f)
                                    : (gw * 0.85f));
                            float rawBy = (rw != null && rw.gunPointOffset.sqrMagnitude > 0.0001f)
                                ? (gripY + rw.gunPointOffset.y * ppu)
                                : ((rw != null && rw.barrelOffset.sqrMagnitude > 0.0001f)
                                    ? (rw.barrelOffset.y * ppu + 6f)
                                    : (gh * 0.56f));
                            px = mbOrigin.x + Mathf.Clamp(rawBx, gw * 0.72f, gw - 3f);
                            py = mbOrigin.y + Mathf.Clamp(rawBy, gh * 0.35f, gh * 0.85f);
                        }
                        else if (m.type == GunPartType.Aimer)
                        {
                            float rawAx = (rw != null && rw.aimerOffset.sqrMagnitude > 0.0001f)
                                ? ((rw.aimerOffset.x + 0.16f) * ppu)
                                : (gw * 0.48f);
                            float rawAy = (rw != null && rw.aimerOffset.sqrMagnitude > 0.0001f)
                                ? ((rw.aimerOffset.y + 0.16f) * ppu)
                                : (gh * 0.72f);
                            px = mbOrigin.x + Mathf.Clamp(rawAx, gw * 0.25f, gw * 0.70f);
                            py = mbOrigin.y + Mathf.Clamp(rawAy, gh * 0.55f, gh * 0.92f);
                        }
                        else if (m.type == GunPartType.Gunstock)
                        {
                            if (rw != null && rw.weaponType == RangedWeaponType.Crossbow && rw.gunstockOffset.sqrMagnitude > 0.0001f)
                            {
                                float rawGx = gw * 0.5f + rw.gunstockOffset.x * ppu - 4f;
                                float rawGy = gh * 0.5f + rw.gunstockOffset.y * ppu + 4f;
                                px = mbOrigin.x + Mathf.Clamp(rawGx, gw * 0.45f, gw * 0.92f);
                                py = mbOrigin.y + Mathf.Clamp(rawGy, gh * 0.18f, gh * 0.75f);
                            }
                            else
                            {
                                px = mbOrigin.x + gw * 0.13f;
                                py = mbOrigin.y + gh * 0.50f;
                            }
                        }
                        else if (m.type == GunPartType.ShellCollector)
                        {
                            px = mbOrigin.x + Mathf.Clamp(gripX + 10f, gw * 0.34f, gw * 0.54f);
                            py = mbOrigin.y + gh * 0.36f;
                        }
                        else if (m.type == SlotUnderbarrel)
                        {
                            bool hasUb = TryGetWeaponUnderbarrelOffset(weaponId, out var ubOff);
                            float rawUx = hasUb ? ((ubOff.x + 0.10f) * ppu) : (gw * 0.62f);
                            float rawUy = hasUb ? ((ubOff.y + 0.08f) * ppu) : (gh * 0.30f);
                            px = mbOrigin.x + Mathf.Clamp(rawUx, gw * 0.45f, gw * 0.90f);
                            py = mbOrigin.y + Mathf.Clamp(rawUy, gh * 0.18f, gh * 0.55f);
                        }
                        else
                        {
                            px = sw * 0.5f;
                            py = sh * 0.5f;
                        }

                        m.anchorStagePos = new Vector2(
                            280f + (px - sw * 0.5f) * scale,
                            125f + (py - sh * 0.5f) * scale);
                    }

                    if (m.topLane) topList.Add(m);
                    else botList.Add(m);
                }

                PackLaneMulti(topList);
                PackLaneMulti(botList);

                for (int i = 0; i < panel.slotMarkers.Count; i++)
                {
                    var m = panel.slotMarkers[i];
                    if (m != null) panel.PlaceMarkerVisual(m);
                }
            }
            catch { }
        }

        private static int CanonicalSlotOrder(GunPartType t)
        {
            if (t == GunPartType.Gunstock || t == GunPartType.Aimer) return 0;
            if (t == GunPartType.ShellCollector || t == GunPartType.Barrel) return 1;
            if (t == SlotUnderbarrel) return 2;
            return 99;
        }

        private static void PackLaneMulti(List<WeaponModifyPanel.SlotMarker> lane)
        {
            if (lane == null || lane.Count == 0) return;
            lane.Sort((a, b) =>
            {
                int c = a.anchorStagePos.x.CompareTo(b.anchorStagePos.x);
                return c != 0 ? c : CanonicalSlotOrder(a.type).CompareTo(CanonicalSlotOrder(b.type));
            });

            int n = lane.Count;
            float[] xs = new float[n];
            const float minX = 27f;
            const float maxX = 533f;
            const float minSep = 64f;
            for (int i = 0; i < n; i++)
            {
                xs[i] = Mathf.Clamp(lane[i].anchorStagePos.x, minX, maxX);
            }
            for (int pass = 0; pass < 8; pass++)
            {
                for (int i = 0; i < n - 1; i++)
                {
                    if (xs[i + 1] - xs[i] < minSep)
                    {
                        float mid = 0.5f * (xs[i] + xs[i + 1]);
                        xs[i] = mid - minSep * 0.5f;
                        xs[i + 1] = mid + minSep * 0.5f;
                    }
                }
                xs[0] = Mathf.Max(minX, xs[0]);
                for (int i = 1; i < n; i++)
                {
                    if (xs[i] < xs[i - 1] + minSep) xs[i] = xs[i - 1] + minSep;
                }
                xs[n - 1] = Mathf.Min(maxX, xs[n - 1]);
                for (int i = n - 2; i >= 0; i--)
                {
                    if (xs[i] > xs[i + 1] - minSep) xs[i] = xs[i + 1] - minSep;
                }
            }
            for (int i = 0; i < n; i++)
            {
                lane[i].chipX = xs[i];
            }
        }

        internal static bool OnBeforeGetPreviewEntry(
            WeaponModifyPanel panel,
            GunPartType slot,
            int candidateId,
            ItemData candidate,
            ref WeaponModifyPanel.PreviewEntry result)
        {
            if (slot != SlotUnderbarrel || panel == null || panel.weaponData == null) return true;

            long key = (((long)(int)slot) << 32) ^ (uint)candidateId;
            try
            {
                if (panel.previewSpriteCache != null && panel.previewSpriteCache.ContainsKey(key))
                {
                    var cached = panel.previewSpriteCache[key];
                    if (cached != null)
                    {
                        result = cached;
                        return false;
                    }
                }

                _copyVisitedScratch.Clear();
                var clone = panel.weaponData.CopyItemData(_copyVisitedScratch);
                if (clone != null)
                {
                    if (candidate != null && candidateId > 0)
                    {
                        float candShots = GetPartItemShots(candidate, candidate.itemId);
                        SetUnderbarrelState(clone, candidate.itemId, candShots, candidate.paintTextureDataID ?? "");
                    }
                    else
                    {
                        ClearUnderbarrelOnWeapon(clone);
                    }

                    var im = ItemManager.instance;
                    var partRects = new Il2CppSystem.Collections.Generic.Dictionary<GunPartType, Rect>();
                    Sprite prevSp = im != null ? im.GetGeneratedGunSprite(clone, false, false, partRects, null) : null;
                    if (prevSp != null)
                    {
                        var entry = new WeaponModifyPanel.PreviewEntry();
                        entry.sprite = prevSp;
                        entry.partRects = partRects;
                        entry.generated = true;
                        panel.previewSpriteCache?.TryAdd(key, entry);
                        result = entry;
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 生成下挂导轨预览图异常: " + ex.Message);
            }

            result = null;
            return false;
        }

        internal static void OnBeforeCandidateHoverEnter(ItemData candidate)
        {
            _inHoverEnter = true;
            _hoverComputeIndex = 0;
            _hoveredCandidate = candidate;
        }

        internal static void OnFinallyCandidateHoverEnter()
        {
            _inHoverEnter = false;
            _hoverComputeIndex = 0;
        }

        internal static void OnBeforeCandidateHoverExit()
        {
            _inHoverEnter = false;
            _hoverComputeIndex = 0;
            _hoveredCandidate = null;
        }

        internal static void OnAfterComputeStats(WeaponModifyPanel panel, ref WeaponModifyPanel.GunStats stats)
        {
            if (panel == null || panel.weaponData == null) return;
            try
            {
                if (!TryGetWeaponUnderbarrelOffset(panel.weaponData.itemId, out _)) return;

                int callNo = _inHoverEnter ? ++_hoverComputeIndex : 1;
                int ubPartId = GetInstalledUnderbarrelId(panel.weaponData);
                float ubShots = ubPartId > 0 ? GetInstalledUnderbarrelShots(panel.weaponData, ubPartId) : 0f;

                if (_inHoverEnter && callNo >= 2 && panel.hasSelectedSlot && panel.selectedSlot == SlotUnderbarrel)
                {
                    if (_hoveredCandidate != null && _hoveredCandidate.itemId > 0)
                    {
                        ubPartId = _hoveredCandidate.itemId;
                        ubShots = GetPartItemShots(_hoveredCandidate, ubPartId);
                    }
                    else
                    {
                        ubPartId = 0;
                        ubShots = 0f;
                    }
                }

                if (ubPartId <= 0) return;

                var im = ItemManager.instance;
                var attr = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId)
                    ? im.itemAttrDic[ubPartId]?.TryCast<ItemAttr_GunPart>()
                    : null;
                if (attr == null) return;

                stats.damage *= ItemAttr_GunPart.DegradeFloat(attr.damageFloat, true, ubShots);
                float inv = ItemAttr_GunPart.DegradeFloat(attr.fireIntervalFloat, false, ubShots);
                if (inv > 0.001f) stats.rpm /= inv;
                stats.bulletSpeed *= ItemAttr_GunPart.DegradeFloat(attr.speedFloat, true, ubShots);
                stats.fireAngle *= ItemAttr_GunPart.DegradeFloat(attr.accuracyFloat, false, ubShots);
                stats.recoil *= ItemAttr_GunPart.DegradeFloat(attr.recoilIntensityFloat, false, ubShots);
                stats.noise *= ItemAttr_GunPart.DegradeFloat(attr.noiseFloat, false, ubShots);
                stats.sightRange *= ItemAttr_GunPart.DegradeFloat(attr.sightRangeFloat, true, ubShots);
                stats.sightAngle *= ItemAttr_GunPart.DegradeFloat(attr.sightAngleFloat, true, ubShots);
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 计算下挂配件面板属性异常: " + ex.Message);
            }
        }

        internal static bool OnBeforeChangeGunPart(ItemData newPart, GunPartType slotType, ItemData weaponData)
        {
            if (newPart != null && weaponData != null)
            {
                var im = ItemManager.instance;
                if (im != null && im.itemAttrDic != null)
                {
                    var rw = im.itemAttrDic.ContainsKey(weaponData.itemId) ? im.itemAttrDic[weaponData.itemId]?.TryCast<ItemAttr_RangedWeapon>() : null;
                    var gp = im.itemAttrDic.ContainsKey(newPart.itemId) ? im.itemAttrDic[newPart.itemId]?.TryCast<ItemAttr_GunPart>() : null;
                    if (rw != null && gp != null && !ArsenalAttachmentRules.IsPartCompatibleWithWeapon(gp, rw))
                    {
                        return false;
                    }
                }
            }
            if (slotType != SlotUnderbarrel) return true;
            if (weaponData == null) return false;

            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                var cd = player != null ? player.characterData : null;

                ArsenalTacticalV2Controller.ReturnInstalledUnderbarrelAmmo(weaponData);
                var oldPart = CreateDetachedUnderbarrelItemData(weaponData);
                if (oldPart != null && player != null)
                {
                    bool returned = false;
                    try { returned = player.AddItemToCharacter(oldPart, true); } catch { returned = false; }
                    if (!returned && gc != null && cd != null)
                    {
                        Vector2 dropPos = new Vector2(player.transform.position.x, player.transform.position.y);
                        gc.DropItem(oldPart, dropPos, 0f, 0f, false, 0f, cd.zLevel, player.standVz);
                    }
                }

                ClearUnderbarrelOnWeapon(weaponData);
                if (newPart != null)
                {
                    float shots = GetPartItemShots(newPart, newPart.itemId);
                    if (!_skipRemoveCarriedInChangeGunPart)
                    {
                        bool consumed = false;
                        if (cd != null)
                        {
                            try { consumed = BasicCharacterController.RemoveCarriedItemFromCharacter(cd, newPart, true); } catch { consumed = false; }
                        }
                        if (!consumed && BasicItemUI.dragDropSourceInventory != null && BasicItemUI.dragDropSourceInventory.itemList != null)
                        {
                            var srcInv = BasicItemUI.dragDropSourceInventory;
                            for (int i = 0; i < srcInv.itemList.Count; i++)
                            {
                                if (srcInv.itemList[i] != null && srcInv.itemList[i].Pointer == newPart.Pointer)
                                {
                                    srcInv.itemList.RemoveAt(i);
                                    srcInv.NotifyDataChanged(true, newPart, false);
                                    break;
                                }
                            }
                        }
                    }
                    bool defaultLightOn =
                        (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightX300Laser) &&
                         newPart.itemId == Phase2PilotContent.IdPartLightX300Laser) ||
                        (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green) &&
                         newPart.itemId == Phase2PilotContent.IdPartLightPerst4Green);
                    SetUnderbarrelState(weaponData, newPart.itemId, shots, newPart.paintTextureDataID ?? "", defaultLightOn ? "1" : "0");
                }

                try { ItemManager.ClearItemDataSpriteCache(); } catch { }
                try { player?.RefreshEquippedItemVisuals(weaponData); } catch { }
                try
                {
                    if (player != null && player.rangedWeapon != null && player.rangedWeapon.weaponData != null &&
                        player.rangedWeapon.weaponData.Pointer == weaponData.Pointer)
                    {
                        SyncUnderbarrelWeaponLight(player.rangedWeapon);
                    }
                }
                catch { }
                try { CharacterWeaponSlotUI.RefreshEquippedWeapon(weaponData, false); } catch { }
                try
                {
                    var rwPanel = RangedWeaponInfoPanel._instance;
                    if (rwPanel != null && rwPanel.weapon != null && rwPanel.weapon.weaponData != null && rwPanel.weapon.weaponData.Pointer == weaponData.Pointer)
                    {
                        rwPanel.RefreshWeaponIcon();
                    }
                }
                catch { }
                try { gc?.RefreshInventoryPanels(); } catch { }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 更换下挂导轨配件异常: " + ex.Message);
            }
            return false;
        }

        internal static void OnAfterTryInstallOnWeaponSlot(
            BasicItemUI itemUi,
            CharacterWeaponSlotUI slotUi,
            ItemAttr partBaseAttr,
            ref bool result)
        {
            if (result || itemUi == null || slotUi == null || itemUi.itemdata == null || slotUi.currentWeaponData == null) return;
            var gp = partBaseAttr != null ? partBaseAttr.TryCast<ItemAttr_GunPart>() : null;
            if (gp == null || gp.gunPartType != SlotUnderbarrel) return;

            var im = ItemManager.instance;
            var weaponData = slotUi.currentWeaponData;
            var rw = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(weaponData.itemId)
                ? im.itemAttrDic[weaponData.itemId]?.TryCast<ItemAttr_RangedWeapon>()
                : null;
            if (!IsWeaponUnderbarrelCompatible(rw) || !gp.IsAmmoCompatible(rw)) return;

            result = TryConsumeDraggedPartAndInstall(itemUi.itemdata, itemUi.inventoryPanel?.inventoryData, weaponData);
            if (result)
            {
                try { slotUi.RefreshSlotUI(); } catch { }
                try { itemUi.FinishWeaponSlotInstall(slotUi, slotUi.weaponSlotIndex); } catch { }
            }
        }

        internal static void OnAfterDropOnDefault(
            BasicItemUI selfUi,
            ItemAttr attr,
            GameObject dropObj,
            ref bool result)
        {
            if (result || selfUi == null || selfUi.itemdata == null || dropObj == null) return;
            var otherUi = dropObj.GetComponentInParent<BasicItemUI>();
            if (otherUi == null || otherUi.itemdata == null || otherUi.itemdata.Pointer == selfUi.itemdata.Pointer) return;

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;

            ItemData partData = null;
            InventoryData partInv = null;
            ItemData weaponData = null;

            var selfGp = attr != null ? attr.TryCast<ItemAttr_GunPart>() : null;
            if (selfGp != null && selfGp.gunPartType == SlotUnderbarrel)
            {
                partData = selfUi.itemdata;
                partInv = selfUi.inventoryPanel?.inventoryData ?? BasicItemUI.dragDropSourceInventory;
                weaponData = otherUi.itemdata;
            }
            else
            {
                var otherAttr = im.itemAttrDic.ContainsKey(otherUi.itemdata.itemId) ? im.itemAttrDic[otherUi.itemdata.itemId] : null;
                var otherGp = otherAttr != null ? otherAttr.TryCast<ItemAttr_GunPart>() : null;
                if (otherGp != null && otherGp.gunPartType == SlotUnderbarrel)
                {
                    partData = otherUi.itemdata;
                    partInv = otherUi.inventoryPanel?.inventoryData ?? BasicItemUI.dragDropSourceInventory;
                    weaponData = selfUi.itemdata;
                    selfGp = otherGp;
                }
            }

            if (partData == null || weaponData == null || selfGp == null) return;
            var rw = im.itemAttrDic.ContainsKey(weaponData.itemId)
                ? im.itemAttrDic[weaponData.itemId]?.TryCast<ItemAttr_RangedWeapon>()
                : null;
            if (!IsWeaponUnderbarrelCompatible(rw) || !selfGp.IsAmmoCompatible(rw)) return;

            if (TryConsumeDraggedPartAndInstall(partData, partInv, weaponData))
            {
                result = true;
            }
        }

        private static bool TryConsumeDraggedPartAndInstall(ItemData partData, InventoryData sourceInv, ItemData weaponData)
        {
            if (partData == null || weaponData == null) return false;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var cd = player != null ? player.characterData : null;

            bool removed = false;
            if (sourceInv != null && sourceInv.itemList != null)
            {
                for (int i = 0; i < sourceInv.itemList.Count; i++)
                {
                    if (sourceInv.itemList[i] != null && sourceInv.itemList[i].Pointer == partData.Pointer)
                    {
                        sourceInv.itemList.RemoveAt(i);
                        sourceInv.NotifyDataChanged(true, partData, false);
                        removed = true;
                        break;
                    }
                }
            }
            if (!removed && cd != null)
            {
                try { removed = BasicCharacterController.RemoveCarriedItemFromCharacter(cd, partData, true); } catch { removed = false; }
            }
            if (!removed) return false;

            bool prevSkip = _skipRemoveCarriedInChangeGunPart;
            try
            {
                _skipRemoveCarriedInChangeGunPart = true;
                ItemAttr_RangedWeapon.ChangeGunPart(partData, SlotUnderbarrel, weaponData);
            }
            finally
            {
                _skipRemoveCarriedInChangeGunPart = prevSkip;
            }
            try { gc?.RefreshInventoryPanels(); } catch { }
            return true;
        }

        internal static void OnAfterBuildDisassembleProducts(
            ItemData weaponData,
            Il2CppSystem.Collections.Generic.List<ItemData> subitemList,
            bool contentsOnly,
            BasicItemUI.DisassembleBuildResult result)
        {
            if (contentsOnly || weaponData == null || subitemList == null) return;
            if (result == BasicItemUI.DisassembleBuildResult.Abort) return;

            ArsenalTacticalV2Controller.ReturnInstalledUnderbarrelAmmo(weaponData, subitemList);
            var ub = CreateDetachedUnderbarrelItemData(weaponData);
            if (ub != null)
            {
                subitemList.Add(ub);
                ClearUnderbarrelOnWeapon(weaponData);
            }
        }

        internal static void OnAfterBuildGunPartsRepairPlan(
            ItemData weaponData,
            CharacterData characterData,
            Il2CppSystem.Collections.Generic.List<InventoryData> externalInventories,
            ref BasicItemUI.GunPartsRepairPlan plan)
        {
            if (weaponData == null || plan == null) return;
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;

            float maxShots = GetMaxFiringShots(ubPartId);
            float curShots = GetInstalledUnderbarrelShots(weaponData, ubPartId);
            if (curShots >= maxShots - 0.5f) return;

            var im = ItemManager.instance;
            var ubAttr = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId) ? im.itemAttrDic[ubPartId] : null;
            string partName = ubAttr != null ? ubAttr.ItemName : (LanguageRegistry.IsCurrentChinese() ? "下挂导轨配件" : "Underbarrel Attachment");

            var matList = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            var kit = new RecipeItemData();
            kit.itemId = 53;
            kit.itemNumber = 1f;
            matList.Add(kit);

            var entry = new BasicItemUI.GunPartsRepairEntry();
            entry.partName = partName;
            entry.durabilityPropertyIndex = -4;
            entry.repairFullValue = maxShots;
            entry.materialList = matList;

            plan.needRepairList?.Add(entry);

            // 在原生 RepairAllGunPartsOf 回调内严禁把负数下标放进 repairableList（否则 Loop 2 写 properties[-4] 必崩）
            if (_repairCallbackDepth > 0) return;

            float haveKits = 0f;
            try
            {
                var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
                if (player != null)
                {
                    haveKits += player.GetTotalItemNumberByID(53);
                }
                else if (characterData != null && characterData.inventoryData != null)
                {
                    haveKits += characterData.inventoryData.GetTotalItemNumberByID(53);
                }
                if (externalInventories != null)
                {
                    for (int i = 0; i < externalInventories.Count; i++)
                    {
                        var inv = externalInventories[i];
                        if (inv != null) haveKits += inv.GetTotalItemNumberByID(53);
                    }
                }
            }
            catch { }

            if (haveKits >= 0.999f)
            {
                plan.repairableList?.Add(entry);
            }
            else
            {
                var miss = new BasicItemUI.GunPartsRepairMissing();
                miss.partName = partName;
                miss.materialItemId = 53;
                miss.missingNumber = 1;
                plan.missingList?.Add(miss);
            }
        }

        private static Type _repairCtxType;
        private static ConstructorInfo _repairCtxPtrCtor;
        private static PropertyInfo _repairCtxWeaponProp;
        private static PropertyInfo _repairCtxExtInvsProp;
        private static PropertyInfo _repairCtxOnAppliedProp;

        internal static bool ApplyDynamicRepairAllPatch(Harmony harmony)
        {
            if (harmony == null) return false;
            try
            {
                Type[] nested = typeof(BasicItemUI).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
                Type targetType = null;
                MethodInfo targetMethod = null;
                for (int i = 0; i < nested.Length; i++)
                {
                    Type nt = nested[i];
                    if (nt == null) continue;
                    var pw = nt.GetProperty("m_weaponData");
                    var pe = nt.GetProperty("m_externalInventories");
                    var pa = nt.GetProperty("onRepairApplied");
                    if (pw == null || pe == null || pa == null) continue;

                    MethodInfo[] methods = nt.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo cand = null;
                    for (int j = 0; j < methods.Length; j++)
                    {
                        var mm = methods[j];
                        if (mm.ReturnType == typeof(bool) &&
                            mm.GetParameters().Length == 0 &&
                            mm.Name.IndexOf("RepairAllGunPartsOf", StringComparison.Ordinal) >= 0)
                        {
                            cand = mm;
                            break;
                        }
                    }
                    if (cand == null) continue;

                    targetType = nt;
                    targetMethod = cand;
                    _repairCtxWeaponProp = pw;
                    _repairCtxExtInvsProp = pe;
                    _repairCtxOnAppliedProp = pa;
                    break;
                }

                if (targetType == null || targetMethod == null)
                {
                    ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 未找到 BasicItemUI 配件一键全修闭包回调，已安全跳过该扩展钩子。");
                    return false;
                }

                _repairCtxType = targetType;
                _repairCtxPtrCtor = targetType.GetConstructor(new[] { typeof(IntPtr) });

                var pre = new HarmonyMethod(typeof(ZedArsenalPatches), nameof(ZedArsenalPatches.OnBeforeRepairAllCallback));
                var post = new HarmonyMethod(typeof(ZedArsenalPatches), nameof(ZedArsenalPatches.OnAfterRepairAllCallback));
                var fin = new HarmonyMethod(typeof(ZedArsenalPatches), nameof(ZedArsenalPatches.OnFinallyRepairAllCallback));
                harmony.Patch(targetMethod, prefix: pre, postfix: post, finalizer: fin);
                ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 动态绑定配件一键全修回调成功: {targetType.FullName}.{targetMethod.Name}");
                return true;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 动态绑定配件一键全修回调异常（不影响主功能）: " + ex.Message);
                return false;
            }
        }

        internal static void OnBeforeRepairAllCallback() => _repairCallbackDepth++;

        internal static void OnFinallyRepairAllCallback()
        {
            if (_repairCallbackDepth > 0) _repairCallbackDepth--;
        }

        internal static void OnAfterRepairAllCallback(Il2CppSystem.Object ctx, ref bool result)
        {
            if (ctx == null || _repairCtxWeaponProp == null) return;

            ItemData wd = null;
            Il2CppSystem.Collections.Generic.List<InventoryData> extInvs = null;
            Il2CppSystem.Action onApplied = null;
            object typedCtx = null;
            try
            {
                typedCtx = (_repairCtxType != null && _repairCtxType.IsInstanceOfType(ctx))
                    ? (object)ctx
                    : _repairCtxPtrCtor?.Invoke(new object[] { ctx.Pointer });
                if (typedCtx == null) return;
                wd = _repairCtxWeaponProp.GetValue(typedCtx) as ItemData;
                extInvs = _repairCtxExtInvsProp?.GetValue(typedCtx) as Il2CppSystem.Collections.Generic.List<InventoryData>;
                onApplied = _repairCtxOnAppliedProp?.GetValue(typedCtx) as Il2CppSystem.Action;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 读取配件全修回调上下文异常: " + ex.Message);
                return;
            }

            if (wd == null) return;
            int ubPartId = GetInstalledUnderbarrelId(wd);
            if (ubPartId <= 0) return;

            float maxShots = GetMaxFiringShots(ubPartId);
            float curShots = GetInstalledUnderbarrelShots(wd, ubPartId);
            if (curShots >= maxShots - 0.5f) return;

            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            if (player == null) return;

            try
            {
                if (BasicItemUI.ConsumeMaterialFromSources(player, extInvs, 53, 1f))
                {
                    wd.SetProperty(PROP_UB_SHOTS, maxShots.ToString("0.###", CultureInfo.InvariantCulture));
                    wd.SetProperty(PROP_UB_DUR, "");
                    try { onApplied?.Invoke(); } catch { }
                    result = true;
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 修理下挂配件异常: " + ex.Message);
            }
        }

        internal static void OnAfterGetInstalledGunPartsPrice(ItemData weaponData, ref float price)
        {
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;
            var im = ItemManager.instance;
            var attr = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId) ? im.itemAttrDic[ubPartId] : null;
            if (attr != null)
            {
                float ratio = GetInstalledUnderbarrelRatio(weaponData, ubPartId);
                price += attr.itemPrice * Mathf.Lerp(0.35f, 1.0f, ratio);
            }
        }

        internal static void OnAfterGetItemInventoryWeight(ItemData weaponData, ref float weight)
        {
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;
            var im = ItemManager.instance;
            var attr = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId) ? im.itemAttrDic[ubPartId] : null;
            if (attr != null)
            {
                weight += attr.weight;
            }
        }

        internal static void OnAfterGetItemDetailString(ItemData weaponData, ref string detail)
        {
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;
            var im = ItemManager.instance;
            var attr = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId) ? im.itemAttrDic[ubPartId] : null;
            if (attr == null) return;

            float maxShots = GetMaxFiringShots(ubPartId);
            float shots = GetInstalledUnderbarrelShots(weaponData, ubPartId);
            bool cn = LanguageRegistry.IsCurrentChinese();
            string slotLabel = cn ? "下挂导轨" : "Underbarrel";
            string lightTag = "";
            if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightX300Laser) && ubPartId == Phase2PilotContent.IdPartLightX300Laser) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green) && ubPartId == Phase2PilotContent.IdPartLightPerst4Green))
            {
                bool on = IsUnderbarrelLightOn(weaponData);
                string keyLbl = GetLightsKeyLabel();
                lightTag = cn
                    ? (on ? $" · 照明:开 [按{keyLbl}开关]" : $" · 照明:关 [按{keyLbl}开启]")
                    : (on ? $" · Light:ON [{keyLbl}]" : $" · Light:OFF [{keyLbl}]");
            }
            string line = $"\n[{slotLabel}] {attr.ItemName} ({Mathf.RoundToInt(shots)}/{Mathf.RoundToInt(maxShots)}{lightTag})";
            detail = string.IsNullOrEmpty(detail) ? line.TrimStart('\n') : (detail + line);
            ArsenalTacticalV2Controller.AppendWeaponDetailString(weaponData, ref detail);
        }

        internal static void OnAfterGetItemTextureCacheNameString(ItemData weaponData, ref string cacheKey)
        {
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId > 0)
            {
                string paint = GetInstalledUnderbarrelPaint(weaponData);
                cacheKey = $"{cacheKey}_ub{ubPartId}_{paint}";
            }
            if (ArsenalTacticalV2Controller.IsWeaponStockFolded(weaponData))
            {
                cacheKey = $"{cacheKey}_sf1";
            }
        }

        internal static void OnBeforeGetGeneratedGunSprite(bool showGunpartDurability)
        {
            _previewDurabilityDepth++;
            _showGunpartDurabilityFlag = showGunpartDurability;
        }

        internal static void OnFinallyGetGeneratedGunSprite()
        {
            if (_previewDurabilityDepth > 0) _previewDurabilityDepth--;
            if (_previewDurabilityDepth == 0) _showGunpartDurabilityFlag = false;
        }

        internal static bool TryGetVanillaBakedStockCutX(int weaponId, out int cutX)
        {
            if (weaponId == 421) { cutX = 29; return true; } // M249 通用机枪 (96x32): 原版将原厂枪托直接画在主图 x=11..28
            if (weaponId == 415) { cutX = 25; return true; } // VSS 微声步枪 (80x32): 原版将木托后框画在主图 x=4..24，x>=25 为握把
            if (weaponId == 440) { cutX = 25; return true; } // 鲁格 .300 马格南 (96x32): 原版将镂空尾托画在主图 x=6..24，x>=25 为握把
            cutX = 0;
            return false;
        }

        private static Sprite GetOrCreateTrimmedVanillaMainBodySprite(Sprite srcSprite, int cutX)
        {
            if (srcSprite == null || cutX <= 0) return srcSprite;
            System.IntPtr key = srcSprite.Pointer;
            if (key != System.IntPtr.Zero &&
                _trimmedVanillaMainBodyCache.TryGetValue(key, out var cached) &&
                cached != null &&
                cached.Pointer != System.IntPtr.Zero)
            {
                return cached;
            }

            try
            {
                Texture2D srcTex = srcSprite.texture;
                if (srcTex == null) return srcSprite;
                Rect r = srcSprite.rect;
                int rx = Mathf.RoundToInt(r.x);
                int ry = Mathf.RoundToInt(r.y);
                int w = Mathf.RoundToInt(r.width);
                int h = Mathf.RoundToInt(r.height);
                if (w < 8 || h < 8) return srcSprite;

                int split = Mathf.Clamp(cutX, 1, w - 1);
                var srcPixels = srcTex.GetPixels(rx, ry, w, h);
                if (srcPixels == null || srcPixels.Length != w * h) return srcSprite;

                var dstPixels = new Il2CppStructArray<Color>(w * h);
                var clear = new Color(0f, 0f, 0f, 0f);
                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        dstPixels[rowOff + x] = (x >= split) ? srcPixels[rowOff + x] : clear;
                    }
                }

                var trimmedTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                trimmedTex.hideFlags = HideFlags.HideAndDontSave;
                trimmedTex.filterMode = FilterMode.Point;
                trimmedTex.wrapMode = TextureWrapMode.Clamp;
                trimmedTex.SetPixels(dstPixels);
                trimmedTex.Apply(false, false);

                float ppu = srcSprite.pixelsPerUnit > 1f ? srcSprite.pixelsPerUnit : 64f;
                Vector2 pv = srcSprite.pivot;
                Vector2 normPivot = new Vector2(
                    w > 0 ? Mathf.Clamp01(pv.x / w) : 0.5f,
                    h > 0 ? Mathf.Clamp01(pv.y / h) : 0.5f);
                var trimmedSp = Sprite.Create(trimmedTex, new Rect(0f, 0f, w, h), normPivot, ppu);
                trimmedSp.hideFlags = HideFlags.HideAndDontSave;

                Phase2PilotContent.PinUnityObject(trimmedTex);
                Phase2PilotContent.PinUnityObject(trimmedSp);

                if (key != System.IntPtr.Zero)
                {
                    _trimmedVanillaMainBodyCache[key] = trimmedSp;
                }
                return trimmedSp;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 裁剪原版一体式枪托底图失败: " + ex.Message);
                return srcSprite;
            }
        }

        private static readonly Dictionary<System.IntPtr, Sprite> _foldedStockSpriteCache =
            new Dictionary<System.IntPtr, Sprite>();
        private static readonly Dictionary<int, Vector2> _bayonetMuzzleMountBlCache =
            new Dictionary<int, Vector2>();

        private static Color[] TryReadSpritePixelsSafe(Sprite sp, out int rw, out int rh)
        {
            rw = 0;
            rh = 0;
            if (sp == null || sp.texture == null) return null;
            try
            {
                Rect r = sp.rect;
                int rx = Mathf.RoundToInt(r.x);
                int ry = Mathf.RoundToInt(r.y);
                rw = Mathf.RoundToInt(r.width);
                rh = Mathf.RoundToInt(r.height);
                if (rw < 4 || rh < 4) return null;

                var tex = sp.texture;
                try
                {
                    if (tex.isReadable)
                    {
                        var arr = tex.GetPixels(rx, ry, rw, rh);
                        if (arr != null && arr.Length == rw * rh) return arr;
                    }
                }
                catch { }

                var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                var prevRt = RenderTexture.active;
                try
                {
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    var copyTex = new Texture2D(rw, rh, TextureFormat.RGBA32, false);
                    copyTex.ReadPixels(new Rect(rx, tex.height - ry - rh, rw, rh), 0, 0);
                    copyTex.Apply(false, false);
                    var arr = copyTex.GetPixels(0, 0, rw, rh);
                    UnityEngine.Object.Destroy(copyTex);
                    if (arr != null && arr.Length == rw * rh) return arr;
                }
                finally
                {
                    RenderTexture.active = prevRt;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            catch { }
            return null;
        }

        private static Sprite GetOrCreateFoldedStockSprite(Sprite srcSprite, out int shiftPx)
        {
            shiftPx = 0;
            if (srcSprite == null) return srcSprite;
            int ow = Mathf.RoundToInt(srcSprite.rect.width);
            int oh = Mathf.RoundToInt(srcSprite.rect.height);
            int fw = Mathf.Max(6, Mathf.RoundToInt(ow * 0.48f));
            shiftPx = Mathf.Max(2, ow - fw + 1);

            System.IntPtr key = srcSprite.Pointer;
            if (key != System.IntPtr.Zero &&
                _foldedStockSpriteCache.TryGetValue(key, out var cached) &&
                cached != null &&
                cached.Pointer != System.IntPtr.Zero)
            {
                return cached;
            }

            try
            {
                var srcPixels = TryReadSpritePixelsSafe(srcSprite, out int rw, out int rh);
                if (srcPixels == null || rw < 6 || rh < 6) return srcSprite;

                fw = Mathf.Max(6, Mathf.RoundToInt(rw * 0.48f));
                shiftPx = Mathf.Max(2, rw - fw + 1);

                var dstPixels = new Il2CppStructArray<Color>(fw * rh);
                var hingeCol = new Color(0.22f, 0.23f, 0.25f, 1f);
                for (int y = 0; y < rh; y++)
                {
                    for (int x = 0; x < fw; x++)
                    {
                        float u = fw > 1 ? (x / (float)(fw - 1)) : 1f;
                        int sx = Mathf.Clamp(Mathf.RoundToInt(u * (rw - 1)), 0, rw - 1);
                        Color c = srcPixels[y * rw + sx];
                        if (c.a > 0.5f)
                        {
                            c = new Color(c.r * 0.86f, c.g * 0.86f, c.b * 0.86f, 1f);
                            if (x >= fw - 2 && y >= rh / 3 && y <= (rh * 2) / 3)
                            {
                                c = hingeCol;
                            }
                        }
                        else
                        {
                            c = new Color(0f, 0f, 0f, 0f);
                        }
                        dstPixels[y * fw + x] = c;
                    }
                }

                var tex = new Texture2D(fw, rh, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.SetPixels(dstPixels);
                tex.Apply(false, false);

                float ppu = srcSprite.pixelsPerUnit > 1f ? srcSprite.pixelsPerUnit : 64f;
                var sp = Sprite.Create(tex, new Rect(0f, 0f, fw, rh), new Vector2(0.5f, 0.5f), ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                Phase2PilotContent.PinUnityObject(tex);
                Phase2PilotContent.PinUnityObject(sp);
                if (key != System.IntPtr.Zero) _foldedStockSpriteCache[key] = sp;
                return sp;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 生成折叠枪托精灵失败: " + ex.Message);
                return srcSprite;
            }
        }

        private static bool TryComputeBayonetMuzzlePixelOffset(
            ItemManager im,
            int weaponId,
            Sprite partSprite,
            float basePpu,
            out Vector2 pixelOffset)
        {
            pixelOffset = Vector2.zero;
            if (im == null || partSprite == null || weaponId < 0) return false;

            float partPpu = partSprite.pixelsPerUnit > 1f ? partSprite.pixelsPerUnit : 64f;
            float partScale = basePpu / partPpu;
            float ph = partSprite.rect.height * partScale;

            if (_bayonetMuzzleMountBlCache.TryGetValue(weaponId, out var cachedAnchor))
            {
                pixelOffset = new Vector2(cachedAnchor.x, cachedAnchor.y + 1f - ph);
                return true;
            }

            try
            {
                var rw = im.itemAttrDic != null && im.itemAttrDic.ContainsKey(weaponId)
                    ? im.itemAttrDic[weaponId]?.TryCast<ItemAttr_RangedWeapon>()
                    : null;
                if (rw == null) return false;

                Sprite baseSp = ModSpriteRegistry.TryGet(weaponId, "MainBody")
                    ?? ModSpriteRegistry.GetMain(weaponId)
                    ?? im.GetItemSprite(weaponId);
                if (baseSp == null) return false;

                int gw = Mathf.RoundToInt(baseSp.rect.width);
                int gh = Mathf.RoundToInt(baseSp.rect.height);
                if (gw < 16 || gh < 8) return false;

                float mx;
                float myBl;
                if (rw.gunPointOffset.sqrMagnitude > 0.0001f)
                {
                    float gripX = gw * 0.5f - rw.spriteOffset.x * basePpu;
                    float gripYBl = gh * 0.5f - rw.spriteOffset.y * basePpu;
                    mx = gripX + rw.gunPointOffset.x * basePpu;
                    myBl = gripYBl + rw.gunPointOffset.y * basePpu;
                }
                else if (rw.barrelOffset.sqrMagnitude > 0.0001f)
                {
                    mx = rw.barrelOffset.x * basePpu;
                    myBl = rw.barrelOffset.y * basePpu + 5f;
                }
                else
                {
                    mx = gw - 6f;
                    myBl = gh * 0.62f;
                }

                float barrelBottomBl = myBl - 2f;
                var px = TryReadSpritePixelsSafe(baseSp, out int rvw, out int rvh);
                if (px != null && rvw == gw && rvh == gh)
                {
                    int x0 = Mathf.Clamp(Mathf.RoundToInt(mx) - 9, 0, gw - 1);
                    int x1 = Mathf.Clamp(Mathf.RoundToInt(mx), 1, gw);
                    int yLow = Mathf.Clamp(Mathf.RoundToInt(myBl) - 6, 0, gh - 1);
                    int yHigh = Mathf.Clamp(Mathf.RoundToInt(myBl) + 3, yLow, gh - 1);
                    var bottoms = new List<int>(10);
                    for (int x = x0; x < x1; x++)
                    {
                        for (int y = yLow; y <= yHigh; y++)
                        {
                            if (px[y * gw + x].a > 0.1f)
                            {
                                bottoms.Add(y);
                                break;
                            }
                        }
                    }
                    if (bottoms.Count > 0)
                    {
                        bottoms.Sort();
                        barrelBottomBl = bottoms[bottoms.Count / 2];
                    }
                }

                const float bayonetGuardX = 12f;
                var anchor = new Vector2(Mathf.Round(mx) - bayonetGuardX, barrelBottomBl);
                _bayonetMuzzleMountBlCache[weaponId] = anchor;
                pixelOffset = new Vector2(anchor.x, anchor.y + 1f - ph);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static void OnBeforeGenerateGunSprite(
            ItemManager im,
            ItemData weaponData,
            Il2CppSystem.Collections.Generic.List<ItemManager.SpriteOffsetData> offsetList)
        {
            if (im == null || weaponData == null || offsetList == null) return;

            if (ArsenalTacticalV2Controller.IsWeaponStockFoldable(weaponData) &&
                ArsenalTacticalV2Controller.IsWeaponStockFolded(weaponData))
            {
                float gunPpu = 64f;
                try
                {
                    Sprite gSp = ModSpriteRegistry.GetMain(weaponData.itemId) ?? im.GetItemSprite(weaponData.itemId);
                    if (gSp != null && gSp.pixelsPerUnit > 1f) gunPpu = gSp.pixelsPerUnit;
                }
                catch { }

                for (int i = 0; i < offsetList.Count; i++)
                {
                    var s = offsetList[i];
                    if (s == null || s.sprite == null) continue;
                    if (s.gunPartSlot != (int)GunPartType.Gunstock) continue;
                    if (s.sprite.rect.width <= 3f) continue;

                    var folded = GetOrCreateFoldedStockSprite(s.sprite, out int shiftPx);
                    if (folded != null && folded.Pointer != s.sprite.Pointer)
                    {
                        float pPpu = folded.pixelsPerUnit > 1f ? folded.pixelsPerUnit : 64f;
                        float ratio = gunPpu / pPpu;
                        s.sprite = folded;
                        s.pixelOffset = new Vector2(s.pixelOffset.x + shiftPx * ratio, s.pixelOffset.y);
                        s.scaledW = Mathf.Max(1, Mathf.RoundToInt(folded.rect.width * ratio));
                        s.scaledH = Mathf.Max(1, Mathf.RoundToInt(folded.rect.height * ratio));
                    }
                }
            }

            if (Phase2PilotContent.IsCustomWeaponId(weaponData.itemId))
            {
                for (int i = offsetList.Count - 1; i >= 0; i--)
                {
                    var s = offsetList[i];
                    if (s == null || s.sprite == null) continue;
                    bool isTinyDummy =
                        (s.sprite.rect.width <= 2.1f && s.sprite.rect.height <= 2.1f) ||
                        (s.scaledW > 0 && s.scaledW <= 2 && s.scaledH > 0 && s.scaledH <= 2);
                    if (isTinyDummy && s.gunPartSlot >= 0)
                    {
                        offsetList.RemoveAt(i);
                    }
                }
            }

            if (TryGetVanillaBakedStockCutX(weaponData.itemId, out int stockCutX) &&
                HasInstalledPartInVanillaSlot(weaponData, GunPartType.Gunstock))
            {
                for (int i = 0; i < offsetList.Count; i++)
                {
                    var s = offsetList[i];
                    if (s == null || s.sprite == null) continue;
                    if (s.gunPartSlot >= 0) break;
                    Rect sr = s.sprite.rect;
                    if (Mathf.Abs(s.pixelOffset.x) < 0.01f &&
                        Mathf.Abs(s.pixelOffset.y) < 0.01f &&
                        sr.width >= 63.5f &&
                        Mathf.Abs(sr.height - 32f) < 0.5f)
                    {
                        s.sprite = GetOrCreateTrimmedVanillaMainBodySprite(s.sprite, stockCutX);
                        break;
                    }
                }
            }

            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;
            if (!TryGetWeaponUnderbarrelOffset(weaponData.itemId, out var anchorOffset)) return;

            var gp = im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId)
                ? im.itemAttrDic[ubPartId]?.TryCast<ItemAttr_GunPart>()
                : null;
            if (gp == null) return;

            Sprite sp = null;
            try
            {
                string paint = GetInstalledUnderbarrelPaint(weaponData);
                sp = !string.IsNullOrEmpty(paint)
                    ? im.GetPaintedPartSprite(ubPartId, paint, weaponData.decalDataList)
                    : im.GetItemSprite(ubPartId);
            }
            catch
            {
                try { sp = im.GetItemSprite(ubPartId); } catch { }
            }
            if (sp == null) return;

            float basePpu = 64f;
            try
            {
                Sprite baseSp = ModSpriteRegistry.GetMain(weaponData.itemId) ?? im.GetItemSprite(weaponData.itemId);
                if (baseSp != null && baseSp.pixelsPerUnit > 1f) basePpu = baseSp.pixelsPerUnit;
            }
            catch { }

            Vector2 pxOffset;
            float ppu = sp.pixelsPerUnit > 1f ? sp.pixelsPerUnit : 64f;
            int scaledW = Mathf.Max(1, Mathf.RoundToInt(sp.rect.width * (basePpu / ppu)));
            int scaledH = Mathf.Max(1, Mathf.RoundToInt(sp.rect.height * (basePpu / ppu)));

            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartUbM9Bayonet) &&
                ubPartId == Phase2PilotContent.IdPartUbM9Bayonet &&
                TryComputeBayonetMuzzlePixelOffset(im, weaponData.itemId, sp, basePpu, out var bayonetPx))
            {
                pxOffset = bayonetPx;
            }
            else
            {
                Vector2 totalOffset = anchorOffset + gp.worldOffset;
                pxOffset = totalOffset * basePpu;
            }

            var sod = new ItemManager.SpriteOffsetData();
            sod.sprite = sp;
            sod.pixelOffset = pxOffset;
            sod.gunPartSlot = (int)SlotUnderbarrel;
            // 原版 GenerateGunSprite 对 durabilityFloat < 1.0 做 Color.red 渐变染色，不显示耐久叠加时必须传 1.0f！
            sod.durabilityFloat = _showGunpartDurabilityFlag ? GetInstalledUnderbarrelRatio(weaponData, ubPartId) : 1.0f;
            sod.scaledW = scaledW;
            sod.scaledH = scaledH;
            offsetList.Add(sod);
        }

        internal static void OnAfterGenerateGunSprite(
            ItemData weaponData,
            Il2CppSystem.Collections.Generic.List<ItemManager.SpriteOffsetData> offsetList,
            Sprite result)
        {
            if (result == null || offsetList == null || offsetList.Count == 0) return;
            int minX = 0;
            int minY = 0;
            for (int i = 0; i < offsetList.Count; i++)
            {
                var s = offsetList[i];
                if (s == null || s.sprite == null) continue;
                int x0 = Mathf.RoundToInt(s.pixelOffset.x);
                int y0 = Mathf.RoundToInt(s.pixelOffset.y);
                if (x0 < minX) minX = x0;
                if (y0 < minY) minY = y0;
            }
            if (_generatedMainBodyOrigins.Count > 512)
            {
                _generatedMainBodyOrigins.Clear();
            }
            _generatedMainBodyOrigins[result.Pointer] = new Vector2(-minX, -minY);
        }

        internal static void OnAfterGunPartAggregate(ItemData weaponData, ref ItemAttr_GunPart.GunPartAggregate agg)
        {
            if (weaponData == null) return;
            if (!TryGetWeaponUnderbarrelOffset(weaponData.itemId, out _)) return;
            int ubPartId = GetInstalledUnderbarrelId(weaponData);
            if (ubPartId <= 0) return;

            var im = ItemManager.instance;
            var gp = im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId)
                ? im.itemAttrDic[ubPartId]?.TryCast<ItemAttr_GunPart>()
                : null;
            if (gp == null) return;

            float ubShots = GetInstalledUnderbarrelShots(weaponData, ubPartId);
            agg.damageFloat *= ItemAttr_GunPart.DegradeFloat(gp.damageFloat, true, ubShots);
            agg.fireIntervalFloat *= ItemAttr_GunPart.DegradeFloat(gp.fireIntervalFloat, false, ubShots);
            agg.speedFloat *= ItemAttr_GunPart.DegradeFloat(gp.speedFloat, true, ubShots);
            agg.accuracyFloat *= ItemAttr_GunPart.DegradeFloat(gp.accuracyFloat, false, ubShots);
            agg.recoilIntensityFloat *= ItemAttr_GunPart.DegradeFloat(gp.recoilIntensityFloat, false, ubShots);
            agg.noiseFloat *= ItemAttr_GunPart.DegradeFloat(gp.noiseFloat, false, ubShots);
            agg.sightRangeFloat *= ItemAttr_GunPart.DegradeFloat(gp.sightRangeFloat, true, ubShots);
            agg.sightAngleFloat *= ItemAttr_GunPart.DegradeFloat(gp.sightAngleFloat, true, ubShots);

            if (gp.laserEffect && ubShots > 0f) agg.laserEffect = true;
            if (gp.thermalVision && ubShots > 0f) agg.thermalVision = true;
            if (gp.nightVisionEffect && ubShots > 0f) agg.nightVisionEffect = true;
            if (gp.sniperScopeEffect && ubShots > 0f)
            {
                agg.sniperScopeEffect = true;
                if (gp.sniperScopeMagnification > agg.sniperScopeMagnification)
                {
                    agg.sniperScopeMagnification = gp.sniperScopeMagnification;
                }
            }
        }

        private static Vector2 ComputeUnderbarrelLocalPos(BasicRangedWeapon weapon, Vector2 extraWorldUnits)
        {
            Vector2 ubOff = new Vector2(0.55f, 0.08f);
            if (weapon == null || weapon.weaponData == null) return ubOff + extraWorldUnits;

            int weaponId = weapon.weaponData.itemId;
            if (TryGetWeaponUnderbarrelOffset(weaponId, out var uo))
            {
                ubOff = uo;
            }

            var im = ItemManager.instance;
            var rw = weapon.weaponAttr;
            if (rw == null && im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(weaponId))
            {
                rw = im.itemAttrDic[weaponId]?.TryCast<ItemAttr_RangedWeapon>();
            }

            Sprite baseSp = null;
            try
            {
                baseSp = ModSpriteRegistry.TryGet(weaponId, "MainBody")
                    ?? ModSpriteRegistry.GetMain(weaponId)
                    ?? (im != null ? im.GetItemSprite(weaponId) : null);
            }
            catch { }

            int regPpu = ModSpriteRegistry.GetPPU(weaponId);
            float ppu = (baseSp != null && baseSp.pixelsPerUnit > 1f)
                ? baseSp.pixelsPerUnit
                : (regPpu > 1 ? regPpu : 64f);
            float gw = (baseSp != null && baseSp.rect.width > 1f) ? baseSp.rect.width : 96f;
            float gh = (baseSp != null && baseSp.rect.height > 1f) ? baseSp.rect.height : 32f;

            Vector2 spriteOff = rw != null ? rw.spriteOffset : weapon.realSpriteOffset;
            return spriteOff - new Vector2(gw / (2f * ppu), gh / (2f * ppu)) + ubOff + extraWorldUnits;
        }

        private static bool TryResolveUnderbarrelPartPoint(
            BasicRangedWeapon weapon,
            int ubPartId,
            ItemAttr_GunPart ubGp,
            float normU,
            float normV,
            out Vector3 weaponLocalPos,
            out Vector2 worldAimDir)
        {
            weaponLocalPos = Vector3.zero;
            worldAimDir = Vector2.right;
            if (weapon == null || weapon.weaponData == null || ubGp == null) return false;

            int weaponId = weapon.weaponData.itemId;
            if (!TryGetWeaponUnderbarrelOffset(weaponId, out var anchorOffset)) return false;

            var im = ItemManager.instance;
            float basePpu = 64f;
            try
            {
                Sprite baseSp = ModSpriteRegistry.TryGet(weaponId, "MainBody")
                    ?? ModSpriteRegistry.GetMain(weaponId)
                    ?? (im != null ? im.GetItemSprite(weaponId) : null);
                if (baseSp != null && baseSp.pixelsPerUnit > 1f) basePpu = baseSp.pixelsPerUnit;
            }
            catch { }

            Sprite partSp = null;
            if (im != null && ubPartId > 0)
            {
                try
                {
                    string paint = GetInstalledUnderbarrelPaint(weapon.weaponData);
                    partSp = !string.IsNullOrEmpty(paint)
                        ? im.GetPaintedPartSprite(ubPartId, paint, weapon.weaponData.decalDataList)
                        : im.GetItemSprite(ubPartId);
                }
                catch
                {
                    try { partSp = im.GetItemSprite(ubPartId); } catch { }
                }
            }

            float partPpu = (partSp != null && partSp.pixelsPerUnit > 1f) ? partSp.pixelsPerUnit : 64f;
            float scaledW = partSp != null ? Mathf.Max(1f, Mathf.Round(partSp.rect.width * (basePpu / partPpu))) : 16f;
            float scaledH = partSp != null ? Mathf.Max(1f, Mathf.Round(partSp.rect.height * (basePpu / partPpu))) : 12f;

            Vector2 pxOffset = (anchorOffset + ubGp.worldOffset) * basePpu;
            Vector2 emitterInUnflippedPx = pxOffset + new Vector2(scaledW * normU, scaledH * normV);

            var sr = weapon.weaponSpriteRenderer;
            var curSprite = sr != null ? sr.sprite : null;
            if (sr != null && curSprite != null)
            {
                if (!_generatedMainBodyOrigins.TryGetValue(curSprite.Pointer, out var mainOriginPx))
                {
                    mainOriginPx = Vector2.zero;
                }
                float curPpu = curSprite.pixelsPerUnit > 1f ? curSprite.pixelsPerUnit : basePpu;
                Vector2 pointPx = mainOriginPx + emitterInUnflippedPx;
                Vector2 srLocal = (pointPx - curSprite.pivot) / curPpu;
                if (sr.flipX) srLocal.x = -srLocal.x;
                if (sr.flipY) srLocal.y = -srLocal.y;

                Vector3 worldPt = sr.transform.TransformPoint(new Vector3(srLocal.x, srLocal.y, 0f));
                weaponLocalPos = weapon.transform.InverseTransformPoint(worldPt);

                Vector3 fwd3 = sr.transform.TransformVector(sr.flipX ? Vector3.left : Vector3.right);
                worldAimDir = new Vector2(fwd3.x, fwd3.y);
            }
            else
            {
                Vector2 local2D = ComputeUnderbarrelLocalPos(weapon, ubGp.worldOffset + new Vector2((scaledW * normU) / basePpu, (scaledH * normV) / basePpu));
                weaponLocalPos = new Vector3(local2D.x, local2D.y, 0f);
                worldAimDir = (Vector2)weapon.transform.right;
            }

            if (worldAimDir.sqrMagnitude < 0.0001f) worldAimDir = Vector2.right;
            else worldAimDir.Normalize();
            return true;
        }

        private static void GetUnderbarrelEmitterNormalizedCoords(int ubPartId, bool forLaser, out float normU, out float normV)
        {
            bool isPerst4 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green)
                && ubPartId == Phase2PilotContent.IdPartLightPerst4Green;
            bool isX400 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightX300Laser)
                && ubPartId == Phase2PilotContent.IdPartLightX300Laser;

            if (isPerst4)
            {
                // part_light_perst4_green.png (18x12): 聚光灯镜片在右下 (x=16.5, y=4.5)；绿激光口在右上 (x=16.5, y=8.5)
                normU = 16.5f / 18f;
                normV = forLaser ? (8.5f / 12f) : (4.5f / 12f);
                return;
            }
            if (isX400)
            {
                // part_light_x300_laser.png (16x12): 强光主灯筒在上方右端 (x=14.5, y=9.5)；红激光口在下方 (x=13.5, y=7.5)
                normU = forLaser ? (13.5f / 16f) : (14.5f / 16f);
                normV = forLaser ? (7.5f / 12f) : (9.5f / 12f);
                return;
            }
            normU = 0.90f;
            normV = 0.55f;
        }

        internal static void OnAfterInitWeaponAttrs(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.weaponData == null) return;
            var player = GameController.instance?.playerCharacter;
            bool isPlayerWeapon = weapon.character != null && player != null && weapon.character.Pointer == player.Pointer;
            TryAutoDetachIncompatibleUnderbarrel(weapon.weaponData, isPlayerWeapon);
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;

            // 检查 1 槽 (瞄具: properties[10]) 与 4 槽 (下挂) 夜间增强与激光/强光灯特性
            int aimerId = (weapon.weaponData.properties != null && weapon.weaponData.properties.Length > 10)
                ? Mathf.RoundToInt(weapon.weaponData.properties[10])
                : 0;
            float aimerShots = (weapon.weaponData.properties != null && weapon.weaponData.properties.Length > 11)
                ? weapon.weaponData.properties[11]
                : DEFAULT_PART_MAX_SHOTS;
            if (aimerId > 0 && aimerShots > 0f && im.itemAttrDic.ContainsKey(aimerId))
            {
                var aimGp = im.itemAttrDic[aimerId]?.TryCast<ItemAttr_GunPart>();
                if (aimGp != null && aimGp.nightVisionEffect)
                {
                    weapon.nightVisionView = true;
                    weapon.nightVisionTint = aimGp.nightVisionTint;
                }
            }

            int ubPartId = GetInstalledUnderbarrelId(weapon.weaponData);
            float ubShots = ubPartId > 0 ? GetInstalledUnderbarrelShots(weapon.weaponData, ubPartId) : 0f;
            ItemAttr_GunPart ubGp = (ubPartId > 0 && ubShots > 0f && im.itemAttrDic.ContainsKey(ubPartId))
                ? im.itemAttrDic[ubPartId]?.TryCast<ItemAttr_GunPart>()
                : null;

            if (ubGp != null && ubGp.nightVisionEffect)
            {
                weapon.nightVisionView = true;
                weapon.nightVisionTint = ubGp.nightVisionTint;
            }

            var ubLaserTf = weapon.transform.Find("ZedArsenal_UnderbarrelLaser");
            GameObject ubLaserGo = ubLaserTf != null ? ubLaserTf.gameObject : null;
            if (ubGp != null && ubGp.laserEffect)
            {
                EnsureUnderbarrelLaserState(weapon, ubPartId, ubGp, active: true);
            }
            else if (ubLaserGo != null)
            {
                try { UnityEngine.Object.Destroy(ubLaserGo); } catch { }
            }

            SyncUnderbarrelWeaponLight(weapon);
        }

        private static void EnsureUnderbarrelLaserState(BasicRangedWeapon weapon, int ubPartId, ItemAttr_GunPart ubGp, bool active)
        {
            if (weapon == null) return;
            var ubLaserTf = weapon.transform.Find("ZedArsenal_UnderbarrelLaser");
            GameObject ubLaserGo = ubLaserTf != null ? ubLaserTf.gameObject : null;
            if (!active || ubGp == null || !ubGp.laserEffect)
            {
                if (ubLaserGo != null && ubLaserGo.activeSelf) ubLaserGo.SetActive(false);
                return;
            }

            try
            {
                if (ubLaserGo == null)
                {
                    var prefab = Resources.Load<GameObject>("FX/LaserPointerEffect");
                    if (prefab != null)
                    {
                        ubLaserGo = UnityEngine.Object.Instantiate(prefab, weapon.transform);
                        if (ubLaserGo != null)
                        {
                            ubLaserGo.name = "ZedArsenal_UnderbarrelLaser";
                            ubLaserGo.hideFlags = HideFlags.HideAndDontSave;
                        }
                    }
                }
                if (ubLaserGo != null)
                {
                    if (!ubLaserGo.activeSelf) ubLaserGo.SetActive(true);
                    GetUnderbarrelEmitterNormalizedCoords(ubPartId, forLaser: true, out float lu, out float lv);
                    if (TryResolveUnderbarrelPartPoint(weapon, ubPartId, ubGp, lu, lv, out var laserLocalPos, out _))
                    {
                        ubLaserGo.transform.localPosition = laserLocalPos;
                    }
                    else
                    {
                        ubLaserGo.transform.localPosition = (Vector3)ComputeUnderbarrelLocalPos(weapon, ubGp.worldOffset + new Vector2(0.18f, 0.06f));
                    }
                    ubLaserGo.transform.localRotation = Quaternion.identity;
                    var lpe = ubLaserGo.GetComponent<LaserPointerEffect>();
                    if (lpe != null)
                    {
                        lpe.rangedWeapon = weapon;
                        lpe.InitLaser(ubGp.laserColor);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 挂载下挂激光特效失败: " + ex.Message);
            }
        }

        internal static void OnBeforeFire(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.weaponData == null)
            {
                _preFireAmmoStack.Add(-1);
                _preFireFrameStack.Add(-1);
                return;
            }
            int ammo = 0;
            try { ammo = BasicRangedWeapon.GetLoadedAmmo(weapon.weaponData); } catch { ammo = 0; }
            _preFireAmmoStack.Add(ammo);
            _preFireFrameStack.Add(weapon.fireFrameFlag);
        }

        internal static void OnAfterFire(BasicRangedWeapon weapon)
        {
            if (_preFireAmmoStack.Count == 0) return;
            int idx = _preFireAmmoStack.Count - 1;
            int preAmmo = _preFireAmmoStack[idx];
            int preFrame = _preFireFrameStack[idx];
            _preFireAmmoStack.RemoveAt(idx);
            _preFireFrameStack.RemoveAt(idx);

            if (weapon == null || weapon.weaponData == null || preAmmo < 0) return;

            int postAmmo = preAmmo;
            try { postAmmo = BasicRangedWeapon.GetLoadedAmmo(weapon.weaponData); } catch { }
            bool fired = postAmmo < preAmmo || weapon.fireFrameFlag != preFrame;
            if (!fired) return;

            int ubPartId = GetInstalledUnderbarrelId(weapon.weaponData);
            if (ubPartId <= 0) return;

            float curShots = GetInstalledUnderbarrelShots(weapon.weaponData, ubPartId);
            if (curShots <= 0f) return;

            float costShots = weapon.m_gunpartDurabilityCostFloat > 0.001f ? weapon.m_gunpartDurabilityCostFloat : 1f;
            float nextShots = Mathf.Max(0f, curShots - costShots);
            weapon.weaponData.SetProperty(PROP_UB_SHOTS, nextShots.ToString("0.###", CultureInfo.InvariantCulture));
            weapon.weaponData.SetProperty(PROP_UB_DUR, "");

            if (nextShots <= 0f)
            {
                try { weapon.InitWepaonAttrs(); } catch { }
            }
        }

        internal static void OnWeaponHolsterOrDisable(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            var beam = FindUnderbarrelLight(weapon);
            if (beam != null && beam.gameObject.activeSelf)
            {
                beam.gameObject.SetActive(false);
            }
            var ubLaser = weapon.transform.Find("ZedArsenal_UnderbarrelLaser");
            if (ubLaser != null && ubLaser.gameObject.activeSelf)
            {
                ubLaser.gameObject.SetActive(false);
            }
        }

        internal static bool HasWorkingUnderbarrelLight(BasicRangedWeapon weapon, out int lightPartId)
        {
            lightPartId = 0;
            if (weapon == null || weapon.weaponData == null) return false;
            int installed = GetInstalledUnderbarrelId(weapon.weaponData);
            if (installed <= 0) return false;

            bool isX400 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightX300Laser)
                && installed == Phase2PilotContent.IdPartLightX300Laser;
            bool isPerst4 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green)
                && installed == Phase2PilotContent.IdPartLightPerst4Green;
            if (!isX400 && !isPerst4) return false;

            if (GetInstalledUnderbarrelShots(weapon.weaponData, installed) <= 0f) return false;
            lightPartId = installed;
            return true;
        }

        internal static bool IsUnderbarrelLightOn(ItemData weaponData)
        {
            if (weaponData == null) return false;
            try { return weaponData.GetProperty(PROP_UB_LIGHT) == "1"; } catch { return false; }
        }

        internal static string GetLightsKeyLabel()
        {
            try
            {
                string k = GameInputManager.GetButtonKeycodeName("Lights");
                if (!string.IsNullOrWhiteSpace(k)) return k.Trim();
            }
            catch { }
            return "L";
        }

        internal static bool OnBeforeLightOnAndOff(HumanCharacterController human)
        {
            if (human == null) return true;
            var gc = GameController.instance;
            if (gc == null || gc.playerCharacter == null || human.Pointer != gc.playerCharacter.Pointer) return true;
            if (human.holsterWeapon) return true;
            if (human.isDriving) return true;

            var rw = human.rangedWeapon;
            if (!HasWorkingUnderbarrelLight(rw, out int lightPartId)) return true;

            var cd = human.characterData;
            var eq = cd != null ? cd.characterEquipmentData : null;
            bool hasBodyLight = (eq != null && eq.lightingToolItemData != null) || human.equippedToolIsNightVision;
            if (hasBodyLight && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            {
                return true;
            }

            bool nextOn = !IsUnderbarrelLightOn(rw.weaponData);
            rw.weaponData.SetProperty(PROP_UB_LIGHT, nextOn ? "1" : "0");
            SyncUnderbarrelWeaponLight(rw);
            ArsenalNetSync.MarkLocalStateDirty();

            try
            {
                bool cn = LanguageRegistry.IsCurrentChinese();
                string partLabel = (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green) && lightPartId == Phase2PilotContent.IdPartLightPerst4Green)
                    ? (cn ? "Perst-4 远射战术枪灯" : "Perst-4 Tactical Spotlight")
                    : (cn ? "X400 强光战术枪灯" : "X400 Tactical Weaponlight");
                string bodyHint = hasBodyLight
                    ? (cn ? $"（按 Shift+{GetLightsKeyLabel()} 可单独开关随身手电/夜视仪）" : $" (Shift+{GetLightsKeyLabel()} toggles body light/NVG)")
                    : "";
                string msg = cn
                    ? $"【{partLabel}】{(nextOn ? "已开启" : "已关闭")}{bodyHint}"
                    : $"[{partLabel}] {(nextOn ? "ON" : "OFF")}{bodyHint}";
                SystemNotificationPanel.ShowNotificationSafe(msg, true);
            }
            catch { }

            return false;
        }

        internal static void OnAfterUpdateHandFlashLightAim(HumanCharacterController human)
        {
            if (human == null || human.rangedWeapon == null) return;
            SyncUnderbarrelWeaponLight(human.rangedWeapon);
        }

        private static Light2D FindUnderbarrelLight(BasicRangedWeapon weapon)
        {
            if (weapon == null) return null;
            var t = weapon.transform.Find("ZedArsenal_X400Light");
            return t != null ? t.GetComponent<Light2D>() : null;
        }

        private static void SyncUnderbarrelWeaponLight(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            var human = weapon.character != null ? weapon.character.TryCast<HumanCharacterController>() : null;
            if (human != null && !human.isPlayer && ArsenalNetSync.HasRemoteStateFor(human))
            {
                // 远端玩家下挂枪灯与激光交由 4 号专线 SyncRemoteWeaponLightAndLaser 权威控制，防止本地缺省属性误灭灯
                return;
            }

            int lightPartId = 0;
            bool shouldBeOn = HasWorkingUnderbarrelLight(weapon, out lightPartId) && IsUnderbarrelLightOn(weapon.weaponData);
            if (human != null && human.holsterWeapon)
            {
                shouldBeOn = false;
            }

            var im = ItemManager.instance;
            int ubPartId = weapon.weaponData != null ? GetInstalledUnderbarrelId(weapon.weaponData) : 0;
            ItemAttr_GunPart ubGp = (ubPartId > 0 && im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(ubPartId))
                ? im.itemAttrDic[ubPartId]?.TryCast<ItemAttr_GunPart>()
                : null;

            bool weaponActiveReady = human == null || !human.holsterWeapon;
            if (weaponActiveReady)
            {
                var ubLaser = weapon.transform.Find("ZedArsenal_UnderbarrelLaser");
                if (ubLaser != null)
                {
                    if (!ubLaser.gameObject.activeSelf) ubLaser.gameObject.SetActive(true);
                    if (ubGp != null)
                    {
                        GetUnderbarrelEmitterNormalizedCoords(ubPartId, forLaser: true, out float lu, out float lv);
                        if (TryResolveUnderbarrelPartPoint(weapon, ubPartId, ubGp, lu, lv, out var laserLocalPos, out _))
                        {
                            ubLaser.localPosition = laserLocalPos;
                        }
                    }
                }
            }

            ApplyUnderbarrelLightCore(weapon, human, lightPartId, ubGp, shouldBeOn);
        }

        internal static void SyncRemoteWeaponLightAndLaser(HumanCharacterController remoteHc, int remoteUbPartId, bool lightOn)
        {
            if (remoteHc == null) return;
            var weapon = remoteHc.rangedWeapon;
            if (weapon == null) return;

            bool weaponReady = weapon.gameObject != null && weapon.gameObject.activeInHierarchy &&
                               !remoteHc.holsterWeapon && !remoteHc.deadFlag;

            var im = ItemManager.instance;
            ItemAttr_GunPart ubGp = (remoteUbPartId > 0 && im != null && im.itemAttrDic != null && im.itemAttrDic.ContainsKey(remoteUbPartId))
                ? im.itemAttrDic[remoteUbPartId]?.TryCast<ItemAttr_GunPart>()
                : null;

            EnsureUnderbarrelLaserState(weapon, remoteUbPartId, ubGp, active: weaponReady && ubGp != null && ubGp.laserEffect);

            bool isLightCapable = (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightX300Laser) && remoteUbPartId == Phase2PilotContent.IdPartLightX300Laser) ||
                                  (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green) && remoteUbPartId == Phase2PilotContent.IdPartLightPerst4Green);
            ApplyUnderbarrelLightCore(weapon, remoteHc, remoteUbPartId, ubGp, weaponReady && isLightCapable && lightOn);
        }

        private static void ApplyUnderbarrelLightCore(
            BasicRangedWeapon weapon, HumanCharacterController human, int lightPartId, ItemAttr_GunPart ubGp, bool shouldBeOn)
        {
            var existing = FindUnderbarrelLight(weapon);
            if (!shouldBeOn)
            {
                if (existing != null && existing.gameObject.activeSelf)
                {
                    existing.gameObject.SetActive(false);
                }
                return;
            }

            if (existing == null)
            {
                existing = CreateUnderbarrelLight(weapon, human, lightPartId);
                if (existing == null) return;
            }

            if (!existing.gameObject.activeSelf)
            {
                existing.gameObject.SetActive(true);
            }

            bool isPerst4 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green)
                && lightPartId == Phase2PilotContent.IdPartLightPerst4Green;

            Vector3 lightLocalPos;
            Vector2 aimDir;
            GetUnderbarrelEmitterNormalizedCoords(lightPartId, forLaser: false, out float u, out float v);
            if (ubGp == null || !TryResolveUnderbarrelPartPoint(weapon, lightPartId, ubGp, u, v, out lightLocalPos, out aimDir))
            {
                Vector2 fallback = ComputeUnderbarrelLocalPos(weapon, new Vector2(0.18f, 0.08f));
                lightLocalPos = new Vector3(fallback.x, fallback.y, 0f);
                aimDir = (Vector2)weapon.transform.right;
                if (aimDir.sqrMagnitude < 0.0001f) aimDir = Vector2.right;
                else aimDir.Normalize();
            }

            existing.transform.localPosition = lightLocalPos;
            existing.transform.localScale = Vector3.one;
            existing.transform.up = new Vector3(aimDir.x, aimDir.y, 0f);
            Vector2 curUp = (Vector2)existing.transform.up;
            if (curUp.sqrMagnitude > 0.0001f)
            {
                float err = Vector2.SignedAngle(curUp.normalized, aimDir);
                if (Mathf.Abs(err) > 0.25f)
                {
                    Vector3 ls = weapon.transform.lossyScale;
                    float sign = (ls.x * ls.y < 0f) ? -1f : 1f;
                    var le = existing.transform.localEulerAngles;
                    existing.transform.localEulerAngles = new Vector3(le.x, le.y, le.z + err * sign);
                }
            }

            float dim = 1.0f;
            if (human != null)
            {
                try { dim = Mathf.Clamp(human.GetFlashlightAmbientDim(), 0.25f, 1.35f); } catch { dim = 1.0f; }
            }

            if (isPerst4)
            {
                existing.color = new Color(0.86f, 0.96f, 1.0f, 1.0f);
                existing.intensity = 1.55f * dim;
                existing.falloffIntensity = 0.40f;
                existing.pointLightInnerRadius = 1.8f;
                existing.pointLightOuterRadius = 18.0f;
                existing.pointLightInnerAngle = 18f;
                existing.pointLightOuterAngle = 46f;
            }
            else
            {
                existing.color = new Color(1.0f, 0.97f, 0.90f, 1.0f);
                existing.intensity = 1.45f * dim;
                existing.falloffIntensity = 0.45f;
                existing.pointLightInnerRadius = 1.6f;
                existing.pointLightOuterRadius = 15.5f;
                existing.pointLightInnerAngle = 22f;
                existing.pointLightOuterAngle = 54f;
            }
        }

        private static Light2D CreateUnderbarrelLight(BasicRangedWeapon weapon, HumanCharacterController human, int lightPartId)
        {
            try
            {
                GameObject template = null;
                if (human != null && human.handFlashLight != null) template = human.handFlashLight.gameObject;
                else if (weapon != null && weapon.gunLight_character != null) template = weapon.gunLight_character.gameObject;
                else if (weapon != null && weapon.gunLight_ground != null) template = weapon.gunLight_ground.gameObject;
                else if (GameController.instance?.playerCharacter?.handFlashLight != null)
                    template = GameController.instance.playerCharacter.handFlashLight.gameObject;

                if (template == null)
                {
                    ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 未找到有效的原版 Light2D 模板，跳过创建下挂枪灯避免渲染层异常。");
                    return null;
                }

                GameObject go = UnityEngine.Object.Instantiate(template, weapon.transform);
                if (go == null) return null;
                go.SetActive(false);

                for (int c = go.transform.childCount - 1; c >= 0; c--)
                {
                    var child = go.transform.GetChild(c);
                    if (child != null) UnityEngine.Object.Destroy(child.gameObject);
                }

                var comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    var c = comps[i];
                    if (c == null) continue;
                    if (c.TryCast<Transform>() == null && c.TryCast<Light2D>() == null)
                    {
                        UnityEngine.Object.Destroy(c);
                    }
                }

                go.name = "ZedArsenal_X400Light";
                go.hideFlags = HideFlags.HideAndDontSave;

                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                var l2d = go.GetComponent<Light2D>();
                if (l2d != null)
                {
                    l2d.enabled = true;
                    l2d.lightType = Light2D.LightType.Point;
                    bool isPerst4 = Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdPartLightPerst4Green)
                        && lightPartId == Phase2PilotContent.IdPartLightPerst4Green;
                    if (isPerst4)
                    {
                        l2d.color = new Color(0.86f, 0.96f, 1.0f, 1.0f);
                        l2d.intensity = 1.55f;
                        l2d.falloffIntensity = 0.40f;
                        l2d.pointLightInnerRadius = 1.8f;
                        l2d.pointLightOuterRadius = 18.0f;
                        l2d.pointLightInnerAngle = 18f;
                        l2d.pointLightOuterAngle = 46f;
                    }
                    else
                    {
                        l2d.color = new Color(1.0f, 0.97f, 0.90f, 1.0f);
                        l2d.intensity = 1.45f;
                        l2d.falloffIntensity = 0.45f;
                        l2d.pointLightInnerRadius = 1.6f;
                        l2d.pointLightOuterRadius = 15.5f;
                        l2d.pointLightInnerAngle = 22f;
                        l2d.pointLightOuterAngle = 54f;
                    }
                }
                return l2d;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 创建下挂强光光束失败: " + ex.Message);
                return null;
            }
        }
    }

    internal static class ArsenalAttachmentRules
    {
        private static bool IsCustomId(int id, int runtimeId) => runtimeId >= 10000 && id == runtimeId;

        private static bool IsHandgunId(int wid)
        {
            if (IsCustomId(wid, Phase2PilotContent.IdGunDeagle50) || IsCustomId(wid, Phase2PilotContent.IdGunFiveseven))
            {
                return true;
            }
            switch (wid)
            {
                case 405:
                case 406:
                case 409:
                case 410:
                case 411:
                case 412:
                case 413:
                case 414:
                case 419:
                case 422:
                case 446:
                case 463:
                case 474:
                case 475:
                case 476:
                case 477:
                case 491:
                case 498:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsBipodCapableWeapon(int wid)
        {
            if (IsCustomId(wid, Phase2PilotContent.IdGunScarH) ||
                IsCustomId(wid, Phase2PilotContent.IdGunSvd) ||
                IsCustomId(wid, Phase2PilotContent.IdGunAn94) ||
                IsCustomId(wid, Phase2PilotContent.IdGunAwm) ||
                IsCustomId(wid, Phase2PilotContent.IdGunM82a1) ||
                IsCustomId(wid, Phase2PilotContent.IdGunHk416) ||
                IsCustomId(wid, Phase2PilotContent.IdGunQbz191) ||
                IsCustomId(wid, Phase2PilotContent.IdGunNtw20) ||
                IsCustomId(wid, Phase2PilotContent.IdGunIndGaussRail) ||
                IsCustomId(wid, Phase2PilotContent.IdGunIndPlasmaPlx9))
            {
                return true;
            }

            switch (wid)
            {
                case 403:
                case 404:
                case 415:
                case 420:
                case 430:
                case 431:
                case 432:
                case 440:
                case 441:
                case 445:
                    return true;
                default:
                    return false;
            }
        }

        internal static bool IsPartCompatibleWithWeapon(ItemAttr_GunPart part, ItemAttr_RangedWeapon weapon)
        {
            if (part == null || weapon == null) return false;
            if (!UnderbarrelSystem.IsNormallySlotModifiable(weapon, part.gunPartType)) return false;
            if (part.gunPartType == UnderbarrelSystem.SlotUnderbarrel && !UnderbarrelSystem.IsWeaponUnderbarrelCompatible(weapon))
            {
                return false;
            }

            int pid = part.itemId;
            int wid = weapon.itemId;
            var slot = part.gunPartType;

            bool isMagCoil = IsCustomId(pid, Phase2PilotContent.IdPartIndMuzzleMagCoil);
            bool isGauss = IsCustomId(wid, Phase2PilotContent.IdGunIndGaussRail);
            bool isPlx9 = IsCustomId(wid, Phase2PilotContent.IdGunIndPlasmaPlx9);
            bool isArc7 = IsCustomId(wid, Phase2PilotContent.IdGunIndArcCannon);
            bool isFlamer = IsCustomId(wid, Phase2PilotContent.IdGunIndThermiteFlamer);
            if (isMagCoil) return isGauss || wid == 465 || isPlx9 || isArc7;
            if (isGauss && slot == GunPartType.Barrel) return isMagCoil;

            // M203 榴弹发射器 / Masterkey 下挂霰弹枪：仅允许装于主流长步枪下护木导轨
            if (IsCustomId(pid, Phase2PilotContent.IdPartUbM203Gl) ||
                IsCustomId(pid, Phase2PilotContent.IdPartUbMasterkey))
            {
                return IsCustomId(wid, Phase2PilotContent.IdGunHk416) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunQbz191) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunScarH) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunAn94) ||
                       wid == 403 || wid == 404 || wid == 420 || wid == 430 || wid == 431 || wid == 432;
            }

            // M9 战术刺刀：装于带刺刀座/前护木导轨的长步枪、霰弹枪与精确步枪
            if (IsCustomId(pid, Phase2PilotContent.IdPartUbM9Bayonet))
            {
                return IsCustomId(wid, Phase2PilotContent.IdGunHk416) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunQbz191) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunScarH) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunAn94) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunBenelliM4) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunKar98k) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunSvd) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunAwm) ||
                       wid == 400 || wid == 403 || wid == 404 || wid == 407 ||
                       wid == 415 || wid == 420 || wid == 430 || wid == 431 ||
                       wid == 432 || wid == 440 || wid == 441;
            }

            // Full Choke 霰弹收束喉管：仅限 12 号霰弹枪枪口
            if (IsCustomId(pid, Phase2PilotContent.IdPartMuzzleFullChoke))
            {
                return weapon.ammoId == 100 && !IsHandgunId(wid) &&
                       wid != 460 && wid != 461 && wid != 462 && wid != 464;
            }

            // SureFire 3-Prong 三叉消焰器：排除手枪、左轮、喷火器与霰弹枪
            if (IsCustomId(pid, Phase2PilotContent.IdPartMuzzle3ProngFlash))
            {
                if (IsHandgunId(wid) || weapon.ammoId == 100 || isFlamer) return false;
            }

            // Vudu 1-10X 狙击变焦镜：排除手枪、霰弹、喷火器、电弧枪与 SKS
            if (IsCustomId(pid, Phase2PilotContent.IdPartOpticVudu1_10x))
            {
                if (IsHandgunId(wid) || weapon.ammoId == 100 || isFlamer || isArc7 || IsCustomId(wid, Phase2PilotContent.IdGunSks)) return false;
            }

            // 智能激光测距红点：排除莫辛老式导轨（其余现代枪及 SKS 均可使用）
            if (IsCustomId(pid, Phase2PilotContent.IdPartOpticRangefinderDot))
            {
                if (IsCustomId(wid, Phase2PilotContent.IdGunMosin)) return false;
            }

            bool isPulseLaser = IsCustomId(wid, Phase2PilotContent.IdGunIndPulseLaser);
            if (isPulseLaser || isArc7)
            {
                if (IsCustomId(pid, Phase2PilotContent.IdPartBipodHeavy)) return false;
                if (slot == GunPartType.Aimer &&
                    (pid == 817 || pid == 818 ||
                     IsCustomId(pid, Phase2PilotContent.IdPartSniper12x) ||
                     IsCustomId(pid, Phase2PilotContent.IdPartOpticPso1_4x)))
                {
                    return false;
                }
            }

            bool isAcidThrower = IsCustomId(wid, Phase2PilotContent.IdGunIndAcidThrower);
            if ((isAcidThrower || isFlamer) && slot == GunPartType.Aimer)
            {
                return pid == 810 || pid == 811 || pid == 819 || pid == 870 || pid == 871 || pid == 875 || pid == 880 ||
                       IsCustomId(pid, Phase2PilotContent.IdPartRmrMicro) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartOpticOkp7Reflex) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartPeq15Laser) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartThermalNvg) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartIndOpticSmartFc);
            }

            if (IsHandgunId(wid))
            {
                if (slot == UnderbarrelSystem.SlotUnderbarrel)
                {
                    return IsCustomId(pid, Phase2PilotContent.IdPartLightX300Laser) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartLightPerst4Green);
                }
                if (slot == GunPartType.Aimer)
                {
                    return pid == 810 || pid == 819 || pid == 870 || pid == 871 ||
                           IsCustomId(pid, Phase2PilotContent.IdPartRmrMicro) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartOpticOkp7Reflex) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartPeq15Laser);
                }
                if (slot == GunPartType.Barrel)
                {
                    if (pid == 808 ||
                        IsCustomId(pid, Phase2PilotContent.IdPartSuppSocomRc2) ||
                        IsCustomId(pid, Phase2PilotContent.IdPartMuzzleNoveskeKx3) ||
                        IsCustomId(pid, Phase2PilotContent.IdPartSuppDtk4Zenit) ||
                        IsCustomId(pid, Phase2PilotContent.IdPartSuppHeavyWrap) ||
                        IsCustomId(pid, Phase2PilotContent.IdPartBrake50Heavy))
                    {
                        return false;
                    }
                }
            }

            if (weapon.ammoId == 100)
            {
                if (slot == UnderbarrelSystem.SlotUnderbarrel && IsCustomId(pid, Phase2PilotContent.IdPartBipodHeavy))
                {
                    return false;
                }
                if (slot == GunPartType.Aimer &&
                    (pid == 817 || pid == 818 || pid == 876 || pid == 881 ||
                     IsCustomId(pid, Phase2PilotContent.IdPartSniper12x) ||
                     IsCustomId(pid, Phase2PilotContent.IdPartOpticPso1_4x)))
                {
                    return false;
                }
                if (slot == GunPartType.Barrel)
                {
                    return pid == 800 || pid == 801 || pid == 802 ||
                           pid == 830 || pid == 831 || pid == 832 || pid == 833 ||
                           IsCustomId(pid, Phase2PilotContent.IdPartSuppSalvo12) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartMuzzleFullChoke);
                }
            }

            if (IsCustomId(wid, Phase2PilotContent.IdGunM82a1) || wid == 445 || IsCustomId(wid, Phase2PilotContent.IdGunNtw20))
            {
                if (slot == UnderbarrelSystem.SlotUnderbarrel)
                {
                    return IsCustomId(pid, Phase2PilotContent.IdPartBipodHeavy);
                }
            }

            if (IsCustomId(wid, Phase2PilotContent.IdGunAwm) ||
                IsCustomId(wid, Phase2PilotContent.IdGunSvd) ||
                wid == 431 ||
                wid == 440 ||
                wid == 441 ||
                isGauss ||
                isPlx9)
            {
                if (slot == UnderbarrelSystem.SlotUnderbarrel)
                {
                    return IsCustomId(pid, Phase2PilotContent.IdPartBipodHeavy) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartLightPerst4Green) ||
                           IsCustomId(pid, Phase2PilotContent.IdPartLightX300Laser) ||
                           ((isGauss || isPlx9) && IsCustomId(pid, Phase2PilotContent.IdPartIndGripServoGyro));
                }
            }

            if (IsCustomId(pid, Phase2PilotContent.IdPartBipodHeavy))
            {
                return IsBipodCapableWeapon(wid);
            }

            if (IsCustomId(wid, Phase2PilotContent.IdGunMosin) && slot == GunPartType.Aimer)
            {
                return pid == 814 || pid == 817 || pid == 818 ||
                       IsCustomId(pid, Phase2PilotContent.IdPartOpticPso1_4x) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartLpvo1_6x) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartSniper12x);
            }

            if (IsCustomId(wid, Phase2PilotContent.IdGunSks) && slot == GunPartType.Aimer)
            {
                return pid == 810 || pid == 814 || pid == 817 || pid == 818 ||
                       IsCustomId(pid, Phase2PilotContent.IdPartOpticPso1_4x) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartLpvo1_6x) ||
                       IsCustomId(pid, Phase2PilotContent.IdPartOpticOkp7Reflex);
            }

            if (IsCustomId(pid, Phase2PilotContent.IdPartStockPt1Zenit))
            {
                return IsCustomId(wid, Phase2PilotContent.IdGunAn94) || wid == 415 || wid == 430 || wid == 432;
            }

            if (IsCustomId(pid, Phase2PilotContent.IdPartOpticPso1_4x))
            {
                return IsCustomId(wid, Phase2PilotContent.IdGunAn94) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunQbz191) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunKar98k) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunSvd) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunPkm) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunMosin) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunSks) ||
                       wid == 415 || wid == 430 || wid == 432 || wid == 433;
            }

            if (IsCustomId(pid, Phase2PilotContent.IdPartSuppDtk4Zenit))
            {
                return IsCustomId(wid, Phase2PilotContent.IdGunScarH) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunQbz191) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunKar98k) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunSvd) ||
                       IsCustomId(wid, Phase2PilotContent.IdGunHk416) ||
                       wid == 403 || wid == 404 || wid == 420 || wid == 421 || wid == 430 || wid == 431 || wid == 432;
            }

            return true;
        }

        internal static void OnAfterIsAmmoCompatible(ItemAttr_GunPart part, ItemAttr_RangedWeapon weapon, ref bool result)
        {
            if (part == null || weapon == null) return;
            if (result)
            {
                if (!IsPartCompatibleWithWeapon(part, weapon))
                {
                    result = false;
                }
                return;
            }

            if (IsCustomId(part.itemId, Phase2PilotContent.IdPartIndMuzzleMagCoil) &&
                (IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndGaussRail) ||
                 IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndPlasmaPlx9) ||
                 IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndArcCannon) ||
                 weapon.itemId == 465))
            {
                result = UnderbarrelSystem.IsNormallySlotModifiable(weapon, part.gunPartType);
                return;
            }

            // 若在独立模式中通过隐藏彩蛋(Shift+F8)生成联动重武，常规通用配件的 ammoIds 已剥离联动弹药以免剧透，
            // 此处按基础等效口径校验确保测试装弹仍可正常挂载兼容器件
            if (Phase2PilotContent.IsCrossoverItemId(weapon.itemId) && IsPartCompatibleWithWeapon(part, weapon))
            {
                var ids = part.ammoIds;
                if (ids == null) return;
                bool isGauss = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndGaussRail);
                bool isLaser = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndPulseLaser);
                bool isAcid = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndAcidThrower);
                bool isPlx9 = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndPlasmaPlx9);
                bool isArc7 = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndArcCannon);
                bool isFlamer = IsCustomId(weapon.itemId, Phase2PilotContent.IdGunIndThermiteFlamer);
                if (!isGauss && !isLaser && !isAcid && !isPlx9 && !isArc7 && !isFlamer) return;

                for (int i = 0; i < ids.Length; i++)
                {
                    int aid = ids[i];
                    if (((isGauss || isPlx9) && aid == 106) ||
                        ((isLaser || isArc7) && aid == 102) ||
                        ((isAcid || isFlamer) && (aid == 102 || aid == 100)))
                    {
                        result = true;
                        return;
                    }
                }
            }
        }

        internal static void FilterAvailableGunParts(
            Il2CppSystem.Collections.Generic.List<ItemAttr_GunPart> list,
            ItemAttr_RangedWeapon weaponAttr)
        {
            if (list == null || weaponAttr == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i];
                if (p == null || !IsPartCompatibleWithWeapon(p, weaponAttr))
                {
                    list.RemoveAt(i);
                }
            }
        }

        internal static void FilterModifyCandidates(
            WeaponModifyPanel panel,
            GunPartType slotType,
            Il2CppSystem.Collections.Generic.List<ItemData> list)
        {
            // 弹壳收集器槽位 (GunPartType.ShellCollector == 3) 候选物为 ItemAttr_Backpack 而非 ItemAttr_GunPart，严禁按枪械配件强转过滤！
            if (slotType == GunPartType.ShellCollector) return;
            if (list == null || panel == null || panel.weaponData == null) return;
            try
            {
                var im = ItemManager.instance;
                if (im == null || im.itemAttrDic == null || !im.itemAttrDic.ContainsKey(panel.weaponData.itemId)) return;
                var weaponAttr = im.itemAttrDic[panel.weaponData.itemId]?.TryCast<ItemAttr_RangedWeapon>();
                if (weaponAttr == null) return;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var item = list[i];
                    // 原版 GetCandidates 固定在 list[0] 插入 null 作为「无 / 拆下配件」按钮行，必须保留！
                    if (item == null) continue;
                    if (!im.itemAttrDic.ContainsKey(item.itemId))
                    {
                        list.RemoveAt(i);
                        continue;
                    }
                    var gp = im.itemAttrDic[item.itemId]?.TryCast<ItemAttr_GunPart>();
                    if (gp == null || gp.gunPartType != slotType || !IsPartCompatibleWithWeapon(gp, weaponAttr))
                    {
                        list.RemoveAt(i);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 过滤改装候选列表异常: " + ex.Message);
            }
        }
    }
}
