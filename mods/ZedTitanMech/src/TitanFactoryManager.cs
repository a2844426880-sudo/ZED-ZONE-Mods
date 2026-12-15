using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    internal sealed class TitanFactoryPowerInfo
    {
        public bool HasGridConnection;
        public bool IsPowered;
        public string StatusTextCn;
        public Vector2 NearestNodePos;
        public bool HasNodePos;
    }

    internal sealed class TitanOwnedItemRef
    {
        public ItemData Item;
        public InventoryData OwnerInventory;
        public int ItemId;
        public int RemainingOrPct;
        public string SourceLabel;
    }

    internal static class TitanFactoryManager
    {
        internal const int FACTORY_ATTR_ID = TitanModularCatalog.FACTORY_BUILDING_ATTR_ID;
        internal const float POWER_SCAN_RADIUS = 16f;
        internal const float CONTAINER_SCAN_RADIUS = 12f;
        internal const float DOCK_SCAN_RADIUS = 5.4f;

        private static readonly Vector2 GantryColliderSize = new Vector2(6.10f, 1.35f);
        private static readonly Vector2 GantryColliderOffset = new Vector2(0f, 1.85f);
        private static readonly Vector2 GantryVisualOffset = new Vector2(0f, 2.00f);

        private const int StageLayer = 19;
        private const float StageBaseX = -5200f;
        private const float StageBaseY = 5200f;
        private const float StageStride = -75f;

        private sealed class GantryVisualRig
        {
            public int Slot;
            public IntPtr Ptr;
            public GameObject StageRoot;
            public Camera OffscreenCam;
            public RenderTexture Rt;
            public GameObject MeshHost;
            public MeshFilter GantryMf;
            public MeshRenderer GantryMr;
            public Material MeshMat;
            public GameObject WorldQuadGo;
            public MeshRenderer QuadMr;
            public Material QuadMat;
            public GameObject WireGo;
            public LineRenderer WireLr;
            public bool CurrentDocked;
            public bool CurrentPowered;
            public bool HasRenderedOnce;
        }

        private static bool _attrInjected;
        private static bool _loggedGantryLitMatOnce;
        private static TerrainObjectAttr _factoryAttr;
        private static RecipeData _factoryRecipe;
        private static string _factoryRecipeSummary = "";

        private static readonly Dictionary<IntPtr, GantryVisualRig> _rigsByPtr = new Dictionary<IntPtr, GantryVisualRig>();
        private static readonly HashSet<int> _usedSlots = new HashSet<int>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _openActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _dismantleActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly HashSet<TerrainObject> _activeFactories = new HashSet<TerrainObject>();
        private static readonly Dictionary<IntPtr, string> _invSourceLabels = new Dictionary<IntPtr, string>();
        private static readonly HashSet<IntPtr> _builtVisualResetPtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, float> _nextVisualSyncAt = new Dictionary<IntPtr, float>();
        private static float _nextEmptyFallbackScanAt;
        private static bool _didEmptyFallbackScanOnce;

        internal static int LastTerminalInvCount { get; private set; }
        internal static int LastTotalInvCount { get; private set; }

        private static bool _aeBridgeResolved;
        private static Type _aeMgrType;
        private static FieldInfo _aeInstField;
        private static PropertyInfo _aeInstProp;
        private static MethodInfo _aeFindCovering;
        private static MethodInfo _aeFindNearest;
        private static MethodInfo _aeEnsureCache;
        private static MethodInfo _aeAppendInvs;
        private static MethodInfo _aeInvalidateSnap;
        private static float _nextAeWarnAt;
        private static float _nextStorageDiagAt;

        private static Mesh _unitQuadMesh;
        private static float _nextPeriodicScanAt;

        private static readonly string[] BlacklistContainerWords = new string[]
        {
            "尸", "骸", "骷髅", "遗体", "骨灰", "坟", "墓", "棺",
            "垃圾", "废墟", "瓦砾", "碎石", "残骸", "报废", "废铁堆", "土堆",
            "马桶", "便池", "巢", "corpse", "skeleton", "grave", "trash", "rubble", "toilet"
        };

        internal static bool IsFactoryAttrId(int id) => id == FACTORY_ATTR_ID;

        internal static TerrainObjectAttr GetFactoryAttr() => _factoryAttr;

        internal static RecipeData GetFactoryRecipe() => _factoryRecipe;

        internal static string GetFactoryName() => TitanL10n.L("重装泰坦总装龙门架", "重裝泰坦總裝龍門架", "Heavy Titan Assembly Gantry");

        internal static string GetFactoryDescription()
        {
            return TitanL10n.L(
                "泰坦机甲工程基地核心设施（需接通 16 米内发电机/电网进行锻造与维修）。" +
                "可停入并拆装 5 大模块（躯干/右臂武器/左肩挂架/机动下肢/动力炉心），支持整机一键拆解回包、专属重型弹药仓管理与全套部件制造。",
                "泰坦機甲工程基地核心設施（需接通 16 米內發電機/電網進行鍛造與維修）。" +
                "可停入並拆裝 5 大模組（軀幹/右臂武器/左肩掛架/機動下肢/動力爐心），支持整機一鍵拆解回包、專屬重型彈藥倉管理與全套部件製造。",
                "Heavy Titan engineering gantry (requires base power within 16m for crafting & full repair). " +
                "Dock a Titan Mech to swap all 5 modular slots, load heavy ordnance crates, apply 3D paint, or disassemble into carryable modules.");
        }

        internal static void RefreshFactoryLocalizedAttr()
        {
            try
            {
                if (_factoryAttr != null)
                {
                    string nm = GetFactoryName();
                    string desc = GetFactoryDescription();
                    _factoryAttr.chineseName = nm;
                    _factoryAttr.englishName = "Heavy Titan Assembly Gantry";
                    _factoryAttr.chineseDescription = desc;
                }
                foreach (var f in _activeFactories)
                {
                    if (f != null && f.gameObject != null && IsCompletedFactory(f))
                        EnsureFactoryInteractRegistered(f);
                }
            }
            catch { }
        }

        internal static Sprite GetFactoryIconSprite()
        {
            TitanModularCatalog.EnsureCatalogInitialized();
            TitanModularCatalog.LoadSpritesFromDisk();
            return TitanModularCatalog.FactoryIconSprite;
        }

        internal static Sprite GetFactoryDirectionSprite(bool isBlueprint)
        {
            TitanModularCatalog.EnsureCatalogInitialized();
            TitanModularCatalog.LoadSpritesFromDisk();
            return TitanModularCatalog.FactoryWorldPreviewSprite ?? TitanModularCatalog.FactoryIconSprite;
        }

        internal static void ResetSessionState()
        {
            try
            {
                var ptrs = new List<IntPtr>(_rigsByPtr.Keys);
                for (int i = 0; i < ptrs.Count; i++) DestroyRigByPtr(ptrs[i]);
                _rigsByPtr.Clear();
                _usedSlots.Clear();
                _activeFactories.Clear();
                _openActions.Clear();
                _dismantleActions.Clear();
                _invSourceLabels.Clear();
                _builtVisualResetPtrs.Clear();
                LastTerminalInvCount = 0;
                LastTotalInvCount = 0;
                _attrInjected = false;
                _factoryAttr = null;
                _factoryRecipe = null;
                _didEmptyFallbackScanOnce = false;
                _nextEmptyFallbackScanAt = 0f;
            }
            catch { }
        }

        internal static void EnsureFactoryAttrInjected()
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                TitanModularCatalog.EnsureItemsInjected();

                if (_attrInjected && _factoryAttr != null && gc.terrainObjectAttrDic.ContainsKey(FACTORY_ATTR_ID))
                    return;

                TerrainObjectAttr cloneBase = null;
                var sortedIds = new List<int>(gc.terrainObjectAttrDic.Count);
                foreach (var kv in gc.terrainObjectAttrDic) sortedIds.Add(kv.Key);
                sortedIds.Sort();

                for (int i = 0; i < sortedIds.Count; i++)
                {
                    int id = sortedIds[i];
                    if (id == FACTORY_ATTR_ID) continue;
                    var a = gc.terrainObjectAttrDic[id];
                    if (a == null || a.recipeData == null || string.IsNullOrEmpty(a.spriteName)) continue;
                    string cn = a.chineseName ?? "";
                    if (cn.Contains("工作台") || cn.Contains("机床") || cn.Contains("电台") || cn.Contains("电脑"))
                    {
                        cloneBase = a;
                        break;
                    }
                    if (cloneBase == null) cloneBase = a;
                }

                if (cloneBase == null) return;

                var recipe = BuildFactoryRecipeData();
                _factoryRecipe = recipe;

                TerrainObjectAttr attr = _factoryAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(cloneBase);
                attr.hideFlags = HideFlags.HideAndDontSave;
                attr.id = FACTORY_ATTR_ID;
                attr.chineseName = GetFactoryName();
                attr.englishName = "Heavy Titan Assembly Gantry";
                attr.chineseDescription = GetFactoryDescription();
                attr.spriteName = cloneBase.spriteName ?? "";
                attr.spriteCount = 1;
                attr.defaultHP = 2500f;
                attr.onHitParticleColor = new Color(0.86f, 0.62f, 0.24f, 1f);
                attr.colliderSize = GantryColliderSize;
                attr.spriteOffset = GantryVisualOffset;
                attr.hasPrefab = false;
                attr.hasCollision = true;
                attr.crossable = false;
                attr.isHollow = false;
                attr.generateShadow = false;
                attr.inSightColorUpdate = true;
                attr.destructible = true;
                attr.canMove = false;
                attr.weight = 45f;
                attr.isProductionObject = false;
                attr.electricConsuming = false;
                attr.unlockByDefault = true;
                attr.techGenre = TechGenre.Construction;
                attr.recipeData = recipe;

                _factoryAttr = attr;
                _attrInjected = true;

                gc.terrainObjectAttrDic[FACTORY_ATTR_ID] = attr;
                if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                {
                    gc.terrainObjectPrefabDic[FACTORY_ATTR_ID] = gc.defaultTerrainObjectPrefab;
                }

                if (gc.allTerrainObjectRecipeList != null)
                {
                    bool found = false;
                    for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                    {
                        var r = gc.allTerrainObjectRecipeList[i];
                        if (r != null && r.itemId == FACTORY_ATTR_ID)
                        {
                            gc.allTerrainObjectRecipeList[i] = recipe;
                            found = true;
                            break;
                        }
                    }
                    if (!found) gc.allTerrainObjectRecipeList.Add(recipe);
                }

                EnsureInGenreLists(gc, attr);
                ZedTitanMechPlugin.LogInfo($"Registered Base Mech Gantry 889550: recipe=[{_factoryRecipeSummary}]");
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogError("EnsureFactoryAttrInjected failed: " + ex.Message);
            }
        }

        internal static void EnsureInGenreLists(GameController gc, TerrainObjectAttr attr)
        {
            if (gc == null || gc.terrainObjectAttrTechGenreDic == null || attr == null) return;
            foreach (var g in new[] { TechGenre.Construction, TechGenre.Electricity })
            {
                if (!gc.terrainObjectAttrTechGenreDic.ContainsKey(g)) continue;
                var list = gc.terrainObjectAttrTechGenreDic[g];
                if (list == null) continue;
                bool exists = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].id == FACTORY_ATTR_ID)
                    {
                        list[i] = attr;
                        exists = true;
                        break;
                    }
                }
                if (!exists) list.Add(attr);
            }
        }

        private static RecipeData BuildFactoryRecipeData()
        {
            var resolved = TitanModularCatalog.ResolveIngredients(TitanModularCatalog.FactoryBuildingRecipeSpecs);
            var recipe = new RecipeData();
            recipe.itemId = FACTORY_ATTR_ID;
            recipe.outputItemNumber = 1;
            recipe.craftTime = 10f;
            recipe.fatigueCost = 5f;
            recipe.iqReqiared = 0f;
            recipe.craftReqiared = 0f;
            recipe.craftDifficultyLevel = 2;
            recipe.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();

            var summary = new System.Text.StringBuilder();
            for (int i = 0; i < resolved.Count; i++)
            {
                var ing = resolved[i];
                if (ing.ItemId < 0) continue;
                var rid = new RecipeItemData();
                rid.itemId = ing.ItemId;
                rid.itemNumber = ing.RequiredCount;
                recipe.recipeItems.Add(rid);
                if (summary.Length > 0) summary.Append(" + ");
                summary.Append(ing.Name).Append("x").Append(ing.RequiredCount);
            }
            _factoryRecipeSummary = summary.ToString();
            return recipe;
        }

        internal static void TrackFactoryObject(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.objectData.objectAttrId != FACTORY_ATTR_ID) return;
            _activeFactories.Add(obj);
            _nextVisualSyncAt[obj.Pointer] = 0f;
            SyncFactoryVisual(obj, false, true);
            if (IsCompletedFactory(obj))
            {
                IgnoreAllMechCollisionsForFactory(obj);
            }
        }

        internal static void UntrackFactoryObject(TerrainObject obj)
        {
            if (obj == null) return;
            _activeFactories.Remove(obj);
            try { DestroyRigByPtr(obj.Pointer); } catch { }
            try { _openActions.Remove(obj.Pointer); } catch { }
            try { _dismantleActions.Remove(obj.Pointer); } catch { }
            try { _builtVisualResetPtrs.Remove(obj.Pointer); } catch { }
            try { _nextVisualSyncAt.Remove(obj.Pointer); } catch { }
        }

        internal static void OnFactoryBuildGhostCreated(TerrainObject ghost)
        {
            if (ghost == null || ghost.objectData == null || ghost.objectData.objectAttrId != FACTORY_ATTR_ID) return;
            try
            {
                if (ghost.attr == null && _factoryAttr != null) ghost.attr = _factoryAttr;
                ghost.craftingColor = new Color(0.36f, 0.80f, 1.0f, 0.68f);
                ghost.defaultSpriteColor = Color.white;
            }
            catch { }
            _activeFactories.Add(ghost);
            SyncFactoryVisual(ghost, true);
        }

        internal static bool IsFactoryCurrentlyLifted(TerrainObject obj)
        {
            if (obj == null) return false;
            try
            {
                if (obj.isLifted || obj.IsLifted) return true;
            }
            catch { }
            try
            {
                var lifting = GameController.instance?.playerCharacter?.liftingTerrainObject;
                if (lifting != null && lifting.Pointer == obj.Pointer) return true;
            }
            catch { }
            return false;
        }

        internal static bool IsCompletedFactory(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.gameObject == null) return false;
            if (!obj.gameObject.activeInHierarchy || !obj.isInUse) return false;
            if (obj.objectData.objectAttrId != FACTORY_ATTR_ID) return false;
            if (obj.isDestroyed || obj.destroyedFlag || obj.isNetUnplacedBlueprint) return false;
            if (IsFactoryCurrentlyLifted(obj)) return false;
            return obj.objectData.craftFinishFlag || obj.IsBuildFinishApplied;
        }

        internal static void SyncFactoryVisual(TerrainObject obj, bool forceLiftedCheck, bool forceStateRefresh = false)
        {
            try
            {
                if (obj == null || obj.objectData == null || obj.objectData.objectAttrId != FACTORY_ATTR_ID) return;

                if (obj.attr == null && _factoryAttr != null) obj.attr = _factoryAttr;

                bool alive = obj.gameObject != null && obj.gameObject.activeInHierarchy && obj.isInUse && !obj.isDestroyed && !obj.destroyedFlag;
                bool lifted = forceLiftedCheck || IsFactoryCurrentlyLifted(obj);
                bool finished = !lifted && IsCompletedFactory(obj);

                var sr = obj.spriteRenderer;
                if (!alive || lifted || !finished)
                {
                    _builtVisualResetPtrs.Remove(obj.Pointer);
                    if (_rigsByPtr.TryGetValue(obj.Pointer, out var oldRig) && oldRig != null)
                    {
                        if (oldRig.WorldQuadGo != null && oldRig.WorldQuadGo.activeSelf) oldRig.WorldQuadGo.SetActive(false);
                        if (oldRig.WireGo != null && oldRig.WireGo.activeSelf) oldRig.WireGo.SetActive(false);
                    }
                    if (sr != null && alive)
                    {
                        if (!sr.enabled) sr.enabled = true;
                        Sprite sp = GetFactoryDirectionSprite(true);
                        if (sp != null && sr.sprite != sp) sr.sprite = sp;

                        Vector3 lp = sr.transform.localPosition;
                        if (Mathf.Abs(lp.x - GantryVisualOffset.x) > 0.04f || Mathf.Abs(lp.y - GantryVisualOffset.y) > 0.04f)
                        {
                            sr.transform.localPosition = new Vector3(GantryVisualOffset.x, GantryVisualOffset.y, lp.z);
                        }

                        if (lifted)
                        {
                            Color cur = sr.color;
                            bool blockedRed = (cur.r > 0.70f && cur.g < 0.50f && cur.b < 0.50f);
                            sr.color = blockedRed
                                ? new Color(1.0f, 0.28f, 0.28f, 0.78f)
                                : new Color(0.42f, 0.86f, 1.0f, 0.76f);
                        }
                        else
                        {
                            Color bpCol = new Color(0.36f, 0.80f, 1.0f, 0.68f);
                            obj.craftingColor = bpCol;
                            sr.color = bpCol;
                        }
                    }
                    return;
                }

                if (!_builtVisualResetPtrs.Contains(obj.Pointer))
                {
                    obj.defaultSpriteColor = Color.white;
                    if (sr != null) sr.color = Color.white;
                    _builtVisualResetPtrs.Add(obj.Pointer);
                }

                // Sync solid back-pillar collider dimensions so front concrete apron stays walk-in friendly
                if (obj.m_collider != null)
                {
                    if (!obj.m_collider.enabled) obj.m_collider.enabled = true;
                    if (obj.m_collider.isTrigger) obj.m_collider.isTrigger = false;
                    if ((obj.m_collider.size - GantryColliderSize).sqrMagnitude > 0.001f)
                        obj.m_collider.size = GantryColliderSize;
                    if ((obj.m_collider.offset - GantryColliderOffset).sqrMagnitude > 0.001f)
                        obj.m_collider.offset = GantryColliderOffset;
                }

                if (!TitanBlueprintLoader.EnsureLoaded(ZedTitanMechPlugin.ModDirectory) ||
                    TitanBlueprintLoader.FactoryEmptyMeshes.Count == 0)
                {
                    if (sr != null)
                    {
                        sr.enabled = true;
                        Sprite sp = GetFactoryDirectionSprite(false);
                        if (sp != null && sr.sprite != sp) sr.sprite = sp;
                        sr.color = Color.white;
                    }
                    return;
                }

                bool newlyCreatedRig = !_rigsByPtr.TryGetValue(obj.Pointer, out var rig) || rig == null || rig.StageRoot == null;
                rig = GetOrCreateRig(obj);
                if (rig == null) return;

                if (sr != null && sr.enabled) sr.enabled = false;
                if (rig.WorldQuadGo != null && !rig.WorldQuadGo.activeSelf)
                    rig.WorldQuadGo.SetActive(true);

                float now = Time.unscaledTime;
                bool dueStateSync = forceStateRefresh || newlyCreatedRig || !rig.HasRenderedOnce ||
                    !_nextVisualSyncAt.TryGetValue(obj.Pointer, out float nextAt) || now >= nextAt;

                if (dueStateSync)
                {
                    _nextVisualSyncAt[obj.Pointer] = now + 0.40f;
                    var dockedMech = FindDockedMech(obj);
                    bool docked = dockedMech != null;
                    var pInfo = EvaluateFactoryPower(obj);
                    bool powered = pInfo.IsPowered;

                    bool changedState = (rig.CurrentDocked != docked) || (rig.CurrentPowered != powered);
                    if (changedState)
                    {
                        ApplyFactoryRigState(rig, docked, powered);
                    }

                    UpdateWireLine(obj, rig, pInfo);

                    if (!rig.HasRenderedOnce || changedState)
                    {
                        rig.HasRenderedOnce = true;
                        if (rig.OffscreenCam != null) rig.OffscreenCam.Render();
                    }
                }

                // Sync sorting layer & order + ambient sight light color matching TerrainObject
                if (sr != null && rig.QuadMr != null)
                {
                    rig.WorldQuadGo.layer = obj.gameObject.layer;
                    rig.QuadMr.sortingLayerID = sr.sortingLayerID;
                    rig.QuadMr.sortingOrder = sr.sortingOrder;
                    if (rig.QuadMat != null)
                    {
                        Color lc = sr.color;
                        if (lc.b - lc.r > 0.25f || lc.a < 0.1f || (lc.r + lc.g + lc.b) < 0.05f)
                        {
                            sr.color = Color.white;
                            lc = Color.white;
                        }
                        Color syncCol = new Color(lc.r, lc.g, lc.b, 1f);
                        rig.QuadMat.color = syncCol;
                        if (rig.QuadMat.HasProperty("_Color")) rig.QuadMat.SetColor("_Color", syncCol);
                        if (rig.QuadMat.HasProperty("_BaseColor")) rig.QuadMat.SetColor("_BaseColor", syncCol);
                        if (rig.QuadMat.HasProperty("_RendererColor")) rig.QuadMat.SetColor("_RendererColor", syncCol);
                    }
                }
            }
            catch { }
        }

        internal static void UpdateAllFactories()
        {
            float now = Time.unscaledTime;
            if (!_attrInjected && now >= _nextPeriodicScanAt)
            {
                _nextPeriodicScanAt = now + 1.50f;
                EnsureFactoryAttrInjected();
            }

            // Avoid costly scene-wide FindObjectsOfType<TerrainObject>() when player is far from base; run fallback scan at most once
            if (_activeFactories.Count == 0 && !_didEmptyFallbackScanOnce && now >= _nextEmptyFallbackScanAt)
            {
                _didEmptyFallbackScanOnce = true;
                _nextEmptyFallbackScanAt = now + 12.0f;
                try
                {
                    var allObjs = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                    if (allObjs != null)
                    {
                        for (int i = 0; i < allObjs.Length; i++)
                        {
                            var to = allObjs[i];
                            if (to != null && to.objectData != null && to.objectData.objectAttrId == FACTORY_ATTR_ID)
                            {
                                _activeFactories.Add(to);
                            }
                        }
                    }
                }
                catch { }
            }

            if (_activeFactories.Count == 0) return;

            var playerTf = GameController.instance?.playerCharacter?.transform;
            bool hasPlayerPos = playerTf != null;
            Vector2 playerPos = hasPlayerPos ? (Vector2)playerTf.position : Vector2.zero;

            List<TerrainObject> dead = null;
            foreach (var f in _activeFactories)
            {
                if (f == null || f.objectData == null || f.gameObject == null || !f.isInUse || f.isDestroyed || f.destroyedFlag)
                {
                    if (dead == null) dead = new List<TerrainObject>();
                    dead.Add(f);
                    continue;
                }
                if (hasPlayerPos &&
                    _rigsByPtr.TryGetValue(f.Pointer, out var existingRig) &&
                    existingRig != null &&
                    existingRig.HasRenderedOnce &&
                    !IsFactoryCurrentlyLifted(f) &&
                    ((Vector2)f.transform.position - playerPos).sqrMagnitude > 4225f)
                {
                    continue;
                }
                bool stateDue = !_nextVisualSyncAt.TryGetValue(f.Pointer, out float nextAt) || now >= nextAt;
                SyncFactoryVisual(f, false, false);
                if (stateDue)
                {
                    if (IsCompletedFactory(f))
                    {
                        EnsureFactoryInteractRegistered(f);
                    }
                    else
                    {
                        if (f.interactSqrRange < 34f) f.interactSqrRange = 34f;
                        if (f.activeRange < 24f) f.activeRange = 24f;
                    }
                }
            }

            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                    UntrackFactoryObject(dead[i]);
            }
        }

        internal static void IgnoreFactoryCollisionsForMech(BasicVehicle mechVehicle)
        {
            if (mechVehicle == null || _activeFactories.Count == 0) return;
            var mechCols = mechVehicle.GetComponentsInChildren<Collider2D>(true);
            if (mechCols == null || mechCols.Length == 0) return;

            foreach (var f in _activeFactories)
            {
                if (!IsCompletedFactory(f) || f.m_collider == null) continue;
                for (int c = 0; c < mechCols.Length; c++)
                {
                    var mc = mechCols[c];
                    if (mc != null && !mc.isTrigger)
                        Physics2D.IgnoreCollision(mc, f.m_collider, true);
                }
            }
        }

        internal static void IgnoreAllMechCollisionsForFactory(TerrainObject factory)
        {
            if (factory == null || factory.m_collider == null) return;
            var mechs = TitanMechAttachment.GetAllActiveMechs();
            for (int i = 0; i < mechs.Count; i++)
            {
                var m = mechs[i];
                if (m == null || m.Vehicle == null) continue;
                var mechCols = m.Vehicle.GetComponentsInChildren<Collider2D>(true);
                if (mechCols == null) continue;
                for (int c = 0; c < mechCols.Length; c++)
                {
                    if (mechCols[c] != null && !mechCols[c].isTrigger)
                        Physics2D.IgnoreCollision(mechCols[c], factory.m_collider, true);
                }
            }
        }

        internal static TitanMechAttachment FindDockedMech(TerrainObject factory)
        {
            if (factory == null) return null;
            Vector2 fPos = factory.transform.position;
            int fz = factory.objectData != null ? factory.objectData.zLayer : 0;
            var list = TitanMechAttachment.GetAllActiveMechs();
            TitanMechAttachment best = null;
            float bestDist = DOCK_SCAN_RADIUS;
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                if (m == null || m.Vehicle == null || m.Vehicle.gameObject == null || !m.Vehicle.gameObject.activeInHierarchy || m.Vehicle.vehicleBodyWorkHP <= 0f) continue;
                int mz = m.Vehicle.vehicleData != null ? m.Vehicle.vehicleData.zLevel : 0;
                if (mz != fz) continue;
                float d = Vector2.Distance(fPos, m.Vehicle.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = m;
                }
            }
            return best;
        }

        internal static TitanFactoryPowerInfo EvaluateFactoryPower(TerrainObject factory)
        {
            var info = new TitanFactoryPowerInfo
            {
                HasGridConnection = false,
                IsPowered = false,
                StatusTextCn = TitanL10n.L("未接入电网 (16m 内无发电机/蓄电池)", "未接入電網 (16m 內無發電機/蓄電池)", "Offline (No generator/battery within 16m)"),
                HasNodePos = false,
            };

            if (!ZedTitanMechPlugin.CfgRequireFactoryPower.Value)
            {
                info.HasGridConnection = true;
                info.IsPowered = true;
                info.StatusTextCn = TitanL10n.L("电网就绪 (配置已开启免电模式)", "電網就緒 (配置已開啟免電模式)", "Power Ready (Free-Power Mode Enabled)");
                return info;
            }

            if (factory == null || factory.objectData == null) return info;

            try
            {
                Vector2 fPos = factory.transform.position;
                int fz = factory.objectData.zLayer;
                var pm = ProductionManager.instance;
                var activeNodes = TerrainObject_Production.activeObjects_Production;

                TerrainObject_Production nearest = null;
                float bestDist = POWER_SCAN_RADIUS;

                if (activeNodes != null)
                {
                    for (int i = 0; i < activeNodes.Count; i++)
                    {
                        var node = activeNodes[i];
                        if (node == null || node.objectData == null || node.gameObject == null || !node.gameObject.activeInHierarchy) continue;
                        if (!node.objectData.craftFinishFlag) continue;
                        if (node.objectData.zLayer != fz) continue;
                        float d = Vector2.Distance(fPos, node.transform.position);
                        if (d <= bestDist)
                        {
                            bestDist = d;
                            nearest = node;
                        }
                    }
                }

                if (nearest == null) return info;

                info.HasGridConnection = true;
                info.HasNodePos = true;
                info.NearestNodePos = nearest.transform.position;

                // 1) Check nearest node itself
                if (IsProductionNodeSupplyingPower(pm, nearest))
                {
                    info.IsPowered = true;
                    info.StatusTextCn = TitanL10n.L($"电网已通电 (距供电节点 {bestDist:F1}m)", $"電網已通電 (距供電節點 {bestDist:F1}m)", $"Grid Powered ({bestDist:F1}m to node)");
                    return info;
                }

                // 2) Check connected ElectricGrid members
                var targetPd = nearest.objectData.productionData ?? pm?.GetProductionDataById(nearest.objectData.productionObjectId);
                if (pm != null && pm.electricGrids != null && targetPd != null)
                {
                    for (int g = 0; g < pm.electricGrids.Count; g++)
                    {
                        var grid = pm.electricGrids[g];
                        if (grid == null) continue;
                        if (!GridContainsNode(grid, targetPd)) continue;

                        if (AnyGridSourcePowered(grid))
                        {
                            info.IsPowered = true;
                            info.StatusTextCn = TitanL10n.L($"基地电网供电正常 (经电杆互联 · {bestDist:F1}m)", $"基地電網供電正常 (經電桿互聯 · {bestDist:F1}m)", $"Base Grid Online ({bestDist:F1}m via poles)");
                            return info;
                        }
                    }
                }

                info.IsPowered = false;
                info.StatusTextCn = TitanL10n.L($"已接入电网 ({bestDist:F1}m)，但发电机未开机 / 蓄电池电量耗尽", $"已接入電網 ({bestDist:F1}m)，但發電機未開機 / 蓄電池電量耗盡", $"Grid Linked ({bestDist:F1}m) — Generator Off / Batteries Empty");
            }
            catch { }

            return info;
        }

        private static bool GridContainsNode(ProductionManager.ElectricGrid grid, ProductionData target)
        {
            if (grid == null || target == null) return false;
            IntPtr p = target.Pointer;
            bool CheckList(Il2CppSystem.Collections.Generic.List<ProductionData> list)
            {
                if (list == null) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].Pointer == p) return true;
                }
                return false;
            }
            return CheckList(grid.generators) || CheckList(grid.storages) || CheckList(grid.consumers) || CheckList(grid.poles);
        }

        private static bool AnyGridSourcePowered(ProductionManager.ElectricGrid grid)
        {
            if (grid.generators != null)
            {
                for (int i = 0; i < grid.generators.Count; i++)
                {
                    if (IsProductionDataPowered(grid.generators[i])) return true;
                }
            }
            if (grid.storages != null)
            {
                for (int i = 0; i < grid.storages.Count; i++)
                {
                    if (IsProductionDataPowered(grid.storages[i])) return true;
                }
            }
            return false;
        }

        private static bool IsProductionDataPowered(ProductionData pd)
        {
            if (pd == null) return false;
            return pd.isFurnaceBurning || pd.solarGenerationWatt > 0.5f || pd.storedWh > 1f || pd.reserveWattage > 0.5f;
        }

        private static bool IsProductionNodeSupplyingPower(ProductionManager pm, TerrainObject_Production node)
        {
            if (node == null || node.objectData == null) return false;
            if (!node.isPowerSwitchedOn) return false;
            var pd = node.objectData.productionData;
            if (pd == null && pm != null && !string.IsNullOrEmpty(node.objectData.productionObjectId))
            {
                pd = pm.GetProductionDataById(node.objectData.productionObjectId);
            }
            return IsProductionDataPowered(pd);
        }

        // ---------------------------------------------------------------------
        // Crafting & Container Material Helpers (Carried + Nearby 12m Storage)
        // ---------------------------------------------------------------------

        internal static bool IsItemLockedByMod(ItemData it)
        {
            if (it == null) return false;
            try
            {
                return string.Equals(it.GetProperty("AE_ITEM_LOCK"), "1", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        private static void LogAeWarnThrottled(string msg)
        {
            if (Time.unscaledTime < _nextAeWarnAt) return;
            _nextAeWarnAt = Time.unscaledTime + 10f;
            ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech][AEBridge] " + msg);
        }

        private static void ResolveAETerminalBridge()
        {
            if (_aeBridgeResolved) return;
            _aeBridgeResolved = true;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    if (!string.Equals(asms[i].GetName().Name, "AETerminal", StringComparison.OrdinalIgnoreCase)) continue;
                    _aeMgrType = asms[i].GetType("AETerminal.AETerminalManager", false);
                    break;
                }
                if (_aeMgrType == null) return;

                const BindingFlags bfStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                const BindingFlags bfInst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

                _aeInstField = _aeMgrType.GetField("Instance", bfStatic);
                _aeInstProp = _aeMgrType.GetProperty("Instance", bfStatic);
                _aeFindCovering = _aeMgrType.GetMethod("FindBuiltTerminalCoveringPoint", bfInst, null, new Type[] { typeof(Vector2), typeof(int) }, null);
                _aeFindNearest = _aeMgrType.GetMethod("FindNearestBuiltAeTerminal", bfInst, null, new Type[] { typeof(float) }, null);
                _aeEnsureCache = _aeMgrType.GetMethod("EnsureConnectedCacheFresh", bfInst, null, new Type[] { typeof(TerrainObject) }, null);
                _aeAppendInvs = _aeMgrType.GetMethod("AppendTerminalInventoriesToList", bfInst, null, new Type[] { typeof(Il2CppSystem.Collections.Generic.List<InventoryData>) }, null);
                _aeInvalidateSnap = _aeMgrType.GetMethod("InvalidateItemCountSnapshot", bfInst, null, Type.EmptyTypes, null);
            }
            catch (Exception ex)
            {
                LogAeWarnThrottled("ResolveAETerminalBridge 异常: " + ex.Message);
            }
        }

        private static object GetAETerminalManagerInstance()
        {
            ResolveAETerminalBridge();
            if (_aeMgrType == null) return null;
            try
            {
                if (_aeInstField != null) return _aeInstField.GetValue(null);
                if (_aeInstProp != null) return _aeInstProp.GetValue(null, null);
            }
            catch { }
            return null;
        }

        internal static void NotifyAETerminalSnapshotDirty()
        {
            try
            {
                object inst = GetAETerminalManagerInstance();
                if (inst != null && _aeInvalidateSnap != null)
                    _aeInvalidateSnap.Invoke(inst, null);
            }
            catch { }
        }

        internal static int CollectAETerminalInventories(TerrainObject factory, Action<InventoryData, string> addInv)
        {
            if (addInv == null) return 0;
            object inst = GetAETerminalManagerInstance();
            if (inst == null || _aeEnsureCache == null || _aeAppendInvs == null) return 0;

            try
            {
                TerrainObject termObj = null;
                var player = GameController.instance?.playerCharacter;

                if (_aeFindCovering != null)
                {
                    if (player != null)
                        termObj = _aeFindCovering.Invoke(inst, new object[] { (Vector2)player.transform.position, int.MinValue }) as TerrainObject;
                    if (termObj == null && factory != null)
                        termObj = _aeFindCovering.Invoke(inst, new object[] { (Vector2)factory.transform.position, int.MinValue }) as TerrainObject;
                }

                if (termObj == null && _aeFindNearest != null)
                {
                    termObj = _aeFindNearest.Invoke(inst, new object[] { 16f }) as TerrainObject;
                }

                if (termObj == null) return 0;

                _aeEnsureCache.Invoke(inst, new object[] { termObj });
                var aeList = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                _aeAppendInvs.Invoke(inst, new object[] { aeList });

                int addedCount = 0;
                for (int i = 0; i < aeList.Count; i++)
                {
                    var inv = aeList[i];
                    if (inv == null || inv.itemList == null || inv.isLocked) continue;
                    addInv(inv, "智能终端");
                    addedCount++;
                }
                return addedCount;
            }
            catch (Exception ex)
            {
                LogAeWarnThrottled("CollectAETerminalInventories 异常: " + ex.Message);
                return 0;
            }
        }

        internal static void NotifyInventoryMutated(InventoryData inv, ItemData changedItem, bool isAddition)
        {
            if (inv == null) return;
            try { inv.SetOccupyDataDirty(); } catch { }
            try { inv.RefreshTotalItemWeight(); } catch { }
            try { inv.NotifyDataChanged(true, changedItem, isAddition); }
            catch
            {
                try { inv.onChangeAction?.Invoke(inv); } catch { }
            }
            NotifyAETerminalSnapshotDirty();
        }

        internal static string GetInventorySourceLabel(InventoryData inv, int indexFallback)
        {
            if (inv != null && _invSourceLabels.TryGetValue(inv.Pointer, out string lbl) && !string.IsNullOrEmpty(lbl))
                return lbl;
            if (indexFallback == 0) return TitanL10n.L("随身", "隨身", "Pockets");
            if (inv != null && inv.isPlayerInventory) return TitanL10n.L("随身包", "隨身包", "Bag");
            return TitanL10n.L("基地储物箱", "基地儲物箱", "Base Crate");
        }

        internal static List<InventoryData> CollectAccessibleInventories(TerrainObject factory, TitanMechAttachment dockedMech)
        {
            var result = new List<InventoryData>(16);
            var seenPtrs = new HashSet<IntPtr>();
            _invSourceLabels.Clear();

            void AddInvTree(InventoryData inv, string sourceLabel, int depth)
            {
                if (inv == null || inv.itemList == null || inv.isLocked) return;
                if (!seenPtrs.Add(inv.Pointer)) return;
                result.Add(inv);
                _invSourceLabels[inv.Pointer] = sourceLabel;
                if (depth >= 2) return;

                string bagSuffix = TitanL10n.L("·包内", "·包內", "·Inner");
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0 || IsItemLockedByMod(it)) continue;
                    var sub = it.inventoryData;
                    if (sub != null && sub.itemList != null && sub.itemList.Count > 0 && !sub.isLocked)
                    {
                        string subLbl = sourceLabel.EndsWith(bagSuffix, StringComparison.Ordinal)
                            ? sourceLabel
                            : sourceLabel + bagSuffix;
                        AddInvTree(sub, subLbl, depth + 1);
                    }
                }
            }

            // 1) Player carried bags & pocket containers
            var gc = GameController.instance;
            var playerData = gc?.playerCharacter?.characterData;
            if (playerData != null)
            {
                var carried = playerData.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                    {
                        var ci = carried[i];
                        string lbl = i == 0
                            ? TitanL10n.L("随身", "隨身", "Pockets")
                            : (ci != null && ci.isPlayerInventory
                                ? TitanL10n.L("随身包", "隨身包", "Bag")
                                : TitanL10n.L("便携容器", "便攜容器", "Container"));
                        AddInvTree(ci, lbl, 0);
                    }
                }
            }

            // 2) Docked mech cargo trunk
            if (dockedMech != null && dockedMech.Vehicle != null && dockedMech.Vehicle.vehicleData != null)
            {
                AddInvTree(dockedMech.Vehicle.vehicleData.inventoryData, TitanL10n.L("机甲货舱", "機甲貨艙", "Mech Cargo"), 0);
            }

            // 3) Soft-reflected AETerminal connected containers & 14m vehicles (covering player / gantry / 16m fallback)
            LastTerminalInvCount = CollectAETerminalInventories(factory, (inv, lbl) => AddInvTree(inv, lbl, 0));

            // 4) Vanilla NearbyStorageLocator (player-centered nearby chests + AETerminal hook fallback)
            try
            {
                var nearbyInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(nearbyInvs);
                for (int i = 0; i < nearbyInvs.Count; i++)
                {
                    AddInvTree(nearbyInvs[i], TitanL10n.L("智能终端·附近箱", "智能終端·附近箱", "AE·Nearby"), 0);
                }
            }
            catch (Exception ex)
            {
                LogAeWarnThrottled("NearbyStorageLocator 采集异常: " + ex.Message);
            }

            // 5) Gantry-centered 12m world container fallback (supports standard furniture + production/fridge containers)
            if (factory != null && factory.objectData != null)
            {
                Vector2 fPos = factory.transform.position;
                int fz = factory.objectData.zLayer;
                try
                {
                    var objs = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                    if (objs != null)
                    {
                        for (int i = 0; i < objs.Length; i++)
                        {
                            var to = objs[i];
                            if (to == null || to.objectData == null || !to.gameObject.activeInHierarchy || !to.isInUse) continue;
                            if (to.isDestroyed || to.destroyedFlag || to.objectData.objectAttrId == FACTORY_ATTR_ID) continue;
                            if (to.objectData.zLayer != fz) continue;
                            if (Vector2.Distance(fPos, to.transform.position) > CONTAINER_SCAN_RADIUS) continue;

                            InventoryData inv = null;
                            try { NearbyStorageLocator.TryGetInventoryNoRoll(to, out inv); } catch { }
                            if (inv == null)
                                inv = to.objectData.inventoryData ?? to.objectData.productionData?.inventoryData1;
                            if (inv == null || inv.itemList == null || inv.isLocked) continue;

                            var attr = to.attr;
                            if (attr != null)
                            {
                                string nm = (attr.chineseName ?? "") + " " + (attr.englishName ?? "");
                                bool bad = false;
                                for (int k = 0; k < BlacklistContainerWords.Length; k++)
                                {
                                    if (nm.IndexOf(BlacklistContainerWords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        bad = true;
                                        break;
                                    }
                                }
                                if (bad) continue;
                            }
                            AddInvTree(inv, TitanL10n.L("基地储物箱", "基地儲物箱", "Base Crate"), 0);
                        }
                    }
                }
                catch { }
            }

            LastTotalInvCount = result.Count;
            return result;
        }

        internal static void LogStorageDiagnosticsOnce(TerrainObject factory, List<InventoryData> invs)
        {
            try
            {
                if (Time.unscaledTime < _nextStorageDiagAt) return;
                _nextStorageDiagAt = Time.unscaledTime + 1.0f;
                var parts = FindOwnedItems(invs, true, null);
                var ammos = FindOwnedItems(invs, false, null);
                ZedTitanMechPlugin.LogInfo(
                    $"[GantryStorage] 容器总计={invs?.Count ?? 0}（终端直连={LastTerminalInvCount}），识别机甲部件={parts.Count}，识别弹药箱={ammos.Count}");
            }
            catch { }
        }

        internal static Dictionary<int, int> CountMaterialsInInventories(List<InventoryData> invs)
        {
            var counts = new Dictionary<int, int>();
            if (invs == null) return counts;
            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null || inv.isLocked) continue;
                for (int j = 0; j < inv.itemList.Count; j++)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || IsItemLockedByMod(it)) continue; // IMPORTANT: ItemID 0 is valid Wood!
                    int qty = Mathf.RoundToInt(Mathf.Max(0f, it.itemNumberFloat));
                    if (qty <= 0) qty = 1;
                    counts.TryGetValue(it.itemId, out int cur);
                    counts[it.itemId] = cur + qty;
                }
            }
            return counts;
        }

        internal static bool HasAllIngredients(List<TitanResolvedIngredient> ings, Dictionary<int, int> counts)
        {
            if (ings == null) return true;
            for (int i = 0; i < ings.Count; i++)
            {
                var ing = ings[i];
                if (ing.ItemId < 0) return false;
                counts.TryGetValue(ing.ItemId, out int have);
                if (have < ing.RequiredCount) return false;
            }
            return true;
        }

        internal static bool ConsumeIngredients(List<InventoryData> invs, List<TitanResolvedIngredient> ings)
        {
            var counts = CountMaterialsInInventories(invs);
            if (!HasAllIngredients(ings, counts)) return false;

            for (int i = 0; i < ings.Count; i++)
            {
                int need = ings[i].RequiredCount;
                int targetId = ings[i].ItemId;
                for (int k = 0; k < invs.Count && need > 0; k++)
                {
                    var inv = invs[k];
                    if (inv == null || inv.itemList == null || inv.isLocked) continue;
                    for (int j = inv.itemList.Count - 1; j >= 0 && need > 0; j--)
                    {
                        var it = inv.itemList[j];
                        if (it == null || it.itemId != targetId || IsItemLockedByMod(it)) continue;
                        int have = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                        if (have <= need)
                        {
                            inv.RemoveItem(it, true);
                            NotifyInventoryMutated(inv, it, false);
                            need -= have;
                        }
                        else
                        {
                            it.itemNumberFloat = have - need;
                            NotifyInventoryMutated(inv, it, false);
                            need = 0;
                        }
                    }
                }
            }
            return true;
        }

        internal static List<TitanOwnedItemRef> FindOwnedItems(List<InventoryData> invs, bool wantParts, TitanSlotType? filterSlot = null)
        {
            TitanModularCatalog.EnsureItemsInjected();
            var list = new List<TitanOwnedItemRef>();
            if (invs == null) return list;

            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null || inv.isLocked) continue;
                string srcLbl = GetInventorySourceLabel(inv, i);
                for (int j = 0; j < inv.itemList.Count; j++)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || IsItemLockedByMod(it)) continue;

                    if (wantParts)
                    {
                        if (!TitanModularCatalog.PartsByItemId.TryGetValue(it.itemId, out var pdef) || pdef == null) continue;
                        if (filterSlot.HasValue && pdef.Slot != filterSlot.Value) continue;
                        int pct = pdef.Slot == TitanSlotType.Torso
                            ? Mathf.RoundToInt(TitanModularCatalog.GetTorsoHpRatio(it) * 100f)
                            : 100;
                        list.Add(new TitanOwnedItemRef
                        {
                            Item = it,
                            OwnerInventory = inv,
                            ItemId = it.itemId,
                            RemainingOrPct = pct,
                            SourceLabel = srcLbl,
                        });
                    }
                    else
                    {
                        if (!TitanModularCatalog.AmmosByItemId.TryGetValue(it.itemId, out var adef) || adef == null) continue;
                        int rem = TitanModularCatalog.GetCrateAmmoRemaining(it);
                        if (rem <= 0) continue;
                        list.Add(new TitanOwnedItemRef
                        {
                            Item = it,
                            OwnerInventory = inv,
                            ItemId = it.itemId,
                            RemainingOrPct = rem,
                            SourceLabel = srcLbl,
                        });
                    }
                }
            }
            return list;
        }

        internal static bool GiveItemToPlayerSafely(ItemData item, Vector2 fallbackDropPos)
        {
            if (item == null) return false;
            var gc = GameController.instance;
            if (gc != null)
            {
                try
                {
                    if (gc.AddItemToPlayer(item, true)) return true;
                }
                catch { }
                try
                {
                    int z = gc.playerCharacter?.characterData != null ? gc.playerCharacter.characterData.zLevel : (sbyte)0;
                    gc.DropItem(item, fallbackDropPos, 0f, 0f, false, 0f, (sbyte)z, 0);
                    return true;
                }
                catch { }
            }
            return false;
        }

        internal static bool RemoveSpecificItem(TitanOwnedItemRef itemRef)
        {
            if (itemRef == null || itemRef.Item == null || itemRef.OwnerInventory == null) return false;
            if (itemRef.OwnerInventory.isLocked || IsItemLockedByMod(itemRef.Item)) return false;
            try
            {
                int qty = Mathf.RoundToInt(itemRef.Item.itemNumberFloat);
                if (qty > 1)
                {
                    itemRef.Item.itemNumberFloat = qty - 1;
                    NotifyInventoryMutated(itemRef.OwnerInventory, itemRef.Item, false);
                    return true;
                }
                if (itemRef.OwnerInventory.RemoveItem(itemRef.Item, true))
                {
                    NotifyInventoryMutated(itemRef.OwnerInventory, itemRef.Item, false);
                    return true;
                }
                return false;
            }
            catch { return false; }
        }

        internal static TitanMechAttachment AssembleNewMechOnFactory(
            TerrainObject factory,
            TitanOwnedItemRef torsoRef,
            TitanOwnedItemRef legsRef,
            TitanOwnedItemRef coreRef,
            TitanOwnedItemRef rightArmRef,
            TitanOwnedItemRef leftShoulderRef,
            string liveryId)
        {
            if (factory == null || torsoRef == null || legsRef == null || coreRef == null) return null;
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(torsoRef.ItemId, out var tDef)) return null;
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(legsRef.ItemId, out var gDef)) return null;
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(coreRef.ItemId, out var cDef)) return null;

            if (TitanNetSync.IsClientOnly())
            {
                TitanNetSync.RequestClientAssembly(
                    factory, torsoRef, legsRef, coreRef, rightArmRef, leftShoulderRef, liveryId, "");
                return null;
            }

            float hpRatio = TitanModularCatalog.GetTorsoHpRatio(torsoRef.Item);
            string rId = "";
            if (rightArmRef != null && TitanModularCatalog.PartsByItemId.TryGetValue(rightArmRef.ItemId, out var rDef))
                rId = rDef.Id;
            string lId = "";
            if (leftShoulderRef != null && TitanModularCatalog.PartsByItemId.TryGetValue(leftShoulderRef.ItemId, out var lDef))
                lId = lDef.Id;

            if (!RemoveSpecificItem(torsoRef) || !RemoveSpecificItem(legsRef) || !RemoveSpecificItem(coreRef))
                return null;
            if (rightArmRef != null) RemoveSpecificItem(rightArmRef);
            if (leftShoulderRef != null) RemoveSpecificItem(leftShoulderRef);

            var loadout = new TitanLoadoutState
            {
                LiveryId = string.Equals(liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? "obsidian_guard" : "wasteland_olive",
                TorsoId = tDef.Id,
                RightArmId = rId,
                LeftShoulderId = lId,
                LegsId = gDef.Id,
                CoreId = cDef.Id,
            };

            Vector2 spawnPos = (Vector2)factory.transform.position + new Vector2(0f, -0.55f);
            int z = factory.objectData != null ? factory.objectData.zLayer : 0;
            var mech = TitanMechManager.SpawnTitanMechWithLoadout(spawnPos, z, loadout, hpRatio, 100f);
            if (mech != null)
            {
                SyncFactoryVisual(factory, false);
                TitanMechManager.ShowToast("泰坦机甲总装完毕！请在【弹药仓】装入对应重型弹药后即可登机出战。");
            }
            return mech;
        }

        internal static bool FullDisassembleMech(TitanMechAttachment mech, TerrainObject factory)
        {
            if (mech == null || mech.Vehicle == null) return false;
            var v = mech.Vehicle;
            if (v.driverCharacterController != null)
            {
                TitanMechManager.ShowToast("驾驶员仍在驾驶舱内，请先下机再拆解整台机甲！");
                return false;
            }

            if (TitanNetSync.IsClientOnly())
            {
                return TitanNetSync.RequestClientFullDisassemble(mech, factory);
            }

            Vector2 dropPos = factory != null ? (Vector2)factory.transform.position : (Vector2)v.transform.position;
            float hpRatio = mech.MaxHullHp > 1f ? Mathf.Clamp01(mech.CurrentHullHp / mech.MaxHullHp) : 1f;
            var st = mech.Loadout;

            foreach (TitanSlotType slot in new[] { TitanSlotType.Torso, TitanSlotType.RightArm, TitanSlotType.LeftShoulder, TitanSlotType.Legs, TitanSlotType.Core })
            {
                string pid = st.GetPartIdForSlot(slot);
                if (string.IsNullOrEmpty(pid)) continue;
                var partItem = TitanModularCatalog.CreatePartItemData(pid, slot == TitanSlotType.Torso ? hpRatio : 1f);
                GiveItemToPlayerSafely(partItem, dropPos);
            }

            for (int i = 0; i < st.AmmoRack.Count; i++)
            {
                var entry = st.AmmoRack[i];
                if (entry == null || string.IsNullOrEmpty(entry.AmmoId) || entry.Remaining <= 0) continue;
                var crate = TitanModularCatalog.CreateAmmoCrateItemData(entry.AmmoId, entry.Remaining);
                GiveItemToPlayerSafely(crate, dropPos);
            }
            st.AmmoRack.Clear();

            var trunk = v.vehicleData?.inventoryData;
            if (trunk != null && trunk.itemList != null)
            {
                for (int i = trunk.itemList.Count - 1; i >= 0; i--)
                {
                    var item = trunk.itemList[i];
                    if (item == null) continue;
                    trunk.RemoveItem(item, false);
                    GiveItemToPlayerSafely(item, dropPos);
                }
            }

            TitanMechManager.RemoveVehicleCleanly(v);
            if (factory != null) SyncFactoryVisual(factory, false);
            TitanMechManager.ShowToast("整机拆解完成！全部模块与剩余弹药箱已回收至背包/龙门架地面。");
            return true;
        }

        // ---------------------------------------------------------------------
        // Interaction Registration (F: Open Gantry, Y: Dismantle)
        // ---------------------------------------------------------------------

        internal static void EnsureFactoryInteractRegistered(TerrainObject factory)
        {
            try
            {
                if (!IsCompletedFactory(factory)) return;
                if (InteractManager.instance == null || factory.gameObject == null) return;
                var go = factory.gameObject;

                if (factory.interactSqrRange > 13.5f || factory.interactSqrRange < 8f) factory.interactSqrRange = 13.5f;
                if (factory.activeRange > 12f || factory.activeRange < 8f) factory.activeRange = 12f;

                if (!InteractManager.instance.HasInteractData(go))
                {
                    try { factory.TryAddDismantleInteract(); } catch { }
                    if (!InteractManager.instance.HasInteractData(go))
                    {
                        var iod = new InteractObjectData();
                        iod.interactObject = go;
                        iod.interactType = InteractType.TerrainObject;
                        iod.interactRange = 3.1f;
                        iod.maxPlayerInteractRange = 3.5f;
                        iod.mouseInteractRange = 3.1f;
                        iod.inSightInteractFlag = false;
                        iod.outOfRangeHint = false;
                        iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

                        var openEntry = new InteractData();
                        openEntry.interactStr = TitanL10n.L("打开重装泰坦总装龙门架", "打開重裝泰坦總裝龍門架", "Open Heavy Titan Gantry");
                        openEntry.interactButtonName = GetInteractButtonName();
                        openEntry.holdingTime = 0f;
                        openEntry.interactObjectTemp = go;
                        openEntry.interactAction = GetOrCreateOpenAction(factory);
                        iod.interactDataList.Add(openEntry);

                        InteractManager.instance.AddInteractObjectData(iod);
                    }
                }
                else
                {
                    var list = InteractManager.instance.interactObjectDataList;
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            var iod = list[i];
                            if (iod == null || iod.interactObject == null) continue;
                            var iGo = iod.interactObject.TryCast<GameObject>();
                            if (iGo != null && iGo.Pointer == go.Pointer)
                                InjectFactoryCardInteract(iod);
                        }
                    }
                }
            }
            catch { }
        }

        internal static void InjectFactoryCardInteract(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (to == null || to.objectData == null || !IsFactoryAttrId(to.objectData.objectAttrId)) return;

            if (IsCompletedFactory(to))
            {
                to.interactSqrRange = 13.5f;
                iod.interactRange = 3.1f;
                iod.maxPlayerInteractRange = 3.5f;
                iod.mouseInteractRange = 3.1f;
            }
            else
            {
                if (iod.interactRange < 5.2f) iod.interactRange = 5.2f;
                if (iod.maxPlayerInteractRange < 5.8f) iod.maxPlayerInteractRange = 5.8f;
                if (iod.mouseInteractRange < 5.5f) iod.mouseInteractRange = 5.5f;
            }
            iod.inSightInteractFlag = false;
            iod.outOfRangeHint = false;

            if (!IsCompletedFactory(to)) return;

            string openStr = TitanL10n.L("打开重装泰坦总装龙门架", "打開重裝泰坦總裝龍門架", "Open Heavy Titan Gantry");
            string disStr = TitanL10n.L("拆除重装泰坦总装龙门架", "拆除重裝泰坦總裝龍門架", "Dismantle Heavy Titan Gantry");
            var openAct = GetOrCreateOpenAction(to);
            var disAct = GetOrCreateDismantleAction(to);

            InteractData openEntry = null;
            bool hasDis = false;
            for (int i = iod.interactDataList.Count - 1; i >= 0; i--)
            {
                var d = iod.interactDataList[i];
                if (d == null || d.interactStr == null) continue;
                if (d.interactStr.Contains("建造") || d.interactStr.IndexOf("Build", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    iod.interactDataList.RemoveAt(i);
                    continue;
                }
                if (d.interactStr.Contains("拆除") || d.interactStr.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hasDis = true;
                    d.interactStr = disStr;
                    d.interactButtonName = GetDismantleButtonName();
                    if (d.holdingTime < 0.8f) d.holdingTime = 1.0f;
                    d.interactObjectTemp = go;
                    d.interactAction = disAct;
                }
                else if (d.interactStr.Contains("龙门架") || d.interactStr.Contains("龍門架") || d.interactStr.Contains("打开") || d.interactStr.Contains("打開") ||
                         d.interactStr.IndexOf("Gantry", StringComparison.OrdinalIgnoreCase) >= 0 || d.interactStr.IndexOf("Open", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    openEntry = d;
                    d.interactStr = openStr;
                    d.interactButtonName = GetInteractButtonName();
                    d.holdingTime = 0f;
                    d.interactObjectTemp = go;
                    d.interactAction = openAct;
                }
            }

            if (openEntry != null)
            {
                int curOpenIdx = iod.interactDataList.IndexOf(openEntry);
                if (curOpenIdx > 0)
                {
                    iod.interactDataList.RemoveAt(curOpenIdx);
                    iod.interactDataList.Insert(0, openEntry);
                }
            }
            else
            {
                var d = new InteractData();
                d.interactStr = openStr;
                d.interactButtonName = GetInteractButtonName();
                d.holdingTime = 0f;
                d.interactObjectTemp = go;
                d.interactAction = openAct;
                iod.interactDataList.Insert(0, d);
            }

            if (!hasDis)
            {
                var dd = new InteractData();
                dd.interactStr = disStr;
                dd.interactButtonName = GetDismantleButtonName();
                dd.holdingTime = 1.0f;
                dd.interactObjectTemp = go;
                dd.interactAction = disAct;
                iod.interactDataList.Add(dd);
            }
        }

        private static string GetInteractButtonName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey)) return GameConfigs.terrainObjectInteractKey; } catch { }
            try { if (!string.IsNullOrEmpty(GameConfigs.itemInteractKey)) return GameConfigs.itemInteractKey; } catch { }
            return "Interact";
        }

        private static string GetDismantleButtonName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.dismantleInteractKey)) return GameConfigs.dismantleInteractKey; } catch { }
            return "DismantleTerrainObject";
        }

        private static InteractManager.InteractDelegate GetOrCreateOpenAction(TerrainObject f)
        {
            if (!_openActions.TryGetValue(f.Pointer, out var act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => TitanFactoryUI.OpenAtFactory(f));
                _openActions[f.Pointer] = act;
            }
            return act;
        }

        private static InteractManager.InteractDelegate GetOrCreateDismantleAction(TerrainObject f)
        {
            if (!_dismantleActions.TryGetValue(f.Pointer, out var act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => DismantleFactorySafely(f));
                _dismantleActions[f.Pointer] = act;
            }
            return act;
        }

        private static void DismantleFactorySafely(TerrainObject factory)
        {
            if (factory == null) return;
            try
            {
                if (TitanFactoryUI.IsOpenForFactory(factory)) TitanFactoryUI.Close();
                UntrackFactoryObject(factory);
                try { InteractManager.instance?.RemoveInteract(factory.gameObject); } catch { }
                try { factory.DropBuildInputItems(); } catch { }
                try { factory.RemoveSilently(); } catch { }
                TitanMechManager.ShowToast("已拆除【重装泰坦总装龙门架】并返还建造成分。");
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Offscreen 3D Gantry Rig Construction & Cleanup
        // ---------------------------------------------------------------------

        private static int AllocateSlot()
        {
            for (int i = 0; i < 64; i++)
            {
                if (_usedSlots.Add(i)) return i;
            }
            return 63;
        }

        private static bool IsGoodLitMaterial(Material mat)
        {
            if (mat == null || mat.shader == null) return false;
            string shName = mat.shader.name ?? "";
            if (shName.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (shName.IndexOf("Hole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                shName.IndexOf("CircleTransparency", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return shName.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Material CreateLitGantryMaterial(TerrainObject obj, Texture tex, string matName)
        {
            Material mat = null;
            try
            {
                Shader litSh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
                if (litSh != null)
                    mat = new Material(litSh);
            }
            catch { }

            if (mat == null)
            {
                try
                {
                    Material src = null;
                    var srMat = obj?.spriteRenderer?.sharedMaterial;
                    if (IsGoodLitMaterial(srMat))
                        src = srMat;
                    else
                    {
                        var gc = GameController.instance;
                        if (gc != null)
                        {
                            if (IsGoodLitMaterial(gc.defaultMaterial))
                                src = gc.defaultMaterial;
                            else if (IsGoodLitMaterial(gc.characterDefaultMaterial))
                                src = gc.characterDefaultMaterial;
                        }
                    }
                    if (src != null)
                        mat = new Material(src);
                }
                catch { }
            }

            if (mat == null)
            {
                Shader fallbackSh = Shader.Find("Sprites/Default")
                    ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                    ?? Shader.Find("UI/Default");
                mat = new Material(fallbackSh != null ? fallbackSh : Shader.Find("Standard"));
            }

            mat.name = matName;
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_RendererColor")) mat.SetColor("_RendererColor", Color.white);
            if (tex != null)
            {
                mat.mainTexture = tex;
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            }

            if (!_loggedGantryLitMatOnce && string.Equals(matName, "TM_GantryLitQuadMat", StringComparison.Ordinal))
            {
                _loggedGantryLitMatOnce = true;
                ZedTitanMechPlugin.LogInfo($"龙门架 3D 世界面片受光材质就绪: shader={mat.shader?.name ?? "null"}");
            }
            return mat;
        }

        private static GantryVisualRig GetOrCreateRig(TerrainObject obj)
        {
            if (_rigsByPtr.TryGetValue(obj.Pointer, out var existing) && existing != null && existing.StageRoot != null)
                return existing;

            int slot = AllocateSlot();
            float sx = StageBaseX + slot * StageStride;

            var stageRoot = new GameObject($"TM_FactoryStage_{slot}");
            stageRoot.hideFlags = HideFlags.HideAndDontSave;
            stageRoot.layer = StageLayer;
            stageRoot.transform.position = new Vector3(sx, StageBaseY, 0f);

            var camGo = new GameObject("FactoryOffscreenCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            camGo.layer = StageLayer;
            camGo.transform.SetParent(stageRoot.transform, false);
            // Pitch=36 deg looking at target (0, 2.05, 0) from 12m back -> (0, 2.05 + 12*sin36, -12*cos36)
            camGo.transform.localPosition = new Vector3(0f, 9.1034f, -9.7082f);
            camGo.transform.localRotation = Quaternion.Euler(36f, 0f, 0f);

            var rt = new RenderTexture(384, 384, 16, RenderTextureFormat.ARGB32);
            rt.name = $"TM_FactoryRT_{slot}";
            rt.filterMode = FilterMode.Point;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();

            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 4.00f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 36f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << StageLayer;
            cam.targetTexture = rt;

            var hostGo = new GameObject("GantryModelHost");
            hostGo.hideFlags = HideFlags.HideAndDontSave;
            hostGo.layer = StageLayer;
            hostGo.transform.SetParent(stageRoot.transform, false);
            hostGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var mf = hostGo.AddComponent<MeshFilter>();
            var mr = hostGo.AddComponent<MeshRenderer>();
            Shader meshSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            var meshMat = new Material(meshSh != null ? meshSh : Shader.Find("Standard"));
            meshMat.hideFlags = HideFlags.HideAndDontSave;
            mr.sharedMaterial = meshMat;

            var wqGo = new GameObject("TM_Gantry3DQuad");
            wqGo.hideFlags = HideFlags.HideAndDontSave;
            wqGo.transform.SetParent(obj.transform, false);
            wqGo.transform.localPosition = new Vector3(GantryVisualOffset.x, GantryVisualOffset.y, 0f);
            wqGo.transform.localScale = new Vector3(9.60f, 9.60f, 1f);

            var qMf = wqGo.AddComponent<MeshFilter>();
            qMf.sharedMesh = GetOrCreateUnitQuadMesh();
            var qMr = wqGo.AddComponent<MeshRenderer>();
            var quadMat = CreateLitGantryMaterial(obj, rt, "TM_GantryLitQuadMat");
            qMr.sharedMaterial = quadMat;

            var wireGo = new GameObject("TM_FactoryPowerWire");
            wireGo.hideFlags = HideFlags.HideAndDontSave;
            wireGo.transform.SetParent(obj.transform, false);
            var lr = wireGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.045f;
            lr.endWidth = 0.045f;
            var wMat = CreateLitGantryMaterial(obj, null, "TM_FactoryWireLitMat");
            lr.sharedMaterial = wMat;
            wireGo.SetActive(false);

            var rig = new GantryVisualRig
            {
                Slot = slot,
                Ptr = obj.Pointer,
                StageRoot = stageRoot,
                OffscreenCam = cam,
                Rt = rt,
                MeshHost = hostGo,
                GantryMf = mf,
                GantryMr = mr,
                MeshMat = meshMat,
                WorldQuadGo = wqGo,
                QuadMr = qMr,
                QuadMat = quadMat,
                WireGo = wireGo,
                WireLr = lr,
                CurrentDocked = false,
                CurrentPowered = false,
                HasRenderedOnce = false,
            };

            ApplyFactoryRigState(rig, false, false);
            _rigsByPtr[obj.Pointer] = rig;
            return rig;
        }

        private static void ApplyFactoryRigState(GantryVisualRig rig, bool docked, bool powered)
        {
            rig.CurrentDocked = docked;
            rig.CurrentPowered = powered;

            var srcDict = docked && TitanBlueprintLoader.FactoryDockedMeshes.Count > 0
                ? TitanBlueprintLoader.FactoryDockedMeshes
                : TitanBlueprintLoader.FactoryEmptyMeshes;
            if (srcDict.TryGetValue("factory_gantry", out var geom) && geom != null && geom.Mesh != null)
            {
                rig.GantryMf.sharedMesh = geom.Mesh;
            }
            if (TitanBlueprintLoader.Liveries.TryGetValue("wasteland_olive", out var pal) && pal != null)
            {
                rig.MeshMat.mainTexture = powered ? pal.AtlasLampOn : pal.AtlasLampOff;
            }
        }

        private static void UpdateWireLine(TerrainObject obj, GantryVisualRig rig, TitanFactoryPowerInfo pInfo)
        {
            if (rig.WireGo == null || rig.WireLr == null) return;
            if (!pInfo.HasGridConnection || !pInfo.HasNodePos)
            {
                if (rig.WireGo.activeSelf) rig.WireGo.SetActive(false);
                return;
            }
            if (!rig.WireGo.activeSelf) rig.WireGo.SetActive(true);
            Vector2 start = (Vector2)obj.transform.position + new Vector2(-2.62f, 3.45f);
            Vector2 end = pInfo.NearestNodePos + new Vector2(0f, 0.85f);
            rig.WireLr.SetPosition(0, new Vector3(start.x, start.y, 0f));
            rig.WireLr.SetPosition(1, new Vector3(end.x, end.y, 0f));
            Color col = pInfo.IsPowered ? new Color(0.28f, 0.88f, 1.0f, 0.85f) : new Color(0.32f, 0.34f, 0.38f, 0.65f);
            rig.WireLr.startColor = col;
            rig.WireLr.endColor = col;
            if (rig.QuadMr != null)
            {
                rig.WireLr.sortingLayerID = rig.QuadMr.sortingLayerID;
                rig.WireLr.sortingOrder = rig.QuadMr.sortingOrder - 1;
            }
        }

        private static void DestroyRigByPtr(IntPtr ptr)
        {
            if (!_rigsByPtr.TryGetValue(ptr, out var rig) || rig == null) return;
            _rigsByPtr.Remove(ptr);
            _usedSlots.Remove(rig.Slot);

            void DestroyObj(UnityEngine.Object o)
            {
                if (o != null) try { UnityEngine.Object.Destroy(o); } catch { }
            }

            if (rig.OffscreenCam != null) rig.OffscreenCam.targetTexture = null;
            DestroyObj(rig.WorldQuadGo);
            DestroyObj(rig.WireGo);
            DestroyObj(rig.StageRoot);
            DestroyObj(rig.MeshMat);
            DestroyObj(rig.QuadMat);
            if (rig.Rt != null)
            {
                try { rig.Rt.Release(); } catch { }
                DestroyObj(rig.Rt);
            }
        }

        private static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "TM_FactoryUnitQuad";
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetVertices((Il2CppStructArray<Vector3>)new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            });
            m.SetUVs(0, (Il2CppStructArray<Vector2>)new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            });
            m.SetTriangles((Il2CppStructArray<int>)new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.normals = (Il2CppStructArray<Vector3>)new[]
            {
                Vector3.back,
                Vector3.back,
                Vector3.back,
                Vector3.back,
            };
            m.colors = (Il2CppStructArray<Color>)new[]
            {
                Color.white,
                Color.white,
                Color.white,
                Color.white,
            };
            m.RecalculateBounds();
            _unitQuadMesh = m;
            return _unitQuadMesh;
        }
    }
}
