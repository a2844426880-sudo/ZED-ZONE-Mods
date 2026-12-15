using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    /// <summary>
    /// Handles spawning real HumanCharacterController elite soldiers, dynamic vanilla + ZedArsenal
    /// equipment/weapon/attachment generation, and battle-worn corpse loot cleanup on death.
    /// Zero hard dependency on ZedArsenal.dll!
    /// </summary>
    internal static class NemesisFactionAndGear
    {
        private const string PROP_ZA_UB_ID = "za_ub_id";
        private const string PROP_ZA_UB_SHOTS = "za_ub_shots";
        private const string PROP_ZA_UB_LIGHT = "za_ub_light";
        private const GunPartType SlotUnderbarrel = (GunPartType)4;

        private struct WeaponSpec
        {
            public string ArsenalGunGuid;
            public string ArsenalMagGuid;
            public string ArsenalAmmoGuid;
            public int FallbackVanillaGunId;
            public int FallbackVanillaMagId;
            public int FallbackVanillaAmmoId;
            public bool TubeFed;
            public string[] OpticGuids;
            public int[] FallbackOpticIds;
            public string[] BarrelGuids;
            public int[] FallbackBarrelIds;
            public string[] StockGuids;
            public int[] FallbackStockIds;
            public string[] UnderbarrelGuids;
        }

        internal static bool SpawnEliteHuman(
            NemesisEnemyDef def,
            Vector2 clearPos,
            SByte zLevel,
            float hpScale,
            float dmgScale,
            NemesisSquadInstance squad,
            out HumanCharacterController human,
            out NemesisHumanUnit unit)
        {
            human = null;
            unit = null;
            if (def == null || !def.IsHuman) return false;

            var igc = InGameController.instance;
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (igc == null || gc == null || im == null) return false;

            try
            {
                var cd = CharacterData.InitBasicHumanCharacterData();
                if (cd == null) return false;

                cd.characterId = "ZN_" + Guid.NewGuid().ToString("N");
                cd.characterName = NemesisCatalog.HostNamePrefix + def.Id;
                cd.characterAttrId = 200; // Looter base MonsterAttr for valid threat evaluation
                cd.camp = NemesisCatalog.GetCampId(def.Faction);
                cd.saveFlag = false;
                cd.agentInitFlag = true; // Prevent GOAPAgent_Survivor.InitAgent from overwriting our loadout
                cd.zLevel = zLevel;
                cd.characterPosition = clearPos;
                cd.appearanceSeed = UnityEngine.Random.Range(1, 999999);
                cd.gender = (def.Kind == NemesisKind.MercMedic && UnityEngine.Random.value < 0.65f) ? 1 : (UnityEngine.Random.value < 0.18f ? 1 : 0);
                cd.faceIndex = UnityEngine.Random.Range(0, 6);
                cd.hairIndex = UnityEngine.Random.Range(0, 8);
                cd.skinIntensity = UnityEngine.Random.Range(0.25f, 0.78f);

                if (cd.inventoryData != null && cd.inventoryData.itemList != null)
                {
                    cd.inventoryData.itemList.Clear();
                    cd.inventoryData.SetOccupyDataDirty();
                }

                try { cd.bodypartsData?.OnCharacterGenerated(); } catch { }
                PrePopulateArmorAndContainers(cd, im, def);
                try { cd.RefreshInventorySize(); } catch { }
                try { cd.RefreshStatus(); } catch { }

                var npcData = new GOAPNPCData();
                npcData.npcGUID = NemesisCatalog.NpcGuidPrefix + Guid.NewGuid().ToString("N");
                npcData.characterData = cd;
                npcData.isBandit = (def.Faction == NemesisFaction.MadDogRaiders);
                npcData.isWanderer = true;
                npcData.npcSavedFlag = false;
                npcData.playfab_combatAggression = 1.0f;
                npcData.npcPosition = clearPos;
                npcData.npcStayPosition = new Vector3(clearPos.x, clearPos.y, zLevel);
                npcData.zLevel = zLevel;
                float scaledHp = Mathf.Max(140f, Mathf.Round(def.BaseHp * Mathf.Clamp(hpScale, 0.15f, 5.0f)));
                npcData.health = scaledHp;
                npcData.stamina = 100f;

                if (cd.characterStatusData != null)
                {
                    cd.characterStatusData.maxhp = scaledHp;
                    cd.characterStatusData.hp = scaledHp;
                }

                // Prefer native Bandit/Looter prefab (monsterId 200 -> GOAPAgent_Looter) wired BEFORE Start()
                // so GOAPAgent.InitAgent() receives non-null npcData and initializes RangeAttack/Reload goals cleanly.
                GameObject looterPrefab = null;
                try
                {
                    var mm = MonsterManager.instance;
                    if (mm != null) looterPrefab = mm.GetMonsterPrefabByMonsterID(200);
                }
                catch { }

                if (looterPrefab != null)
                {
                    Transform parent = gc.characterParent;
                    GameObject go = parent != null
                        ? UnityEngine.Object.Instantiate(looterPrefab, new Vector3(clearPos.x, clearPos.y, 0f), Quaternion.identity, parent)
                        : UnityEngine.Object.Instantiate(looterPrefab, new Vector3(clearPos.x, clearPos.y, 0f), Quaternion.identity);
                    if (go != null)
                    {
                        human = go.GetComponent<HumanCharacterController>();
                        if (human != null)
                        {
                            human.characterData = cd;
                            human.isPlayer = false;
                            human.standVz = gc.playerCharacter != null ? gc.playerCharacter.standVz : (int)zLevel;
                            try { human.ResumeRuntimeAnimation(); } catch { }

                            var preAgent = go.GetComponent<GOAPAgent>();
                            if (preAgent != null)
                            {
                                npcData.agentCache = preAgent;
                                preAgent.npcData = npcData;
                            }
                            try { GOAPNPCManager.instance?.RegisterNPC(npcData.npcGUID, preAgent); } catch { }
                        }
                        else
                        {
                            UnityEngine.Object.Destroy(go);
                        }
                    }
                }

                if (human == null)
                {
                    NemesisPatches.SuppressVanillaNpcBlockOnSpawn = true;
                    try
                    {
                        human = igc.CreateHumanNPC(npcData);
                    }
                    finally
                    {
                        NemesisPatches.SuppressVanillaNpcBlockOnSpawn = false;
                    }
                    if (human == null) return false;
                    var fbAgent = human.GetComponent<GOAPAgent>();
                    if (fbAgent != null)
                    {
                        npcData.agentCache = fbAgent;
                        fbAgent.npcData = npcData;
                    }
                }

                human.isPlayer = false;
                human.transform.position = new Vector3(clearPos.x, clearPos.y, 0f);
                if (gc.playerCharacter != null)
                {
                    human.standVz = gc.playerCharacter.standVz;
                }
                human.hideOutsideSightFlag = false;
                human.HideOutsideSightFlag = false;

                human.maxHP = scaledHp;
                human.difficultyFullHP = scaledHp;
                human.hp = scaledHp;
                human.defaultMoveSpeed = def.MoveSpeed;

                float vScale = def.VisualScale;
                if (ZedNemesisPlugin.CfgGlobalVisualScale != null)
                {
                    vScale *= Mathf.Clamp(ZedNemesisPlugin.CfgGlobalVisualScale.Value, 0.75f, 1.50f);
                }
                if (Mathf.Abs(vScale - 1.0f) > 0.01f)
                {
                    human.transform.localScale = new Vector3(vScale, vScale, 1f);
                }

                // Disable friendly talk interaction if present
                try
                {
                    var inter = human.GetComponent<InteractableNPC>();
                    if (inter != null) inter.enabled = false;
                }
                catch { }

                // Configure native GOAPAgent and bind NemesisHumanUnit BEFORE resuming GOAP
                // so the very first AI tick already enforces faction diplomacy rules.
                var agent = human.GetComponent<GOAPAgent>();
                if (agent != null)
                {
                    agent.defaultSightRange = Mathf.Max(22f, def.SightRange);
                    agent.defailtSightAngle = 165f;
                    try { agent.PauseGOAP(); } catch { }
                    EquipWeaponsAndTacticalKit(human, agent, im, def);
                }
                else
                {
                    EquipWeaponsAndTacticalKit(human, null, im, def);
                }

                NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
                NemesisHumanVisuals.RegisterHostRole(human, def.Id);
                NemesisHumanVisuals.PushClothRole(def.Id);
                try
                {
                    try { human.RefreshAllEquippedItemVisuals(); } catch { }
                }
                finally
                {
                    NemesisHumanVisuals.PopClothRole();
                }
                try { human.RefreshEquipmentGains(); } catch { }
                bool spawnHolstered = (def.Faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(null));
                if (spawnHolstered)
                {
                    try { human.HolsterWeapon(true, false); } catch { }
                }
                else
                {
                    human.holsterWeapon = false;
                    human.hosterRangedWeapon = false;
                    try { human.PullOutWeapon(); } catch { }
                    try { human.FinishEquipWeaponDraw(); } catch { }
                }

                NemesisHumanUnit.SanitizeNpcLights(human);

                unit = human.gameObject.GetComponent<NemesisHumanUnit>() ?? human.gameObject.AddComponent<NemesisHumanUnit>();
                unit.Bind(human, agent, def, hpScale, dmgScale, squad);
                if (agent != null)
                {
                    try { agent.ResumeGOAP(); } catch { }
                }
                NemesisHumanVisuals.ApplyAllVisualOverrides(human, def.Id);
                return true;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] SpawnEliteHuman failed: " + ex);
                if (human != null && human.gameObject != null)
                {
                    try { UnityEngine.Object.Destroy(human.gameObject); } catch { }
                }
                human = null;
                unit = null;
                return false;
            }
        }

        private static void PrePopulateArmorAndContainers(CharacterData cd, ItemManager im, NemesisEnemyDef def)
        {
            if (cd == null || im == null || def == null) return;
            var eq = cd.characterEquipmentData;
            if (eq == null)
            {
                eq = new CharacterEquipmentData();
                cd.characterEquipmentData = eq;
            }

            int[] clothPool;
            int[] headDecoPool;
            int[] maskPool;
            int[] cloakPool;
            int[] bagPool;
            bool equipExo = false;

            switch (def.Faction)
            {
                case NemesisFaction.IronOrder:
                    clothPool = (def.Kind == NemesisKind.IronJuggernaut || def.Kind == NemesisKind.IronShieldTrooper || def.Kind == NemesisKind.IronCommanderBoss)
                        ? new[] { 10950, 10240 }
                        : new[] { 10240, 10110, 10950 };
                    equipExo = (def.Kind == NemesisKind.IronCommanderBoss);
                    headDecoPool = new[] { 1617, 1618 };
                    maskPool = new[] { 1302 };
                    cloakPool = def.Kind == NemesisKind.IronSniper ? new[] { 1501, 1502 } : new[] { 1501 };
                    bagPool = new[] { 513, 514 };
                    break;

                case NemesisFaction.ObsidianMercs:
                    clothPool = def.Kind == NemesisKind.MercMedic
                        ? new[] { 10800, 10030 }
                        : new[] { 10800, 10100, 10030 };
                    headDecoPool = new[] { 1625, 1617, 1618 };
                    maskPool = new[] { 1302, 1301 };
                    cloakPool = new[] { 1502, 1501 };
                    bagPool = new[] { 513, 512 };
                    break;

                case NemesisFaction.MadDogRaiders:
                default:
                    clothPool = def.Kind == NemesisKind.RaiderWelder
                        ? new[] { 10920, 10930 }
                        : (def.Kind == NemesisKind.RaiderBreacher ? new[] { 10640, 10050, 10060 } : new[] { 10050, 10070, 10600 });
                    headDecoPool = def.Kind == NemesisKind.RaiderWelder
                        ? new[] { 1615 }
                        : new[] { 1615, 1608 };
                    maskPool = new[] { 1300, 1301 };
                    cloakPool = new[] { 1504, 1503 };
                    bagPool = new[] { 511, 512, 502 };
                    break;
            }

            int pickedClothBase = clothPool[UnityEngine.Random.Range(0, clothPool.Length)];
            var singleBaseArr = new Il2CppStructArray<int>(new[] { pickedClothBase });

            if (eq.torseItemList == null) eq.torseItemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            if (eq.legItemList == null) eq.legItemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            eq.torseItemList.Clear();
            eq.legItemList.Clear();

            var hat = SafeMakeClothingPiece(singleBaseArr, 0);
            var torso = SafeMakeClothingPiece(singleBaseArr, 1);
            var leg = SafeMakeClothingPiece(singleBaseArr, 2);
            var foot = SafeMakeClothingPiece(singleBaseArr, 3);

            if (hat != null) eq.hatItemData = hat;
            if (torso != null)
            {
                eq.torseItemData = torso;
                eq.torseItemList.Add(torso);
            }
            if (leg != null)
            {
                eq.legItemData = leg;
                eq.legItemList.Add(leg);
            }
            if (foot != null) eq.feetItemData = foot;

            if (equipExo)
            {
                var exoArr = new Il2CppStructArray<int>(new[] { 10040 });
                var exoTorso = SafeMakeClothingPiece(exoArr, 1);
                if (exoTorso != null)
                {
                    eq.exoskeletonItemData = exoTorso;
                }
            }

            if (headDecoPool.Length > 0)
            {
                var deco = CreateFullItem(im, headDecoPool[UnityEngine.Random.Range(0, headDecoPool.Length)], 1f);
                if (deco != null) eq.headDecorationItemData = deco;
            }
            if (maskPool.Length > 0)
            {
                var mask = CreateFullItem(im, maskPool[UnityEngine.Random.Range(0, maskPool.Length)], 1f);
                if (mask != null) eq.faceMaskItemData = mask;
            }
            bool shouldEquipCloak = def.Kind == NemesisKind.IronCommando
                || def.Kind == NemesisKind.IronSniper
                || def.Kind == NemesisKind.IronCommanderBoss
                || def.Faction == NemesisFaction.ObsidianMercs
                || def.Kind == NemesisKind.RaiderBreacher
                || def.Kind == NemesisKind.RaiderMarksman;
            if (cloakPool.Length > 0 && shouldEquipCloak)
            {
                var cloak = CreateFullItem(im, cloakPool[UnityEngine.Random.Range(0, cloakPool.Length)], 1f);
                if (cloak != null) eq.cloakItemData = cloak;
            }
            if (bagPool.Length > 0)
            {
                var bag = CreateFullItem(im, bagPool[UnityEngine.Random.Range(0, bagPool.Length)], 1f);
                if (bag != null)
                {
                    EnsureBagInventory(bag, im);
                    eq.backpackItemData = bag;
                }
            }
        }

        private static ItemData SafeMakeClothingPiece(Il2CppStructArray<int> baseIdArr, int slotIdx)
        {
            try
            {
                var item = CharacterData.RandomWornCloth(baseIdArr, slotIdx);
                if (item != null)
                {
                    item.durability = 100f;
                    item.itemNumberFloat = 1f;
                }
                return item;
            }
            catch { return null; }
        }

        internal static void EnsureBagInventoryPublic(ItemData bag, ItemManager im)
        {
            EnsureBagInventory(bag, im);
        }

        internal static ItemData BuildMilitaryDisplayWeapon(ItemManager im, bool highTier, out int magId, out int ammoId)
        {
            magId = -1;
            ammoId = -1;
            if (im == null) return null;
            var roles = highTier
                ? new[] { NemesisKind.IronCommanderBoss, NemesisKind.IronSniper, NemesisKind.IronJuggernaut, NemesisKind.IronCommando }
                : new[] { NemesisKind.IronCommando, NemesisKind.IronGrenadier, NemesisKind.IronShieldTrooper, NemesisKind.IronEmpEng };
            var chosen = roles[UnityEngine.Random.Range(0, roles.Length)];
            var spec = PickWeaponSpecForRole(chosen);
            return BuildEquippedFirearm(im, spec, out magId, out ammoId);
        }

        internal static ItemData CreateMilitaryClothingPiece(int baseId, int slotIdx)
        {
            try
            {
                var arr = new Il2CppStructArray<int>(new[] { baseId });
                return SafeMakeClothingPiece(arr, slotIdx);
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureBagInventory(ItemData bag, ItemManager im)
        {
            if (bag == null || im == null) return;
            try
            {
                var bpAttr = im.FindItemAttrById(bag.itemId)?.TryCast<ItemAttr_Backpack>();
                if (bag.inventoryData == null) bag.inventoryData = new InventoryData();
                var inv = bag.inventoryData;
                if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                if (inv.itemFeatureLimit == null) inv.itemFeatureLimit = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                if (inv.inventorySizeX <= 0 || inv.inventorySizeY <= 0)
                {
                    inv.inventorySizeX = (bpAttr != null && bpAttr.inventorySize.x > 0) ? bpAttr.inventorySize.x : 8;
                    inv.inventorySizeY = (bpAttr != null && bpAttr.inventorySize.y > 0) ? bpAttr.inventorySize.y : 8;
                }
                inv.disableStack = false;
                inv.isLocked = false;
                inv.SetOccupyDataDirty();
            }
            catch { }
        }

        private static void EquipWeaponsAndTacticalKit(HumanCharacterController human, GOAPAgent agent, ItemManager im, NemesisEnemyDef def)
        {
            if (human == null || im == null || def == null) return;

            var spec = PickWeaponSpecForRole(def.Kind);
            int magId = -1;
            int ammoId = -1;
            ItemData primaryGun = BuildEquippedFirearm(im, spec, out magId, out ammoId);

            // Sidearm or Melee in Slot 1!
            int meleeOrSidearmId = -1;
            if (def.Kind == NemesisKind.RaiderWelder)
            {
                meleeOrSidearmId = 324; // Maintenance hammer / fire axe 312
                if (im.FindItemAttrById(meleeOrSidearmId) == null) meleeOrSidearmId = 312;
            }
            else if (def.Kind == NemesisKind.IronSniper || def.Kind == NemesisKind.MercMarksman || def.Kind == NemesisKind.IronJuggernaut || def.Kind == NemesisKind.IronShieldTrooper || def.Kind == NemesisKind.IronCommanderBoss)
            {
                // Sidearm automatic pistol / Glock 18 / Combat Master
                int[] sidearms = { 414, 413, 405 };
                meleeOrSidearmId = sidearms[UnityEngine.Random.Range(0, sidearms.Length)];
            }
            else
            {
                // Tactical knife / machete / axe
                int[] blades = { 316, 309, 312 };
                meleeOrSidearmId = blades[UnityEngine.Random.Range(0, blades.Length)];
            }

            if (def.Kind == NemesisKind.RaiderWelder)
            {
                // Slot 0 = melee sledgehammer, Slot 1 = tactical shotgun
                var hammer = CreateFullItem(im, meleeOrSidearmId, 1f);
                if (hammer != null)
                {
                    human.EquipWeaponSlot(hammer, 0);
                }
                if (primaryGun != null)
                {
                    human.EquipWeaponSlot(primaryGun, 1);
                }
                if (hammer != null)
                {
                    human.EquipMeleeWeapon(hammer, false);
                    human.EquipWeapon_WeaponSlot(0);
                }
                else if (primaryGun != null)
                {
                    human.EquipRangedWeapon(primaryGun, false);
                    human.EquipWeapon_WeaponSlot(1);
                }
            }
            else
            {
                if (primaryGun != null)
                {
                    human.EquipWeaponSlot(primaryGun, 0);
                    human.EquipRangedWeapon(primaryGun, false);
                    human.EquipWeapon_WeaponSlot(0);
                }
                if (meleeOrSidearmId >= 0)
                {
                    var sec = CreateFullItem(im, meleeOrSidearmId, 1f);
                    if (sec != null)
                    {
                        var secRw = im.FindItemAttrById(sec.itemId)?.TryCast<ItemAttr_RangedWeapon>();
                        if (secRw != null && secRw.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine && secRw.defaultMagazineId > 0)
                        {
                            var sm = BuildFullMagazine(im, secRw.defaultMagazineId);
                            if (sm != null)
                            {
                                ItemManager.EnsureRangedWeaponProperties(sec);
                                ItemAttr_RangedWeapon.SwapMagazineIntoWeapon(sec, sm);
                            }
                        }
                        human.EquipWeaponSlot(sec, 1);
                        if (secRw != null && (meleeOrSidearmId == 414 || meleeOrSidearmId == 413 || meleeOrSidearmId == 405))
                        {
                            TryInstallModPart(im, sec, secRw, GunPartType.Aimer, new[] { "xiyue.arsenal.part.rmr_micro" }, new[] { 810, 819 });
                            TryInstallModPart(im, sec, secRw, GunPartType.Barrel, new[] { "xiyue.arsenal.part.supp_osprey_smg" }, new[] { 803, 804 });
                            TryInstallUnderbarrelProperty(im, sec, secRw, new[] { "xiyue.arsenal.part.light_x300_laser" });
                        }
                    }
                }
            }

            // Place spare magazines + ammo + healing + tactical throwables into backpack/inventory
            var cd = human.characterData;
            var bagInv = (cd != null && cd.characterEquipmentData != null && cd.characterEquipmentData.backpackItemData != null)
                ? cd.characterEquipmentData.backpackItemData.inventoryData
                : null;
            var bodyInv = cd != null ? cd.inventoryData : null;

            if (magId > 0)
            {
                for (int m = 0; m < 2; m++)
                {
                    var spareMag = BuildFullMagazine(im, magId);
                    if (spareMag != null) AddToPreferInv(bagInv, bodyInv, spareMag);
                }
            }
            if (ammoId >= 0)
            {
                var ammoAttr = im.FindItemAttrById(ammoId);
                if (ammoAttr != null)
                {
                    int stack = Mathf.Min(Mathf.Max(6, ammoAttr.stackNumber > 1 ? ammoAttr.stackNumber / 2 : 12), 24);
                    var ammoItem = CreateFullItem(im, ammoId, stack);
                    if (ammoItem != null) AddToPreferInv(bagInv, bodyInv, ammoItem);
                }
            }

            // Medical items
            int healCount = def.Kind == NemesisKind.MercMedic ? 3 : 2;
            for (int h = 0; h < healCount; h++)
            {
                AddToPreferInv(bagInv, bodyInv, CreateFullItem(im, h == 0 ? 221 : 220, 1f));
            }

            // Throwable slot (Grenade 600, Molotov 601, Flashbang 612, Healing Smoke 620)
            int throwId = 600;
            if (def.Kind == NemesisKind.MercMedic) throwId = 620;
            else if (def.Faction == NemesisFaction.MadDogRaiders) throwId = UnityEngine.Random.value < 0.65f ? 601 : 600;
            else if (def.Kind == NemesisKind.MercAssaulter) throwId = 612;

            var throwItem = CreateFullItem(im, throwId, 1f);
            if (throwItem != null)
            {
                try { human.EquipThrowable(throwItem); }
                catch { AddToPreferInv(bagInv, bodyInv, throwItem); }
            }

            // Extra loot drops stored in backpack for corpse looting
            if (def.LootTable != null)
            {
                for (int i = 0; i < def.LootTable.Length; i++)
                {
                    var entry = def.LootTable[i];
                    if (UnityEngine.Random.value > entry.Probability * 0.55f) continue;
                    int lid = NemesisCatalog.ResolveLootItemId(entry, im);
                    if (lid < 0) continue; // Iron Law 1: Wood = 0, only < 0 invalid
                    int cnt = UnityEngine.Random.Range(entry.MinCount, entry.MaxCount + 1);
                    var li = CreateFullItem(im, lid, cnt);
                    if (li != null) AddToPreferInv(bagInv, bodyInv, li);
                }
            }

            if (agent != null)
            {
                try { agent.UpdateCurrentWeaponLoadedState(); } catch { }
            }

            NemesisHumanUnit.SanitizeNpcLights(human);
        }

        /// <summary>
        /// Re-applies Nemesis stats, camp, equipped weapon visuals, and ammo after HumanCharacterController.Start()/Init()/InitCoroutine()
        /// finishes on early frames (which otherwise resets characterStatusData.maxhp/hp back to vanilla 100 and holsters guns).
        /// </summary>
        internal static void EnsurePostStartLoadoutAndStats(
            HumanCharacterController human,
            GOAPAgent agent,
            NemesisEnemyDef def,
            float hpScale,
            bool tookCombatDamage)
        {
            if (human == null || def == null || human.deadFlag) return;
            var cd = human.characterData;
            if (cd != null)
            {
                cd.camp = NemesisCatalog.GetCampId(def.Faction);
                cd.saveFlag = false;
                cd.agentInitFlag = true;
            }

            float scaledHp = Mathf.Max(140f, Mathf.Round(def.BaseHp * Mathf.Clamp(hpScale, 0.15f, 5.0f)));
            if (cd != null && cd.characterStatusData != null)
            {
                cd.characterStatusData.maxhp = scaledHp;
            }
            human.maxHP = scaledHp;
            human.difficultyFullHP = scaledHp;

            if (!tookCombatDamage)
            {
                if (cd != null && cd.characterStatusData != null)
                {
                    cd.characterStatusData.hp = scaledHp;
                }
                human.hp = scaledHp;
                human.defaultMoveSpeed = def.MoveSpeed;
            }

            if (def.Kind != NemesisKind.RaiderWelder && human.rangedWeapon == null)
            {
                try { human.LoadEquipments(false); } catch { }
            }

            bool holdFireHolstered = NemesisHumanUnit.TryGet(human, out var hu) && hu.ShouldStayHolstered();
            if (holdFireHolstered)
            {
                if (!human.holsterWeapon && !human.hosterRangedWeapon)
                {
                    try { human.HolsterWeapon(true, false); } catch { }
                }
            }
            else if (human.holsterWeapon || human.hosterRangedWeapon)
            {
                human.holsterWeapon = false;
                human.hosterRangedWeapon = false;
                try { human.PullOutWeapon(); } catch { }
                try { human.FinishEquipWeaponDraw(); } catch { }
            }

            if (human.rangedWeapon != null && human.rangedWeapon.weaponData != null)
            {
                int loaded = 0;
                try { loaded = BasicRangedWeapon.GetLoadedAmmo(human.rangedWeapon.weaponData); } catch { }
                if (loaded <= 0)
                {
                    RefillWeaponMagazine(human, human.rangedWeapon);
                }
            }

            if (agent != null)
            {
                try { agent.UpdateCurrentWeaponLoadedState(); } catch { }
            }

            NemesisHumanUnit.SanitizeNpcLights(human);
        }

        internal static void RefillWeaponMagazine(HumanCharacterController human, BasicRangedWeapon rw)
        {
            if (rw == null || rw.weaponData == null) return;
            var im = ItemManager.instance;
            if (im == null) return;

            try
            {
                var rwAttr = im.FindItemAttrById(rw.weaponData.itemId)?.TryCast<ItemAttr_RangedWeapon>();
                if (rwAttr == null) return;

                bool usesMag = rwAttr.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine && rwAttr.defaultMagazineId > 0;
                if (usesMag)
                {
                    var mag = BuildFullMagazine(im, rwAttr.defaultMagazineId);
                    if (mag != null)
                    {
                        ItemManager.EnsureRangedWeaponProperties(rw.weaponData);
                        ItemAttr_RangedWeapon.SwapMagazineIntoWeapon(rw.weaponData, mag);
                    }
                }
                else if (rwAttr.ammoId > 0)
                {
                    int loadCount = Mathf.Clamp(rwAttr.magazineSize > 0 ? rwAttr.magazineSize : 10, 1, 20);
                    var loose = CreateFullItem(im, rwAttr.ammoId, loadCount);
                    if (loose != null)
                    {
                        var list = new Il2CppSystem.Collections.Generic.List<ItemData>();
                        list.Add(loose);
                        ItemAttr_RangedWeapon.LoadLooseAmmoIntoWeapon(rw.weaponData, list, null, 0);
                    }
                }

                if (rw.isMalfunction)
                {
                    try { BasicRangedWeapon.CoolDownOnMalfunctionCleared(rw.weaponData); } catch { }
                }
                rw.isReloading = false;
                rw._isReloading = false;
                try { human?.GetComponent<GOAPAgent>()?.UpdateCurrentWeaponLoadedState(); } catch { }
            }
            catch { }
        }

        private static bool AddToPreferInv(InventoryData bag, InventoryData fallback, ItemData item)
        {
            if (item == null) return false;
            try
            {
                if (bag != null && bag.TryAddItem(item, false, true)) return true;
            }
            catch { }
            try
            {
                if (fallback != null && fallback.TryAddItem(item, false, true)) return true;
            }
            catch { }
            return false;
        }

        private static WeaponSpec PickWeaponSpecForRole(NemesisKind kind)
        {
            switch (kind)
            {
                case NemesisKind.IronCommando:
                    return UnityEngine.Random.value < 0.5f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.hk416",
                            ArsenalMagGuid = "xiyue.arsenal.mag.hk416_30",
                            FallbackVanillaGunId = 403, // AR-15
                            FallbackVanillaMagId = 703,
                            FallbackVanillaAmmoId = 102,
                            OpticGuids = new[] { "xiyue.arsenal.part.holo_g33", "xiyue.arsenal.part.lpvo_1_6x", "xiyue.arsenal.part.optic_acog_4x" },
                            FallbackOpticIds = new[] { 813, 815 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_socom_rc2", "xiyue.arsenal.part.comp_tactical", "xiyue.arsenal.part.supp_dtk4_zenit" },
                            FallbackBarrelIds = new[] { 807, 808 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_ctr_fde", "xiyue.arsenal.part.stock_ubr_heavy" },
                            FallbackStockIds = new[] { 823, 824 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_vertical", "xiyue.arsenal.part.grip_angled", "xiyue.arsenal.part.light_x300_laser" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.scar_h",
                            ArsenalMagGuid = "xiyue.arsenal.mag.scarh20",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x51",
                            FallbackVanillaGunId = 420, // Tavor SAR
                            FallbackVanillaMagId = 703,
                            FallbackVanillaAmmoId = 102,
                            OpticGuids = new[] { "xiyue.arsenal.part.lpvo_1_6x", "xiyue.arsenal.part.optic_acog_4x", "xiyue.arsenal.part.holo_g33" },
                            FallbackOpticIds = new[] { 814, 816 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_dtk4_zenit", "xiyue.arsenal.part.brake_50_heavy", "xiyue.arsenal.part.supp_socom_rc2" },
                            FallbackBarrelIds = new[] { 840, 807 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_prs", "xiyue.arsenal.part.stock_ubr_heavy" },
                            FallbackStockIds = new[] { 824, 826 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_angled", "xiyue.arsenal.part.bipod_heavy", "xiyue.arsenal.part.light_x300_laser" },
                        };

                case NemesisKind.IronSniper:
                    return UnityEngine.Random.value < 0.62f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.m82a1",
                            ArsenalMagGuid = "xiyue.arsenal.mag.m82_10",
                            FallbackVanillaGunId = 445, // GM6 Lynx .50 BMG (muzzle & stock locked)
                            FallbackVanillaMagId = 770,
                            FallbackVanillaAmmoId = 106,
                            OpticGuids = new[] { "xiyue.arsenal.part.sniper_12x", "xiyue.arsenal.part.thermal_nvg" },
                            FallbackOpticIds = new[] { 818, 817 },
                            BarrelGuids = null,
                            FallbackBarrelIds = null,
                            StockGuids = null,
                            FallbackStockIds = null,
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.bipod_heavy" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.awm",
                            ArsenalMagGuid = "xiyue.arsenal.mag.awm_5",
                            FallbackVanillaGunId = 440, // Ruger .300 Mag
                            FallbackVanillaMagId = 760,
                            FallbackVanillaAmmoId = 105,
                            OpticGuids = new[] { "xiyue.arsenal.part.sniper_12x", "xiyue.arsenal.part.lpvo_1_6x", "xiyue.arsenal.part.thermal_nvg" },
                            FallbackOpticIds = new[] { 818, 817 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_heavy_wrap", "xiyue.arsenal.part.brake_50_heavy" },
                            FallbackBarrelIds = new[] { 850 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_prs" },
                            FallbackStockIds = new[] { 824 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.bipod_heavy" },
                        };

                case NemesisKind.IronEmpEng:
                    return new WeaponSpec
                    {
                        ArsenalGunGuid = "xiyue.arsenal.gun.p90",
                        ArsenalMagGuid = "xiyue.arsenal.mag.p90_50",
                        ArsenalAmmoGuid = "xiyue.arsenal.ammo.57x28",
                        FallbackVanillaGunId = 402, // MP5-K (bullpup P90 & integral grip MP5-K lock underbarrel/stock)
                        FallbackVanillaMagId = 700,
                        FallbackVanillaAmmoId = 101,
                        OpticGuids = new[] { "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.peq15_laser", "xiyue.arsenal.part.holo_g33" },
                        FallbackOpticIds = new[] { 810, 811 },
                        BarrelGuids = new[] { "xiyue.arsenal.part.supp_osprey_smg", "xiyue.arsenal.part.comp_tactical" },
                        FallbackBarrelIds = new[] { 803, 804 },
                        StockGuids = null,
                        FallbackStockIds = null,
                        UnderbarrelGuids = null,
                    };

                case NemesisKind.IronJuggernaut:
                    return UnityEngine.Random.value < 0.55f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.m240b",
                            ArsenalMagGuid = "xiyue.arsenal.mag.m240b_100",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x51",
                            FallbackVanillaGunId = 421, // M249 (integral folding bipod & locked barrel)
                            FallbackVanillaMagId = 741,
                            FallbackVanillaAmmoId = 102,
                            OpticGuids = new[] { "xiyue.arsenal.part.optic_acog_4x", "xiyue.arsenal.part.holo_g33", "xiyue.arsenal.part.lpvo_1_6x" },
                            FallbackOpticIds = new[] { 813, 815 },
                            BarrelGuids = null,
                            FallbackBarrelIds = null,
                            StockGuids = new[] { "xiyue.arsenal.part.stock_ubr_heavy" },
                            FallbackStockIds = new[] { 824 },
                            UnderbarrelGuids = null,
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.pkm",
                            ArsenalMagGuid = "xiyue.arsenal.mag.pkm_100",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x54r",
                            FallbackVanillaGunId = 433, // RPK (integral folding bipod)
                            FallbackVanillaMagId = 752,
                            FallbackVanillaAmmoId = 104,
                            OpticGuids = new[] { "xiyue.arsenal.part.optic_okp7_reflex", "xiyue.arsenal.part.optic_pso1_4x", "xiyue.arsenal.part.optic_acog_4x" },
                            FallbackOpticIds = new[] { 813, 814 },
                            BarrelGuids = null,
                            FallbackBarrelIds = new[] { 841 },
                            StockGuids = null,
                            FallbackStockIds = null,
                            UnderbarrelGuids = null,
                        };

                case NemesisKind.IronShieldTrooper:
                    return UnityEngine.Random.value < 0.55f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.vector45",
                            ArsenalMagGuid = "xiyue.arsenal.mag.vector33",
                            FallbackVanillaGunId = 401, // Vector 9mm
                            FallbackVanillaMagId = 700,
                            FallbackVanillaAmmoId = 101,
                            OpticGuids = new[] { "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.peq15_laser" },
                            FallbackOpticIds = new[] { 810, 811 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_osprey_smg", "xiyue.arsenal.part.comp_tactical" },
                            FallbackBarrelIds = new[] { 803, 855 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_skeleton_ti" },
                            FallbackStockIds = new[] { 822 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.light_x300_laser" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.p90",
                            ArsenalMagGuid = "xiyue.arsenal.mag.p90_50",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.57x28",
                            FallbackVanillaGunId = 402, // MP5-K
                            FallbackVanillaMagId = 700,
                            FallbackVanillaAmmoId = 101,
                            OpticGuids = new[] { "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.peq15_laser" },
                            FallbackOpticIds = new[] { 810, 811 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_osprey_smg", "xiyue.arsenal.part.comp_tactical" },
                            FallbackBarrelIds = new[] { 803, 804 },
                            StockGuids = null,
                            FallbackStockIds = null,
                            UnderbarrelGuids = null,
                        };

                case NemesisKind.IronGrenadier:
                    return UnityEngine.Random.value < 0.55f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.scar_h",
                            ArsenalMagGuid = "xiyue.arsenal.mag.scarh20",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x51",
                            FallbackVanillaGunId = 420, // Tavor
                            FallbackVanillaMagId = 703,
                            FallbackVanillaAmmoId = 102,
                            OpticGuids = new[] { "xiyue.arsenal.part.holo_g33", "xiyue.arsenal.part.optic_acog_4x" },
                            FallbackOpticIds = new[] { 813, 815 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.comp_tactical", "xiyue.arsenal.part.supp_socom_rc2" },
                            FallbackBarrelIds = new[] { 807, 808 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_ctr_fde", "xiyue.arsenal.part.stock_ubr_heavy" },
                            FallbackStockIds = new[] { 823, 824 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_vertical" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.hk416",
                            ArsenalMagGuid = "xiyue.arsenal.mag.hk416_30",
                            FallbackVanillaGunId = 403, // AR-15
                            FallbackVanillaMagId = 703,
                            FallbackVanillaAmmoId = 102,
                            OpticGuids = new[] { "xiyue.arsenal.part.holo_g33", "xiyue.arsenal.part.optic_acog_4x" },
                            FallbackOpticIds = new[] { 813, 815 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.comp_tactical", "xiyue.arsenal.part.supp_socom_rc2" },
                            FallbackBarrelIds = new[] { 807, 808 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_ctr_fde" },
                            FallbackStockIds = new[] { 823 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_vertical" },
                        };

                case NemesisKind.IronCommanderBoss:
                    return new WeaponSpec
                    {
                        ArsenalGunGuid = "xiyue.arsenal.ind.gun_minigun_vulcan",
                        ArsenalMagGuid = "xiyue.arsenal.ind.mag_vulcan_300",
                        ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x51",
                        FallbackVanillaGunId = 421, // M249 heavy belt-fed fallback if ZedArsenal is absent
                        FallbackVanillaMagId = 741,
                        FallbackVanillaAmmoId = 102,
                        OpticGuids = null,
                        FallbackOpticIds = null,
                        BarrelGuids = null,
                        FallbackBarrelIds = null,
                        StockGuids = null,
                        FallbackStockIds = null,
                        UnderbarrelGuids = null,
                    };

                case NemesisKind.MercAssaulter:
                    return UnityEngine.Random.value < 0.55f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.an94",
                            ArsenalMagGuid = "xiyue.arsenal.mag.an94_30",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.545x39",
                            FallbackVanillaGunId = 432, // MK47
                            FallbackVanillaMagId = 750,
                            FallbackVanillaAmmoId = 104,
                            OpticGuids = new[] { "xiyue.arsenal.part.optic_okp7_reflex", "xiyue.arsenal.part.optic_pso1_4x", "xiyue.arsenal.part.holo_g33" },
                            FallbackOpticIds = new[] { 811, 815 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_dtk4_zenit", "xiyue.arsenal.part.supp_socom_rc2" },
                            FallbackBarrelIds = new[] { 840, 807 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_pt1_zenit", "xiyue.arsenal.part.stock_ctr_fde" },
                            FallbackStockIds = new[] { 825, 823 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_rk1_zenit", "xiyue.arsenal.part.light_perst4_green" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.vector45",
                            ArsenalMagGuid = "xiyue.arsenal.mag.vector33",
                            FallbackVanillaGunId = 401, // Vector 9mm (has clean underbarrel rail)
                            FallbackVanillaMagId = 700,
                            FallbackVanillaAmmoId = 101,
                            OpticGuids = new[] { "xiyue.arsenal.part.holo_g33", "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.peq15_laser" },
                            FallbackOpticIds = new[] { 811, 810 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_osprey_smg", "xiyue.arsenal.part.comp_tactical" },
                            FallbackBarrelIds = new[] { 855, 803 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_skeleton_ti", "xiyue.arsenal.part.stock_ctr_fde" },
                            FallbackStockIds = new[] { 822, 823 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_vertical", "xiyue.arsenal.part.grip_angled", "xiyue.arsenal.part.light_x300_laser" },
                        };

                case NemesisKind.MercMarksman:
                    return new WeaponSpec
                    {
                        ArsenalGunGuid = "xiyue.arsenal.gun.svd",
                        ArsenalMagGuid = "xiyue.arsenal.mag.svd10",
                        ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x54r",
                        FallbackVanillaGunId = 415, // VSS
                        FallbackVanillaMagId = 750,
                        FallbackVanillaAmmoId = 104,
                        OpticGuids = new[] { "xiyue.arsenal.part.optic_pso1_4x", "xiyue.arsenal.part.thermal_nvg", "xiyue.arsenal.part.lpvo_1_6x" },
                        FallbackOpticIds = new[] { 816, 817 },
                        BarrelGuids = new[] { "xiyue.arsenal.part.supp_dtk4_zenit", "xiyue.arsenal.part.supp_heavy_wrap" },
                        FallbackBarrelIds = new[] { 841 },
                        StockGuids = new[] { "xiyue.arsenal.part.stock_pt1_zenit" },
                        FallbackStockIds = new[] { 825 },
                        UnderbarrelGuids = new[] { "xiyue.arsenal.part.bipod_heavy", "xiyue.arsenal.part.light_perst4_green" },
                    };

                case NemesisKind.MercMedic:
                    return new WeaponSpec
                    {
                        ArsenalGunGuid = "xiyue.arsenal.gun.benelli_m4",
                        TubeFed = true,
                        FallbackVanillaGunId = 400, // M870 Tactical (has underbarrel rail)
                        FallbackVanillaAmmoId = 100,
                        OpticGuids = new[] { "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.optic_okp7_reflex", "xiyue.arsenal.part.holo_g33" },
                        FallbackOpticIds = new[] { 810, 811 },
                        BarrelGuids = new[] { "xiyue.arsenal.part.supp_salvo12" },
                        FallbackBarrelIds = new[] { 802, 801 },
                        StockGuids = new[] { "xiyue.arsenal.part.stock_ctr_fde", "xiyue.arsenal.part.stock_ubr_heavy" },
                        FallbackStockIds = new[] { 823, 828 },
                        UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_angled", "xiyue.arsenal.part.light_x300_laser" },
                    };

                case NemesisKind.RaiderWelder:
                case NemesisKind.RaiderBreacher:
                    return new WeaponSpec
                    {
                        ArsenalGunGuid = "xiyue.arsenal.gun.aa12",
                        ArsenalMagGuid = "xiyue.arsenal.mag.aa12_20",
                        FallbackVanillaGunId = 464, // Striker (drum/locked stock & underbarrel)
                        TubeFed = false,
                        FallbackVanillaAmmoId = 100,
                        OpticGuids = new[] { "xiyue.arsenal.part.peq15_laser", "xiyue.arsenal.part.rmr_micro", "xiyue.arsenal.part.optic_okp7_reflex" },
                        FallbackOpticIds = new[] { 870, 810 },
                        BarrelGuids = new[] { "xiyue.arsenal.part.supp_salvo12" },
                        FallbackBarrelIds = new[] { 800, 801 },
                        StockGuids = null,
                        FallbackStockIds = null,
                        UnderbarrelGuids = null,
                    };

                case NemesisKind.RaiderMarksman:
                default:
                    return UnityEngine.Random.value < 0.65f
                        ? new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.sks",
                            TubeFed = true,
                            FallbackVanillaGunId = 430, // AK47
                            FallbackVanillaMagId = 750,
                            FallbackVanillaAmmoId = 104,
                            OpticGuids = new[] { "xiyue.arsenal.part.optic_pso1_4x", "xiyue.arsenal.part.optic_okp7_reflex", "xiyue.arsenal.part.lpvo_1_6x" },
                            FallbackOpticIds = new[] { 814, 810 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.comp_tactical", "xiyue.arsenal.part.supp_dtk4_zenit" },
                            FallbackBarrelIds = new[] { 833, 840 },
                            StockGuids = new[] { "xiyue.arsenal.part.stock_pt1_zenit" },
                            FallbackStockIds = new[] { 825 },
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.grip_rk1_zenit" },
                        }
                        : new WeaponSpec
                        {
                            ArsenalGunGuid = "xiyue.arsenal.gun.mosin",
                            ArsenalAmmoGuid = "xiyue.arsenal.ammo.762x54r",
                            TubeFed = true,
                            FallbackVanillaGunId = 441, // Winchester 70
                            FallbackVanillaAmmoId = 104,
                            OpticGuids = new[] { "xiyue.arsenal.part.optic_pso1_4x", "xiyue.arsenal.part.lpvo_1_6x", "xiyue.arsenal.part.sniper_12x" },
                            FallbackOpticIds = new[] { 817, 814 },
                            BarrelGuids = new[] { "xiyue.arsenal.part.supp_heavy_wrap" },
                            FallbackBarrelIds = new[] { 832 },
                            StockGuids = null,
                            FallbackStockIds = null,
                            UnderbarrelGuids = new[] { "xiyue.arsenal.part.bipod_heavy" },
                        };
            }
        }

        private static ItemData BuildEquippedFirearm(ItemManager im, WeaponSpec spec, out int resolvedMagId, out int resolvedAmmoId)
        {
            resolvedMagId = -1;
            resolvedAmmoId = -1;

            int gunId = NemesisCatalog.ResolveRuntimeIdByGuid(spec.ArsenalGunGuid, im);
            bool usingArsenalGun = gunId >= 0;
            if (!usingArsenalGun) gunId = spec.FallbackVanillaGunId;

            var gunAttr = im.FindItemAttrById(gunId);
            var rw = gunAttr != null ? gunAttr.TryCast<ItemAttr_RangedWeapon>() : null;
            if (rw == null) return null;

            var gun = CreateFullItem(im, gunId, 1f);
            if (gun == null) return null;
            ItemManager.EnsureRangedWeaponProperties(gun);

            resolvedAmmoId = rw.ammoId;
            if (resolvedAmmoId < 0)
            {
                resolvedAmmoId = usingArsenalGun && !string.IsNullOrEmpty(spec.ArsenalAmmoGuid)
                    ? NemesisCatalog.ResolveRuntimeIdByGuid(spec.ArsenalAmmoGuid, im)
                    : spec.FallbackVanillaAmmoId;
            }

            bool usesMag = !spec.TubeFed && rw.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine;
            if (usesMag)
            {
                if (usingArsenalGun && !string.IsNullOrEmpty(spec.ArsenalMagGuid))
                {
                    resolvedMagId = NemesisCatalog.ResolveRuntimeIdByGuid(spec.ArsenalMagGuid, im);
                }
                if (resolvedMagId <= 0)
                {
                    resolvedMagId = rw.defaultMagazineId > 0
                        ? rw.defaultMagazineId
                        : (spec.FallbackVanillaMagId > 0 ? spec.FallbackVanillaMagId : -1);
                }
            }
            else
            {
                resolvedMagId = -1;
            }

            if (resolvedMagId > 0 && usesMag)
            {
                var fullMag = BuildFullMagazine(im, resolvedMagId);
                if (fullMag != null)
                {
                    try { ItemAttr_RangedWeapon.SwapMagazineIntoWeapon(gun, fullMag); } catch { }
                }
            }
            else if (resolvedAmmoId > 0)
            {
                int loadCount = Mathf.Clamp(rw.magazineSize > 0 ? rw.magazineSize : 8, 1, 16);
                var loose = CreateFullItem(im, resolvedAmmoId, loadCount);
                if (loose != null)
                {
                    try
                    {
                        var list = new Il2CppSystem.Collections.Generic.List<ItemData>();
                        list.Add(loose);
                        ItemAttr_RangedWeapon.LoadLooseAmmoIntoWeapon(gun, list, null, 0);
                    }
                    catch { }
                }
            }

            // Attach tactical gun parts (Aimer, Barrel, Gunstock) checking weapon modifiability and caliber fit
            TryInstallModPart(im, gun, rw, GunPartType.Aimer, spec.OpticGuids, spec.FallbackOpticIds);
            TryInstallModPart(im, gun, rw, GunPartType.Barrel, spec.BarrelGuids, spec.FallbackBarrelIds);
            TryInstallModPart(im, gun, rw, GunPartType.Gunstock, spec.StockGuids, spec.FallbackStockIds);
            TryInstallUnderbarrelProperty(im, gun, rw, spec.UnderbarrelGuids);

            return gun;
        }

        private static bool CanInstallPartOnWeapon(ItemAttr_GunPart gp, ItemAttr_RangedWeapon rw, GunPartType slot)
        {
            if (gp == null || rw == null) return false;
            if (gp.gunPartType != slot) return false;

            bool slotOpen = false;
            try { slotOpen = rw.IsSlotModifiable(slot); }
            catch { slotOpen = false; }
            if (!slotOpen) return false;

            bool compat = false;
            try { compat = gp.IsAmmoCompatible(rw); }
            catch { compat = false; }
            return compat;
        }

        private static void TryInstallModPart(
            ItemManager im,
            ItemData gun,
            ItemAttr_RangedWeapon rw,
            GunPartType slot,
            string[] arsenalGuids,
            int[] fallbackVanillaIds)
        {
            if (im == null || gun == null || rw == null) return;
            bool slotOpen = false;
            try { slotOpen = rw.IsSlotModifiable(slot); }
            catch { slotOpen = false; }
            if (!slotOpen) return;

            int chosenPartId = -1;
            if (arsenalGuids != null)
            {
                for (int i = 0; i < arsenalGuids.Length; i++)
                {
                    int pid = NemesisCatalog.ResolveRuntimeIdByGuid(arsenalGuids[i], im);
                    if (pid < 0) continue;
                    var gp = im.FindItemAttrById(pid)?.TryCast<ItemAttr_GunPart>();
                    if (CanInstallPartOnWeapon(gp, rw, slot))
                    {
                        chosenPartId = pid;
                        break;
                    }
                }
            }
            if (chosenPartId < 0 && fallbackVanillaIds != null)
            {
                for (int i = 0; i < fallbackVanillaIds.Length; i++)
                {
                    int pid = fallbackVanillaIds[i];
                    if (pid < 0) continue;
                    var gp = im.FindItemAttrById(pid)?.TryCast<ItemAttr_GunPart>();
                    if (CanInstallPartOnWeapon(gp, rw, slot))
                    {
                        chosenPartId = pid;
                        break;
                    }
                }
            }

            if (chosenPartId < 0) return;

            var gpAttr = im.FindItemAttrById(chosenPartId)?.TryCast<ItemAttr_GunPart>();
            float dur = (gpAttr != null && gpAttr.firingDurability > 0f) ? gpAttr.firingDurability : 0f;

            try
            {
                // 直接按原生 ChangeGunPart 协议写入 gun.properties，严禁调用原版 ChangeGunPart（其内部会调用 ReturnEquippedGunPart 把 NPC 原枪随机配件塞进本地玩家背包）
                ItemManager.EnsureRangedWeaponProperties(gun);
                var props = gun.properties;
                if (props == null || props.Length < 14)
                {
                    var expanded = new Il2CppStructArray<float>(14);
                    if (props != null)
                    {
                        for (int i = 0; i < props.Length; i++) expanded[i] = props[i];
                    }
                    props = expanded;
                    gun.properties = props;
                }

                if (slot == GunPartType.Barrel)
                {
                    props[8] = chosenPartId;
                    props[9] = dur;
                }
                else if (slot == GunPartType.Aimer)
                {
                    props[10] = chosenPartId;
                    props[11] = dur;
                }
                else if (slot == GunPartType.Gunstock)
                {
                    props[12] = chosenPartId;
                    props[13] = dur;
                }
            }
            catch { }
        }

        private static void TryInstallUnderbarrelProperty(
            ItemManager im,
            ItemData gun,
            ItemAttr_RangedWeapon rw,
            string[] underbarrelGuids)
        {
            if (im == null || gun == null || rw == null || underbarrelGuids == null) return;
            bool ubOpen = false;
            try { ubOpen = rw.IsSlotModifiable(SlotUnderbarrel); }
            catch { ubOpen = false; }
            if (!ubOpen) return;

            for (int i = 0; i < underbarrelGuids.Length; i++)
            {
                int pid = NemesisCatalog.ResolveRuntimeIdByGuid(underbarrelGuids[i], im);
                if (pid < 0) continue;
                var gp = im.FindItemAttrById(pid)?.TryCast<ItemAttr_GunPart>();
                if (!CanInstallPartOnWeapon(gp, rw, SlotUnderbarrel)) continue;
                float shots = gp.firingDurability > 1f ? gp.firingDurability : 2000f;
                try
                {
                    gun.SetProperty(PROP_ZA_UB_ID, pid.ToString());
                    gun.SetProperty(PROP_ZA_UB_SHOTS, Mathf.RoundToInt(shots * 0.65f).ToString());
                    gun.SetProperty(PROP_ZA_UB_LIGHT, "0");
                }
                catch { }
                return;
            }
        }

        internal static ItemData BuildFullMagazine(ItemManager im, int magId)
        {
            if (im == null || magId <= 0) return null;
            var magAttr = im.FindItemAttrById(magId)?.TryCast<ItemAttr_Magazine>();
            if (magAttr == null) return null;
            var mag = CreateFullItem(im, magId, 1f);
            if (mag == null || magAttr.magazineSize <= 0) return mag;

            var orig = mag.properties;
            var next = new Il2CppStructArray<float>(Math.Max(1, orig != null ? orig.Length : 1));
            if (orig != null)
            {
                for (int i = 0; i < orig.Length; i++) next[i] = orig[i];
            }
            next[0] = magAttr.magazineSize;
            mag.properties = next;
            return mag;
        }

        internal static ItemData CreateFullItem(ItemManager im, int itemId, float count)
        {
            if (im == null || itemId < 0) return null;
            var attr = im.FindItemAttrById(itemId);
            if (attr == null) return null;

            var item = im.GetRandomDataByAttr(attr, false, false);
            if (item == null) return null;

            float maxDur = InventoryData.MAX_ITEM_DURABILITY > 1f ? InventoryData.MAX_ITEM_DURABILITY : 100f;
            item.durability = maxDur;

            if (attr.stackNumber > 1)
            {
                item.itemNumberFloat = Mathf.Clamp(count, 1f, attr.stackNumber);
            }
            else if (item.itemNumberFloat <= 0f)
            {
                item.itemNumberFloat = 1f;
            }
            return item;
        }

        /// <summary>
        /// Populates an Iron Order base vault/munitions crate with ZedArsenal gear when installed,
        /// seamlessly falling back to top-tier vanilla firearms/ammo/parts when ZedArsenal is absent.
        /// </summary>
        internal static void PopulateCitadelVaultCrate(InventoryData inv, ItemManager im, bool isCommanderHq)
        {
            if (inv == null || im == null) return;
            try
            {
                if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                inv.itemList.Clear();

                var gunChoices = isCommanderHq
                    ? new[] { NemesisKind.IronCommanderBoss, NemesisKind.IronSniper, NemesisKind.IronJuggernaut }
                    : new[] { NemesisKind.IronCommando, NemesisKind.IronGrenadier, NemesisKind.IronShieldTrooper };
                var chosenRole = gunChoices[UnityEngine.Random.Range(0, gunChoices.Length)];
                var wSpec = PickWeaponSpecForRole(chosenRole);
                var crateGun = BuildEquippedFirearm(im, wSpec, out int magId, out int ammoId);
                if (crateGun != null)
                {
                    inv.TryAddItem(crateGun, false, true);
                }
                if (magId >= 0)
                {
                    int magCount = isCommanderHq ? 2 : 1;
                    for (int m = 0; m < magCount; m++)
                    {
                        var extraMag = BuildFullMagazine(im, magId);
                        if (extraMag != null) inv.TryAddItem(extraMag, false, true);
                    }
                }
                if (ammoId >= 0)
                {
                    var extraAmmo = CreateFullItem(im, ammoId, isCommanderHq ? 24 : 14);
                    if (extraAmmo != null) inv.TryAddItem(extraAmmo, false, true);
                }

                // Armor / Optics / Medical / Grenades (Arsenal -> Vanilla dual-track)
                var bonusSpecs = isCommanderHq
                    ? new[]
                    {
                        new LootEntrySpec(817, 0.90f, 1, 1, "xiyue.arsenal.part.thermal_nvg"),
                        new LootEntrySpec(818, 0.70f, 1, 1, "xiyue.arsenal.part.sniper_12x"),
                        new LootEntrySpec(221, 1.00f, 2, 3),
                        new LootEntrySpec(600, 0.95f, 2, 4),
                        new LootEntrySpec(59, 1.00f, 4, 8),
                    }
                    : new[]
                    {
                        new LootEntrySpec(813, 0.65f, 1, 1, "xiyue.arsenal.part.holo_g33"),
                        new LootEntrySpec(807, 0.55f, 1, 1, "xiyue.arsenal.part.supp_socom_rc2"),
                        new LootEntrySpec(221, 0.90f, 1, 2),
                        new LootEntrySpec(600, 0.80f, 1, 2),
                        new LootEntrySpec(35, 0.90f, 2, 5),
                    };
                for (int i = 0; i < bonusSpecs.Length; i++)
                {
                    var bs = bonusSpecs[i];
                    if (UnityEngine.Random.value > bs.Probability) continue;
                    int lid = NemesisCatalog.ResolveLootItemId(bs, im);
                    if (lid < 0) continue;
                    int cnt = UnityEngine.Random.Range(bs.MinCount, bs.MaxCount + 1);
                    var it = CreateFullItem(im, lid, cnt);
                    if (it != null) inv.TryAddItem(it, false, true);
                }

                inv.SetOccupyDataDirty();
            }
            catch { }
        }

        /// <summary>
        /// Called right before HumanCharacterController.CharacterDead creates the lootable corpse container.
        /// Applies battle-worn durability to armor/guns and trims excess AI reserve ammo so looting is rewarding yet balanced.
        /// </summary>
        internal static void PrepareCorpseLootBeforeDeath(HumanCharacterController human, NemesisEnemyDef def)
        {
            if (human == null || human.characterData == null) return;
            var cd = human.characterData;
            cd.saveFlag = false;

            float scale = ZedNemesisPlugin.CfgHumanCorpseGearDurabilityScale != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgHumanCorpseGearDurabilityScale.Value, 0.15f, 1.0f)
                : 0.50f;

            var eq = cd.characterEquipmentData;
            if (eq != null)
            {
                DegradeSingle(eq.hatItemData, scale);
                DegradeSingle(eq.torseItemData, scale);
                DegradeSingle(eq.legItemData, scale);
                DegradeSingle(eq.feetItemData, scale);
                DegradeSingle(eq.faceMaskItemData, scale);
                DegradeSingle(eq.headDecorationItemData, scale);
                DegradeSingle(eq.cloakItemData, scale);
                DegradeSingle(eq.exoskeletonItemData, scale);
                DegradeSingle(eq.backpackItemData, Mathf.Max(0.45f, scale));

                if (eq.torseItemList != null)
                {
                    for (int i = 0; i < eq.torseItemList.Count; i++) DegradeSingle(eq.torseItemList[i], scale);
                }
                if (eq.legItemList != null)
                {
                    for (int i = 0; i < eq.legItemList.Count; i++) DegradeSingle(eq.legItemList[i], scale);
                }
                if (eq.weaponItemDataAry != null)
                {
                    for (int i = 0; i < eq.weaponItemDataAry.Length; i++) DegradeSingle(eq.weaponItemDataAry[i], scale);
                }
                DegradeSingle(eq.currentWeaponItemData, scale);

                // Trim excess duplicate mags/ammo in backpack so corpses drop 1 spare mag + small ammo stack
                if (eq.backpackItemData != null && eq.backpackItemData.inventoryData != null)
                {
                    TrimExcessAmmoInInventory(eq.backpackItemData.inventoryData);
                }
            }

            if (cd.inventoryData != null)
            {
                TrimExcessAmmoInInventory(cd.inventoryData);
            }

            if (def != null && def.LootCashMax > 0f && UnityEngine.Random.value < 0.72f)
            {
                cd.currency += Mathf.Round(UnityEngine.Random.Range(def.LootCashMin, def.LootCashMax));
            }
        }

        private static void DegradeSingle(ItemData item, float scale)
        {
            if (item == null || item.itemId < 0) return;
            float roll = UnityEngine.Random.Range(0.75f, 1.25f) * scale;
            item.durability = Mathf.Clamp(roll * 100f, 12f, 92f);
        }

        private static void TrimExcessAmmoInInventory(InventoryData inv)
        {
            if (inv == null || inv.itemList == null) return;
            var im = ItemManager.instance;
            if (im == null) return;

            int keptMags = 0;
            bool changed = false;
            for (int i = inv.itemList.Count - 1; i >= 0; i--)
            {
                var item = inv.itemList[i];
                if (item == null) continue;
                var attr = im.FindItemAttrById(item.itemId);
                if (attr == null) continue;

                if (attr.itemType == ItemType.Magazine)
                {
                    keptMags++;
                    if (keptMags > 1)
                    {
                        inv.itemList.RemoveAt(i);
                        changed = true;
                    }
                    else if (item.properties != null && item.properties.Length > 0)
                    {
                        item.properties[0] = Mathf.Max(1f, Mathf.Round(item.properties[0] * UnityEngine.Random.Range(0.25f, 0.70f)));
                    }
                }
                else if (attr.itemType == ItemType.Ammo)
                {
                    if (item.itemNumberFloat > 16f)
                    {
                        item.itemNumberFloat = UnityEngine.Random.Range(5, 16);
                    }
                }
            }
            if (changed)
            {
                try { inv.SetOccupyDataDirty(); } catch { }
            }
        }
    }
}
