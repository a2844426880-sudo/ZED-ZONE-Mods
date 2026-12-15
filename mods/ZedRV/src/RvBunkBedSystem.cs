using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    internal static class RvBunkBedSystem
    {
        internal const string RV_BUNK_LOWER_BUTTON_NAME = "ZedRV_BunkLower";
        internal const string NET_PREFIX = "__ZEDRV_BUNK__:";

        private const string LOWER_COVER_GO_NAME = "RV_BunkLowerCover";
        private const string UPPER_COVER_GO_NAME = "RV_BunkUpperCover";

        private sealed class BunkOccupancy
        {
            public string BedGuid;
            public int PlayerId;
            public string PlayerName;
            public int Slot; // 0 = lower, 1 = upper
            public bool IsFormalSleep;
            public bool IsPreClaim;
            public Vector2 BedPos;
            public int BedDir;
            public float UpdatedAt;
        }

        private sealed class CachedBedMasks
        {
            public TerrainObject Bed;
            public SpriteRenderer LowerSr;
            public SpriteRenderer UpperSr;
            public int AppliedDir = -1;
            public bool SavedSgState;
            public bool OriginalSgEnabled;
            public int OriginalOrder;
            public bool SortingBoosted;
        }

        private static bool _attrInjected;
        private static TerrainObjectAttr _bunkAttr;
        private static RecipeData _bunkRecipe;

        // Per-bed runtime registry & active occupancies (up to 2 per bedGuid: slot 0 lower, slot 1 upper)
        private static readonly Dictionary<string, CachedBedMasks> _bedCache = new Dictionary<string, CachedBedMasks>(StringComparer.Ordinal);
        private static readonly Dictionary<IntPtr, CachedBedMasks> _bedByPtr = new Dictionary<IntPtr, CachedBedMasks>();
        private static readonly Dictionary<string, BunkOccupancy> _occupancies = new Dictionary<string, BunkOccupancy>(StringComparer.Ordinal); // key: bedGuid|slot
        private static readonly Dictionary<IntPtr, string> _interactTitles = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _upperActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _lowerActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();

        // Local lounge (live lying down while waiting or resting without advancing time)
        private static bool _localLoungeActive;
        private static string _localLoungeBedGuid = "";
        private static int _localLoungeSlot = -1;
        private static Vector3 _localLoungeSavedStandPos;
        private static int _localLoungeSavedSortLayer;
        private static int _localLoungeSavedSortOrder;
        private static bool _localLoungeSavedSortValid;
        private static float _localLoungeToastCooldown = -10f;

        // Pending formal sleep context (from choosing sleep duration on a bunk slot, or transitioning from lounge)
        private static bool _pendingFormalSleep;
        private static string _pendingBedGuid = "";
        private static int _pendingSlot = -1;
        private static Vector3 _pendingRestoreStandPos;
        private static bool _pendingHasRestoreStandPos;
        private static float _pendingSetAt = -10f;

        // Active formal sleep claim for local player (held until HumanCharacterController.Wakeup)
        private static bool _localFormalActive;
        private static string _localFormalBedGuid = "";
        private static int _localFormalSlot = -1;
        private static Vector3 _localFormalRestoreStandPos;
        private static bool _localFormalHasRestoreStandPos;
        private static int _localFormalSavedSortLayer;
        private static int _localFormalSavedSortOrder;
        private static bool _localFormalSavedSortValid;

        // Multiplayer silent sync dedup
        private static readonly HashSet<string> _dedupKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> _dedupOrder = new Queue<string>(160);
        private static int _seqCounter = 1;
        private static bool _wasOnline;
        private static float _clientReqAt = -1f;
        private static bool _clientReqSent;
        private static float _nextPeriodicScanAt = -1f;

        // Animator bool probe cache (avoid repeating array checks)
        private static bool _sleepAnimParamChecked;
        private static string _sleepAnimParamName;

        internal static bool IsBunkBedAttrId(int id) => id == RvCatalogAndAssets.BUNK_BED_ATTR_ID;

        internal static string GetBunkBedName() => RvL10n.L(
            "紧凑双层上下铺",
            "緊湊雙層上下舖",
            "Compact Bunk Bed");

        internal static string GetBunkBedDesc() => RvL10n.L(
            "房车与基地通用省空间双层床（4方向可旋转，[B]键建造分类）。单人床占地却可同时睡两人：靠近后分别按上铺/下铺交互键睡上下两层，支持随时躺卧小憩等队友或联机双人暖床过夜，亦可设为联机重生点。",
            "房車與基地通用省空間雙層床（4方向可旋轉，[B]鍵建造分類）。單人床佔地卻可同時睡兩人：靠近後分別按上舖/下舖互動鍵睡上下兩層，支援隨時躺臥小憩等隊友或連線雙人暖床過夜，亦可設為連線重生點。",
            "Space-saving 4-way rotatable bunk bed ([B] Construction) for RVs & bases. Fits 1-bed footprint while sleeping 2: use separate Upper/Lower keys to nap or sleep together and set co-op respawn.");

        internal static void RefreshBunkLocalization()
        {
            if (_bunkAttr != null)
            {
                string nm = GetBunkBedName();
                string desc = GetBunkBedDesc();
                _bunkAttr.chineseName = nm;
                _bunkAttr.englishName = "Compact Bunk Bed";
                _bunkAttr.chineseDescription = desc;
            }
            string title = GetBunkBedName();
            foreach (var kv in _bedCache)
            {
                var to = kv.Value?.Bed;
                if (to == null || to.gameObject == null) continue;
                try
                {
                    _interactTitles[to.gameObject.Pointer] = title;
                    RefreshPromptIfInRange(to);
                }
                catch { }
            }
        }

        internal static TerrainObjectAttr GetBunkBedAttr() => _bunkAttr;
        internal static RecipeData GetBunkBedRecipe() => _bunkRecipe;

        internal static bool IsLocalPlayerOnBunk => _localLoungeActive || _localFormalActive;

        internal static string GetLowerKeyDisplayName()
        {
            KeyCode kc = ZedRVPlugin.CfgBunkLowerKey != null ? ZedRVPlugin.CfgBunkLowerKey.Value : KeyCode.T;
            string s = kc.ToString();
            if (s.StartsWith("Alpha", StringComparison.Ordinal) && s.Length == 6)
                return s.Substring(5);
            return s;
        }

        internal static bool TryGetInteractTitle(GameObject go, out string title)
        {
            title = null;
            if (go == null) return false;
            return _interactTitles.TryGetValue(go.Pointer, out title);
        }

        internal static void ResetSession()
        {
            _attrInjected = false;
            _bunkAttr = null;
            _bunkRecipe = null;
            _bedCache.Clear();
            _bedByPtr.Clear();
            _occupancies.Clear();
            _interactTitles.Clear();
            _upperActions.Clear();
            _lowerActions.Clear();

            _localLoungeActive = false;
            _localLoungeBedGuid = "";
            _localLoungeSlot = -1;
            _localLoungeSavedSortValid = false;

            _pendingFormalSleep = false;
            _pendingBedGuid = "";
            _pendingSlot = -1;
            _pendingHasRestoreStandPos = false;

            _localFormalActive = false;
            _localFormalBedGuid = "";
            _localFormalSlot = -1;
            _localFormalHasRestoreStandPos = false;
            _localFormalSavedSortValid = false;

            _dedupKeys.Clear();
            _dedupOrder.Clear();
            _wasOnline = false;
            _clientReqAt = -1f;
            _clientReqSent = false;
            _nextPeriodicScanAt = -1f;
            _sleepAnimParamChecked = false;
            _sleepAnimParamName = null;
        }

        internal static void EnsureBunkBedAttrInjected()
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
                if (_attrInjected && _bunkAttr != null && gc.terrainObjectAttrDic.ContainsKey(RvCatalogAndAssets.BUNK_BED_ATTR_ID))
                    return;

                TerrainObjectAttr cloneBase = null;
                foreach (var kv in gc.terrainObjectAttrDic)
                {
                    var a = kv.Value;
                    if (a == null || a.recipeData == null || string.IsNullOrEmpty(a.spriteName)) continue;
                    string cn = a.chineseName ?? "";
                    if (!a.isProductionObject && !a.hasPrefab && a.canMove && (cn.Contains("床") || cn.Contains("椅") || cn.Contains("柜")))
                    {
                        cloneBase = a;
                        break;
                    }
                    if (cloneBase == null && !a.isProductionObject && !a.hasPrefab) cloneBase = a;
                }
                if (cloneBase == null)
                {
                    foreach (var kv in gc.terrainObjectAttrDic)
                    {
                        if (kv.Value != null) { cloneBase = kv.Value; break; }
                    }
                }
                if (cloneBase == null) return;

                var resolved = RvCatalogAndAssets.ResolveIngredients(RvCatalogAndAssets.BunkBedBuildRecipeSpecs);
                var recipe = new RecipeData();
                recipe.itemId = RvCatalogAndAssets.BUNK_BED_ATTR_ID;
                recipe.outputItemNumber = 1;
                recipe.craftTime = 6f;
                recipe.fatigueCost = 3f;
                recipe.iqReqiared = 0f;
                recipe.craftReqiared = 0f;
                recipe.craftDifficultyLevel = 1;
                recipe.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                for (int i = 0; i < resolved.Count; i++)
                {
                    if (resolved[i].ItemId < 0) continue; // Wood ID=0 is valid!
                    var rid = new RecipeItemData();
                    rid.itemId = resolved[i].ItemId;
                    rid.itemNumber = resolved[i].RequiredCount;
                    recipe.recipeItems.Add(rid);
                }
                _bunkRecipe = recipe;

                TerrainObjectAttr attr = _bunkAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(cloneBase);
                attr.hideFlags = HideFlags.HideAndDontSave;
                attr.id = RvCatalogAndAssets.BUNK_BED_ATTR_ID;
                attr.chineseName = GetBunkBedName();
                attr.englishName = "Compact Bunk Bed";
                attr.chineseDescription = GetBunkBedDesc();
                attr.spriteName = "CompactBunkBed";
                attr.spriteCount = 4;
                attr.defaultHP = 360f;
                attr.onHitParticleColor = new Color(0.55f, 0.50f, 0.42f, 1f);
                attr.colliderSize = new Vector2(3.6f, 1.8f); // GetPlaceCheckBox = *0.5f => 1.8x0.9 (dir 0/1) & 0.9x1.8 (dir 2/3)
                attr.spriteOffset = Vector2.zero;
                attr.randomSize = false;
                attr.hasPrefab = false;
                attr.hideInDoor = false;
                attr.isHollow = false;
                attr.hasCollision = true;
                attr.hasReflection = false;
                attr.generateShadow = false;
                attr.hasWater = false;
                attr.shadowCaster = false;
                attr.crossable = false;
                attr.destructible = true;
                attr.produceItemOnHit = false;
                attr.inSightColorUpdate = true;
                attr.weight = 38f; // Strictly <= 50kg!
                attr.canMove = true;
                attr.canBurn = true;
                attr.isProductionObject = false;
                attr.productionAutoOutput = false;
                attr.electricConsuming = false;
                attr.electricWattage = 0f;
                attr.unlockByDefault = true;
                attr.techGenre = TechGenre.Construction;
                attr.bodyWarmTime = 2.0f;
                attr.recipeData = recipe;

                // Dismantle drops wood / metal
                var outList = new Il2CppSystem.Collections.Generic.List<int>();
                outList.Add(0);
                outList.Add(0);
                outList.Add(59);
                outList.Add(59);
                attr.outputItemList = outList;

                _bunkAttr = attr;
                _attrInjected = true;

                gc.terrainObjectAttrDic[RvCatalogAndAssets.BUNK_BED_ATTR_ID] = attr;
                if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                    gc.terrainObjectPrefabDic[RvCatalogAndAssets.BUNK_BED_ATTR_ID] = gc.defaultTerrainObjectPrefab;

                if (gc.allTerrainObjectRecipeList != null)
                {
                    bool found = false;
                    for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                    {
                        if (gc.allTerrainObjectRecipeList[i] != null && gc.allTerrainObjectRecipeList[i].itemId == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
                        {
                            gc.allTerrainObjectRecipeList[i] = recipe;
                            found = true;
                            break;
                        }
                    }
                    if (!found) gc.allTerrainObjectRecipeList.Add(recipe);
                }

                if (gc.terrainObjectAttrTechGenreDic != null && gc.terrainObjectAttrTechGenreDic.ContainsKey(TechGenre.Construction))
                {
                    var list = gc.terrainObjectAttrTechGenreDic[TechGenre.Construction];
                    if (list != null)
                    {
                        bool exists = false;
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] != null && list[i].id == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
                            {
                                list[i] = attr;
                                exists = true;
                                break;
                            }
                        }
                        if (!exists) list.Add(attr);
                    }
                }
                ZedRVPlugin.LogInfo("已注册 4 方向通用家具: 紧凑双层上下铺 (889912)");
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("注册双层上下铺失败: " + ex.Message);
            }
        }

        internal static void ApplyBunkBedVisual(TerrainObject to)
        {
            if (to == null || to.objectData == null || !IsBunkBedAttrId(to.objectData.objectAttrId)) return;
            try
            {
                RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
                int dir = NormalizeDir(to.objectData.direction);

                if (to.spriteRenderer != null)
                {
                    var sp = RvCatalogAndAssets.BunkBedDirSprites[dir];
                    if (sp != null) to.spriteRenderer.sprite = sp;
                }

                var col = to.m_collider ?? to.GetComponent<BoxCollider2D>();
                if (col != null)
                {
                    bool vert = (dir == 2 || dir == 3);
                    col.size = vert ? new Vector2(0.90f, 1.80f) : new Vector2(1.80f, 0.90f);
                }

                EnsureBedCachedMasks(to, dir);
            }
            catch { }
        }

        private static CachedBedMasks EnsureBedCachedMasks(TerrainObject to, int dir)
        {
            if (to == null || to.objectData == null) return null;
            string guid = EnsureBedGuid(to);
            if (!_bedByPtr.TryGetValue(to.Pointer, out var masks) || masks == null)
            {
                masks = new CachedBedMasks { Bed = to };
                if (to.m_sortingGroup != null)
                {
                    masks.SavedSgState = true;
                    masks.OriginalSgEnabled = to.m_sortingGroup.enabled;
                    masks.OriginalOrder = to.m_sortingGroup.sortingOrder;
                }
                _bedByPtr[to.Pointer] = masks;
            }
            masks.Bed = to;
            if (!string.IsNullOrEmpty(guid)) _bedCache[guid] = masks;

            if (masks.LowerSr == null)
                masks.LowerSr = FindOrCreateCoverSr(to, LOWER_COVER_GO_NAME);
            if (masks.UpperSr == null)
                masks.UpperSr = FindOrCreateCoverSr(to, UPPER_COVER_GO_NAME);

            if (masks.AppliedDir != dir)
            {
                masks.AppliedDir = dir;
                if (masks.LowerSr != null && RvCatalogAndAssets.BunkLowerCoverSprites[dir] != null)
                    masks.LowerSr.sprite = RvCatalogAndAssets.BunkLowerCoverSprites[dir];
                if (masks.UpperSr != null && RvCatalogAndAssets.BunkUpperCoverSprites[dir] != null)
                    masks.UpperSr.sprite = RvCatalogAndAssets.BunkUpperCoverSprites[dir];
            }

            if (to.spriteRenderer != null)
            {
                SyncCoverSrVisualBase(masks.LowerSr, to.spriteRenderer);
                SyncCoverSrVisualBase(masks.UpperSr, to.spriteRenderer);
            }

            return masks;
        }

        private static SpriteRenderer FindOrCreateCoverSr(TerrainObject to, string childName)
        {
            var existingTf = to.transform.Find(childName);
            GameObject go = existingTf != null ? existingTf.gameObject : new GameObject(childName);
            go.hideFlags = HideFlags.HideAndDontSave;
            if (existingTf == null) go.transform.SetParent(to.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;
            var sr = go.GetComponent<SpriteRenderer>() ?? go.AddComponent<SpriteRenderer>();
            sr.enabled = false;
            return sr;
        }

        private static void SyncCoverSrVisualBase(SpriteRenderer coverSr, SpriteRenderer baseSr)
        {
            if (coverSr == null || baseSr == null) return;
            coverSr.gameObject.layer = baseSr.gameObject.layer;
            coverSr.sortingLayerID = baseSr.sortingLayerID;
            if (baseSr.sharedMaterial != null && coverSr.sharedMaterial != baseSr.sharedMaterial)
                coverSr.sharedMaterial = baseSr.sharedMaterial;
            coverSr.color = baseSr.color;
        }

        internal static void UntrackBunkBed(TerrainObject to)
        {
            if (to == null) return;
            _upperActions.Remove(to.Pointer);
            _lowerActions.Remove(to.Pointer);
            _interactTitles.Remove(to.gameObject.Pointer);
            _bedByPtr.Remove(to.Pointer);
            if (to.objectData != null && !string.IsNullOrEmpty(to.objectData.terrainObejctGUID))
                _bedCache.Remove(to.objectData.terrainObejctGUID);
        }

        internal static void InjectBunkCardInteract(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (!IsReadyBunkBed(to)) return;

            ApplyBunkBedVisual(to);
            string guid = EnsureBedGuid(to);
            _interactTitles[go.Pointer] = GetBunkBedName();

            if (!_upperActions.TryGetValue(to.Pointer, out var upperAct))
            {
                var cap = to;
                upperAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OnInteractSlot(cap, isUpper: true));
                _upperActions[to.Pointer] = upperAct;
            }
            if (!_lowerActions.TryGetValue(to.Pointer, out var lowerAct))
            {
                var cap = to;
                lowerAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OnInteractSlot(cap, isUpper: false));
                _lowerActions[to.Pointer] = lowerAct;
            }

            string fBtn = RvManager.GetInteractButtonName();
            string tBtn = RV_BUNK_LOWER_BUTTON_NAME;
            int localPid = GetLocalNetPlayerId();

            string upperLabel = GetSlotButtonLabel(guid, slot: 1, localPid, isUpper: true);
            string lowerLabel = GetSlotButtonLabel(guid, slot: 0, localPid, isUpper: false);

            UpsertInteractEntry(iod.interactDataList, go, fBtn, upperLabel, upperAct, insertIndex: 0);
            UpsertInteractEntry(iod.interactDataList, go, tBtn, lowerLabel, lowerAct, insertIndex: 1);

            // Multiplayer respawn anchor support (mirrors vanilla TerrainObject_Furniture_Bed.OnPlayerEnterRange)
            try
            {
                if (ZedZone.Net.NetworkManager.isOnline && !HasAnchorEntry(iod.interactDataList))
                {
                    int zl = to.objectData.zLayer;
                    ZedZone.Net.NetRespawnAnchors.AddAnchorInteract(iod, 1, to.transform.position, zl, RvCatalogAndAssets.BUNK_BED_ATTR_ID, guid);
                }
            }
            catch { }
        }

        internal static void EnsureBunkEnterRangeInteract(TerrainObject to)
        {
            if (!IsReadyBunkBed(to)) return;
            try
            {
                ApplyBunkBedVisual(to);
                var im = InteractManager.instance;
                if (im == null) return;

                var go = to.gameObject;
                // Try find an already-registered InteractObjectData for this bed
                InteractObjectData found = null;
                var list = im.interactObjectDataList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var d = list[i];
                        if (d == null || d.interactObject == null) continue;
                        var dg = d.interactObject.TryCast<GameObject>();
                        if (dg != null && dg.Pointer == go.Pointer)
                        {
                            found = d;
                            break;
                        }
                    }
                }
                if (found != null)
                {
                    InjectBunkCardInteract(found);
                }
                else
                {
                    var created = new InteractObjectData();
                    created.interactObject = go;
                    created.interactType = InteractType.TerrainObject;
                    created.interactRange = 2.4f;
                    created.mouseInteractRange = 2.6f;
                    created.maxPlayerInteractRange = 2.8f;
                    created.inSightInteractFlag = false;
                    created.beatsCorpse = true;
                    created.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
                    InjectBunkCardInteract(created);
                    im.AddInteractObjectData(created);
                }
            }
            catch { }
        }

        private static bool HasAnchorEntry(Il2CppSystem.Collections.Generic.List<InteractData> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d == null || string.IsNullOrEmpty(d.interactStr)) continue;
                if (d.interactStr.Contains("重生") || d.interactStr.IndexOf("Respawn", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string GetSlotButtonLabel(string guid, int slot, int localPid, bool isUpper)
        {
            string slotName = isUpper ? RvL10n.L("上铺", "上舖", "Upper Bunk") : RvL10n.L("下铺", "下舖", "Lower Bunk");
            if (_localLoungeActive && _localLoungeSlot == slot && string.Equals(_localLoungeBedGuid, guid, StringComparison.Ordinal))
                return RvL10n.L("起身离开" + slotName, "起身離開" + slotName, "Leave " + slotName);

            var occ = GetOccupancy(guid, slot);
            if (occ != null && occ.PlayerId != localPid)
            {
                return occ.IsPreClaim
                    ? RvL10n.L($"{slotName} ({occ.PlayerName} 准备睡)", $"{slotName} ({occ.PlayerName} 準備睡)", $"{slotName} ({occ.PlayerName} Claimed)")
                    : RvL10n.L($"{slotName} ({occ.PlayerName} 在睡)", $"{slotName} ({occ.PlayerName} 在睡)", $"{slotName} ({occ.PlayerName} Sleeping)");
            }

            return RvL10n.L("睡" + slotName, "睡" + slotName, "Sleep: " + slotName);
        }

        private static void UpsertInteractEntry(
            Il2CppSystem.Collections.Generic.List<InteractData> list,
            GameObject go,
            string btnName,
            string label,
            InteractManager.InteractDelegate act,
            int insertIndex)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d == null) continue;
                if (string.Equals(d.interactButtonName, btnName, StringComparison.Ordinal))
                {
                    d.interactStr = label;
                    d.interactAction = act;
                    d.interactObjectTemp = go;
                    d.holdingTime = 0f;
                    return;
                }
            }

            var entry = new InteractData();
            entry.interactStr = label;
            entry.interactButtonName = btnName;
            entry.holdingTime = 0f;
            entry.interactObjectTemp = go;
            entry.interactAction = act;
            if (insertIndex >= 0 && insertIndex <= list.Count)
                list.Insert(insertIndex, entry);
            else
                list.Add(entry);
        }

        private static void RefreshPromptIfInRange(TerrainObject to)
        {
            if (to == null) return;
            try
            {
                var im = InteractManager.instance;
                if (im == null || im.interactObjectDataList == null) return;
                var go = to.gameObject;
                for (int i = 0; i < im.interactObjectDataList.Count; i++)
                {
                    var d = im.interactObjectDataList[i];
                    if (d == null || d.interactObject == null) continue;
                    var dg = d.interactObject.TryCast<GameObject>();
                    if (dg != null && dg.Pointer == go.Pointer)
                    {
                        InjectBunkCardInteract(d);
                        break;
                    }
                }
            }
            catch { }
        }

        private static void OnInteractSlot(TerrainObject to, bool isUpper)
        {
            if (!IsReadyBunkBed(to)) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null) return;

            int slot = isUpper ? 1 : 0;
            string slotCn = isUpper ? RvL10n.L("上铺", "上舖", "Upper Bunk") : RvL10n.L("下铺", "下舖", "Lower Bunk");
            string guid = EnsureBedGuid(to);

            if (_localLoungeActive && _localLoungeSlot == slot && string.Equals(_localLoungeBedGuid, guid, StringComparison.Ordinal))
            {
                ExitLocalLounge(restorePos: true);
                RefreshPromptIfInRange(to);
                return;
            }

            if (player.drivingVehicle != null)
            {
                RvManager.ShowToast(RvL10n.L("请先下车再上床休息！", "請先下車再上床休息！", "Exit the vehicle before getting into bed!"), true);
                return;
            }
            if (player.liftingTerrainObject != null || player.isBuildingObject)
            {
                RvManager.ShowToast(RvL10n.L("请先放下手中的物品或取消建造，再上床！", "請先放下手中的物品或取消建造，再上床！", "Put down carried objects or cancel placement before resting!"), true);
                return;
            }
            if (player.isSleeping || player.deadFlag || player.netDeadFlag || player.netDownedFlag || player.IsNetImpactDowned)
                return;

            int localPid = GetLocalNetPlayerId();
            var occ = GetOccupancy(guid, slot);
            if (occ != null && occ.PlayerId != localPid)
            {
                string altSlot = isUpper ? RvL10n.L("下铺", "下舖", "Lower Bunk") : RvL10n.L("上铺", "上舖", "Upper Bunk");
                RvManager.ShowToast(RvL10n.L(
                    $"这张床的{slotCn}正在被 {occ.PlayerName} 占用，请换{altSlot}休息！",
                    $"這張床的{slotCn}正在被 {occ.PlayerName} 佔用，請換{altSlot}休息！",
                    $"{slotCn} is occupied by {occ.PlayerName} — use the {altSlot}!"), true);
                return;
            }

            OpenSleepOptionMenu(to, isUpper);
        }

        private static void OpenSleepOptionMenu(TerrainObject to, bool isUpper)
        {
            string slotCn = isUpper ? RvL10n.L("上铺", "上舖", "Upper Bunk") : RvL10n.L("下铺", "下舖", "Lower Bunk");
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null)
                {
                    EnterLocalLounge(to, isUpper);
                    return;
                }

                var group = new CommonOptionGroupData();
                group.titleStr = RvL10n.L($"紧凑双层上下铺 · {slotCn}", $"緊湊雙層上下舖 · {slotCn}", $"Compact Bunk · {slotCn}");
                group.optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>();

                var capturedBed = to;
                AddMenuOption(group, RvL10n.L(
                    $"躺{slotCn}休息（不跳时间 · 等队友一起睡）",
                    $"躺{slotCn}休息（不跳時間 · 等隊友一起睡）",
                    $"Lounge on {slotCn} (No time skip · Wait for co-op)"), _ => EnterLocalLounge(capturedBed, isUpper));
                AddMenuOption(group, RvL10n.L("小睡 2 小时", "小睡 2 小時", "Nap 2 Hours"), _ => BeginBunkFormalSleep(capturedBed, isUpper, 2f / 24f));
                AddMenuOption(group, RvL10n.L("小睡 4 小时", "小睡 4 小時", "Nap 4 Hours"), _ => BeginBunkFormalSleep(capturedBed, isUpper, 4f / 24f));
                AddMenuOption(group, RvL10n.L("睡到精力恢复", "睡到精力恢復", "Sleep Until Rested"), _ =>
                {
                    float hours = ComputeHoursUntilRested(GameController.instance?.playerCharacter);
                    BeginBunkFormalSleep(capturedBed, isUpper, hours / 24f);
                });
                AddMenuOption(group, RvL10n.L("睡到天亮（清晨 6:00）", "睡到天亮（清晨 6:00）", "Sleep Until Dawn (6:00 AM)"), _ =>
                {
                    float days = ComputeDaysUntilDawn();
                    BeginBunkFormalSleep(capturedBed, isUpper, days);
                });

                panel.OpenPanel(group);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开双层床睡眠选项失败，切换为直接躺卧休息: " + ex.Message);
                EnterLocalLounge(to, isUpper);
            }
        }

        private static void AddMenuOption(CommonOptionGroupData group, string label, Action<Il2CppSystem.Object> callback)
        {
            var opt = new CommonOptionData();
            opt.optionContent = label;
            opt.onSelectAction = (GameController.CommonDelegate)callback;
            group.optionDatas.Add(opt);
        }

        private static float ComputeHoursUntilRested(HumanCharacterController player)
        {
            try
            {
                var st = player?.characterData?.characterStatusData;
                if (st != null && st.maxEnergy > 1f)
                {
                    float missingRatio = Mathf.Clamp01((st.maxEnergy - st.energy) / st.maxEnergy);
                    return Mathf.Clamp(2f + missingRatio * 8f, 2f, 10f);
                }
            }
            catch { }
            return 6f;
        }

        private static float ComputeDaysUntilDawn()
        {
            try
            {
                var gd = GameController.instance?.gameData;
                if (gd != null)
                {
                    float tod = gd.inGameTime - Mathf.Floor(gd.inGameTime);
                    float diff = 0.25f - tod; // 0.25 = 06:00 AM
                    if (diff < (1f / 24f)) diff += 1f;
                    return Mathf.Clamp(diff, 2f / 24f, 18f / 24f);
                }
            }
            catch { }
            return 8f / 24f;
        }

        private static void BeginBunkFormalSleep(TerrainObject to, bool isUpper, float sleepDays)
        {
            if (!IsReadyBunkBed(to)) return;
            var tc = TimeController.instance;
            var player = GameController.instance?.playerCharacter;
            if (tc == null || player == null) return;

            if (TimeController.IsPlayerTooAwakeToSleep())
            {
                RvManager.ShowToast(RvL10n.L(
                    "现在精神还很饱满睡不着哦！可以先选「躺床上休息」在床铺小憩或等队友。",
                    "現在精神還很飽滿睡不著喔！可以先選「躺床上休息」在床舖小憩或等隊友。",
                    "Too well-rested to fall asleep! Pick Lounge to lie down and rest or wait for teammates."), true);
                return;
            }

            string guid = EnsureBedGuid(to);
            int slot = isUpper ? 1 : 0;

            Vector3 standAnchor = _localLoungeActive ? _localLoungeSavedStandPos : player.transform.position;
            bool hadStand = true;

            // If transitioning out of local lounge, temporarily restore stand pos & rigidbody cleanly
            if (_localLoungeActive)
            {
                ExitLocalLounge(restorePos: true, clearOccupancy: false);
            }

            ComputeBunkSlotPose(to, isUpper, out _, out _, out Vector3 vanillaPos, out int vanillaDir);

            _pendingFormalSleep = true;
            _pendingBedGuid = guid;
            _pendingSlot = slot;
            _pendingRestoreStandPos = standAnchor;
            _pendingHasRestoreStandPos = hadStand;
            _pendingSetAt = Time.unscaledTime;

            bool preClaimedOnline = false;
            if (IsOnlineAndReady())
            {
                ClaimOccupancy(
                    guid,
                    slot,
                    GetLocalNetPlayerId(),
                    GetLocalPlayerDisplayName(),
                    isFormal: true,
                    (Vector2)to.transform.position,
                    NormalizeDir(to.objectData.direction),
                    broadcast: true,
                    isPreClaim: true);
                preClaimedOnline = true;
                SyncBedRenderingAndMasks(to);
            }

            try
            {
                tc.StartSleeping(Mathf.Max(1f / 24f, sleepDays), vanillaPos, vanillaDir, 2.0f, false);
            }
            catch (Exception ex)
            {
                _pendingFormalSleep = false;
                if (preClaimedOnline && !_localFormalActive && !_localLoungeActive)
                {
                    ReleaseOccupancyByPlayer(guid, GetLocalNetPlayerId(), broadcast: true);
                    SyncBedRenderingAndMasks(to);
                }
                ZedRVPlugin.LogError("发起双层床睡眠异常: " + ex.Message);
            }
        }

        private static void EnterLocalLounge(TerrainObject to, bool isUpper)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || !IsReadyBunkBed(to)) return;

            string guid = EnsureBedGuid(to);
            int slot = isUpper ? 1 : 0;

            if (_localLoungeActive)
                ExitLocalLounge(restorePos: true);

            _localLoungeActive = true;
            _localLoungeBedGuid = guid;
            _localLoungeSlot = slot;
            _localLoungeSavedStandPos = ComputeSafeStandPosOutsideBed(to, player.transform.position);

            if (player.behindFillSortingGroup != null)
            {
                _localLoungeSavedSortValid = true;
                _localLoungeSavedSortLayer = player.behindFillSortingGroup.sortingLayerID;
                _localLoungeSavedSortOrder = player.behindFillSortingGroup.sortingOrder;
            }

            try { player.TurnOffLight(); } catch { }
            try { player.HolsterWeapon(true, false); } catch { }
            try
            {
                if (player.m_rigidbody != null)
                {
                    player.m_rigidbody.velocity = Vector2.zero;
                    player.m_rigidbody.angularVelocity = 0f;
                    player.m_rigidbody.simulated = false;
                }
            }
            catch { }

            ApplySleepAnimBool(player, true);
            try { player.SuspendRuntimeAnimation(999f); } catch { }

            ComputeBunkSlotPose(to, isUpper, out Vector3 visPos, out float eulerZ, out _, out _);
            player.transform.position = new Vector3(visPos.x, visPos.y, player.transform.position.z);
            player.transform.eulerAngles = new Vector3(0f, 0f, eulerZ);

            ClaimOccupancy(guid, slot, GetLocalNetPlayerId(), GetLocalPlayerDisplayName(), isFormal: false, (Vector2)to.transform.position, NormalizeDir(to.objectData.direction), broadcast: true);
            SyncBedRenderingAndMasks(to);
            RefreshPromptIfInRange(to);

            if (Time.unscaledTime - _localLoungeToastCooldown > 1.2f)
            {
                _localLoungeToastCooldown = Time.unscaledTime;
                string slotCn = isUpper ? RvL10n.L("上铺", "上舖", "Upper Bunk") : RvL10n.L("下铺", "下舖", "Lower Bunk");
                string keyHint = isUpper ? RvManager.GetInteractButtonName() : GetLowerKeyDisplayName();
                RvManager.ShowToast(RvL10n.L(
                    $"已躺上{slotCn}小憩～按任意移动键或 [{keyHint}] 可起身；队友靠近可同睡另一铺位！",
                    $"已躺上{slotCn}小憩～按任意移動鍵或 [{keyHint}] 可起身；隊友靠近可同睡另一舖位！",
                    $"Lounging on {slotCn} — move or press [{keyHint}] to stand up; teammates can share the other bunk!"), true);
            }
        }

        internal static void ExitLocalLounge(bool restorePos, bool clearOccupancy = true)
        {
            if (!_localLoungeActive) return;
            string guid = _localLoungeBedGuid;
            _localLoungeActive = false;
            _localLoungeBedGuid = "";
            _localLoungeSlot = -1;

            var player = GameController.instance?.playerCharacter;
            if (player != null)
            {
                ApplySleepAnimBool(player, false);
                try { player.ResumeRuntimeAnimation(); } catch { }
                player.transform.eulerAngles = Vector3.zero;
                if (restorePos)
                {
                    Vector3 safePos = _localLoungeSavedStandPos;
                    var bed = FindBedByGuid(guid);
                    if (bed != null) safePos = ComputeSafeStandPosOutsideBed(bed, safePos);
                    player.transform.position = new Vector3(safePos.x, safePos.y, player.transform.position.z);
                }
                try
                {
                    if (player.m_rigidbody != null)
                    {
                        player.m_rigidbody.velocity = Vector2.zero;
                        player.m_rigidbody.angularVelocity = 0f;
                        player.m_rigidbody.simulated = true;
                    }
                }
                catch { }
                if (_localLoungeSavedSortValid && player.behindFillSortingGroup != null)
                {
                    player.behindFillSortingGroup.sortingLayerID = _localLoungeSavedSortLayer;
                    player.behindFillSortingGroup.sortingOrder = _localLoungeSavedSortOrder;
                }
            }
            _localLoungeSavedSortValid = false;

            if (clearOccupancy && !string.IsNullOrEmpty(guid))
            {
                ReleaseOccupancyByPlayer(guid, GetLocalNetPlayerId(), broadcast: true);
                var bed = FindBedByGuid(guid);
                if (bed != null)
                {
                    SyncBedRenderingAndMasks(bed);
                    RefreshPromptIfInRange(bed);
                }
            }
        }

        internal static void OnBeforeCharacterStartSleeping(
            HumanCharacterController player,
            float sleepTime,
            ref Vector3 sleepPos,
            ref int sleepDirection,
            ref float sleepBodyTemperature)
        {
            var local = GameController.instance?.playerCharacter;
            if (player == null || local == null || player.Pointer != local.Pointer) return;

            TerrainObject targetBed = null;
            bool isUpper = true;
            bool hasRestore = false;
            Vector3 restorePos = player.transform.position;

            if (_pendingFormalSleep && Time.unscaledTime - _pendingSetAt <= 120f)
            {
                targetBed = FindBedByGuid(_pendingBedGuid);
                if (targetBed != null)
                {
                    isUpper = (_pendingSlot == 1);
                    hasRestore = _pendingHasRestoreStandPos;
                    restorePos = _pendingRestoreStandPos;
                }
                _pendingFormalSleep = false;
            }
            else if (_localLoungeActive)
            {
                targetBed = FindBedByGuid(_localLoungeBedGuid);
                if (targetBed != null)
                {
                    isUpper = (_localLoungeSlot == 1);
                    hasRestore = true;
                    restorePos = _localLoungeSavedStandPos;
                    ExitLocalLounge(restorePos: true, clearOccupancy: false);
                }
                else
                {
                    ExitLocalLounge(restorePos: true);
                }
            }

            // Multiplayer co-sleep auto-claim: when a guest/host clicks Agree on NetSleepVote while near/in RV with a Bunk Bed
            if (targetBed == null && sleepBodyTemperature <= -1f)
            {
                targetBed = FindBestBunkForPlayerCoSleep(player, out isUpper);
                if (targetBed != null)
                {
                    hasRestore = true;
                    restorePos = ComputeSafeStandPosOutsideBed(targetBed, player.transform.position);
                }
            }

            if (targetBed == null || !IsReadyBunkBed(targetBed)) return;

            ComputeBunkSlotPose(targetBed, isUpper, out _, out _, out Vector3 vanillaPos, out int vanillaDir);
            sleepPos = vanillaPos;
            sleepDirection = vanillaDir;
            sleepBodyTemperature = 2.0f; // Warm indoor bunk protection for BOTH sleepers!

            if (player.behindFillSortingGroup != null)
            {
                _localFormalSavedSortValid = true;
                _localFormalSavedSortLayer = player.behindFillSortingGroup.sortingLayerID;
                _localFormalSavedSortOrder = player.behindFillSortingGroup.sortingOrder;
            }

            _localFormalActive = true;
            _localFormalBedGuid = EnsureBedGuid(targetBed);
            _localFormalSlot = isUpper ? 1 : 0;
            _localFormalHasRestoreStandPos = hasRestore;
            _localFormalRestoreStandPos = restorePos;

            ClaimOccupancy(
                _localFormalBedGuid,
                _localFormalSlot,
                GetLocalNetPlayerId(),
                GetLocalPlayerDisplayName(),
                isFormal: true,
                (Vector2)targetBed.transform.position,
                NormalizeDir(targetBed.objectData.direction),
                broadcast: true);
        }

        internal static void OnAfterCharacterStartSleeping(HumanCharacterController player)
        {
            var local = GameController.instance?.playerCharacter;
            if (player == null || local == null || player.Pointer != local.Pointer) return;
            if (!_localFormalActive) return;

            var bed = FindBedByGuid(_localFormalBedGuid);
            if (bed == null || !IsReadyBunkBed(bed)) return;

            bool isUpper = (_localFormalSlot == 1);
            ComputeBunkSlotPose(bed, isUpper, out Vector3 visPos, out float eulerZ, out _, out _);
            player.transform.position = new Vector3(visPos.x, visPos.y, player.transform.position.z);
            player.transform.eulerAngles = new Vector3(0f, 0f, eulerZ);
            SyncBedRenderingAndMasks(bed);
        }

        internal static void OnAfterCharacterWakeup(HumanCharacterController player)
        {
            var local = GameController.instance?.playerCharacter;
            if (player == null || local == null || player.Pointer != local.Pointer) return;
            if (!_localFormalActive) return;

            string guid = _localFormalBedGuid;
            bool hasRestore = _localFormalHasRestoreStandPos;
            Vector3 restorePos = _localFormalRestoreStandPos;
            bool sortValid = _localFormalSavedSortValid;
            int sortLayer = _localFormalSavedSortLayer;
            int sortOrder = _localFormalSavedSortOrder;

            _localFormalActive = false;
            _localFormalBedGuid = "";
            _localFormalSlot = -1;
            _localFormalHasRestoreStandPos = false;
            _localFormalSavedSortValid = false;

            if (sortValid && player.behindFillSortingGroup != null)
            {
                player.behindFillSortingGroup.sortingLayerID = sortLayer;
                player.behindFillSortingGroup.sortingOrder = sortOrder;
            }

            var bed = FindBedByGuid(guid);
            Vector3 finalPos = hasRestore ? restorePos : player.transform.position;
            if (bed != null) finalPos = ComputeSafeStandPosOutsideBed(bed, finalPos);
            player.transform.position = new Vector3(finalPos.x, finalPos.y, player.transform.position.z);

            ReleaseOccupancyByPlayer(guid, GetLocalNetPlayerId(), broadcast: true);
            if (bed != null)
            {
                SyncBedRenderingAndMasks(bed);
                RefreshPromptIfInRange(bed);
            }
        }

        internal static void Tick(HumanCharacterController localPlayer, bool blocking)
        {
            TickJoinSync();

            // Periodic cleanup of stale remote claims & scan newly loaded bunk beds
            if (Time.unscaledTime >= _nextPeriodicScanAt)
            {
                _nextPeriodicScanAt = Time.unscaledTime + 0.65f;
                SweepAndRefreshAllVisibleBunks();
            }

            if (_localLoungeActive)
            {
                TickLocalLounge(localPlayer, blocking);
            }
            else if (_localFormalActive && localPlayer != null)
            {
                var bed = FindBedByGuid(_localFormalBedGuid);
                if (bed != null && IsReadyBunkBed(bed))
                {
                    ComputeBunkSlotPose(bed, _localFormalSlot == 1, out Vector3 visPos, out float eulerZ, out _, out _);
                    localPlayer.transform.position = new Vector3(visPos.x, visPos.y, localPlayer.transform.position.z);
                    localPlayer.transform.eulerAngles = new Vector3(0f, 0f, eulerZ);
                }
            }

            // Replicate any occupied bunk beds visually for both local & remote sleepers
            if (_occupancies.Count > 0)
            {
                ApplyRemoteAndCoverVisuals(localPlayer);
            }
        }

        private static void TickLocalLounge(HumanCharacterController player, bool blocking)
        {
            if (player == null || player.deadFlag || player.netDeadFlag || player.netDownedFlag || player.IsNetImpactDowned || player.drivingVehicle != null)
            {
                ExitLocalLounge(restorePos: true);
                return;
            }

            var bed = FindBedByGuid(_localLoungeBedGuid);
            if (bed == null || !IsReadyBunkBed(bed))
            {
                ExitLocalLounge(restorePos: true);
                return;
            }

            // Exit gracefully if player presses any movement key or Space/Escape while unblocked
            if (!blocking)
            {
                bool movePressed =
                    Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.D) ||
                    Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow) ||
                    Input.GetKeyDown(KeyCode.Space) ||
                    Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D);

                if (movePressed)
                {
                    ExitLocalLounge(restorePos: true);
                    return;
                }
            }

            ComputeBunkSlotPose(bed, _localLoungeSlot == 1, out Vector3 visPos, out float eulerZ, out _, out _);
            player.transform.position = new Vector3(visPos.x, visPos.y, player.transform.position.z);
            player.transform.eulerAngles = new Vector3(0f, 0f, eulerZ);
            if (player.m_rigidbody != null)
            {
                player.m_rigidbody.velocity = Vector2.zero;
                if (player.m_rigidbody.simulated) player.m_rigidbody.simulated = false;
            }
            try { player.SuspendRuntimeAnimation(2.0f); } catch { }

            // Gentle passive energy recovery while resting on bunk
            try
            {
                var st = player.characterData?.characterStatusData;
                if (st != null && st.maxEnergy > 0f && st.energy < st.maxEnergy)
                {
                    float nextE = Mathf.Min(st.maxEnergy, st.energy + Time.deltaTime * 2.2f);
                    st.energy = nextE;
                    player.energy = nextE;
                }
            }
            catch { }
        }

        private static bool IsSleepVoteActiveSafe()
        {
            try
            {
                return ZedZone.Net.NetSleepVote.IsVoteOpen || ZedZone.Net.NetSleepVote.HostBusy;
            }
            catch
            {
                return false;
            }
        }

        private static void SweepAndRefreshAllVisibleBunks()
        {
            var expiredKeys = new List<string>();
            var touchedBeds = new HashSet<string>(StringComparer.Ordinal);
            float now = Time.unscaledTime;
            int localPid = GetLocalNetPlayerId();
            bool voteActive = IsSleepVoteActiveSafe();
            bool releaseLocalPreClaim = false;
            string releaseLocalBedGuid = "";

            if (_pendingFormalSleep && (now - _pendingSetAt > 4f) && !voteActive)
            {
                string staleBedGuid = _pendingBedGuid;
                _pendingFormalSleep = false;
                if (!_localFormalActive && !_localLoungeActive && !string.IsNullOrEmpty(staleBedGuid))
                {
                    releaseLocalPreClaim = true;
                    releaseLocalBedGuid = staleBedGuid;
                    touchedBeds.Add(staleBedGuid);
                }
            }

            foreach (var kv in _occupancies)
            {
                var occ = kv.Value;
                if (occ == null) { expiredKeys.Add(kv.Key); continue; }
                if (occ.IsPreClaim)
                {
                    if (occ.PlayerId == localPid)
                    {
                        if ((now - occ.UpdatedAt > 4f) && !voteActive && !_localFormalActive && !_localLoungeActive)
                        {
                            expiredKeys.Add(kv.Key);
                            releaseLocalPreClaim = true;
                            if (string.IsNullOrEmpty(releaseLocalBedGuid)) releaseLocalBedGuid = occ.BedGuid;
                            if (!string.IsNullOrEmpty(occ.BedGuid)) touchedBeds.Add(occ.BedGuid);
                        }
                    }
                    else if (((now - occ.UpdatedAt > 4f) && !voteActive) || (now - occ.UpdatedAt > 20f))
                    {
                        expiredKeys.Add(kv.Key);
                        if (!string.IsNullOrEmpty(occ.BedGuid)) touchedBeds.Add(occ.BedGuid);
                    }
                }
                else if (occ.PlayerId != localPid && (now - occ.UpdatedAt > 600f))
                {
                    expiredKeys.Add(kv.Key);
                    if (!string.IsNullOrEmpty(occ.BedGuid)) touchedBeds.Add(occ.BedGuid);
                }
            }

            for (int i = 0; i < expiredKeys.Count; i++)
                _occupancies.Remove(expiredKeys[i]);

            if (releaseLocalPreClaim)
                ReleaseOccupancyByPlayer(releaseLocalBedGuid, localPid, broadcast: true);

            foreach (var bg in touchedBeds)
            {
                var b = FindBedByGuid(bg);
                if (b != null) RefreshPromptIfInRange(b);
            }

            // Ensure any tracked bunk bed has synced covers & colliders
            if (_bedByPtr.Count == 0) return;
            var toRemove = new List<IntPtr>();
            foreach (var kv in _bedByPtr)
            {
                var m = kv.Value;
                if (m == null || m.Bed == null || !IsReadyBunkBed(m.Bed))
                {
                    toRemove.Add(kv.Key);
                    continue;
                }
                SyncBedRenderingAndMasks(m.Bed);
            }
            for (int i = 0; i < toRemove.Count; i++)
                _bedByPtr.Remove(toRemove[i]);
        }

        private static void ApplyRemoteAndCoverVisuals(HumanCharacterController localPlayer)
        {
            bool online = false;
            try { online = ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null; } catch { online = false; }
            int localPid = GetLocalNetPlayerId();

            Dictionary<int, HumanCharacterController> remoteMap = null;
            if (online)
            {
                bool hasRemoteOcc = false;
                foreach (var kv in _occupancies)
                {
                    if (kv.Value != null && !kv.Value.IsPreClaim && kv.Value.PlayerId != localPid) { hasRemoteOcc = true; break; }
                }
                if (hasRemoteOcc)
                {
                    remoteMap = CollectRemotePlayersById(localPlayer);
                }
            }

            var updatedBeds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in _occupancies)
            {
                var occ = kv.Value;
                if (occ == null || occ.IsPreClaim) continue;
                var bed = FindBedByGuid(occ.BedGuid);
                if (bed == null || !IsReadyBunkBed(bed)) continue;

                updatedBeds.Add(occ.BedGuid);
                if (occ.PlayerId != localPid && remoteMap != null && remoteMap.TryGetValue(occ.PlayerId, out var remoteHuman) && remoteHuman != null)
                {
                    ComputeBunkSlotPose(bed, occ.Slot == 1, out Vector3 visPos, out float eulerZ, out _, out _);
                    remoteHuman.transform.position = new Vector3(visPos.x, visPos.y, remoteHuman.transform.position.z);
                    remoteHuman.transform.eulerAngles = new Vector3(0f, 0f, eulerZ);
                    ApplySleeperSortOrder(remoteHuman, bed, occ.Slot == 1);
                }
                else if (occ.PlayerId == localPid && localPlayer != null)
                {
                    ApplySleeperSortOrder(localPlayer, bed, occ.Slot == 1);
                }
            }

            foreach (var bedGuid in updatedBeds)
            {
                var bed = FindBedByGuid(bedGuid);
                if (bed != null) SyncBedRenderingAndMasks(bed);
            }
        }

        private static Dictionary<int, HumanCharacterController> CollectRemotePlayersById(HumanCharacterController localPlayer)
        {
            var map = new Dictionary<int, HumanCharacterController>();
            try
            {
                var nps = ZedZone.Net.NetPlayerSync.instance;
                var all = nps != null ? UnityEngine.Object.FindObjectsOfType<HumanCharacterController>(false) : null;
                if (all == null) return map;
                for (int i = 0; i < all.Length; i++)
                {
                    var hc = all[i];
                    if (hc == null || (localPlayer != null && hc.Pointer == localPlayer.Pointer)) continue;
                    if (nps.TryGetPlayerIdOf(hc, out int pid) && pid >= 0)
                        map[pid] = hc;
                }
            }
            catch { }
            return map;
        }

        private static void ApplySleeperSortOrder(HumanCharacterController sleeper, TerrainObject bed, bool isUpper)
        {
            if (sleeper == null || sleeper.behindFillSortingGroup == null || bed?.spriteRenderer == null) return;
            bool bedVisible = !bed.isStandHidden && bed.spriteRenderer.enabled;
            if (!bedVisible) return;

            int bedSortLayer = bed.spriteRenderer.sortingLayerID;
            int bedBaseOrder = bed.spriteRenderer.sortingOrder;
            // Five-layer sandwich: Bed Base (+0) < Lower Sleeper (+1) < Lower Cover (+2) < Upper Sleeper (+3) < Upper Cover (+4)
            int targetOrder = bedBaseOrder + (isUpper ? 3 : 1);
            if (sleeper.behindFillSortingGroup.sortingLayerID != bedSortLayer)
                sleeper.behindFillSortingGroup.sortingLayerID = bedSortLayer;
            if (sleeper.behindFillSortingGroup.sortingOrder != targetOrder)
                sleeper.behindFillSortingGroup.sortingOrder = targetOrder;
        }

        private static void SyncBedRenderingAndMasks(TerrainObject bed)
        {
            if (bed == null || bed.objectData == null || !IsBunkBedAttrId(bed.objectData.objectAttrId)) return;
            string guid = EnsureBedGuid(bed);
            int dir = NormalizeDir(bed.objectData.direction);
            if (_bedByPtr.TryGetValue(bed.Pointer, out var existing) && existing != null && existing.AppliedDir != dir)
                ApplyBunkBedVisual(bed);
            var masks = EnsureBedCachedMasks(bed, dir);
            if (masks == null) return;

            var occLo = GetOccupancy(guid, 0);
            var occUp = GetOccupancy(guid, 1);
            bool hasLower = occLo != null && !occLo.IsPreClaim;
            bool hasUpper = occUp != null && !occUp.IsPreClaim;
            bool bedVisible = !bed.isStandHidden && bed.spriteRenderer != null && bed.spriteRenderer.enabled && !bed.isLifted && !bed.IsLifted;
            bool anyOccupied = bedVisible && (hasLower || hasUpper);

            // Disable TerrainObject's parent SortingGroup ONLY while occupied so sleepers' external
            // behindFillSortingGroup (+1 / +3) can interleave cleanly between Base (+0), LowerCover (+2), UpperCover (+4).
            if (bed.m_sortingGroup != null)
            {
                if (anyOccupied)
                {
                    if (!masks.SortingBoosted)
                    {
                        masks.OriginalSgEnabled = bed.m_sortingGroup.enabled;
                        masks.OriginalOrder = bed.m_sortingGroup.sortingOrder;
                        masks.SavedSgState = true;
                        masks.SortingBoosted = true;
                    }
                    if (bed.m_sortingGroup.enabled) bed.m_sortingGroup.enabled = false;
                }
                else if (masks.SortingBoosted)
                {
                    masks.SortingBoosted = false;
                    if (masks.SavedSgState)
                    {
                        bed.m_sortingGroup.enabled = masks.OriginalSgEnabled;
                        bed.m_sortingGroup.sortingOrder = masks.OriginalOrder;
                    }
                }
            }

            int baseOrder = bed.spriteRenderer != null ? bed.spriteRenderer.sortingOrder : 0;
            if (masks.LowerSr != null)
            {
                bool showLo = bedVisible && hasLower;
                if (masks.LowerSr.enabled != showLo) masks.LowerSr.enabled = showLo;
                if (showLo && bed.spriteRenderer != null)
                {
                    SyncCoverSrVisualBase(masks.LowerSr, bed.spriteRenderer);
                    masks.LowerSr.sortingOrder = baseOrder + 2;
                }
            }
            if (masks.UpperSr != null)
            {
                bool showUp = bedVisible && hasUpper;
                if (masks.UpperSr.enabled != showUp) masks.UpperSr.enabled = showUp;
                if (showUp && bed.spriteRenderer != null)
                {
                    SyncCoverSrVisualBase(masks.UpperSr, bed.spriteRenderer);
                    masks.UpperSr.sortingOrder = baseOrder + 4;
                }
            }
        }

        internal static void ComputeBunkSlotPose(
            TerrainObject bed,
            bool isUpper,
            out Vector3 visualWorldPos,
            out float visualEulerZ,
            out Vector3 vanillaStartSleepPos,
            out int vanillaSleepDir)
        {
            int dir = bed != null && bed.objectData != null ? NormalizeDir(bed.objectData.direction) : 0;
            Vector3 bedPos = bed != null ? bed.transform.position : Vector3.zero;

            // Grounded sprite pivot is at py=80 (16px from bottom of 64x96 sprite @ 32 PPU).
            // Character transform.position is at FEET (~1.3m tall), so horizontal orientations shift feet toward footboard
            // to match pillow centers verified in bunk_bed_4dir_qa.png!
            if (dir == 0)
            {
                // Pillow left (x=14px), ladder right; head -X => eulerZ = 90 (vanilla sleepDir=2 adds +0.7, +0.2)
                visualWorldPos = bedPos + new Vector3(0.68f, isUpper ? 0.96f : 0.14f, 0f);
                visualEulerZ = 90f;
                vanillaSleepDir = 2;
                vanillaStartSleepPos = visualWorldPos - new Vector3(0.70f, 0.20f, 0f);
            }
            else if (dir == 1)
            {
                // Mirrored: pillow right (x=50px), ladder left; head +X => eulerZ = 270 (vanilla sleepDir=3 adds -0.7, +0.2)
                visualWorldPos = bedPos + new Vector3(-0.68f, isUpper ? 0.96f : 0.14f, 0f);
                visualEulerZ = 270f;
                vanillaSleepDir = 3;
                vanillaStartSleepPos = visualWorldPos - new Vector3(-0.70f, 0.20f, 0f);
            }
            else if (dir == 2)
            {
                // Vertical East (against west wall): head North (eulerZ=0, vanilla sleepDir=0 adds 0, -0.3)
                visualWorldPos = bedPos + new Vector3(-0.02f, isUpper ? 0.94f : -0.12f, 0f);
                visualEulerZ = 0f;
                vanillaSleepDir = 0;
                vanillaStartSleepPos = visualWorldPos - new Vector3(0f, -0.30f, 0f);
            }
            else
            {
                // Vertical West (mirrored against east wall): head North (eulerZ=0)
                visualWorldPos = bedPos + new Vector3(0.02f, isUpper ? 0.94f : -0.12f, 0f);
                visualEulerZ = 0f;
                vanillaSleepDir = 0;
                vanillaStartSleepPos = visualWorldPos - new Vector3(0f, -0.30f, 0f);
            }
        }

        private static Vector3 ComputeSafeStandPosOutsideBed(TerrainObject bed, Vector3 fallbackPos)
        {
            if (bed == null) return fallbackPos;
            Vector2 bedPos = bed.transform.position;
            int dir = bed.objectData != null ? NormalizeDir(bed.objectData.direction) : 0;

            Vector2[] candidates = (dir == 2)
                ? new[] { bedPos + new Vector2(0.85f, 0f), bedPos + new Vector2(0f, -1.25f), bedPos + new Vector2(-0.85f, 0f), bedPos + new Vector2(0f, 1.25f) }
                : (dir == 3)
                    ? new[] { bedPos + new Vector2(-0.85f, 0f), bedPos + new Vector2(0f, -1.25f), bedPos + new Vector2(0.85f, 0f), bedPos + new Vector2(0f, 1.25f) }
                    : new[] { bedPos + new Vector2(0f, -0.88f), bedPos + new Vector2(0f, 0.88f), bedPos + new Vector2(1.25f, 0f), bedPos + new Vector2(-1.25f, 0f) };

            // Keep candidate outside bed box & wall colliders
            BoxCollider2D bedCol = bed.m_collider ?? bed.GetComponent<BoxCollider2D>();
            for (int i = 0; i < candidates.Length; i++)
            {
                Vector2 c = candidates[i];
                if (bedCol != null && bedCol.OverlapPoint(c)) continue;
                try
                {
                    if (Physics2D.OverlapCircle(c, 0.22f, GameConfigs.characterBlockLayerMask) == null)
                        return new Vector3(c.x, c.y, fallbackPos.z);
                }
                catch
                {
                    return new Vector3(c.x, c.y, fallbackPos.z);
                }
            }

            Vector2 first = candidates[0];
            return new Vector3(first.x, first.y, fallbackPos.z);
        }

        private static TerrainObject FindBestBunkForPlayerCoSleep(HumanCharacterController player, out bool pickedUpper)
        {
            pickedUpper = true;
            if (player == null) return null;

            Vector2 pPos = player.transform.position;
            float maxDist = RvManager.IsLocalPlayerInsideAnyRv ? 8.5f : 4.2f;
            float bestDist = float.MaxValue;
            TerrainObject bestBed = null;
            bool bestSlotUpper = true;
            int localPid = GetLocalNetPlayerId();

            var rvRef = RvManager.IsLocalPlayerInsideAnyRv ? RvManager.LocalPlayerCurrentRv : null;
            var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>(false);
            if (all == null) return null;

            for (int i = 0; i < all.Length; i++)
            {
                var to = all[i];
                if (!IsReadyBunkBed(to)) continue;
                Vector2 bPos = to.transform.position;
                float d = Vector2.Distance(pPos, bPos);
                bool insideSameRv = rvRef?.CabinCtrl != null && rvRef.CabinCtrl.IsWorldPointInsideCabinOrRoof(bPos);
                if (!insideSameRv && d > maxDist) continue;

                string guid = EnsureBedGuid(to);
                var occUpper = GetOccupancy(guid, 1);
                var occLower = GetOccupancy(guid, 0);
                bool upperFree = occUpper == null || occUpper.PlayerId == localPid;
                bool lowerFree = occLower == null || occLower.PlayerId == localPid;
                if (!upperFree && !lowerFree) continue;

                if (d < bestDist)
                {
                    bestDist = d;
                    bestBed = to;
                    // Auto-pick whichever free slot lets teammates share the bunk; host prefers upper, client prefers lower to naturally split!
                    bool preferUpper = true;
                    try { preferUpper = !ZedZone.Net.NetworkManager.isOnline || ZedZone.Net.NetworkManager.isHost; } catch { preferUpper = true; }
                    bestSlotUpper = preferUpper
                        ? (upperFree ? true : false)
                        : (lowerFree ? false : true);
                }
            }

            pickedUpper = bestSlotUpper;
            return bestBed;
        }

        private static TerrainObject FindBedByGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            if (_bedCache.TryGetValue(guid, out var cached) && cached?.Bed != null)
                return cached.Bed;

            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>(false);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        var to = all[i];
                        if (!IsReadyBunkBed(to)) continue;
                        string g = to.objectData.terrainObejctGUID;
                        if (string.Equals(g, guid, StringComparison.Ordinal))
                        {
                            EnsureBedCachedMasks(to, NormalizeDir(to.objectData.direction));
                            return to;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static bool IsReadyBunkBed(TerrainObject to)
        {
            if (to == null || to.objectData == null || !IsBunkBedAttrId(to.objectData.objectAttrId)) return false;
            if (to.isDestroyed || to.destroyedFlag || to.isLifted || to.IsLifted) return false;
            if (to.objectData.isPlayerBuilt && !to.objectData.craftFinishFlag && !to.IsBuildFinishApplied) return false;
            return true;
        }

        private static string EnsureBedGuid(TerrainObject to)
        {
            if (to?.objectData == null) return "";
            string guid = to.objectData.terrainObejctGUID;
            if (string.IsNullOrEmpty(guid))
            {
                guid = Guid.NewGuid().ToString("N");
                to.objectData.terrainObejctGUID = guid;
            }
            return guid;
        }

        private static int NormalizeDir(int raw) => ((raw % 4) + 4) % 4;

        private static BunkOccupancy GetOccupancy(string bedGuid, int slot)
        {
            if (string.IsNullOrEmpty(bedGuid)) return null;
            _occupancies.TryGetValue(bedGuid + "|" + slot, out var occ);
            return occ;
        }

        private static void ClaimOccupancy(string bedGuid, int slot, int playerId, string playerName, bool isFormal, Vector2 bedPos, int bedDir, bool broadcast, bool isPreClaim = false)
        {
            if (string.IsNullOrEmpty(bedGuid)) return;
            // Release any prior slot held by the same player on other/same beds first
            ReleaseAllByPlayer(playerId);

            var occ = new BunkOccupancy
            {
                BedGuid = bedGuid,
                Slot = slot,
                PlayerId = playerId,
                PlayerName = string.IsNullOrEmpty(playerName) ? RvL10n.L($"玩家{playerId}", $"玩家{playerId}", $"Player {playerId}") : playerName,
                IsFormalSleep = isFormal,
                IsPreClaim = isPreClaim,
                BedPos = bedPos,
                BedDir = bedDir,
                UpdatedAt = Time.unscaledTime,
            };
            _occupancies[bedGuid + "|" + slot] = occ;

            if (broadcast && IsOnlineAndReady())
            {
                int seq = unchecked(_seqCounter++);
                int stateFlag = isPreClaim ? 2 : (isFormal ? 1 : 0);
                string bPosStr = bedPos.x.ToString("F2", CultureInfo.InvariantCulture) + "," + bedPos.y.ToString("F2", CultureInfo.InvariantCulture);
                SendNetPayload($"{NET_PREFIX}CLAIM|{seq}|{playerId}|{B64(occ.PlayerName)}|{B64(bedGuid)}|{slot}|{stateFlag}|{bPosStr}|{bedDir}");
            }
        }

        private static void ReleaseOccupancyByPlayer(string bedGuid, int playerId, bool broadcast)
        {
            ReleaseAllByPlayer(playerId);
            if (broadcast && IsOnlineAndReady())
            {
                int seq = unchecked(_seqCounter++);
                SendNetPayload($"{NET_PREFIX}REL|{seq}|{playerId}|{B64(bedGuid ?? "")}");
            }
        }

        private static void ReleaseAllByPlayer(int playerId)
        {
            if (_occupancies.Count == 0) return;
            var rm = new List<string>();
            foreach (var kv in _occupancies)
            {
                if (kv.Value != null && kv.Value.PlayerId == playerId)
                    rm.Add(kv.Key);
            }
            for (int i = 0; i < rm.Count; i++)
                _occupancies.Remove(rm[i]);
        }

        private static void ApplySleepAnimBool(HumanCharacterController player, bool sleeping)
        {
            try
            {
                var anim = player?.animator;
                if (anim == null) return;
                if (!_sleepAnimParamChecked)
                {
                    _sleepAnimParamChecked = true;
                    var ps = anim.parameters;
                    if (ps != null)
                    {
                        for (int i = 0; i < ps.Length; i++)
                        {
                            var p = ps[i];
                            if (p == null) continue;
                            if (p.type == AnimatorControllerParameterType.Bool &&
                                (string.Equals(p.name, "isSleeping", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(p.name, "isSleep", StringComparison.OrdinalIgnoreCase)))
                            {
                                _sleepAnimParamName = p.name;
                                break;
                            }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(_sleepAnimParamName))
                    anim.SetBool(_sleepAnimParamName, sleeping);
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Multiplayer Sync (Silent NetChatSync Channel matching RvSecuritySystem)
        // ---------------------------------------------------------------------

        private static void TickJoinSync()
        {
            bool online = false;
            bool isClient = false;
            try
            {
                online = ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null;
                isClient = online && ZedZone.Net.NetworkManager.isClient && !ZedZone.Net.NetworkManager.isHost;
            }
            catch { online = false; isClient = false; }

            if (!online)
            {
                _wasOnline = false;
                _clientReqAt = -1f;
                _clientReqSent = false;
                return;
            }

            if (!_wasOnline)
            {
                _wasOnline = true;
                _clientReqSent = false;
                _clientReqAt = isClient ? Time.unscaledTime + 2.0f : -1f;
            }

            if (isClient && !_clientReqSent && _clientReqAt > 0f && Time.unscaledTime >= _clientReqAt && IsOnlineAndReady())
            {
                _clientReqSent = true;
                int seq = unchecked(_seqCounter++);
                SendNetPayload($"{NET_PREFIX}REQ|{seq}|{GetLocalNetPlayerId()}");
            }
        }

        internal static void HandleNetMessage(string raw, bool isOnHost)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
            string[] parts = raw.Substring(NET_PREFIX.Length).Split('|');
            if (parts.Length < 3) return;

            string cmd = parts[0];
            if (!int.TryParse(parts[1], out int seq)) return;
            if (!int.TryParse(parts[2], out int senderId)) return;

            int localId = GetLocalNetPlayerId();
            if (cmd == "REQ")
            {
                if (isOnHost && senderId != localId && RememberDedup("REQ|" + senderId + "|" + seq))
                {
                    BroadcastAllOccupancies();
                }
                return;
            }

            if (senderId == localId) return;
            string dk = cmd + "|" + senderId + "|" + seq;
            if (!RememberDedup(dk)) return;

            if (isOnHost)
                SendNetPayload(raw);

            if (cmd == "CLAIM" && parts.Length >= 9)
            {
                string pName = UnB64(parts[3]);
                string guid = UnB64(parts[4]);
                if (!int.TryParse(parts[5], out int slot)) return;
                bool isPreClaim = parts[6] == "2";
                bool formal = isPreClaim || parts[6] == "1";
                Vector2 bPos = Vector2.zero;
                string[] xy = parts[7].Split(',');
                if (xy.Length == 2)
                {
                    float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out bPos.x);
                    float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out bPos.y);
                }
                int.TryParse(parts[8], out int bDir);

                ClaimOccupancy(guid, slot, senderId, pName, formal, bPos, bDir, broadcast: false, isPreClaim: isPreClaim);
                var bed = FindBedByGuid(guid);
                if (bed != null)
                {
                    SyncBedRenderingAndMasks(bed);
                    RefreshPromptIfInRange(bed);
                }
            }
            else if (cmd == "REL" && parts.Length >= 4)
            {
                string guid = UnB64(parts[3]);
                ReleaseAllByPlayer(senderId);
                var bed = FindBedByGuid(guid);
                if (bed != null)
                {
                    SyncBedRenderingAndMasks(bed);
                    RefreshPromptIfInRange(bed);
                }
            }
        }

        private static void BroadcastAllOccupancies()
        {
            if (!IsOnlineAndReady()) return;
            foreach (var kv in _occupancies)
            {
                var o = kv.Value;
                if (o == null) continue;
                int seq = unchecked(_seqCounter++);
                int stateFlag = o.IsPreClaim ? 2 : (o.IsFormalSleep ? 1 : 0);
                string bPosStr = o.BedPos.x.ToString("F2", CultureInfo.InvariantCulture) + "," + o.BedPos.y.ToString("F2", CultureInfo.InvariantCulture);
                SendNetPayload($"{NET_PREFIX}CLAIM|{seq}|{o.PlayerId}|{B64(o.PlayerName)}|{B64(o.BedGuid)}|{o.Slot}|{stateFlag}|{bPosStr}|{o.BedDir}");
            }
        }

        private static bool IsOnlineAndReady()
        {
            return ZedRvDirectNet.IsOnline();
        }

        private static int GetLocalNetPlayerId()
        {
            try { return ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; }
            catch { return 0; }
        }

        private static string GetLocalPlayerDisplayName()
        {
            RvSecuritySystem.GetLocalPlayerIdentity(out _, out string disp);
            return string.IsNullOrEmpty(disp) ? RvL10n.L("房车成员", "房車成員", "RV Member") : disp;
        }

        private static void SendNetPayload(string payload)
        {
            try
            {
                if (IsOnlineAndReady())
                    ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static bool RememberDedup(string key)
        {
            if (!_dedupKeys.Add(key)) return false;
            _dedupOrder.Enqueue(key);
            while (_dedupOrder.Count > 160)
                _dedupKeys.Remove(_dedupOrder.Dequeue());
            return true;
        }

        private static string B64(string s) => string.IsNullOrEmpty(s) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

        private static string UnB64(string b)
        {
            if (string.IsNullOrEmpty(b)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b)); }
            catch { return ""; }
        }
    }
}
