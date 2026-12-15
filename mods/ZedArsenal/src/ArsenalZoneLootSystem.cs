using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedArsenal
{
    /// <summary>
    /// 三级区域与房间搜刮分配系统：
    /// Tier 1（民宅/农场/超市/野外）= 民用猎枪、手枪、弓弩、基础民用配件与防具；
    /// Tier 2（枪店/警局/安保室/病院/民用保险箱/商场）= 商业冲锋枪、霰弹枪、半自动步枪与警用防弹衣；
    /// Tier 3（军事基地/军械库/核电站/生化研究所/堡垒/门禁金库）= 军用突击步枪、轻机枪、反器材狙、重型防弹/防辐射/外骨骼/夜视仪与军规特战配件；
    /// 同时彻底禁止 12 件 ZedIndustry 联动独占品掉入常规随机搜刮箱，并净化高级军械箱内的 .22 / 气枪 / 木弓杂物。
    /// </summary>
    internal static class ArsenalZoneLootSystem
    {
        internal const int TierCivilian = 1;
        internal const int TierCommercialPolice = 2;
        internal const int TierMilitaryEndgame = 3;

        private enum MerchantRollMode
        {
            None = 0,
            WandererOrCivilianNpc = 1,
            CampWeaponMerchant = 2
        }

        private struct LootContext
        {
            public int Tier;
            public bool IsMilitaryArmory;
            public bool IsHazmatZone;
            public bool IsAirdropBox;
            public MerchantRollMode MerchantMode;
        }

        private const string PROP_BM_SMUGGLE = "za_bm_smuggle";
        private const int PROP_IDX_AIRDROP_BOOSTED = 36;
        private const string PROP_VAL_AIRDROP_BOOSTED = "za_ab_1";

        private static readonly Stack<LootContext> _contextStack = new Stack<LootContext>(8);
        private static bool _inReplacementRoll;
        private static int _merchantRestockTier3Weapons;
        private static int _merchantRestockTier3Others;
        private static readonly HashSet<IntPtr> _freshSmugglePtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, long> _sanitizedShelfSigCache = new Dictionary<IntPtr, long>(64);

        private static int _cachedItemCount = -1;
        private static Dictionary<(ItemType itemType, int maxTier), List<ItemAttr>> _tierCandidateCache;
        private static Dictionary<(ItemType itemType, int exactTier), List<ItemAttr>> _exactTierCandidateCache;
        private static readonly HashSet<int> _tier2Ids = new HashSet<int>();
        private static readonly HashSet<int> _tier3Ids = new HashSet<int>();
        private static readonly HashSet<int> _merchantStrategicBanIds = new HashSet<int>();
        private static readonly HashSet<int> _merchantApexSniperOrLmgPriceIds = new HashSet<int>();
        private static readonly HashSet<int> _merchantEliteOpticOrArmorPriceIds = new HashSet<int>();
        private static readonly HashSet<int> _militaryJunkIds = new HashSet<int>();
        private static readonly HashSet<int> _hazmatArmorIds = new HashSet<int> { 10910, 10940 };
        private static int _lastBuiltRuntimeSig;

        internal static bool IsActiveLootRoll => _contextStack.Count > 0;
        internal static int CurrentTier => _contextStack.Count > 0 ? _contextStack.Peek().Tier : 0;

        internal static void PushContainerContext(TerrainObject_Furniture_Inventory furniture)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;

            var ctx = new LootContext { Tier = TierCivilian, IsMilitaryArmory = false, IsHazmatZone = false, IsAirdropBox = false };
            try
            {
                if (furniture != null)
                {
                    ApplyChunkContext(furniture.currentChunkData, ref ctx);
                    if (furniture.currentChunkData != null && furniture.objectData != null &&
                        TryFindRoomType(furniture.currentChunkData, furniture.objectData, out RoomType roomType))
                    {
                        ApplyRoomContext(roomType, ref ctx);
                    }
                    ApplyContainerAttrContext(furniture.attr, ref ctx);

                    bool isSupplyBox = furniture.TryCast<TerrainObject_SupplyBox>() != null ||
                                       (furniture.attr != null && furniture.attr.id == 514);
                    if (isSupplyBox)
                    {
                        ctx.IsAirdropBox = true;
                        ctx.Tier = TierMilitaryEndgame;
                        ctx.IsMilitaryArmory = true;
                    }
                }
            }
            catch { }
            _contextStack.Push(ctx);
        }
        internal static void PushChunkEntityContext(ChunkData chunk, bool defaultMilitary = false)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;

            var ctx = new LootContext
            {
                Tier = defaultMilitary ? TierCommercialPolice : TierCivilian,
                IsMilitaryArmory = false,
                IsHazmatZone = false
            };
            try
            {
                ApplyChunkContext(chunk, ref ctx);
            }
            catch { }
            _contextStack.Push(ctx);
        }

        internal static bool IsSingleIslandSurvivalMode()
        {
            try { return GameConfigs.IsCataclysmMode || GameConfigs.IsHordeMode; }
            catch { return false; }
        }

        private static bool TryGetCorpseMonsterId(TerrainObject_Corpse corpse, out int monsterId)
        {
            monsterId = -1;
            if (corpse == null || corpse.objectData == null) return false;
            try
            {
                string raw = corpse.objectData.GetProperty(0);
                return !string.IsNullOrEmpty(raw) && int.TryParse(raw.Trim(), out monsterId);
            }
            catch { return false; }
        }

        private static bool IsApexOrCataclysmBoss(TerrainObject_Corpse corpse, int monsterId)
        {
            if (corpse != null)
            {
                try { if (corpse.IsBossWreck) return true; } catch { }
            }
            if (monsterId < 0) return false;
            try
            {
                if (CataclysmBossTable.TryGet(monsterId, out _)) return true;
            }
            catch { }
            return monsterId == ZedZone.HordeMode.HordeWaveTable.IdKing ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdGiant ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdCorpsewheel ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdSpiderRobot ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdMutatedBear;
        }

        private static bool IsMilitaryOrHeavyInfected(int monsterId)
        {
            return monsterId == ZedZone.HordeMode.HordeWaveTable.IdArmy ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdBreaker ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdFlamethrower ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdGenerator ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdFanBlade;
        }

        private static bool IsRaiderOrSpecial(int monsterId)
        {
            return monsterId == 200 || monsterId == 201 ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdRaider ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdFirefighter ||
                   monsterId == ZedZone.HordeMode.HordeWaveTable.IdBlaster;
        }

        internal static void PushCorpseContext(TerrainObject_Corpse corpse)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;

            var ctx = new LootContext { Tier = TierCivilian, IsMilitaryArmory = false, IsHazmatZone = false };
            try
            {
                ApplyChunkContext(corpse != null ? corpse.currentChunkData : null, ref ctx);
                TryGetCorpseMonsterId(corpse, out int monsterId);

                if (IsApexOrCataclysmBoss(corpse, monsterId))
                {
                    ctx.Tier = TierMilitaryEndgame;
                    ctx.IsMilitaryArmory = true;
                }
                else if (IsMilitaryOrHeavyInfected(monsterId))
                {
                    ctx.Tier = TierMilitaryEndgame;
                    if (monsterId == ZedZone.HordeMode.HordeWaveTable.IdArmy) ctx.IsMilitaryArmory = true;
                }
                else if (IsRaiderOrSpecial(monsterId))
                {
                    int target = (IsSingleIslandSurvivalMode() && UnityEngine.Random.value < 0.25f)
                        ? TierMilitaryEndgame
                        : TierCommercialPolice;
                    if (ctx.Tier < target) ctx.Tier = target;
                }
            }
            catch { }
            _contextStack.Push(ctx);
        }

        internal static void OnAfterCorpseLootGenerated(TerrainObject_Corpse corpse)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;
            if (corpse == null || corpse.objectData == null || corpse.objectData.inventoryData == null)
                return;

            TryGetCorpseMonsterId(corpse, out int monsterId);
            if (!IsApexOrCataclysmBoss(corpse, monsterId)) return;

            float trophyChance = IsSingleIslandSurvivalMode() ? 0.70f : 0.30f;
            if (UnityEngine.Random.value >= trophyChance) return;

            var im = ItemManager.instance;
            if (im == null) return;
            EnsureTierSetsAndCache(im);

            try
            {
                var inv = corpse.objectData.inventoryData;
                var curSize = inv.inventorySize;
                if (curSize.x < 8 || curSize.y < 8)
                {
                    inv.inventorySize = new Vector2Int(Math.Max(curSize.x, 8), Math.Max(curSize.y, 8));
                }

                if (UnityEngine.Random.value < 0.50f)
                {
                    int gunId = PickValidCandidateId(im, GetStandaloneTier3WeaponPool());
                    if (gunId >= 0)
                    {
                        var gunData = CreateTierLootItem(im, gunId, rollAffix: true);
                        if (gunData != null)
                        {
                            inv.TryAddItem(gunData, false, true);
                            var rw = ArsenalOverhaulCore.TryGetAttr(im, gunId)?.TryCast<ItemAttr_RangedWeapon>();
                            if (rw != null && rw.ammoId >= 0)
                            {
                                var ammo = Phase2PilotContent.CreateMintItem(im, rw.ammoId, UnityEngine.Random.Range(10, 26));
                                if (ammo != null) inv.TryAddItem(ammo, false, true);
                            }
                        }
                    }
                }
                else
                {
                    int partId = PickValidCandidateId(im, GetStandaloneTier3PartPool());
                    if (partId >= 0)
                    {
                        var partData = CreateTierLootItem(im, partId, rollAffix: false);
                        if (partData != null) inv.TryAddItem(partData, false, true);
                    }
                    int ammoId = PickValidCandidateId(im, GetHighCaliberAmmoPool());
                    if (ammoId >= 0)
                    {
                        var ammo = Phase2PilotContent.CreateMintItem(im, ammoId, UnityEngine.Random.Range(12, 30));
                        if (ammo != null) inv.TryAddItem(ammo, false, true);
                    }
                }

                // 2.0 灾变 Boss 额外概率掉落 Tier 3 战术护具/高阶防弹板
                if (ArsenalArmorSystem.IsRegistered && UnityEngine.Random.value < 0.35f)
                {
                    var armorTier3 = new List<int>(16);
                    ArsenalArmorSystem.CollectLootIdsByTier(3, armorTier3);
                    int armorId = PickValidCandidateId(im, armorTier3.ToArray());
                    if (armorId >= 0)
                    {
                        var armorItem = CreateTierLootItem(im, armorId, rollAffix: false);
                        if (armorItem != null) inv.TryAddItem(armorItem, false, true);
                    }
                }
            }
            catch { }
        }

        internal static bool PushHordeHeapContext(TerrainObject_HordeCorpseHeap heap)
        {
            bool wasUninitialized = heap != null && heap.objectData != null && heap.objectData.inventoryData == null;
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return wasUninitialized;

            var ctx = new LootContext { Tier = TierCommercialPolice, IsMilitaryArmory = false, IsHazmatZone = false };
            try
            {
                if (heap != null)
                {
                    ApplyChunkContext(heap.currentChunkData, ref ctx);
                    int members = heap.MemberCount;
                    float floor = 0f;
                    try { floor = TerrainObject_HordeCorpseHeap.GetRarityFloor(members); } catch { }
                    if (members >= 16 || floor >= 0.50f)
                    {
                        ctx.Tier = TierMilitaryEndgame;
                        if (members >= 28) ctx.IsMilitaryArmory = true;
                    }
                    else if (ctx.Tier < TierCommercialPolice)
                    {
                        ctx.Tier = TierCommercialPolice;
                    }
                }
            }
            catch { }
            _contextStack.Push(ctx);
            return wasUninitialized;
        }

        internal static void OnAfterHordeHeapLootGenerated(TerrainObject_HordeCorpseHeap heap, bool wasUninitialized)
        {
            if (!wasUninitialized) return;
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;
            if (!IsSingleIslandSurvivalMode() || heap == null || heap.objectData == null || heap.objectData.inventoryData == null)
                return;

            int members = heap.MemberCount;
            if (members < 22 || UnityEngine.Random.value >= 0.45f) return;

            var im = ItemManager.instance;
            if (im == null) return;
            EnsureTierSetsAndCache(im);

            try
            {
                var inv = heap.objectData.inventoryData;
                var curSize = inv.inventorySize;
                if (curSize.x < 8 || curSize.y < 8)
                {
                    inv.inventorySize = new Vector2Int(Math.Max(curSize.x, 8), Math.Max(curSize.y, 8));
                }

                if (UnityEngine.Random.value < 0.50f)
                {
                    int magId = PickValidCandidateId(im, GetTier2And3MagazinePool());
                    if (magId >= 0)
                    {
                        var magData = CreateTierLootItem(im, magId, rollAffix: false);
                        if (magData != null) inv.TryAddItem(magData, false, true);
                    }
                }
                else
                {
                    int ammoId = PickValidCandidateId(im, GetHighCaliberAmmoPool());
                    if (ammoId >= 0)
                    {
                        var ammoData = Phase2PilotContent.CreateMintItem(im, ammoId, UnityEngine.Random.Range(14, 34));
                        if (ammoData != null) inv.TryAddItem(ammoData, false, true);
                    }
                }
            }
            catch { }
        }

        private static int[] GetModOnlyTier3WeaponPool() => new[]
        {
            Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH, Phase2PilotContent.IdGunAn94,
            Phase2PilotContent.IdGunP90, Phase2PilotContent.IdGunAa12, Phase2PilotContent.IdGunSvd,
            Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunPkm, Phase2PilotContent.IdGunM240b,
            Phase2PilotContent.IdGunM82a1,
            Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunRpg7, Phase2PilotContent.IdGunNtw20
        };

        private static int[] GetStandaloneTier3WeaponPool() => new[]
        {
            404, 415, 420, 421, 432, 433, 434, 445, 446,
            Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH, Phase2PilotContent.IdGunAn94,
            Phase2PilotContent.IdGunP90, Phase2PilotContent.IdGunAa12, Phase2PilotContent.IdGunSvd,
            Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunPkm, Phase2PilotContent.IdGunM240b,
            Phase2PilotContent.IdGunM82a1,
            Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunRpg7, Phase2PilotContent.IdGunNtw20
        };

        private static int[] GetStandaloneTier3PartPool() => new[]
        {
            875, 876, 880, 881, 818, 840, 841, 871,
            Phase2PilotContent.IdPartHoloG33, Phase2PilotContent.IdPartLpvo1_6x, Phase2PilotContent.IdPartSniper12x,
            Phase2PilotContent.IdPartThermalNvg, Phase2PilotContent.IdPartPeq15Laser, Phase2PilotContent.IdPartBrake50Heavy,
            Phase2PilotContent.IdPartSuppHeavyWrap, Phase2PilotContent.IdPartSuppSocomRc2, Phase2PilotContent.IdPartSuppSalvo12,
            Phase2PilotContent.IdPartSuppDtk4Zenit, Phase2PilotContent.IdPartGripRk1Zenit,
            Phase2PilotContent.IdPartLightPerst4Green, Phase2PilotContent.IdPartLightX300Laser,
            Phase2PilotContent.IdPartBipodHeavy, Phase2PilotContent.IdPartStockPrs,
            Phase2PilotContent.IdPartStockUbrHeavy, Phase2PilotContent.IdPartStockPt1Zenit,
            Phase2PilotContent.IdPartStockSkeletonTi,
            Phase2PilotContent.IdPartOpticVudu1_10x, Phase2PilotContent.IdPartOpticRangefinderDot,
            Phase2PilotContent.IdPartMuzzleFullChoke, Phase2PilotContent.IdPartMuzzle3ProngFlash,
            Phase2PilotContent.IdPartStockMcxFold, Phase2PilotContent.IdPartUbM203Gl,
            Phase2PilotContent.IdPartUbMasterkey, Phase2PilotContent.IdPartUbM9Bayonet
        };

        private static int[] GetTier2And3MagazinePool() => new[]
        {
            740, 741, 752, 760, 770,
            Phase2PilotContent.IdMagScar20, Phase2PilotContent.IdMagSvd10, Phase2PilotContent.IdMagP90_50,
            Phase2PilotContent.IdMagAa12_20, Phase2PilotContent.IdMagAn94_30, Phase2PilotContent.IdMagAwm_5,
            Phase2PilotContent.IdMagPkm_100, Phase2PilotContent.IdMagM240b_100, Phase2PilotContent.IdMagM82_10,
            Phase2PilotContent.IdMagHk416_30,
            Phase2PilotContent.IdMagDeagle_7, Phase2PilotContent.IdMagFiveseven_20,
            Phase2PilotContent.IdMagQbz191_30, Phase2PilotContent.IdMagUmp45_25,
            Phase2PilotContent.IdMagNtw20_3
        };

        private static int[] GetHighCaliberAmmoPool() => new[]
        {
            106, 105, 104, 102, 100,
            Phase2PilotContent.IdAmmo762x51, Phase2PilotContent.IdAmmo762x54r,
            Phase2PilotContent.IdAmmo545x39, Phase2PilotContent.IdAmmo57x28,
            Phase2PilotContent.IdAmmo50Ae, Phase2PilotContent.IdAmmo58x42,
            Phase2PilotContent.IdAmmoPg7vRocket, Phase2PilotContent.IdAmmo20x82mm
        };

        private static int PickValidCandidateId(ItemManager im, int[] ids)
        {
            if (im == null || ids == null || ids.Length == 0) return -1;
            var valid = new List<int>(ids.Length);
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (id < 0 || Phase2PilotContent.IsCrossoverItemId(id)) continue;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (attr != null) valid.Add(id);
            }
            if (valid.Count == 0) return -1;
            return valid[UnityEngine.Random.Range(0, valid.Count)];
        }

        private static ItemData CreateAttrLootData(ItemManager im, ItemAttr attr, bool rollWeaponAffix = true)
        {
            if (im == null || attr == null) return null;
            try
            {
                _inReplacementRoll = true;
                var data = im.GetRandomDataByAttr(attr, true, false);
                if (data != null && rollWeaponAffix && attr.itemType == ItemType.RangedWeapon &&
                    ZedArsenalPlugin.CfgEnableWeaponAffixOverhaul != null &&
                    ZedArsenalPlugin.CfgEnableWeaponAffixOverhaul.Value)
                {
                    ArsenalWeaponAffixSystem.OnAfterLootItemCreated(im, data);
                }
                return data;
            }
            catch { return null; }
            finally { _inReplacementRoll = false; }
        }

        private static ItemData CreateTierLootItem(ItemManager im, int itemId, bool rollAffix)
        {
            if (im == null || itemId < 0) return null;
            var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
            return CreateAttrLootData(im, attr, rollAffix);
        }

        internal static void OnAfterHordeWeaponPool(int wave, ref Il2CppStructArray<int> result)
        {
            if (ZedArsenalPlugin.CfgEnablePhase2PilotArsenal == null || !ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value)
                return;
            if (result == null) return;
            var im = ItemManager.instance;
            if (im == null) return;

            var merged = new List<int>(result.Length + 8);
            var seen = new HashSet<int>();
            for (int i = 0; i < result.Length; i++)
            {
                int id = result[i];
                if (seen.Add(id)) merged.Add(id);
            }

            int[] extra;
            if (wave <= 2)
                extra = new[] { Phase2PilotContent.IdGunMosin, Phase2PilotContent.IdGunKar98k };
            else if (wave <= 4)
                extra = new[] { Phase2PilotContent.IdGunSks, Phase2PilotContent.IdGunBenelliM4, Phase2PilotContent.IdGunDeagle50, Phase2PilotContent.IdGunFiveseven, Phase2PilotContent.IdGunKsg12 };
            else if (wave <= 6)
                extra = new[] { Phase2PilotContent.IdGunVector45, Phase2PilotContent.IdGunP90, Phase2PilotContent.IdGunAn94, Phase2PilotContent.IdGunUmp45, Phase2PilotContent.IdGunKsg12 };
            else if (wave <= 9)
                extra = new[] { Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH, Phase2PilotContent.IdGunAn94, Phase2PilotContent.IdGunP90, Phase2PilotContent.IdGunSvd, Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunUmp45 };
            else if (wave <= 12)
                extra = new[]
                {
                    Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH,
                    Phase2PilotContent.IdGunSvd, Phase2PilotContent.IdGunAa12,
                    Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunPkm,
                    Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunRpg7
                };
            else
                extra = new[]
                {
                    Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH,
                    Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunPkm,
                    Phase2PilotContent.IdGunM240b, Phase2PilotContent.IdGunM82a1,
                    Phase2PilotContent.IdGunAa12,
                    Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunRpg7, Phase2PilotContent.IdGunNtw20
                };

            bool addedAny = false;
            for (int i = 0; i < extra.Length; i++)
            {
                int gid = extra[i];
                if (Phase2PilotContent.IsValidModRuntimeId(gid) && !Phase2PilotContent.IsCrossoverItemId(gid) &&
                    seen.Add(gid) && ArsenalOverhaulCore.TryGetAttr(im, gid) != null)
                {
                    merged.Add(gid);
                    addedAny = true;
                }
            }
            if (!addedAny) return;

            var arr = new Il2CppStructArray<int>(merged.Count);
            for (int i = 0; i < merged.Count; i++) arr[i] = merged[i];
            result = arr;
        }

        internal static void OnAfterHordeSupplyBox(int wave, bool isElite, ref Il2CppSystem.Collections.Generic.List<RecipeItemData> result)
        {
            if (result == null) return;
            var im = ItemManager.instance;
            if (im == null) return;
            EnsureTierSetsAndCache(im);

            if (ZedArsenalPlugin.CfgEnableTacticalAttachments != null && ZedArsenalPlugin.CfgEnableTacticalAttachments.Value)
            {
                float chance = isElite ? 0.85f : 0.45f;
                if (UnityEngine.Random.value < chance)
                {
                    int[] cands;
                    if (wave <= 5)
                    {
                        cands = new[]
                        {
                            Phase2PilotContent.IdPartRmrMicro, Phase2PilotContent.IdPartOpticOkp7Reflex,
                            Phase2PilotContent.IdPartGripVertical, Phase2PilotContent.IdPartGripAngled,
                            Phase2PilotContent.IdPartLightX300Laser, Phase2PilotContent.IdPartStockCtrFde,
                            Phase2PilotContent.IdPartCompTactical, Phase2PilotContent.IdPartMuzzleNoveskeKx3,
                            Phase2PilotContent.IdPartMuzzleFullChoke, Phase2PilotContent.IdPartMuzzle3ProngFlash,
                            Phase2PilotContent.IdPartStockMcxFold, Phase2PilotContent.IdPartUbM9Bayonet
                        };
                    }
                    else if (wave <= 12)
                    {
                        cands = new[]
                        {
                            Phase2PilotContent.IdPartHoloG33, Phase2PilotContent.IdPartLpvo1_6x,
                            Phase2PilotContent.IdPartOpticAcog4x, Phase2PilotContent.IdPartOpticPso1_4x,
                            Phase2PilotContent.IdPartPeq15Laser, Phase2PilotContent.IdPartSuppSocomRc2,
                            Phase2PilotContent.IdPartSuppOspreySmg, Phase2PilotContent.IdPartSuppSalvo12,
                            Phase2PilotContent.IdPartGripRk1Zenit, Phase2PilotContent.IdPartLightPerst4Green,
                            Phase2PilotContent.IdPartStockPt1Zenit, Phase2PilotContent.IdPartStockUbrHeavy,
                            Phase2PilotContent.IdPartOpticRangefinderDot, Phase2PilotContent.IdPartMuzzleFullChoke,
                            Phase2PilotContent.IdPartMuzzle3ProngFlash, Phase2PilotContent.IdPartStockMcxFold,
                            Phase2PilotContent.IdPartUbM9Bayonet, Phase2PilotContent.IdPartUbMasterkey
                        };
                    }
                    else
                    {
                        cands = new[]
                        {
                            Phase2PilotContent.IdPartSniper12x, Phase2PilotContent.IdPartThermalNvg,
                            Phase2PilotContent.IdPartPeq15Laser, Phase2PilotContent.IdPartBrake50Heavy,
                            Phase2PilotContent.IdPartSuppHeavyWrap, Phase2PilotContent.IdPartSuppDtk4Zenit,
                            Phase2PilotContent.IdPartBipodHeavy, Phase2PilotContent.IdPartStockPrs,
                            Phase2PilotContent.IdPartStockSkeletonTi, Phase2PilotContent.IdPartLightPerst4Green,
                            Phase2PilotContent.IdPartOpticVudu1_10x, Phase2PilotContent.IdPartOpticRangefinderDot,
                            Phase2PilotContent.IdPartUbM203Gl, Phase2PilotContent.IdPartUbMasterkey
                        };
                    }

                    int pickedId = PickValidCandidateId(im, cands);
                    if (pickedId >= 0)
                    {
                        try { result.Add(ZedZone.HordeMode.HordeRewardTable.RI(pickedId, 1f)); } catch { }
                    }
                }
            }

            // 精英波空投第 7 波起高概率额外附赠 1 把 Tier 3 高阶武器 + 配套弹药与备用弹匣
            if (isElite && wave >= 7 &&
                ZedArsenalPlugin.CfgEnableZoneLootTiering != null && ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
            {
                float eliteGunChance = wave >= 11 ? 0.65f : 0.40f;
                if (UnityEngine.Random.value < eliteGunChance)
                {
                    int gunId = PickValidCandidateId(im, GetStandaloneTier3WeaponPool());
                    if (gunId >= 0)
                    {
                        try
                        {
                            int rounds = ZedZone.HordeMode.HordeRewardTable.KitRounds(gunId, wave);
                            if (rounds <= 0) rounds = 30;
                            ZedZone.HordeMode.HordeRewardTable.AddWeaponKit(result, gunId, rounds, 2);
                        }
                        catch { }
                    }
                }
            }

            // 第 5 波起在空投奖励包中概率加入 2.0 战术护具或防弹插板（避免联动专属品混入）
            if (ArsenalArmorSystem.IsRegistered && wave >= 5)
            {
                float armorChance = isElite ? 0.55f : 0.30f;
                if (UnityEngine.Random.value < armorChance)
                {
                    int armorTier = wave >= 10 ? TierMilitaryEndgame : TierCommercialPolice;
                    var armorIds = new List<int>(16);
                    ArsenalArmorSystem.CollectLootIdsByTier(armorTier, armorIds, excludeVestsForMerchant: true);
                    int armorId = PickValidCandidateId(im, armorIds.ToArray());
                    if (armorId >= 0)
                    {
                        try { result.Add(ZedZone.HordeMode.HordeRewardTable.RI(armorId, 1f)); } catch { }
                    }
                }
            }
        }

        internal static void OnAfterFurnitureLootGenerated(TerrainObject_Furniture_Inventory furniture, InventoryData inv)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;
            if (furniture == null) return;

            var supplyBox = furniture.TryCast<TerrainObject_SupplyBox>();
            if (supplyBox == null || !supplyBox.explosionFlag) return;

            var objData = furniture.objectData;
            var targetInv = inv ?? (objData != null ? objData.inventoryData : null);
            if (targetInv == null) return;

            if (objData != null)
            {
                try
                {
                    if (string.Equals(objData.GetProperty(PROP_IDX_AIRDROP_BOOSTED), PROP_VAL_AIRDROP_BOOSTED, StringComparison.Ordinal)) return;
                }
                catch { }
            }

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;
            EnsureTierSetsAndCache(im);

            bool singleIsland = IsSingleIslandSurvivalMode();
            bool hadTier3Gun = false;
            bool hadModGun = false;
            string addedGunName = "none";
            string addedExtraName = "none";

            try
            {
                var items = targetInv.itemList;
                if (items != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null || it.itemId < 0) continue;
                        var itAttr = ArsenalOverhaulCore.TryGetAttr(im, it.itemId);
                        if (itAttr != null && itAttr.itemType == ItemType.RangedWeapon)
                        {
                            if (Phase2PilotContent.IsCustomWeaponId(it.itemId))
                            {
                                hadModGun = true;
                            }
                            if (ClassifyItemTier(it.itemId, itAttr) >= TierMilitaryEndgame)
                            {
                                hadTier3Gun = true;
                            }
                        }
                    }
                }

                // 1. 原版保底：若整箱连一把 Tier 3 枪都没有，高概率补发一把全池 Tier 3 枪（不覆盖原版）
                if (!hadTier3Gun)
                {
                    float gunChance = singleIsland ? 0.80f : 0.45f;
                    if (UnityEngine.Random.value < gunChance)
                    {
                        EnsureInventoryMinGrid(targetInv, 10, 10);

                        ItemData gunData = RollExactTierItem(im, ItemType.RangedWeapon, TierMilitaryEndgame, preferMilitary: true, isHazmatZone: false, flatterRarity: true);
                        if (gunData == null)
                        {
                            int fallbackGunId = PickValidCandidateId(im, GetStandaloneTier3WeaponPool());
                            if (fallbackGunId >= 0) gunData = CreateTierLootItem(im, fallbackGunId, rollAffix: true);
                        }

                        if (gunData != null && targetInv.TryAddItem(gunData, false, true))
                        {
                            if (Phase2PilotContent.IsCustomWeaponId(gunData.itemId)) hadModGun = true;
                            var rwAttr = ArsenalOverhaulCore.TryGetAttr(im, gunData.itemId);
                            addedGunName = rwAttr != null && !string.IsNullOrEmpty(rwAttr.itemName)
                                ? $"{rwAttr.itemName}({gunData.itemId})"
                                : gunData.itemId.ToString();

                            var rw = rwAttr?.TryCast<ItemAttr_RangedWeapon>();
                            if (rw != null && rw.ammoId >= 0 && !Phase2PilotContent.IsCrossoverItemId(rw.ammoId))
                            {
                                int ammoCount = (rw.ammoId == 106 || rw.damage >= 550f)
                                    ? UnityEngine.Random.Range(8, 17)
                                    : UnityEngine.Random.Range(18, 37);
                                var ammoData = Phase2PilotContent.CreateMintItem(im, rw.ammoId, ammoCount);
                                if (ammoData != null) targetInv.TryAddItem(ammoData, false, true);
                            }
                            if (rw != null && rw.defaultMagazineId > 0 && !Phase2PilotContent.IsCrossoverItemId(rw.defaultMagazineId))
                            {
                                var magData = Phase2PilotContent.CreateMintItem(im, rw.defaultMagazineId, 1f);
                                if (magData != null) targetInv.TryAddItem(magData, false, true);
                            }
                        }
                    }
                }

                // 2. 独立 MOD 高阶军械补给判定：即使空投内已带原版枪，也高概率额外刷出 1 把专属 MOD Tier 3 武器与配套弹药/弹匣
                if (!hadModGun)
                {
                    float modGunChance = singleIsland ? 0.65f : 0.50f;
                    if (UnityEngine.Random.value < modGunChance)
                    {
                        EnsureInventoryMinGrid(targetInv, 10, 10);
                        int modGunId = PickValidCandidateId(im, GetModOnlyTier3WeaponPool());
                        ItemData modGunData = modGunId >= 0 ? CreateTierLootItem(im, modGunId, rollAffix: true) : null;
                        if (modGunData != null && targetInv.TryAddItem(modGunData, false, true))
                        {
                            var rwAttr = ArsenalOverhaulCore.TryGetAttr(im, modGunData.itemId);
                            string modLabel = rwAttr != null && !string.IsNullOrEmpty(rwAttr.itemName)
                                ? $"{rwAttr.itemName}({modGunData.itemId})"
                                : modGunData.itemId.ToString();
                            addedGunName = addedGunName == "none" ? modLabel : (addedGunName + "+" + modLabel);

                            var rw = rwAttr?.TryCast<ItemAttr_RangedWeapon>();
                            if (rw != null && rw.ammoId >= 0 && !Phase2PilotContent.IsCrossoverItemId(rw.ammoId))
                            {
                                int ammoCount = (rw.ammoId == 106 || rw.damage >= 550f)
                                    ? UnityEngine.Random.Range(8, 17)
                                    : UnityEngine.Random.Range(18, 37);
                                var ammoData = Phase2PilotContent.CreateMintItem(im, rw.ammoId, ammoCount);
                                if (ammoData != null) targetInv.TryAddItem(ammoData, false, true);
                            }
                            if (rw != null && rw.defaultMagazineId > 0 && !Phase2PilotContent.IsCrossoverItemId(rw.defaultMagazineId))
                            {
                                var magData = Phase2PilotContent.CreateMintItem(im, rw.defaultMagazineId, 1f);
                                if (magData != null) targetInv.TryAddItem(magData, false, true);
                            }
                        }
                    }
                }

                if (singleIsland && UnityEngine.Random.value < 0.45f)
                {
                    EnsureInventoryMinGrid(targetInv, 10, 10);

                    int extraId = -1;
                    bool pickArmor = ArsenalArmorSystem.IsRegistered && UnityEngine.Random.value < 0.50f;
                    if (pickArmor)
                    {
                        var armorT3 = new List<int>(16);
                        ArsenalArmorSystem.CollectLootIdsByTier(3, armorT3, excludeVestsForMerchant: true);
                        extraId = PickValidCandidateId(im, armorT3.ToArray());
                    }
                    if (extraId < 0)
                    {
                        extraId = PickValidCandidateId(im, GetStandaloneTier3PartPool());
                    }

                    if (extraId >= 0 && !Phase2PilotContent.IsCrossoverItemId(extraId))
                    {
                        var extraItem = CreateTierLootItem(im, extraId, rollAffix: false);
                        if (extraItem != null && targetInv.TryAddItem(extraItem, false, true))
                        {
                            var exAttr = ArsenalOverhaulCore.TryGetAttr(im, extraId);
                            addedExtraName = exAttr != null && !string.IsNullOrEmpty(exAttr.itemName)
                                ? $"{exAttr.itemName}({extraId})"
                                : extraId.ToString();
                        }
                    }
                }
            }
            catch { }

            if (objData != null)
            {
                try { objData.SetProperty(PROP_IDX_AIRDROP_BOOSTED, PROP_VAL_AIRDROP_BOOSTED); } catch { }
            }

            ZedArsenalPlugin.LogSource?.LogInfo(
                $"[ZedArsenal] 信号枪空投补给强化: mode={(singleIsland ? "SingleIsland" : "Sandbox")}, hadTier3Gun={hadTier3Gun}, addedGun={addedGunName}, addedExtra={addedExtraName}");
        }

        private static void EnsureInventoryMinGrid(InventoryData inv, int minW, int minH)
        {
            if (inv == null) return;
            var curSize = inv.inventorySize;
            if (curSize.x < minW || curSize.y < minH)
            {
                inv.inventorySize = new Vector2Int(Math.Max(curSize.x, minW), Math.Max(curSize.y, minH));
            }
        }

        internal static void PushRoomContext(RoomData room)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;

            LootContext ctx = _contextStack.Count > 0
                ? _contextStack.Peek()
                : new LootContext { Tier = TierCivilian, IsMilitaryArmory = false, IsHazmatZone = false };
            try
            {
                if (room != null)
                {
                    ApplyRoomContext(room.roomType, ref ctx);
                }
            }
            catch { }
            _contextStack.Push(ctx);
        }
        internal static void PushSafeContext()
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;

            LootContext ctx = _contextStack.Count > 0
                ? _contextStack.Peek()
                : new LootContext { Tier = TierCommercialPolice, IsMilitaryArmory = false, IsHazmatZone = false };
            if (ctx.Tier < TierCommercialPolice)
            {
                ctx.Tier = TierCommercialPolice;
            }
            _contextStack.Push(ctx);
        }

        internal static void PopContext()
        {
            if (_contextStack.Count > 0)
            {
                _contextStack.Pop();
            }
        }

        internal static void PopMerchantContext()
        {
            if (_contextStack.Count > 0 && _contextStack.Peek().MerchantMode != MerchantRollMode.None)
            {
                _contextStack.Pop();
            }
        }

        private static bool IsMerchantTieringEnabled() =>
            ZedArsenalPlugin.CfgEnableMerchantTierAndPriceOverhaul != null &&
            ZedArsenalPlugin.CfgEnableMerchantTierAndPriceOverhaul.Value;

        private static bool IsWeaponMerchantNpc(NPCData_NPCInteract npcData)
        {
            if (npcData == null) return false;
            try
            {
                var taskNpc = npcData.ownerTaskNPC;
                if (taskNpc != null && taskNpc.npcConfig != null)
                {
                    return taskNpc.npcConfig.role == TaskNPCRole.WeaponMerchant;
                }
            }
            catch { }
            return false;
        }

        internal static void PushMerchantContext(NPCData_NPCInteract npcData, bool forceWanderer)
        {
            if (!IsMerchantTieringEnabled()) return;

            bool isWeaponMerchant = !forceWanderer && IsWeaponMerchantNpc(npcData);
            _merchantRestockTier3Weapons = 0;
            _merchantRestockTier3Others = 0;
            _freshSmugglePtrs.Clear();

            var ctx = new LootContext
            {
                Tier = isWeaponMerchant ? TierMilitaryEndgame : TierCommercialPolice,
                IsMilitaryArmory = false,
                IsHazmatZone = false,
                MerchantMode = isWeaponMerchant ? MerchantRollMode.CampWeaponMerchant : MerchantRollMode.WandererOrCivilianNpc
            };
            _contextStack.Push(ctx);
        }

        internal static void OnAfterMerchantRestock(NPCData_NPCInteract npcData, bool isWanderer)
        {
            try
            {
                if (!IsMerchantTieringEnabled() || npcData == null) return;
                bool isWeaponMerchant = !isWanderer && IsWeaponMerchantNpc(npcData);
                var inv = npcData.tradingInventoryData;
                if (inv != null && _freshSmugglePtrs.Count > 0 && inv.itemList != null)
                {
                    for (int i = 0; i < inv.itemList.Count; i++)
                    {
                        var it = inv.itemList[i];
                        if (it != null && _freshSmugglePtrs.Contains(it.Pointer))
                        {
                            try { it.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        }
                    }
                }
                _freshSmugglePtrs.Clear();
                if (!isWanderer && isWeaponMerchant && IsSingleIslandSurvivalMode() && inv != null)
                {
                    TryInjectSingleIslandMerchantResupply(npcData, inv);
                }
                SanitizeMerchantInventory(npcData, inv, isWeaponMerchant, allowFreshQuotaRoll: isWeaponMerchant);
            }
            catch { }
        }

        private static void TryInjectSingleIslandMerchantResupply(NPCData_NPCInteract npcData, InventoryData inv)
        {
            var im = ItemManager.instance;
            if (npcData == null || inv == null || im == null) return;
            EnsureTierSetsAndCache(im);

            (int id, int minCnt, int maxCnt)[] ammoPool =
            {
                (106, 10, 20),
                (105, 14, 28),
                (Phase2PilotContent.IdAmmo57x28, 35, 70),
                (Phase2PilotContent.IdAmmo762x54r, 25, 50),
                (Phase2PilotContent.IdAmmo762x51, 25, 50),
                (Phase2PilotContent.IdAmmo545x39, 35, 70),
                (Phase2PilotContent.IdAmmo50Ae, 18, 36),
                (Phase2PilotContent.IdAmmo58x42, 35, 70)
            };
            var validAmmo = new List<(int id, int minCnt, int maxCnt)>(ammoPool.Length);
            for (int i = 0; i < ammoPool.Length; i++)
            {
                if (ammoPool[i].id >= 0 && !Phase2PilotContent.IsCrossoverItemId(ammoPool[i].id) &&
                    ArsenalOverhaulCore.TryGetAttr(im, ammoPool[i].id) != null)
                {
                    validAmmo.Add(ammoPool[i]);
                }
            }
            if (validAmmo.Count > 0)
            {
                var pick = validAmmo[UnityEngine.Random.Range(0, validAmmo.Count)];
                var ammoData = Phase2PilotContent.CreateMintItem(im, pick.id, UnityEngine.Random.Range(pick.minCnt, pick.maxCnt + 1));
                if (ammoData != null)
                {
                    try { ammoData.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                    npcData.AddMerchandise(ammoData);
                }
            }

            if (UnityEngine.Random.value < 0.60f)
            {
                int[] magPool =
                {
                    770, 760, 740, 741, 752,
                    Phase2PilotContent.IdMagM82_10, Phase2PilotContent.IdMagAwm_5, Phase2PilotContent.IdMagSvd10,
                    Phase2PilotContent.IdMagPkm_100, Phase2PilotContent.IdMagM240b_100,
                    Phase2PilotContent.IdMagP90_50, Phase2PilotContent.IdMagAa12_20,
                    Phase2PilotContent.IdMagDeagle_7, Phase2PilotContent.IdMagFiveseven_20,
                    Phase2PilotContent.IdMagQbz191_30, Phase2PilotContent.IdMagUmp45_25
                };
                int magId = PickValidCandidateId(im, magPool);
                if (magId >= 0)
                {
                    var magData = Phase2PilotContent.CreateMintItem(im, magId, 1f);
                    if (magData != null)
                    {
                        try { magData.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        npcData.AddMerchandise(magData);
                    }
                }
            }
        }

        internal static void SanitizeMerchantNpcData(NPCData_NPCInteract npcData)
        {
            if (!IsMerchantTieringEnabled() || npcData == null) return;
            try
            {
                bool isWeaponMerchant = IsWeaponMerchantNpc(npcData);
                SanitizeMerchantInventory(npcData, npcData.tradingInventoryData, isWeaponMerchant, allowFreshQuotaRoll: false);
                var ownerNpc = npcData.ownerNPCData;
                if (ownerNpc != null && ownerNpc.tradingInventoryData != null &&
                    (npcData.tradingInventoryData == null || ownerNpc.tradingInventoryData.Pointer != npcData.tradingInventoryData.Pointer))
                {
                    SanitizeMerchantInventory(npcData, ownerNpc.tradingInventoryData, isWeaponMerchant, allowFreshQuotaRoll: false);
                }
            }
            catch { }
        }

        internal static void SanitizeWandererInventory(InventoryData inv)
        {
            if (!IsMerchantTieringEnabled() || inv == null) return;
            try
            {
                SanitizeMerchantInventory(null, inv, isWeaponMerchant: false, allowFreshQuotaRoll: false);
            }
            catch { }
        }

        private static long ComputeInventorySignature(InventoryData inv)
        {
            var list = inv?.itemList;
            if (list == null) return 0L;
            long sig = list.Count * 1000003L;
            for (int i = 0; i < list.Count; i++)
            {
                var it = list[i];
                if (it == null) continue;
                int tagged = 0;
                try
                {
                    if (it.GetProperty(PROP_BM_SMUGGLE) == "1") tagged = 1;
                }
                catch { }
                sig = sig * 1315423911L + it.itemId * 7L + tagged + 31L;
            }
            return sig;
        }

        private static bool IsBannedOrOverTierMerchantItem(int id, ItemAttr attr, bool isWeaponMerchant, ItemData itemData, bool allowFreshQuotaRoll, ref int smuggleWepCount, ref int smuggleOtherCount)
        {
            if (Phase2PilotContent.IsCrossoverItemId(id)) return true;

            bool singleIsland = IsSingleIslandSurvivalMode();
            bool isAmmoOrMag = attr != null && (attr.itemType == ItemType.Ammo || attr.itemType == ItemType.Magazine);
            bool hasSmuggleTag = false;
            try { hasSmuggleTag = itemData != null && itemData.GetProperty(PROP_BM_SMUGGLE) == "1"; } catch { }

            if (_merchantStrategicBanIds.Contains(id))
            {
                if (!(singleIsland && isWeaponMerchant && isAmmoOrMag && (hasSmuggleTag || allowFreshQuotaRoll)))
                {
                    return true;
                }
            }

            int tier = ClassifyItemTier(id, attr);
            if (!isWeaponMerchant)
            {
                return tier >= TierMilitaryEndgame;
            }

            if (tier < TierMilitaryEndgame) return false;

            bool isWeapon = attr != null && attr.itemType == ItemType.RangedWeapon;
            int otherQuota = singleIsland ? 3 : 1;

            if (!hasSmuggleTag)
            {
                // 如果是在本次 restock 刚生成阶段（例如通过 specifyItemGenerationList 直接刷出）给予一次超低走私骰子；否则旧存档直接净化
                if (allowFreshQuotaRoll)
                {
                    float wepChance = singleIsland ? 0.055f : 0.018f;
                    float otherChance = singleIsland ? 0.08f : 0.025f;
                    if (isWeapon && smuggleWepCount < 1 && UnityEngine.Random.value < wepChance)
                    {
                        smuggleWepCount++;
                        try { itemData?.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        return false;
                    }
                    if (!isWeapon && smuggleOtherCount < otherQuota && UnityEngine.Random.value < otherChance)
                    {
                        smuggleOtherCount++;
                        try { itemData?.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        return false;
                    }
                }
                return true;
            }

            if (isWeapon)
            {
                smuggleWepCount++;
                return smuggleWepCount > 1;
            }
            smuggleOtherCount++;
            return smuggleOtherCount > otherQuota;
        }

        private static void SanitizeMerchantInventory(NPCData_NPCInteract npcData, InventoryData inv, bool isWeaponMerchant, bool allowFreshQuotaRoll)
        {
            if (inv == null || inv.itemList == null) return;
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;

            EnsureTierSetsAndCache(im);

            long curSig = ComputeInventorySignature(inv);
            if (_sanitizedShelfSigCache.TryGetValue(inv.Pointer, out long cachedSig) && cachedSig == curSig)
            {
                return;
            }

            var items = inv.itemList;
            var snapshot = new List<ItemData>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null) snapshot.Add(items[i]);
            }

            int smuggleWepCount = 0;
            int smuggleOtherCount = 0;
            var toReplace = new List<(ItemData item, ItemType type)>();

            for (int i = 0; i < snapshot.Count; i++)
            {
                var it = snapshot[i];
                int id = it.itemId;
                if (id < 0) continue;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (IsBannedOrOverTierMerchantItem(id, attr, isWeaponMerchant, it, allowFreshQuotaRoll, ref smuggleWepCount, ref smuggleOtherCount))
                {
                    toReplace.Add((it, attr != null ? attr.itemType : ItemType.RangedWeapon));
                }
            }

            if (toReplace.Count > 0)
            {
                int replacedCount = 0;
                int safeTier = isWeaponMerchant ? TierCommercialPolice : TierCivilian;
                for (int i = 0; i < toReplace.Count; i++)
                {
                    var (badItem, badType) = toReplace[i];
                    try { inv.RemoveItem(badItem, false); } catch { }

                    ItemData repl = RollReplacement(im, badType, safeTier, preferMilitary: false, isHazmatZone: false);
                    if (repl == null && badType != ItemType.RangedWeapon)
                    {
                        repl = RollReplacement(im, ItemType.RangedWeapon, safeTier, false, false);
                    }
                    if (repl == null)
                    {
                        repl = RollReplacement(im, ItemType.Ammo, safeTier, false, false);
                    }

                    bool placed = false;
                    if (repl != null)
                    {
                        try
                        {
                            placed = npcData != null
                                ? npcData.AddMerchandise(repl)
                                : inv.TryAddItem(repl, false, true);
                        }
                        catch { placed = false; }

                        if (!placed && badType == ItemType.RangedWeapon)
                        {
                            // 若大枪尺寸放不进剩余空位，降级替换为紧凑商业手枪/冲锋枪/弹药
                            ItemData compact = RollReplacement(im, ItemType.Ammo, safeTier, false, false);
                            if (compact != null)
                            {
                                try
                                {
                                    placed = npcData != null
                                        ? npcData.AddMerchandise(compact)
                                        : inv.TryAddItem(compact, false, true);
                                }
                                catch { }
                            }
                        }
                    }
                    replacedCount++;
                }

                try { inv.NotifyDataChanged(true, null, false); } catch { }
                if (npcData != null)
                {
                    try { npcData.RefreshDiscountItems(); } catch { }
                }
                ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 已净化商人货架越级违禁军火 {replacedCount} 件并平替为常规商队物资。");
            }

            if (_sanitizedShelfSigCache.Count > 512) _sanitizedShelfSigCache.Clear();
            _sanitizedShelfSigCache[inv.Pointer] = ComputeInventorySignature(inv);
        }

        internal static void OnAfterGetDiscountItemIDSet(Il2CppSystem.Collections.Generic.HashSet<int> result)
        {
            if (!IsMerchantTieringEnabled() || result == null || result.Count == 0) return;
            var im = ItemManager.instance;
            if (im != null) EnsureTierSetsAndCache(im);

            foreach (int banId in _merchantStrategicBanIds)
            {
                if (result.Contains(banId)) result.Remove(banId);
            }
            foreach (int t3Id in _tier3Ids)
            {
                if (result.Contains(t3Id)) result.Remove(t3Id);
            }
        }

        internal static void OnAfterGetMerchandiseUnitPrice(
            ItemData itemData,
            ItemAttr itemAttr,
            Il2CppSystem.Collections.Generic.HashSet<int> discountIDHashSet,
            ref int result)
        {
            if (!IsMerchantTieringEnabled() || result <= 0) return;
            ItemAttr attr = itemAttr;
            if (attr == null && itemData != null && itemData.itemId >= 0)
            {
                attr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, itemData.itemId);
            }
            if (attr == null || attr.itemId < 0) return;

            var im = ItemManager.instance;
            if (im != null) EnsureTierSetsAndCache(im);

            int id = attr.itemId;
            int tier = ClassifyItemTier(id, attr);

            if (tier >= TierMilitaryEndgame)
            {
                // 高阶军火绝不参与半价特惠打折
                if (discountIDHashSet != null && discountIDHashSet.Contains(id))
                {
                    result *= 2;
                }

                if (attr.itemType == ItemType.RangedWeapon)
                {
                    bool apexGun = _merchantApexSniperOrLmgPriceIds.Contains(id);
                    int scaled = Mathf.RoundToInt(result * (apexGun ? 3.5f : 3.2f));
                    int floor = apexGun ? 11800 : 8200;
                    if (scaled < floor) scaled = floor;
                    if (scaled > result) result = scaled;
                }
                else if (attr.itemType == ItemType.Ammo)
                {
                    int scaled = Mathf.RoundToInt(result * 1.45f);
                    if (scaled > result) result = scaled;
                }
                else if (attr.itemType == ItemType.Magazine)
                {
                    int scaled = Mathf.RoundToInt(result * 2.2f);
                    if (scaled < 450) scaled = 450;
                    if (scaled > result) result = scaled;
                }
                else
                {
                    bool eliteGearOrOptic = _merchantEliteOpticOrArmorPriceIds.Contains(id);
                    int scaled = Mathf.RoundToInt(result * (eliteGearOrOptic ? 2.8f : 2.5f));
                    int floor = eliteGearOrOptic ? 3400 : 2100;
                    if (scaled < floor) scaled = floor;
                    if (scaled > result) result = scaled;
                }
            }
            else if (tier == TierCommercialPolice && attr.itemType == ItemType.RangedWeapon)
            {
                int scaled = Mathf.RoundToInt(result * 1.35f);
                bool compactSidearm = attr.itemSize.x <= 4 && attr.itemSize.y <= 2;
                int floor = compactSidearm ? 980 : 1650;
                if (scaled < floor) scaled = floor;
                if (scaled > result) result = scaled;
            }
        }

        private static void ApplyChunkContext(ChunkData chunk, ref LootContext ctx)
        {
            if (chunk == null) return;
            ChunkType ct = chunk.chunkType;
            switch (ct)
            {
                case ChunkType.MilitaryBase:
                case ChunkType.Armory:
                case ChunkType.Fortress:
                case ChunkType.WeaponTestingGround:
                case ChunkType.MilitoryFactory:
                case ChunkType.RadarStation:
                    ctx.Tier = Math.Max(ctx.Tier, TierMilitaryEndgame);
                    ctx.IsMilitaryArmory = true;
                    break;

                case ChunkType.NuclearPlant:
                case ChunkType.BioLab:
                case ChunkType.Laboratory:
                    ctx.Tier = Math.Max(ctx.Tier, TierMilitaryEndgame);
                    ctx.IsHazmatZone = true;
                    break;

                case ChunkType.GunShop:
                case ChunkType.TradingCamp:
                case ChunkType.CargoTransferStation:
                case ChunkType.EngineFactory:
                case ChunkType.SuperFab:
                case ChunkType.AutoFactory:
                case ChunkType.HordeCamp:
                case ChunkType.Port:
                case ChunkType.Mall:
                case ChunkType.CargoAirport:
                case ChunkType.CargoAirport_Runway:
                case ChunkType.CargoShip_Front:
                case ChunkType.CargoShip_Middle:
                case ChunkType.CargoShip_Back:
                    ctx.Tier = Math.Max(ctx.Tier, TierCommercialPolice);
                    break;

                case ChunkType.Hospital:
                    ctx.Tier = Math.Max(ctx.Tier, TierCommercialPolice);
                    ctx.IsHazmatZone = true;
                    break;
            }
        }

        private static void ApplyRoomContext(RoomType rt, ref LootContext ctx)
        {
            switch (rt)
            {
                case RoomType.MilitaryArmoryRoom:
                case RoomType.ArmoryVaultRoom:
                case RoomType.MilitaryTentRoom:
                case RoomType.FactoryPlant_50BMG:
                    ctx.Tier = Math.Max(ctx.Tier, TierMilitaryEndgame);
                    ctx.IsMilitaryArmory = true;
                    break;

                case RoomType.LabRoom:
                case RoomType.ReactorControlRoom:
                case RoomType.HealthPhysicsRoom:
                    ctx.Tier = Math.Max(ctx.Tier, TierMilitaryEndgame);
                    ctx.IsHazmatZone = true;
                    break;

                case RoomType.gunshopRoom:
                case RoomType.PoliceStationRoom:
                case RoomType.DetentionRoom:
                case RoomType.SecurityRoom:
                case RoomType.FactoryPlant:
                case RoomType.FactoryShipEngine:
                case RoomType.TurbineHallRoom:
                    ctx.Tier = Math.Max(ctx.Tier, TierCommercialPolice);
                    break;

                case RoomType.HospitalRoom:
                    ctx.Tier = Math.Max(ctx.Tier, TierCommercialPolice);
                    ctx.IsHazmatZone = true;
                    break;
            }
        }

        private static void ApplyContainerAttrContext(TerrainObjectAttr attr, ref LootContext ctx)
        {
            if (attr == null) return;
            string cn = attr.chineseName ?? "";
            string en = attr.englishName ?? "";

            if (attr.id == 514 ||
                cn.IndexOf("空投", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("补给箱", StringComparison.Ordinal) >= 0 ||
                en.IndexOf("Airdrop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Supply", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.IsAirdropBox = true;
            }

            if (ctx.IsAirdropBox ||
                cn.IndexOf("重武器", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("重型弹药", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("护甲柜", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("金库", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("堆芯", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("军械", StringComparison.Ordinal) >= 0 ||
                en.IndexOf("Armory", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Vault", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.Tier = TierMilitaryEndgame;
                ctx.IsMilitaryArmory = true;
            }
            else if (cn.IndexOf("保险箱", StringComparison.Ordinal) >= 0 ||
                     cn.IndexOf("保险柜", StringComparison.Ordinal) >= 0 ||
                     cn.IndexOf("枪架", StringComparison.Ordinal) >= 0 ||
                     cn.IndexOf("安检", StringComparison.Ordinal) >= 0 ||
                     en.IndexOf("Safe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     en.IndexOf("GunRack", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.Tier = Math.Max(ctx.Tier, TierCommercialPolice);
            }

            if (cn.IndexOf("辐射防护", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("生物安全", StringComparison.Ordinal) >= 0 ||
                cn.IndexOf("冷冻柜", StringComparison.Ordinal) >= 0 ||
                en.IndexOf("Radiation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Biosafety", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.IsHazmatZone = true;
            }
        }

        private static bool TryFindRoomType(ChunkData chunk, TerrainObjectData tod, out RoomType roomType)
        {
            roomType = RoomType.LivingRoom;
            var buildings = chunk.buildingDataList;
            if (buildings == null || buildings.Count == 0) return false;

            Vector2Int coord = new Vector2Int(Mathf.RoundToInt(tod.localPositionX), Mathf.RoundToInt(tod.localPositionY));
            sbyte z = tod.zLayer;

            for (int b = 0; b < buildings.Count; b++)
            {
                var bd = buildings[b];
                if (bd == null || bd.buildingFloorDataList == null) continue;
                var floors = bd.buildingFloorDataList;
                for (int f = 0; f < floors.Count; f++)
                {
                    var fl = floors[f];
                    if (fl == null || fl.floorIndex != z || fl.roomDataList == null) continue;
                    if (MatchRoomInList(fl.roomDataList, coord, out roomType))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool MatchRoomInList(Il2CppSystem.Collections.Generic.List<RoomData> rooms, Vector2Int coord, out RoomType rt)
        {
            rt = RoomType.LivingRoom;
            if (rooms == null) return false;
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                if (r == null) continue;

                int halfX = (r.roomSizeX >> 1) + 1;
                int halfY = (r.roomSizeY >> 1) + 1;
                if (Math.Abs(coord.x - r.centerPointX) <= halfX && Math.Abs(coord.y - r.centerPointY) <= halfY)
                {
                    var areas = r.areaList;
                    if (areas == null || areas.Count == 0)
                    {
                        rt = r.roomType;
                        return true;
                    }
                    for (int a = 0; a < areas.Count; a++)
                    {
                        if (areas[a] == coord)
                        {
                            rt = r.roomType;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        internal static void OnAfterRollLootItem(ItemManager im, ref ItemData result)
        {
            if (_inReplacementRoll || im == null || result == null) return;

            bool isMerchantCtx = _contextStack.Count > 0 && _contextStack.Peek().MerchantMode != MerchantRollMode.None;
            if (!isMerchantCtx && (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)) return;

            EnsureTierSetsAndCache(im);

            int id = result.itemId;
            if (Phase2PilotContent.IsCrossoverItemId(id))
            {
                int safeTier = TierCommercialPolice;
                if (_contextStack.Count > 0)
                {
                    var top = _contextStack.Peek();
                    safeTier = top.MerchantMode != MerchantRollMode.None
                        ? (top.MerchantMode == MerchantRollMode.CampWeaponMerchant ? TierCommercialPolice : TierCivilian)
                        : top.Tier;
                }
                var attrC = ArsenalOverhaulCore.TryGetAttr(im, id);
                ItemType tp = attrC != null ? attrC.itemType : ItemType.Material;
                var repl = RollReplacement(im, tp, safeTier, false, false);
                if (repl != null) result = repl;
                return;
            }

            if (_contextStack.Count == 0) return;

            var ctx = _contextStack.Peek();
            var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
            if (attr == null) return;

            int itemTier = ClassifyItemTier(id, attr);
            bool needReplace = false;
            int targetTier = ctx.Tier;
            bool forceMilitary = false;

            if (ctx.MerchantMode != MerchantRollMode.None)
            {
                bool singleIsland = IsSingleIslandSurvivalMode();
                bool isAmmoOrMag = attr.itemType == ItemType.Ammo || attr.itemType == ItemType.Magazine;
                bool allowBandBypass = ctx.MerchantMode == MerchantRollMode.CampWeaponMerchant && singleIsland && isAmmoOrMag;
                if (_merchantStrategicBanIds.Contains(id) && !allowBandBypass)
                {
                    needReplace = true;
                    targetTier = ctx.MerchantMode == MerchantRollMode.CampWeaponMerchant ? TierCommercialPolice : TierCivilian;
                }
                else if (ctx.MerchantMode == MerchantRollMode.WandererOrCivilianNpc)
                {
                    if (itemTier >= TierMilitaryEndgame)
                    {
                        needReplace = true;
                        targetTier = UnityEngine.Random.value < 0.30f ? TierCommercialPolice : TierCivilian;
                    }
                    else if (itemTier == TierCommercialPolice && attr.itemType == ItemType.RangedWeapon && UnityEngine.Random.value < 0.65f)
                    {
                        needReplace = true;
                        targetTier = TierCivilian;
                    }
                }
                else if (ctx.MerchantMode == MerchantRollMode.CampWeaponMerchant && itemTier >= TierMilitaryEndgame)
                {
                    bool isWeapon = attr.itemType == ItemType.RangedWeapon;
                    int otherCap = singleIsland ? 3 : 1;
                    float wepProb = singleIsland ? 0.055f : 0.018f;
                    float otherProb = singleIsland ? 0.08f : 0.025f;
                    if (isWeapon)
                    {
                        if (_merchantRestockTier3Weapons < 1 && UnityEngine.Random.value < wepProb)
                        {
                            _merchantRestockTier3Weapons++;
                            _freshSmugglePtrs.Add(result.Pointer);
                            try { result.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        }
                        else
                        {
                            needReplace = true;
                            targetTier = TierCommercialPolice;
                        }
                    }
                    else
                    {
                        if (_merchantRestockTier3Others < otherCap && UnityEngine.Random.value < otherProb)
                        {
                            _merchantRestockTier3Others++;
                            _freshSmugglePtrs.Add(result.Pointer);
                            try { result.SetProperty(PROP_BM_SMUGGLE, "1"); } catch { }
                        }
                        else
                        {
                            needReplace = true;
                            targetTier = TierCommercialPolice;
                        }
                    }
                }
            }
            else if (itemTier > ctx.Tier)
            {
                needReplace = true;
            }
            else if (ctx.IsMilitaryArmory && _militaryJunkIds.Contains(id))
            {
                if (ctx.IsAirdropBox)
                {
                    ItemData eliteRepl = RollExactTierItem(im, attr.itemType, TierMilitaryEndgame, preferMilitary: true, isHazmatZone: ctx.IsHazmatZone, flatterRarity: true)
                                      ?? RollExactTierItem(im, ItemType.RangedWeapon, TierMilitaryEndgame, preferMilitary: true, isHazmatZone: ctx.IsHazmatZone, flatterRarity: true);
                    if (eliteRepl != null)
                    {
                        result = eliteRepl;
                        return;
                    }
                }
                needReplace = true;
                forceMilitary = true;
            }
            else if (ctx.IsAirdropBox && attr.itemType == ItemType.RangedWeapon && itemTier < TierMilitaryEndgame)
            {
                bool singleIsland = IsSingleIslandSurvivalMode();
                int upgradedTier = 0;
                if (singleIsland)
                {
                    if (itemTier <= TierCivilian)
                        upgradedTier = UnityEngine.Random.value < 0.85f ? TierMilitaryEndgame : TierCommercialPolice;
                    else if (UnityEngine.Random.value < 0.65f)
                        upgradedTier = TierMilitaryEndgame;
                }
                else
                {
                    if (itemTier <= TierCivilian)
                    {
                        if (UnityEngine.Random.value < 0.65f)
                            upgradedTier = UnityEngine.Random.value < 0.55f ? TierMilitaryEndgame : TierCommercialPolice;
                    }
                    else if (UnityEngine.Random.value < 0.35f)
                    {
                        upgradedTier = TierMilitaryEndgame;
                    }
                }

                if (upgradedTier >= TierCommercialPolice)
                {
                    var upgraded = RollExactTierItem(
                        im,
                        ItemType.RangedWeapon,
                        upgradedTier,
                        preferMilitary: true,
                        isHazmatZone: ctx.IsHazmatZone,
                        flatterRarity: upgradedTier >= TierMilitaryEndgame);
                    if (upgraded != null)
                    {
                        result = upgraded;
                        return;
                    }
                }
            }
            else if (_hazmatArmorIds.Contains(id) && !ctx.IsHazmatZone && UnityEngine.Random.value < 0.85f)
            {
                needReplace = true;
                targetTier = ctx.Tier;
            }
            else if (!ctx.IsAirdropBox && ctx.Tier >= TierMilitaryEndgame && itemTier == TierMilitaryEndgame &&
                     (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.Clothing ||
                      attr.itemType == ItemType.FaceMask || attr.itemType == ItemType.Backpack))
            {
                // 灾变/单岛模式或稀少物资设置 (<0.99) 豁免三阶降级；常规沙盒从原先 55% 降级放宽至仅 20% 降级（保留率 80%）
                bool scarceLoot = false;
                try { scarceLoot = GameConfigs.GetLootRarityFloat() < 0.99f; } catch { }
                if (!IsSingleIslandSurvivalMode() && !scarceLoot && UnityEngine.Random.value > 0.80f)
                {
                    needReplace = true;
                    targetTier = TierCommercialPolice;
                }
            }

            if (!needReplace) return;

            var replacement = RollReplacement(im, attr.itemType, targetTier, forceMilitary, ctx.IsHazmatZone);
            if (replacement != null)
            {
                result = replacement;
            }
        }

        internal static void OnAfterCalculateItemWeight(ItemAttr attr, ItemType itemType, bool gunPossessionFlag, ref float result)
        {
            if (ZedArsenalPlugin.CfgEnableZoneLootTiering == null || !ZedArsenalPlugin.CfgEnableZoneLootTiering.Value)
                return;
            if (!gunPossessionFlag || result <= 0f || itemType != ItemType.RangedWeapon || attr == null)
                return;
            if (_contextStack.Count == 0)
                return;

            var ctx = _contextStack.Peek();
            if (!ctx.IsMilitaryArmory && !ctx.IsAirdropBox)
                return;

            try
            {
                var mcd = GameController.instance?.gameData?.mapConfigData;
                if (mcd == null || mcd.gunPossession != 2) return;

                var rw = attr.TryCast<ItemAttr_RangedWeapon>();
                if (rw == null) return;
                if (rw.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine &&
                    rw.gunActionType != ItemAttr_RangedWeapon.ActionType.BoltAction &&
                    (int)rw.gunActionType != 3)
                {
                    // 军事基地与空投箱内，抵消原版"猎枪为主(gunPossession==2)"对现代弹匣枪的 1/8 权重误伤
                    result *= 8.0f;
                }
            }
            catch { }
        }

        private static ItemData RollExactTierItem(ItemManager im, ItemType itemType, int exactTier, bool preferMilitary, bool isHazmatZone, bool flatterRarity = false)
        {
            EnsureTierSetsAndCache(im);
            if (_exactTierCandidateCache != null &&
                _exactTierCandidateCache.TryGetValue((itemType, exactTier), out var exactPool) &&
                exactPool != null && exactPool.Count > 0)
            {
                ItemAttr chosen = WeightedPick(exactPool, preferMilitary, isHazmatZone, flatterRarity);
                if (chosen != null) return CreateAttrLootData(im, chosen, rollWeaponAffix: true);
            }
            return RollReplacement(im, itemType, exactTier, preferMilitary, isHazmatZone);
        }

        private static ItemData RollReplacement(ItemManager im, ItemType itemType, int maxTier, bool preferMilitary, bool isHazmatZone)
        {
            EnsureTierSetsAndCache(im);
            List<ItemAttr> pool = null;

            for (int t = maxTier; t >= TierCivilian; t--)
            {
                if (_tierCandidateCache.TryGetValue((itemType, t), out var cand) && cand.Count > 0)
                {
                    pool = cand;
                    break;
                }
            }

            if ((pool == null || pool.Count == 0) && itemType != ItemType.Material)
            {
                _tierCandidateCache.TryGetValue((ItemType.Material, TierCivilian), out pool);
            }
            if (pool == null || pool.Count == 0) return null;

            ItemAttr chosen = WeightedPick(pool, preferMilitary, isHazmatZone);
            return CreateAttrLootData(im, chosen, rollWeaponAffix: true);
        }

        private static ItemAttr WeightedPick(List<ItemAttr> pool, bool preferMilitary, bool isHazmatZone, bool flatterRarity = false)
        {
            float totalWeight = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                totalWeight += ComputeCandidateWeight(pool[i], preferMilitary, isHazmatZone, flatterRarity);
            }
            if (totalWeight <= 0f) return pool[UnityEngine.Random.Range(0, pool.Count)];

            float roll = UnityEngine.Random.value * totalWeight;
            float acc = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                acc += ComputeCandidateWeight(pool[i], preferMilitary, isHazmatZone, flatterRarity);
                if (roll <= acc) return pool[i];
            }
            return pool[pool.Count - 1];
        }

        private static float ComputeCandidateWeight(ItemAttr attr, bool preferMilitary, bool isHazmatZone, bool flatterRarity = false)
        {
            if (attr == null) return 0f;
            if (preferMilitary && _militaryJunkIds.Contains(attr.itemId)) return 0.01f;
            if (_hazmatArmorIds.Contains(attr.itemId) && !isHazmatZone) return 0.12f;

            // ZED ZONE 引擎中 itemRarity 越高越稀有（M82A1 = 0.982, 5.45 弹药 = 0.52），因此反比映射为权重
            float inv = Mathf.Clamp(1f - attr.itemRarity, 0.002f, 1f);
            float exp = flatterRarity ? 0.72f : 1.35f;
            return Mathf.Pow(inv, exp);
        }

        private static void EnsureTierSetsAndCache(ItemManager im)
        {
            int curSig = (Phase2PilotContent.IdGunIndGaussRail * 31) ^
                         (Phase2PilotContent.IdGunHk416 * 17) ^
                         (Phase2PilotContent.IdGunQbz191 * 19) ^
                         (Phase2PilotContent.IdGunNtw20 * 23) ^
                         (Phase2PilotContent.IdGunIndPlasmaPlx9 * 29) ^
                         Phase2PilotContent.IdPartThermalNvg ^
                         (ArsenalArmorSystem.IdVestJpcBase * 13);
            int itemCount = im.itemAttrDic != null ? im.itemAttrDic.Count : 0;
            if (_tierCandidateCache != null && _cachedItemCount == itemCount && _lastBuiltRuntimeSig == curSig)
            {
                return;
            }

            _cachedItemCount = itemCount;
            _lastBuiltRuntimeSig = curSig;
            RebuildStaticIdSets();

            _tierCandidateCache = new Dictionary<(ItemType, int), List<ItemAttr>>();
            if (im.itemAttrDic == null) return;

            var byTypeAndExactTier = new Dictionary<(ItemType, int), List<ItemAttr>>();
            foreach (var entry in im.itemAttrDic)
            {
                var attr = entry.Value;
                if (attr == null || attr.itemId < 0 || attr.hiddenItem) continue;
                if (!attr.generateItemInRoom && !attr.generateItemInField && attr.generateItemInCoastFloat <= 0f) continue;
                if (Phase2PilotContent.IsCrossoverItemId(attr.itemId)) continue;

                int tier = ClassifyItemTier(attr.itemId, attr);
                var key = (attr.itemType, tier);
                if (!byTypeAndExactTier.TryGetValue(key, out var list))
                {
                    list = new List<ItemAttr>();
                    byTypeAndExactTier[key] = list;
                }
                list.Add(attr);
            }

            _exactTierCandidateCache = byTypeAndExactTier;

            foreach (ItemType it in Enum.GetValues(typeof(ItemType)))
            {
                for (int maxT = 1; maxT <= 3; maxT++)
                {
                    var merged = new List<ItemAttr>();
                    for (int t = 1; t <= maxT; t++)
                    {
                        if (byTypeAndExactTier.TryGetValue((it, t), out var exact))
                        {
                            merged.AddRange(exact);
                        }
                    }
                    if (merged.Count > 0)
                    {
                        _tierCandidateCache[(it, maxT)] = merged;
                    }
                }
            }
        }

        private static int ClassifyItemTier(int id, ItemAttr attr)
        {
            if (Phase2PilotContent.IsCrossoverItemId(id)) return 99;
            if (_tier3Ids.Contains(id)) return TierMilitaryEndgame;
            if (_tier2Ids.Contains(id)) return TierCommercialPolice;

            if (attr != null)
            {
                if (attr.itemType == ItemType.RangedWeapon && attr.itemRarity >= 0.955f)
                    return TierMilitaryEndgame;
                if (attr.itemType == ItemType.RangedWeapon && attr.itemRarity >= 0.88f)
                    return TierCommercialPolice;
                if (attr.itemType == ItemType.GunPart && attr.itemRarity >= 0.72f)
                    return TierMilitaryEndgame;
            }
            return TierCivilian;
        }

        private static void RebuildStaticIdSets()
        {
            _tier2Ids.Clear();
            _tier3Ids.Clear();
            _merchantStrategicBanIds.Clear();
            _merchantApexSniperOrLmgPriceIds.Clear();
            _merchantEliteOpticOrArmorPriceIds.Clear();
            _militaryJunkIds.Clear();

            // Tier 3 军规/末日级重火力、重甲、夜视、外骨骼与特种配件
            int[] vanillaTier3 =
            {
                // 军用制式/特种/重型武器
                404, 415, 420, 421, 432, 433, 434, 445, 446, 465, 466, 467, 468, 480, 481, 482, 483, 485, 487, 488, 489, 499,
                1080, 1092,
                // 重型防弹衣/外骨骼/军盔/夜视仪/白隼系列/高容背包/炮塔/手炮零件
                10040, 10240, 10500, 10910, 10940, 10950,
                1617, 1618, 1625, 1076, 1077, 1083, 1084, 1085, 1086,
                514, 96, 613, 620, 906, 961, 962, 963,
                // 高级配件、大弹鼓、反器材/榴弹弹药
                807, 809, 818, 827, 840, 841, 850, 871, 875, 876, 880, 881,
                740, 741, 752, 770,
                106, 120, 122, 123
            };
            for (int i = 0; i < vanillaTier3.Length; i++) _tier3Ids.Add(vanillaTier3[i]);

            int[] customTier3 =
            {
                Phase2PilotContent.IdGunHk416, Phase2PilotContent.IdGunScarH, Phase2PilotContent.IdGunAn94,
                Phase2PilotContent.IdGunP90, Phase2PilotContent.IdGunAa12, Phase2PilotContent.IdGunSvd,
                Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunPkm, Phase2PilotContent.IdGunM240b,
                Phase2PilotContent.IdGunM82a1,
                Phase2PilotContent.IdGunQbz191, Phase2PilotContent.IdGunRpg7, Phase2PilotContent.IdGunNtw20,
                Phase2PilotContent.IdPartHoloG33, Phase2PilotContent.IdPartSniper12x, Phase2PilotContent.IdPartThermalNvg,
                Phase2PilotContent.IdPartPeq15Laser, Phase2PilotContent.IdPartBrake50Heavy, Phase2PilotContent.IdPartSuppHeavyWrap,
                Phase2PilotContent.IdPartSuppSocomRc2, Phase2PilotContent.IdPartSuppSalvo12, Phase2PilotContent.IdPartSuppDtk4Zenit,
                Phase2PilotContent.IdPartGripRk1Zenit, Phase2PilotContent.IdPartLightPerst4Green, Phase2PilotContent.IdPartBipodHeavy,
                Phase2PilotContent.IdPartStockPrs, Phase2PilotContent.IdPartStockUbrHeavy, Phase2PilotContent.IdPartStockSkeletonTi,
                Phase2PilotContent.IdPartOpticVudu1_10x, Phase2PilotContent.IdPartUbM203Gl, Phase2PilotContent.IdPartUbMasterkey,
                Phase2PilotContent.IdMagP90_50, Phase2PilotContent.IdMagAa12_20, Phase2PilotContent.IdMagAwm_5,
                Phase2PilotContent.IdMagPkm_100, Phase2PilotContent.IdMagM240b_100, Phase2PilotContent.IdMagM82_10,
                Phase2PilotContent.IdMagQbz191_30, Phase2PilotContent.IdMagNtw20_3,
                Phase2PilotContent.IdAmmo57x28, Phase2PilotContent.IdAmmoPg7vRocket, Phase2PilotContent.IdAmmo20x82mm
            };
            for (int i = 0; i < customTier3.Length; i++)
            {
                if (Phase2PilotContent.IsValidModRuntimeId(customTier3[i])) _tier3Ids.Add(customTier3[i]);
            }
            var armorT3 = new List<int>(16);
            ArsenalArmorSystem.CollectLootIdsByTier(3, armorT3);
            for (int i = 0; i < armorT3.Count; i++) _tier3Ids.Add(armorT3[i]);

            _hazmatArmorIds.Clear();
            _hazmatArmorIds.Add(10910);
            _hazmatArmorIds.Add(10940);
            if (ArsenalArmorSystem.IdMaskGp7 > 10000) _hazmatArmorIds.Add(ArsenalArmorSystem.IdMaskGp7);
            if (ArsenalArmorSystem.IdMaskM50 > 10000) _hazmatArmorIds.Add(ArsenalArmorSystem.IdMaskM50);
            if (ArsenalArmorSystem.IdPlateLeadRad > 10000) _hazmatArmorIds.Add(ArsenalArmorSystem.IdPlateLeadRad);

            // Tier 2 枪店/警局/安保室/病院/保险箱（商业及警用枪械与轻型护甲）
            int[] vanillaTier2 =
            {
                400, 401, 402, 403, 408, 414, 417, 422, 423, 424, 430, 440, 464,
                46, 10020, 10030, 10100, 10110, 10120, 10140, 10800, 10900, 10920, 10930, 1302, 1506, 1614, 513, 520, 600, 612,
                800, 801, 802, 803, 804, 805, 806, 808, 810, 811, 813, 814, 815, 816, 817, 819, 820, 821, 822, 823, 824, 825, 826, 855, 856, 870,
                700, 701, 702, 703, 704, 722, 723, 750, 751, 760,
                102, 104, 105
            };
            for (int i = 0; i < vanillaTier2.Length; i++) _tier2Ids.Add(vanillaTier2[i]);

            int[] customTier2 =
            {
                Phase2PilotContent.IdGunSks, Phase2PilotContent.IdGunBenelliM4, Phase2PilotContent.IdGunVector45,
                Phase2PilotContent.IdGunDeagle50, Phase2PilotContent.IdGunFiveseven,
                Phase2PilotContent.IdGunKsg12, Phase2PilotContent.IdGunUmp45,
                Phase2PilotContent.IdPartRmrMicro, Phase2PilotContent.IdPartOpticOkp7Reflex, Phase2PilotContent.IdPartLpvo1_6x,
                Phase2PilotContent.IdPartOpticAcog4x, Phase2PilotContent.IdPartOpticPso1_4x, Phase2PilotContent.IdPartCompTactical,
                Phase2PilotContent.IdPartMuzzleNoveskeKx3, Phase2PilotContent.IdPartSuppOspreySmg, Phase2PilotContent.IdPartGripVertical,
                Phase2PilotContent.IdPartGripAngled, Phase2PilotContent.IdPartLightX300Laser, Phase2PilotContent.IdPartStockCtrFde,
                Phase2PilotContent.IdPartStockPt1Zenit, Phase2PilotContent.IdPartOpticRangefinderDot,
                Phase2PilotContent.IdPartMuzzleFullChoke, Phase2PilotContent.IdPartMuzzle3ProngFlash,
                Phase2PilotContent.IdPartStockMcxFold, Phase2PilotContent.IdPartUbM9Bayonet,
                Phase2PilotContent.IdMagVector33, Phase2PilotContent.IdMagScar20, Phase2PilotContent.IdMagSvd10,
                Phase2PilotContent.IdMagAn94_30, Phase2PilotContent.IdMagHk416_30,
                Phase2PilotContent.IdMagDeagle_7, Phase2PilotContent.IdMagFiveseven_20, Phase2PilotContent.IdMagUmp45_25,
                Phase2PilotContent.IdAmmo762x51, Phase2PilotContent.IdAmmo762x54r, Phase2PilotContent.IdAmmo545x39,
                Phase2PilotContent.IdAmmo50Ae, Phase2PilotContent.IdAmmo58x42
            };
            for (int i = 0; i < customTier2.Length; i++)
            {
                if (Phase2PilotContent.IsValidModRuntimeId(customTier2[i])) _tier2Ids.Add(customTier2[i]);
            }
            var armorT2 = new List<int>(16);
            ArsenalArmorSystem.CollectLootIdsByTier(2, armorT2);
            for (int i = 0; i < armorT2.Count; i++) _tier2Ids.Add(armorT2[i]);

            // 高级军械箱内需要清退的民用/原始/气动杂物
            int[] junk =
            {
                407, 410, 411, 412, 447, 450, 451, 455, 456, 457, 458, 459, 461, 469,
                470, 471, 472, 473, 474, 475, 476, 477, 486, 490, 491, 492, 493, 494, 495, 496, 497, 498,
                103, 110, 111, 112, 706, 707, 708, 709, 710, 711
            };
            for (int i = 0; i < junk.Length; i++) _militaryJunkIds.Add(junk[i]);

            // 商人绝对禁售名单：.50 BMG 反器材重狙、弹链通用重机枪、连发重榴弹、未来重武、动力外骨骼与重型防化/重甲（仅能深入禁区搜刮）
            int[] merchantBan =
            {
                421, 445, 465, 466, 467, 468, 480, 481, 482, 483, 487, 488, 499,
                1080, 1083, 1084, 1085, 1086, 1092, 1625, 10040, 10910, 10940, 10950,
                96, 106, 122, 123, 613, 741, 770
            };
            for (int i = 0; i < merchantBan.Length; i++) _merchantStrategicBanIds.Add(merchantBan[i]);
            int[] customBan =
            {
                Phase2PilotContent.IdGunM82a1, Phase2PilotContent.IdGunPkm, Phase2PilotContent.IdGunM240b,
                Phase2PilotContent.IdGunRpg7, Phase2PilotContent.IdGunNtw20,
                Phase2PilotContent.IdMagM82_10, Phase2PilotContent.IdMagPkm_100, Phase2PilotContent.IdMagM240b_100,
                Phase2PilotContent.IdMagNtw20_3,
                Phase2PilotContent.IdAmmoPg7vRocket, Phase2PilotContent.IdAmmo20x82mm
            };
            for (int i = 0; i < customBan.Length; i++)
            {
                if (Phase2PilotContent.IsValidModRuntimeId(customBan[i])) _merchantStrategicBanIds.Add(customBan[i]);
            }
            ArsenalArmorSystem.CollectMerchantBanIds(_merchantStrategicBanIds);

            // 极低概率走私精锐狙击/机枪/精密军备黑市底价分类
            int[] apexPriceIds =
            {
                433, Phase2PilotContent.IdGunAwm, Phase2PilotContent.IdGunSvd, Phase2PilotContent.IdGunScarH,
                Phase2PilotContent.IdGunQbz191
            };
            for (int i = 0; i < apexPriceIds.Length; i++)
            {
                if (apexPriceIds[i] >= 0) _merchantApexSniperOrLmgPriceIds.Add(apexPriceIds[i]);
            }
            int[] eliteGearIds =
            {
                818, 876, 881, 1076, 1077, 1617, 1618, 10240, 514,
                Phase2PilotContent.IdPartThermalNvg, Phase2PilotContent.IdPartSniper12x,
                Phase2PilotContent.IdPartSuppHeavyWrap, Phase2PilotContent.IdPartSuppDtk4Zenit,
                Phase2PilotContent.IdPartOpticVudu1_10x, Phase2PilotContent.IdPartUbM203Gl
            };
            for (int i = 0; i < eliteGearIds.Length; i++)
            {
                if (eliteGearIds[i] >= 0) _merchantEliteOpticOrArmorPriceIds.Add(eliteGearIds[i]);
            }
            ArsenalArmorSystem.CollectEliteMerchantPriceIds(_merchantEliteOpticOrArmorPriceIds);
        }
    }
}
