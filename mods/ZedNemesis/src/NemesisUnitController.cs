using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedNemesis
{
    public sealed class NemesisUnitController : MonoBehaviour
    {
        internal static readonly Dictionary<IntPtr, NemesisUnitController> ByHostPtr = new Dictionary<IntPtr, NemesisUnitController>();
        internal static readonly List<NemesisUnitController> LiveUnits = new List<NemesisUnitController>(24);

        private ZombieController _host;
        private NemesisEnemyDef _def;
        private NemesisPaperDollRig _rig;

        private readonly List<Renderer> _vanillaRenderers = new List<Renderer>(16);
        private float _hpScale = 1.0f;
        private float _dmgScale = 1.0f;

        private float _aimDeg = 12f;
        private float _walkPhase;
        private Vector2 _desiredVel;
        private Vector2 _curVel;
        private float _facingAngleDeg = 12f;

        private float _hitFlashTimer;
        private float _stunUntil;
        private float _guardBrokenUntil;
        private float _overheatUntil;
        private float _empBlockedUntil;
        private float _sacsRupturedFlag;

        private float _attackCooldown = 1.0f;
        private float _secondaryCooldown = 2.5f;
        private float _strafeSign = 1f;
        private float _strafeSwapTimer = 2.0f;

        // Specific boss/enemy ability sub-states
        private bool _sniperAiming;
        private float _sniperAimTimer;
        private LineRenderer _telegraphLr;
        private int _cachedRenderLayer;
        private int _cachedSortingLayerId;

        private bool _behemothWindup;
        private bool _behemothCharging;
        private float _behemothTimer;
        private Vector2 _behemothChargeDir;

        private bool _houndPouncing;
        private float _houndPounceTimer;
        private float _houndVoltTick;

        // Iron War Hound (K9) diplomacy, overhead marker & citadel 5-stage training state
        private string _siteId;
        private bool _hasTrainingZone;
        private Vector2 _trainTrainerPos;
        private Vector2 _trainTargetPos;
        private Vector2[] _trainRunWaypoints;
        private int _trainDogIndex;
        private NemesisHumanUnit _trainerHuman;
        private int _trainStage;
        private float _trainStageTimer;
        private float _trainMoveTimeout;
        private int _trainWaypointIdx;
        private bool _trainStageActionDone;
        private float _dogBarkCooldown;
        private float _dogBiteCooldown;
        private float _dogPounceCooldown;
        private float _dogBubbleCooldown;
        private float _dogBarkPoseUntil;
        private float _dogPatrolWaitTimer;
        private bool _hasDogPatrolOrigin;
        private Vector2 _dogPatrolOrigin;
        private Vector2 _dogPatrolWaypoint;
        private static float _lastDogBubbleGlobalTime = -99f;
        private bool _dogForceHostilePlayer;
        private NemesisRigSubPose _rigSubPose = NemesisRigSubPose.Normal;
        private GameObject _factionMarkerGo;
        private SpriteRenderer _factionMarkerSr;
        private bool _lastMarkerHostile;

        private float _rearDamageAccum;
        private float _reactiveWinStart = -99f;
        private float _reactiveWinOut;
        private bool _tookCombatDamage;
        private bool _deathHandled;
        private float _corpseFadeTimer = -1f;
        private float _collapseAnim;

        private int _hostOrigSpriteLayer = -1;
        private int _hostOrigSortLayerId;
        private int _hostOrigOrder = 20;
        private Quaternion _hostSpriteRot = Quaternion.identity;
        private float _hostSpriteZ;
        private float _vanillaRescanTimer = 0.25f;
        private int _vanillaRescanLeft = 6;
        private static int _buildingLayer = -2;
        private static int _doorsLayer = -2;

        [HideFromIl2Cpp]
        internal ZombieController GetHost() => _host;

        [HideFromIl2Cpp]
        internal NemesisEnemyDef GetDef() => _def;

        internal string SiteId { [HideFromIl2Cpp] get => _siteId; }

        [HideFromIl2Cpp]
        internal bool IsDeadOrDying() => _deathHandled || _host == null || _host.deadFlag;

        [HideFromIl2Cpp]
        internal void ConfigureIronHoundTraining(
            string siteId,
            Vector2 trainerPos,
            Vector2 targetPos,
            Vector2[] waypoints,
            int dogIndex,
            NemesisHumanUnit trainer)
        {
            _siteId = siteId ?? string.Empty;
            _hasTrainingZone = true;
            _trainTrainerPos = trainerPos;
            _trainTargetPos = targetPos;
            _trainRunWaypoints = waypoints;
            _trainDogIndex = Mathf.Max(0, dogIndex);
            _trainerHuman = trainer;

            // Stagger stages across multiple dogs so K9 drill looks natural rather than robotic sync
            int mod = _trainDogIndex % 3;
            _trainStage = mod == 0 ? 1 : (mod == 1 ? 2 : 0);
            _trainStageTimer = mod == 0 ? 2.6f : (mod == 1 ? 2.2f : 0f);
            _trainMoveTimeout = 7.5f;
            _trainWaypointIdx = 0;
            _trainStageActionDone = false;
        }

        [HideFromIl2Cpp]
        internal bool IsIronHoundHostileToPlayer()
        {
            if (_def == null || _def.Kind != NemesisKind.IronWarHound) return false;
            if (_dogForceHostilePlayer || NemesisFactionDiplomacy.WantedStars > 0) return true;
            if (!string.IsNullOrEmpty(_siteId))
            {
                var site = NemesisIronCitadel.GetSiteById(_siteId);
                if (site != null && site.AlarmActive) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal void NotifyDamagedByPlayer()
        {
            _dogForceHostilePlayer = true;
        }

        [HideFromIl2Cpp]
        internal void TriggerRedCombatFromAlarm(BasicCharacterController target, Vector2 intrudePos)
        {
            if (IsDeadOrDying()) return;
            var player = GameController.instance?.playerCharacter;
            if (target != null && player != null && target.Pointer == player.Pointer)
            {
                _dogForceHostilePlayer = true;
            }
            _houndPouncing = false;
            _rigSubPose = NemesisRigSubPose.DogBark;
            _dogBarkPoseUntil = Time.time + 0.45f;
            if (_dogBarkCooldown <= 0f && _host != null)
            {
                _dogBarkCooldown = 1.8f;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogBark, _host.transform.position, 0.56f);
                TryShowDogBubble("汪！发现入侵者！", 2.4f, 8f, urgent: true);
            }
        }

        [HideFromIl2Cpp]
        internal void CalmDownTowardPlayer()
        {
            _dogForceHostilePlayer = false;
            _houndPouncing = false;
            _rigSubPose = NemesisRigSubPose.Normal;
            _trainStage = 0;
            _trainStageTimer = 0f;
            _trainMoveTimeout = 6.5f;
            _trainStageActionDone = false;
        }

        [HideFromIl2Cpp]
        internal bool TryShowDogBubble(string line, float duration = 2.4f, float unitCooldown = 14f, bool urgent = false)
        {
            if (ZedNemesisPlugin.CfgEnableNpcStatusBubbles != null && !ZedNemesisPlugin.CfgEnableNpcStatusBubbles.Value)
                return false;
            if (IsDeadOrDying() || _host == null || string.IsNullOrEmpty(line))
                return false;

            var player = GameController.instance?.playerCharacter;
            if (player == null || player.deadFlag) return false;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            if (Vector2.Distance((Vector2)_host.transform.position, pPos) > 24f)
                return false;

            float now = Time.unscaledTime;
            if (!urgent)
            {
                if (_dogBubbleCooldown > 0f) return false;
                if (now - _lastDogBubbleGlobalTime < 3.4f) return false;
            }
            else
            {
                if (now - _lastDogBubbleGlobalTime < 1.6f) return false;
            }

            try
            {
                _host.ShowDialogueBubble(line, Mathf.Clamp(duration, 1.8f, 4.0f));
                _dogBubbleCooldown = unitCooldown;
                _lastDogBubbleGlobalTime = now;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public NemesisUnitController(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        internal static bool TryGet(BasicCharacterController ch, out NemesisUnitController unit)
        {
            unit = null;
            if (ch == null) return false;
            return ByHostPtr.TryGetValue(ch.Pointer, out unit) && unit != null;
        }

        [HideFromIl2Cpp]
        internal static void PruneDeadOrNull()
        {
            for (int i = LiveUnits.Count - 1; i >= 0; i--)
            {
                var u = LiveUnits[i];
                if (u == null || u._host == null)
                {
                    LiveUnits.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void ClearAllLive()
        {
            for (int i = LiveUnits.Count - 1; i >= 0; i--)
            {
                var u = LiveUnits[i];
                if (u != null && u.gameObject != null)
                {
                    try { Destroy(u.gameObject); } catch { }
                }
            }
            LiveUnits.Clear();
            ByHostPtr.Clear();
        }

        [HideFromIl2Cpp]
        internal void Bind(ZombieController host, NemesisEnemyDef def, float hpScale, float dmgScale)
        {
            _host = host;
            _def = def;
            _hpScale = Mathf.Max(0.1f, hpScale);
            _dmgScale = Mathf.Max(0.1f, dmgScale);
            _reactiveWinStart = -99f;
            _reactiveWinOut = 0f;

            if (!LiveUnits.Contains(this)) LiveUnits.Add(this);
            ByHostPtr[host.Pointer] = this;

            float scaledHp = Mathf.Round(def.BaseHp * _hpScale);
            try
            {
                if (host.characterData != null)
                {
                    host.characterData.characterName = NemesisCatalog.HostNamePrefix + def.Id;
                    host.characterData.camp = NemesisCatalog.GetCampId(def.Faction);
                    host.characterData.saveFlag = false;
                }
                host.maxHP = scaledHp;
                host.difficultyFullHP = scaledHp;
                host.hp = scaledHp;
                host.onHitDontChangeMaterial = true;
                host.updateColorFlag = false;
                host.buffImmuneToAcid = true;
                host.defaultMoveSpeed = def.MoveSpeed;
                if (host.ai != null) host.ai.enabled = false;
                if (host.animator != null) host.animator.enabled = false;
                DisableVanillaMutationSkills(host, true);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] Bind stats warning: " + ex.Message);
            }

            NemesisRenderHelper.CaptureFromVanillaHost(
                host,
                out _hostOrigSpriteLayer,
                out _hostOrigSortLayerId,
                out _hostOrigOrder,
                out _hostSpriteRot,
                out _hostSpriteZ);
            CacheAndHideVanillaRenderers();
            ExpandBigEnemyHitbox();

            _rig = new NemesisPaperDollRig(def.Id, def.VisualScale, def.WeaponScale);
            if (def.Kind == NemesisKind.IronWarHound && host != null)
            {
                _dogPatrolOrigin = host.transform.position;
                _hasDogPatrolOrigin = true;
            }
            SyncVisualRootPosition();
            CreateTelegraphLine();
            CreateIronHoundFactionMarkerIfNeeded();
            SyncSortingNow();
            _rig.RenderPose(_aimDeg, 0f, false, false, 0f);
        }

        [HideFromIl2Cpp]
        internal void ReapplyPostInitState()
        {
            if (_host == null || _def == null || _deathHandled || _host.deadFlag) return;
            try
            {
                if (_host.characterData != null)
                {
                    _host.characterData.characterName = NemesisCatalog.HostNamePrefix + _def.Id;
                    _host.characterData.camp = NemesisCatalog.GetCampId(_def.Faction);
                    _host.characterData.saveFlag = false;
                }
                float scaledHp = Mathf.Round(_def.BaseHp * _hpScale);
                _host.maxHP = scaledHp;
                _host.difficultyFullHP = scaledHp;
                if (!_tookCombatDamage)
                {
                    if (_host.characterData != null && _host.characterData.characterStatusData != null)
                    {
                        _host.characterData.characterStatusData.maxhp = scaledHp;
                        _host.characterData.characterStatusData.hp = scaledHp;
                    }
                    _host.hp = scaledHp;
                }
                _host.onHitDontChangeMaterial = true;
                _host.updateColorFlag = false;
                _host.buffImmuneToAcid = true;
                _host.defaultMoveSpeed = _def.MoveSpeed;
                if (_host.ai != null) _host.ai.enabled = false;
                if (_host.animator != null) _host.animator.enabled = false;
                DisableVanillaMutationSkills(_host, false);
                CacheAndHideVanillaRenderers();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void DisableVanillaMutationSkills(ZombieController host, bool firstBind)
        {
            if (host == null) return;
            try
            {
                host._mutationSkillsEnabled = false;
                host._captureCorpseForMutation = false;
                host.tentacleFlag = false;
                host.armTentacleFlag = 0;
                host.growTentacleRate = 0f;

                var tlr = host.TryCast<ZombieController_TentacleLongRange>();
                if (tlr != null)
                {
                    try { tlr.DestroyOwnTentacles(); } catch { }
                }
                if (firstBind)
                {
                    try { host.StopAllCoroutines(); } catch { }
                    try { host.DestroyParasiteTentaclesIfAny(); } catch { }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void CacheAndHideVanillaRenderers()
        {
            _vanillaRenderers.Clear();
            try
            {
                var allR = _host.GetComponentsInChildren<Renderer>(true);
                if (allR != null)
                {
                    for (int i = 0; i < allR.Length; i++)
                    {
                        var r = allR[i];
                        if (r != null)
                        {
                            r.enabled = false;
                            _vanillaRenderers.Add(r);
                        }
                    }
                }
                if (_host.skewShadow != null) _host.skewShadow.enabled = false;
                if (_host.shadowSprite != null) _host.shadowSprite.enabled = false;
                if (_host.shadowMaskClone != null) _host.shadowMaskClone.enabled = false;
                if (_host.shadowObj != null) _host.shadowObj.SetActive(false);
                if (_host.sortingGroupTemp != null) _host.sortingGroupTemp.enabled = false;
                if (_host.behindFillSortingGroup != null) _host.behindFillSortingGroup.enabled = false;
                _host.hideOutsideSightFlag = false;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private Vector3 GetVisualGroundPosition()
        {
            if (_host == null) return Vector3.zero;
            Vector3 p = _host.transform.position;
            try
            {
                p += _host.standVisualOffset;
            }
            catch { }
            p.z = _hostSpriteZ;
            return p;
        }

        [HideFromIl2Cpp]
        private void SyncVisualRootPosition()
        {
            if (_rig == null || _host == null) return;
            try
            {
                if (_host.spriteParent != null)
                {
                    _hostSpriteRot = _host.spriteParent.rotation;
                    _hostSpriteZ = _host.spriteParent.position.z;
                }
            }
            catch { }
            _rig.SyncWorldTransform(GetVisualGroundPosition(), _hostSpriteRot);
        }

        [HideFromIl2Cpp]
        private void ExpandBigEnemyHitbox()
        {
            if (_def == null || _host == null) return;
            try
            {
                var torsoCol = _host.rangedAimTorsoCollider;
                if (torsoCol != null && torsoCol.gameObject != null && torsoCol.gameObject.layer != _host.gameObject.layer)
                {
                    var extraGo = new GameObject("NemesisHitbox");
                    extraGo.hideFlags = HideFlags.HideAndDontSave;
                    extraGo.layer = torsoCol.gameObject.layer;
                    extraGo.transform.SetParent(transform, false);
                    var box = extraGo.AddComponent<BoxCollider2D>();
                    box.isTrigger = false;
                    float gScale = ZedNemesisPlugin.CfgGlobalVisualScale != null
                        ? Mathf.Clamp(ZedNemesisPlugin.CfgGlobalVisualScale.Value, 0.5f, 2.5f)
                        : 1.0f;

                    switch (_def.Kind)
                    {
                        case NemesisKind.BioIronBehemoth:
                            box.size = new Vector2(2.35f, 3.50f) * gScale;
                            box.offset = new Vector2(0f, 1.75f) * gScale;
                            break;
                        case NemesisKind.BioAcidSpitter:
                            box.size = new Vector2(1.35f, 2.40f) * gScale;
                            box.offset = new Vector2(0f, 1.20f) * gScale;
                            break;
                        case NemesisKind.BioVoltHound:
                            box.size = new Vector2(1.65f, 1.25f) * gScale;
                            box.offset = new Vector2(0f, 0.62f) * gScale;
                            break;
                        case NemesisKind.IronWarHound:
                            box.size = new Vector2(1.45f, 1.05f) * gScale;
                            box.offset = new Vector2(0f, 0.50f) * gScale;
                            break;
                        case NemesisKind.RaiderWelder:
                            box.size = new Vector2(0.98f, 2.20f) * gScale;
                            box.offset = new Vector2(0f, 1.10f) * gScale;
                            break;
                        default:
                            box.size = new Vector2(0.78f, 1.95f) * gScale;
                            box.offset = new Vector2(0f, 0.98f) * gScale;
                            break;
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void CreateTelegraphLine()
        {
            if (_def == null) return;
            if (_def.Kind != NemesisKind.IronSniper && _def.Kind != NemesisKind.BioIronBehemoth) return;

            NemesisRenderHelper.ResolveSpriteLayerAndSorting(
                _host,
                _host != null ? (Vector2)_host.transform.position : Vector2.zero,
                _hostOrigSpriteLayer,
                _hostOrigSortLayerId,
                _hostOrigOrder,
                out int layer,
                out int sortLayerId,
                out _);

            Color c0 = _def.Kind == NemesisKind.IronSniper
                ? new Color(1.0f, 0.16f, 0.20f, 0.92f)
                : new Color(0.96f, 0.56f, 0.14f, 0.85f);
            Color c1 = _def.Kind == NemesisKind.IronSniper
                ? new Color(1.0f, 0.45f, 0.45f, 0.72f)
                : new Color(0.96f, 0.28f, 0.12f, 0.45f);
            float w = _def.Kind == NemesisKind.IronSniper ? 0.055f : 0.95f;

            _telegraphLr = NemesisCombatEffects.CreateWorldLine(
                "NemesisTelegraph_" + _def.Id, c0, c1, w, sortLayerId, layer, 380);
            _telegraphLr.gameObject.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void SyncSortingNow()
        {
            if (_rig == null || _host == null) return;
            NemesisRenderHelper.ResolveSpriteLayerAndSorting(
                _host,
                _host.transform.position,
                _hostOrigSpriteLayer,
                _hostOrigSortLayerId,
                _hostOrigOrder,
                out int rLayer,
                out int sLayerId,
                out int baseOrder);
            _cachedRenderLayer = rLayer;
            _cachedSortingLayerId = sLayerId;

            if (_telegraphLr != null)
            {
                _telegraphLr.gameObject.layer = rLayer;
                _telegraphLr.sortingLayerID = sLayerId;
            }

            Color tint = _hitFlashTimer > 0f
                ? new Color(1f, 0.42f, 0.38f, 1f)
                : (_stunUntil > Time.time ? new Color(0.68f, 0.92f, 1f, 1f) : Color.white);
            if (_corpseFadeTimer >= 0f)
            {
                float alpha = Mathf.Clamp01(_corpseFadeTimer / 1.5f);
                tint = new Color(0.7f, 0.7f, 0.7f, alpha);
            }

            _rig.SyncSortingAndLayer(rLayer, sLayerId, baseOrder, tint, _deathHandled);
            SyncIronHoundFactionMarker(rLayer, sLayerId, baseOrder);
        }

        [HideFromIl2Cpp]
        private void CreateIronHoundFactionMarkerIfNeeded()
        {
            if (_def == null || _def.Kind != NemesisKind.IronWarHound || _factionMarkerGo != null) return;
            try
            {
                Sprite spr = CharacterFactionMarker.ResolveSprite();
                if (spr == null) spr = CharacterFactionMarker.BuildFallbackSprite();
                if (spr == null) return;

                _factionMarkerGo = new GameObject("NemesisDogFactionMarker");
                _factionMarkerGo.hideFlags = HideFlags.HideAndDontSave;
                _factionMarkerSr = _factionMarkerGo.AddComponent<SpriteRenderer>();
                _factionMarkerSr.sprite = spr;
                try
                {
                    if (CharacterFactionMarker.s_material != null)
                        _factionMarkerSr.sharedMaterial = CharacterFactionMarker.s_material;
                }
                catch { }

                float worldW = spr.bounds.size.x;
                float targetW = 0.30f;
                float sc = worldW > 0.01f ? Mathf.Clamp(targetW / worldW, 0.15f, 2.2f) : 1.0f;
                _factionMarkerGo.transform.localScale = new Vector3(sc, sc, 1f);

                bool hostile = IsIronHoundHostileToPlayer();
                _lastMarkerHostile = hostile;
                _factionMarkerSr.color = hostile ? CharacterFactionMarker.colHostile : CharacterFactionMarker.colNeutral;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SyncIronHoundFactionMarker(int renderLayer, int sortLayerId, int baseOrder)
        {
            if (_factionMarkerGo == null || _factionMarkerSr == null || _host == null) return;
            if (_deathHandled || _host.deadFlag)
            {
                if (_factionMarkerGo.activeSelf) _factionMarkerGo.SetActive(false);
                return;
            }
            if (!_factionMarkerGo.activeSelf) _factionMarkerGo.SetActive(true);

            float yOff = 1.18f;
            try
            {
                if (CharacterFactionMarker.petHeight > 0.25f && CharacterFactionMarker.petHeight < 2.2f)
                    yOff = CharacterFactionMarker.petHeight;
            }
            catch { }

            Vector3 gp = GetVisualGroundPosition();
            _factionMarkerGo.transform.position = new Vector3(gp.x, gp.y + yOff, gp.z);
            _factionMarkerGo.layer = renderLayer;

            int resolvedSortLayerId = sortLayerId;
            try
            {
                if (!string.IsNullOrEmpty(CharacterFactionMarker.sortingLayer))
                {
                    int id = SortingLayer.NameToID(CharacterFactionMarker.sortingLayer);
                    if (id != 0) resolvedSortLayerId = id;
                }
            }
            catch { }

            _factionMarkerSr.sortingLayerID = resolvedSortLayerId;
            int minOrder = baseOrder + 50;
            try
            {
                minOrder = Mathf.Max(minOrder, CharacterFactionMarker.sortingOrder);
            }
            catch { }
            _factionMarkerSr.sortingOrder = minOrder;

            bool hostile = IsIronHoundHostileToPlayer();
            if (hostile != _lastMarkerHostile)
            {
                _lastMarkerHostile = hostile;
            }
            _factionMarkerSr.color = hostile ? CharacterFactionMarker.colHostile : CharacterFactionMarker.colNeutral;
        }

        public void Update()
        {
            if (_host == null || _def == null) return;
            if (Time.timeScale <= 0.001f) return;

            float dt = Time.deltaTime;
            if (_hitFlashTimer > 0f) _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);

            if (_vanillaRescanLeft > 0)
            {
                _vanillaRescanTimer -= dt;
                if (_vanillaRescanTimer <= 0f)
                {
                    _vanillaRescanTimer = 0.25f;
                    _vanillaRescanLeft--;
                    if (_hostOrigSpriteLayer < 0)
                    {
                        NemesisRenderHelper.CaptureFromVanillaHost(
                            _host,
                            out _hostOrigSpriteLayer,
                            out _hostOrigSortLayerId,
                            out _hostOrigOrder,
                            out _hostSpriteRot,
                            out _hostSpriteZ);
                    }
                    CacheAndHideVanillaRenderers();
                }
            }

            for (int i = 0; i < _vanillaRenderers.Count; i++)
            {
                var r = _vanillaRenderers[i];
                if (r != null && r.enabled) r.enabled = false;
            }

            if (_deathHandled)
            {
                _collapseAnim = Mathf.MoveTowards(_collapseAnim, 1f, dt * 4.5f);
                _corpseFadeTimer -= dt;
                SyncVisualRootPosition();
                SyncSortingNow();
                _rig?.RenderPose(_aimDeg, 0f, false, _sacsRupturedFlag > 0f, _collapseAnim);
                if (_telegraphLr != null && _telegraphLr.gameObject.activeSelf) _telegraphLr.gameObject.SetActive(false);
                if (_corpseFadeTimer <= 0f)
                {
                    CleanupAndDestroy();
                }
                return;
            }

            if (_host.deadFlag || _host.hp <= 0.01f)
            {
                HandleDeathOnce(_host.transform.position, Vector2.up);
                return;
            }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.deadFlag)
            {
                _desiredVel = Vector2.zero;
                SyncVisualRootPosition();
                SyncSortingNow();
                _rig?.RenderPose(_aimDeg, 0f, false, false, 0f);
                return;
            }

            _host.standVz = player.standVz;
            if (_host.ai != null && _host.ai.enabled) _host.ai.enabled = false;
            if (_host._mutationSkillsEnabled || _host.tentacleFlag)
            {
                DisableVanillaMutationSkills(_host, false);
            }

            TickBehavior(dt, gc, player);

            if (_curVel.sqrMagnitude > 0.08f)
            {
                float stepRate = Mathf.Clamp(_curVel.magnitude * 0.42f, 0.9f, 3.2f);
                _walkPhase = (_walkPhase + dt * stepRate) % 1.0f;
            }
            else
            {
                _walkPhase = 0f;
            }

            SyncVisualRootPosition();
            SyncSortingNow();
            ComputeVisualFlags(out bool spFx, out bool altSt);
            _rig?.RenderPose(_aimDeg, _walkPhase, spFx, altSt, 0f, _rigSubPose);
        }

        public void LateUpdate()
        {
            if (_host == null)
            {
                if (_rig != null)
                {
                    _rig.DestroyRig();
                    _rig = null;
                }
                return;
            }
            SyncVisualRootPosition();
        }

        public void FixedUpdate()
        {
            if (_host == null || _deathHandled)
            {
                if (_host != null && _host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                return;
            }
            var rb = _host.m_rigidbody;
            if (rb == null) return;

            float dt = Time.fixedDeltaTime;
            Vector2 tgt = Time.time < _stunUntil ? Vector2.zero : _desiredVel;
            _curVel = Vector2.Lerp(_curVel, tgt, Mathf.Clamp01(dt * 10f));
            rb.velocity = _curVel;
            try { _host.realVelocity = _curVel; } catch { }
        }

        [HideFromIl2Cpp]
        private void ComputeVisualFlags(out bool specialFx, out bool altState)
        {
            specialFx = false;
            altState = false;
            switch (_def.Kind)
            {
                case NemesisKind.IronSniper:
                    altState = _sniperAiming;
                    specialFx = _sniperAiming;
                    break;
                case NemesisKind.IronEmpEng:
                    altState = Time.time < _empBlockedUntil || _secondaryCooldown > 7.5f;
                    specialFx = _secondaryCooldown > 8.0f;
                    break;
                case NemesisKind.RaiderWelder:
                    altState = Time.time >= _guardBrokenUntil && _attackCooldown > 0.7f;
                    specialFx = Time.time >= _guardBrokenUntil && _curVel.sqrMagnitude > 1.2f;
                    break;
                case NemesisKind.BioAcidSpitter:
                    altState = _sacsRupturedFlag > 0f;
                    specialFx = _attackCooldown > 3.1f;
                    break;
                case NemesisKind.BioVoltHound:
                    altState = _houndPouncing;
                    specialFx = _houndPouncing || Time.time < _stunUntil;
                    break;
                case NemesisKind.IronWarHound:
                    altState = _houndPouncing;
                    specialFx = _houndPouncing || _rigSubPose == NemesisRigSubPose.DogPounce || _rigSubPose == NemesisRigSubPose.DogBark;
                    break;
                case NemesisKind.BioIronBehemoth:
                    altState = Time.time < _overheatUntil;
                    specialFx = _behemothWindup || _behemothCharging;
                    break;
            }
        }

        [HideFromIl2Cpp]
        private bool ResolveMutantTarget(
            GameController gc,
            HumanCharacterController player,
            Vector2 myPos,
            out BasicCharacterController targetChar,
            out BasicVehicle targetVeh,
            out Vector2 targetPos)
        {
            targetChar = null;
            targetVeh = null;
            targetPos = myPos;

            float bestD2 = 46f * 46f;
            int myCamp = (_host != null && _host.characterData != null) ? _host.characterData.camp : NemesisCatalog.CampBiotech;
            int myVz = _host != null ? _host.standVz : 0;

            if (player != null && !player.deadFlag && Mathf.Abs(player.standVz - myVz) <= 1)
            {
                bool pInVeh = player.isDriving && player.drivingVehicle != null;
                Vector2 pPos = pInVeh ? (Vector2)player.drivingVehicle.transform.position : (Vector2)player.transform.position;
                float d2 = (pPos - myPos).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    targetChar = player;
                    targetVeh = pInVeh ? player.drivingVehicle : null;
                    targetPos = pPos;
                }
            }

            // Target rival human Nemesis soldiers (camp 7101/7102/7103) when closer or fighting nearby
            var humans = NemesisHumanUnit.LiveHumans;
            for (int i = 0; i < humans.Count; i++)
            {
                var hu = humans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                if (hu.CampId == myCamp) continue;
                if (Mathf.Abs(hu.Host.standVz - myVz) > 1) continue;

                Vector2 hPos = hu.Host.transform.position;
                float d2 = (hPos - myPos).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    targetChar = hu.Host;
                    targetVeh = (hu.Host.isDriving && hu.Host.drivingVehicle != null) ? hu.Host.drivingVehicle : null;
                    targetPos = targetVeh != null ? (Vector2)targetVeh.transform.position : hPos;
                }
            }

            return targetChar != null;
        }

        [HideFromIl2Cpp]
        private void TickBehavior(float dt, GameController gc, HumanCharacterController player)
        {
            if (Time.time < _stunUntil)
            {
                _desiredVel = Vector2.zero;
                _houndPouncing = false;
                _rigSubPose = NemesisRigSubPose.Normal;
                HideTelegraph();
                return;
            }

            if (_def.Kind == NemesisKind.IronWarHound)
            {
                TickIronWarHoundBehavior(dt, gc, player);
                return;
            }

            Vector2 myPos = _host.transform.position;
            if (!ResolveMutantTarget(gc, player, myPos, out var targetChar, out var targetVeh, out var targetPos))
            {
                _desiredVel = Vector2.zero;
                HideTelegraph();
                return;
            }

            bool targetInVehicle = targetVeh != null;
            Vector2 toTarget = targetPos - myPos;
            float dist = toTarget.magnitude;
            Vector2 dirToTarget = dist > 0.01f ? (toTarget / dist) : Vector2.right;

            _strafeSwapTimer -= dt;
            if (_strafeSwapTimer <= 0f)
            {
                _strafeSwapTimer = UnityEngine.Random.Range(1.6f, 3.0f);
                _strafeSign = -_strafeSign;
            }

            if (dist > 46f)
            {
                MoveToward(dirToTarget, _def.MoveSpeed * 0.6f);
                FaceDirection(dirToTarget, dt * 360f);
                HideTelegraph();
                return;
            }

            _attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
            _secondaryCooldown = Mathf.Max(0f, _secondaryCooldown - dt);

            switch (_def.Kind)
            {
                case NemesisKind.IronSniper:
                    TickSniper(dt, gc, targetChar, targetVeh, myPos, targetPos, dist, dirToTarget, targetInVehicle);
                    break;
                case NemesisKind.IronEmpEng:
                    TickEmpEngineer(dt, gc, targetChar, targetVeh, myPos, targetPos, dist, dirToTarget);
                    break;
                case NemesisKind.RaiderWelder:
                    TickRaiderWelder(dt, gc, targetChar, targetVeh, myPos, targetPos, dist, dirToTarget, targetInVehicle);
                    break;
                case NemesisKind.BioAcidSpitter:
                    TickAcidSpitter(dt, targetChar, myPos, targetPos, dist, dirToTarget);
                    break;
                case NemesisKind.BioVoltHound:
                    TickVoltHound(dt, gc, targetChar, targetVeh, myPos, targetPos, dist, dirToTarget, targetInVehicle);
                    break;
                case NemesisKind.BioIronBehemoth:
                    TickIronBehemoth(dt, gc, targetChar, targetVeh, myPos, targetPos, dist, dirToTarget, targetInVehicle);
                    break;
            }
        }

        [HideFromIl2Cpp]
        private void TickIronWarHoundBehavior(float dt, GameController gc, HumanCharacterController player)
        {
            HideTelegraph();
            _attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
            _secondaryCooldown = Mathf.Max(0f, _secondaryCooldown - dt);
            _dogBarkCooldown = Mathf.Max(0f, _dogBarkCooldown - dt);
            _dogBiteCooldown = Mathf.Max(0f, _dogBiteCooldown - dt);
            _dogPounceCooldown = Mathf.Max(0f, _dogPounceCooldown - dt);
            _dogBubbleCooldown = Mathf.Max(0f, _dogBubbleCooldown - dt);

            Vector2 myPos = _host.transform.position;
            if (ResolveIronHoundTarget(gc, player, myPos, out var targetChar, out var targetVeh, out var targetPos))
            {
                TickIronWarHoundCombat(dt, player, targetChar, targetVeh, myPos, targetPos);
                return;
            }

            _houndPouncing = false;
            if (_hasTrainingZone)
            {
                TickIronWarHoundTraining(dt, myPos);
            }
            else
            {
                TickIronWarHoundWildPatrol(dt, myPos);
            }
        }

        [HideFromIl2Cpp]
        private bool ResolveIronHoundTarget(
            GameController gc,
            HumanCharacterController player,
            Vector2 myPos,
            out BasicCharacterController targetChar,
            out BasicVehicle targetVeh,
            out Vector2 targetPos)
        {
            targetChar = null;
            targetVeh = null;
            targetPos = myPos;

            float scanRange = _hasTrainingZone ? 22f : 24f;
            float bestD2 = scanRange * scanRange;
            int myVz = _host != null ? _host.standVz : 0;

            // 1. Player only becomes a target when hostile (WantedStars > 0, Site Alarm, or damaged by player)
            if (player != null && !player.deadFlag && IsIronHoundHostileToPlayer() && Mathf.Abs(player.standVz - myVz) <= 1)
            {
                bool pInVeh = player.isDriving && player.drivingVehicle != null;
                Vector2 pPos = pInVeh ? (Vector2)player.drivingVehicle.transform.position : (Vector2)player.transform.position;
                float d2 = (pPos - myPos).sqrMagnitude;
                if (d2 <= 28f * 28f)
                {
                    bestD2 = Mathf.Min(bestD2, d2);
                    targetChar = player;
                    targetVeh = pInVeh ? player.drivingVehicle : null;
                    targetPos = pPos;
                }
            }

            // 2. Rival elite human enemies (Raiders / Hostile Mercs)
            var humans = NemesisHumanUnit.LiveHumans;
            for (int i = 0; i < humans.Count; i++)
            {
                var hu = humans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                if (hu.CampId == NemesisCatalog.CampIronOrder) continue;
                if (Mathf.Abs(hu.Host.standVz - myVz) > 1) continue;
                if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(NemesisCatalog.CampIronOrder, hu.Host, null)) continue;

                bool inVeh = hu.Host.isDriving && hu.Host.drivingVehicle != null;
                Vector2 hPos = inVeh ? (Vector2)hu.Host.drivingVehicle.transform.position : (Vector2)hu.Host.transform.position;
                if (_hasTrainingZone && (hPos - _trainTargetPos).sqrMagnitude > 26f * 26f) continue;

                float d2 = (hPos - myPos).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    targetChar = hu.Host;
                    targetVeh = inVeh ? hu.Host.drivingVehicle : null;
                    targetPos = hPos;
                }
            }

            // 3. Rival Biotech mutants (ignore friendly Iron War Hounds)
            for (int i = 0; i < LiveUnits.Count; i++)
            {
                var mu = LiveUnits[i];
                if (mu == null || mu == this || mu.IsDeadOrDying()) continue;
                var mHost = mu.GetHost();
                if (mHost == null || mHost.deadFlag) continue;
                if (mu._def != null && mu._def.Faction == NemesisFaction.IronOrder) continue;
                if (Mathf.Abs(mHost.standVz - myVz) > 1) continue;

                Vector2 mPos = mHost.transform.position;
                if (_hasTrainingZone && (mPos - _trainTargetPos).sqrMagnitude > 26f * 26f) continue;

                float d2 = (mPos - myPos).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    targetChar = mHost;
                    targetVeh = null;
                    targetPos = mPos;
                }
            }

            // 4. Vanilla zombies and bandits wandering near base or dog patrol
            if (gc != null && gc.characterList != null)
            {
                var chars = gc.characterList;
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag) continue;
                    if (_host != null && ch.Pointer == _host.Pointer) continue;
                    if (player != null && ch.Pointer == player.Pointer) continue;
                    if (Mathf.Abs(ch.standVz - myVz) > 1) continue;
                    if (TryGet(ch, out var otherCtrl) && otherCtrl._def != null && otherCtrl._def.Faction == NemesisFaction.IronOrder) continue;
                    if (NemesisHumanUnit.TryGet(ch, out var otherHu) && otherHu.CampId == NemesisCatalog.CampIronOrder) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(NemesisCatalog.CampIronOrder, ch, null)) continue;

                    Vector2 cPos = ch.transform.position;
                    if (_hasTrainingZone && (cPos - _trainTargetPos).sqrMagnitude > 25f * 25f) continue;

                    float d2 = (cPos - myPos).sqrMagnitude;
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        targetChar = ch;
                        targetVeh = null;
                        targetPos = cPos;
                    }
                }
            }

            return targetChar != null;
        }

        [HideFromIl2Cpp]
        private void TickIronWarHoundCombat(
            float dt,
            HumanCharacterController player,
            BasicCharacterController target,
            BasicVehicle targetVeh,
            Vector2 myPos,
            Vector2 targetPos)
        {
            Vector2 toTarget = targetPos - myPos;
            float dist = toTarget.magnitude;
            Vector2 dir = dist > 0.01f ? (toTarget / dist) : Vector2.right;
            bool inVeh = targetVeh != null;
            float surfDist = GetSurfaceDistance(myPos, inVeh, targetVeh, dist);

            if (_dogBarkCooldown <= 0f && dist <= 22f)
            {
                _dogBarkCooldown = UnityEngine.Random.Range(4.2f, 7.0f);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogBark, myPos, 0.48f);
                _dogBarkPoseUntil = Time.time + 0.35f;
                if (player != null && target != null && target.Pointer == player.Pointer)
                {
                    TryShowDogBubble("汪！发现可疑入侵者！", 2.4f, 15f, urgent: false);
                }
            }

            if (_houndPouncing)
            {
                _houndPounceTimer -= dt;
                _rigSubPose = NemesisRigSubPose.DogPounce;
                MoveToward(_desiredVel.sqrMagnitude > 0.01f ? _desiredVel.normalized : dir, 10.6f);
                FaceDirection(dir, dt * 720f);
                if (surfDist <= 2.15f || _houndPounceTimer <= 0f)
                {
                    _houndPouncing = false;
                    _rigSubPose = NemesisRigSubPose.Normal;
                    if (surfDist <= 2.35f && _dogBiteCooldown <= 0f)
                    {
                        ExecuteIronHoundBite(player, target, myPos, targetPos, dir);
                    }
                }
                return;
            }

            FaceDirection(dir, dt * 640f);
            float weave = Mathf.Sin(Time.time * 4.5f + GetInstanceID());
            Vector2 perp = new Vector2(-dir.y, dir.x) * weave;
            if (surfDist > 1.45f)
            {
                MoveToward((dir + perp * 0.25f).normalized, _def.MoveSpeed * 1.12f);
            }
            else
            {
                _desiredVel = Vector2.zero;
            }

            _rigSubPose = (Time.time < _dogBarkPoseUntil) ? NemesisRigSubPose.DogBark : NemesisRigSubPose.Normal;

            if (_dogPounceCooldown <= 0f && surfDist >= 3.0f && surfDist <= 7.5f)
            {
                _dogPounceCooldown = 3.6f;
                _houndPouncing = true;
                _houndPounceTimer = 0.48f;
                _rigSubPose = NemesisRigSubPose.DogPounce;
                _desiredVel = dir * 10.6f;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogBark, myPos, 0.52f);
                return;
            }

            if (surfDist <= 2.15f && _dogBiteCooldown <= 0f)
            {
                ExecuteIronHoundBite(player, target, myPos, targetPos, dir);
            }
        }

        [HideFromIl2Cpp]
        private void ExecuteIronHoundBite(
            HumanCharacterController player,
            BasicCharacterController target,
            Vector2 myPos,
            Vector2 targetPos,
            Vector2 dir)
        {
            _dogBiteCooldown = 0.92f;
            _rigSubPose = NemesisRigSubPose.DogBark;
            _dogBarkPoseUntil = Time.time + 0.30f;

            bool isPlayerTarget = player != null && target != null && target.Pointer == player.Pointer;
            float footDmg = isPlayerTarget ? (12f * _dmgScale) : (42f * _dmgScale);
            float vehDmg = 72f * _dmgScale;

            NemesisAudioSynth.PlayAt(UnityEngine.Random.value < 0.55f ? NemesisAudioSynth.ClipDogGrowl : NemesisAudioSynth.ClipDogBark, myPos, 0.62f);
            NemesisCombatEffects.ApplyDamageToAnyCharacter(target, vehDmg, footDmg, targetPos, dir * 185f, _host, 2);

            if (UnityEngine.Random.value < 0.24f)
            {
                TryShowDogBubble("汪！咬住目标！", 2.1f, 16f, urgent: false);
            }
        }

        [HideFromIl2Cpp]
        private void TickIronWarHoundTraining(float dt, Vector2 myPos)
        {
            // Resolve current trainer anchor (follow live trainer within reasonable bounds, fallback to fixed post)
            Vector2 trainerSpot = _trainTrainerPos;
            bool trainerAlive = _trainerHuman != null && _trainerHuman.IsAlive && _trainerHuman.Host != null &&
                                _trainerHuman.AlertState != NemesisAlertState.Red_Combat;
            if (trainerAlive)
            {
                Vector2 liveT = _trainerHuman.Host.transform.position;
                if ((liveT - _trainTrainerPos).sqrMagnitude <= 14f * 14f)
                {
                    trainerSpot = liveT;
                }
            }

            Vector2 toTarget = _trainTargetPos - trainerSpot;
            Vector2 drillForward = toTarget.sqrMagnitude > 0.04f ? toTarget.normalized : Vector2.right;
            Vector2 drillSide = new Vector2(-drillForward.y, drillForward.x);
            Vector2 heelPoint = trainerSpot + drillForward * 1.45f + drillSide * ((_trainDogIndex - 0.5f) * 1.25f);

            switch (_trainStage)
            {
                case 0: // Stage 0: Return to trainer heel mark
                    _rigSubPose = NemesisRigSubPose.Normal;
                    _trainMoveTimeout -= dt;
                    Vector2 d0 = heelPoint - myPos;
                    if (d0.sqrMagnitude <= 0.85f * 0.85f || _trainMoveTimeout <= 0f)
                    {
                        _desiredVel = Vector2.zero;
                        _trainStage = 1;
                        _trainStageTimer = 3.4f + (_trainDogIndex % 3) * 0.55f;
                        _trainStageActionDone = false;
                        FaceDirection(trainerSpot - myPos, 720f);
                    }
                    else
                    {
                        FaceDirection(d0, dt * 520f);
                        MoveToward(d0, _def.MoveSpeed * 0.86f);
                    }
                    break;

                case 1: // Stage 1: DogSit at trainer heel and respond to commands
                    _desiredVel = Vector2.zero;
                    _trainStageTimer -= dt;
                    FaceDirection(trainerSpot - myPos, dt * 340f);

                    if (!_trainStageActionDone && _trainStageTimer <= 2.9f)
                    {
                        _trainStageActionDone = true;
                        if (_trainDogIndex == 0 && trainerAlive)
                        {
                            string[] cmds =
                            {
                                "K9列队！原地坐下警戒！",
                                "稳住重心，准备扑咬演练！",
                                "保持警觉，听我口令行动！"
                            };
                            _trainerHuman.TryShowStatusBubble(cmds[UnityEngine.Random.Range(0, cmds.Length)], 2.6f, 22f, 14f, false);
                        }
                        if (_dogBarkCooldown <= 0f)
                        {
                            _dogBarkCooldown = 3.5f;
                            _dogBarkPoseUntil = Time.time + 0.38f;
                            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogBark, myPos, 0.34f);
                            if (UnityEngine.Random.value < 0.45f)
                            {
                                TryShowDogBubble("汪！（立正回应）", 2.0f, 18f, false);
                            }
                        }
                    }

                    _rigSubPose = (Time.time < _dogBarkPoseUntil) ? NemesisRigSubPose.DogBark : NemesisRigSubPose.DogSit;

                    if (_trainStageTimer <= 0f)
                    {
                        _trainStage = 2;
                        _trainStageTimer = 2.8f + (_trainDogIndex % 3) * 0.45f;
                        _trainStageActionDone = false;
                    }
                    break;

                case 2: // Stage 2: DogProne stalking sandbag dummy
                    _desiredVel = Vector2.zero;
                    _trainStageTimer -= dt;
                    _rigSubPose = NemesisRigSubPose.DogProne;
                    FaceDirection(_trainTargetPos - myPos, dt * 360f);

                    if (!_trainStageActionDone && _trainStageTimer <= 2.1f)
                    {
                        _trainStageActionDone = true;
                        if (_dogBarkCooldown <= 0f && UnityEngine.Random.value < 0.6f)
                        {
                            _dogBarkCooldown = 3.0f;
                            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogGrowl, myPos, 0.28f);
                            if (UnityEngine.Random.value < 0.38f)
                            {
                                TryShowDogBubble("（压低伏地，锁定训练靶标…）", 2.2f, 20f, false);
                            }
                        }
                    }

                    if (_trainStageTimer <= 0f)
                    {
                        _trainStage = 3;
                        _trainStageTimer = 4.2f;
                        _trainMoveTimeout = 3.4f;
                        _trainStageActionDone = false;
                    }
                    break;

                case 3: // Stage 3: Sprint & DogPounce sandbag dummy (pure drill visual, no real block damage)
                    if (!_trainStageActionDone)
                    {
                        _trainMoveTimeout -= dt;
                        Vector2 dTarget = _trainTargetPos - myPos;
                        float distT = dTarget.magnitude;
                        if (distT <= 1.85f || _trainMoveTimeout <= 0f)
                        {
                            _trainStageActionDone = true;
                            _trainStageTimer = 0.72f;
                            _desiredVel = Vector2.zero;
                            _rigSubPose = NemesisRigSubPose.DogPounce;
                            FaceDirection(_trainTargetPos - myPos, 720f);
                            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipDogBark, myPos, 0.44f);
                            SpawnDogTrainingDust(_trainTargetPos);
                            if (UnityEngine.Random.value < 0.42f)
                            {
                                TryShowDogBubble("汪呜！扑咬命中靶标！", 2.1f, 18f, false);
                            }
                        }
                        else
                        {
                            FaceDirection(dTarget, dt * 620f);
                            MoveToward(dTarget, _def.MoveSpeed * 1.16f);
                            _rigSubPose = distT <= 4.2f ? NemesisRigSubPose.DogPounce : NemesisRigSubPose.Normal;
                        }
                    }
                    else
                    {
                        _desiredVel = Vector2.zero;
                        _rigSubPose = NemesisRigSubPose.DogPounce;
                        _trainStageTimer -= dt;
                        if (_trainStageTimer <= 0f)
                        {
                            _trainStage = 4;
                            _trainWaypointIdx = 0;
                            _trainMoveTimeout = 5.5f;
                            _rigSubPose = NemesisRigSubPose.Normal;
                        }
                    }
                    break;

                case 4: // Stage 4: Agility patrol run across courtyard cones/waypoints
                    _rigSubPose = NemesisRigSubPose.Normal;
                    if (_trainRunWaypoints == null || _trainRunWaypoints.Length == 0)
                    {
                        _trainStage = 0;
                        _trainMoveTimeout = 7.5f;
                        break;
                    }
                    if (_trainWaypointIdx >= _trainRunWaypoints.Length)
                    {
                        _trainStage = 0;
                        _trainMoveTimeout = 7.5f;
                        break;
                    }

                    Vector2 wp = _trainRunWaypoints[_trainWaypointIdx];
                    Vector2 dWp = wp - myPos;
                    _trainMoveTimeout -= dt;
                    if (dWp.sqrMagnitude <= 1.0f * 1.0f || _trainMoveTimeout <= 0f)
                    {
                        _trainWaypointIdx++;
                        _trainMoveTimeout = 5.5f;
                        if (_trainWaypointIdx >= _trainRunWaypoints.Length)
                        {
                            _trainStage = 0;
                            _trainMoveTimeout = 7.5f;
                        }
                    }
                    else
                    {
                        FaceDirection(dWp, dt * 520f);
                        MoveToward(dWp, _def.MoveSpeed * 0.90f);
                    }
                    break;
            }
        }

        [HideFromIl2Cpp]
        private void TickIronWarHoundWildPatrol(float dt, Vector2 myPos)
        {
            if (!_hasDogPatrolOrigin)
            {
                _dogPatrolOrigin = myPos;
                _dogPatrolWaypoint = myPos;
                _hasDogPatrolOrigin = true;
            }

            if (_dogPatrolWaitTimer > 0f)
            {
                _dogPatrolWaitTimer -= dt;
                _desiredVel = Vector2.zero;
                _rigSubPose = NemesisRigSubPose.DogSit;
                if (_dogPatrolWaitTimer <= 0f)
                {
                    _dogPatrolWaypoint = _dogPatrolOrigin + UnityEngine.Random.insideUnitCircle * 5.2f;
                    _trainMoveTimeout = 5.5f;
                }
                return;
            }

            _rigSubPose = NemesisRigSubPose.Normal;
            _trainMoveTimeout -= dt;
            Vector2 d = _dogPatrolWaypoint - myPos;
            if (d.sqrMagnitude <= 0.85f * 0.85f || _trainMoveTimeout <= 0f)
            {
                _desiredVel = Vector2.zero;
                _dogPatrolWaitTimer = UnityEngine.Random.Range(3.0f, 4.4f);
                _rigSubPose = NemesisRigSubPose.DogSit;
            }
            else
            {
                FaceDirection(d, dt * 460f);
                MoveToward(d, _def.MoveSpeed * 0.62f);
            }
        }

        [HideFromIl2Cpp]
        private void SpawnDogTrainingDust(Vector2 spot)
        {
            Color cDust0 = new Color(0.92f, 0.82f, 0.62f, 0.78f);
            Color cDust1 = new Color(0.68f, 0.60f, 0.46f, 0.12f);
            for (int i = 0; i < 3; i++)
            {
                Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
                Vector2 from = spot + new Vector2(0f, 0.25f);
                Vector2 to = from + dir * UnityEngine.Random.Range(0.45f, 0.95f);
                NemesisCombatEffects.SpawnTracer(from, to, cDust0, cDust1, 0.08f, 0.16f, _cachedRenderLayer, _cachedSortingLayerId);
            }
        }

        [HideFromIl2Cpp]
        private void TickSniper(float dt, GameController gc, BasicCharacterController target, BasicVehicle targetVeh, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir, bool inVeh)
        {
            FaceDirection(dir, dt * 420f);
            if (_sniperAiming)
            {
                _desiredVel = Vector2.zero;
                _sniperAimTimer -= dt;
                if (_telegraphLr != null)
                {
                    if (!_telegraphLr.gameObject.activeSelf) _telegraphLr.gameObject.SetActive(true);
                    Vector2 origin = _rig != null ? _rig.AnchorLaserWorld : (myPos + new Vector2(0f, 0.9f));
                    _telegraphLr.SetPosition(0, origin);
                    _telegraphLr.SetPosition(1, origin + dir * 28f);
                    float pulse = 0.03f + 0.045f * Mathf.Abs(Mathf.Sin(Time.time * 18f));
                    _telegraphLr.startWidth = pulse;
                    _telegraphLr.endWidth = pulse * 0.6f;
                }

                if (_sniperAimTimer <= 0f)
                {
                    _sniperAiming = false;
                    HideTelegraph();
                    _attackCooldown = 3.2f;

                    Vector2 muzzle = _rig != null ? _rig.AnchorMuzzleWorld : (myPos + new Vector2(0f, 0.9f));
                    Vector2 hitPt = muzzle + dir * 28f;
                    bool hitTarget = CheckLineHitTarget(muzzle, dir, 28f, targetVeh, target, out Vector2 resolvedPt);
                    hitPt = resolvedPt;

                    NemesisCombatEffects.SpawnTracer(muzzle, hitPt, new Color(1f, 0.85f, 0.35f, 0.98f), new Color(1f, 0.42f, 0.12f, 0.9f), 0.09f, 0.16f, _cachedRenderLayer, _cachedSortingLayerId);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipBarrettBoom, muzzle, 0.85f);
                    if (hitTarget)
                    {
                        NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 620f * _dmgScale, 42f * _dmgScale, hitPt, dir * 420f, _host, 5);
                    }
                }
                return;
            }

            HideTelegraph();
            if (dist < 11.5f) MoveToward(-dir, _def.MoveSpeed * 0.95f);
            else if (dist > 20.5f) MoveToward(dir, _def.MoveSpeed);
            else MoveToward(new Vector2(-dir.y, dir.x) * _strafeSign, _def.MoveSpeed * 0.55f);

            if (_attackCooldown <= 0f && dist <= 25f && HasClearLineOfSight(myPos, targetPos))
            {
                _sniperAiming = true;
                _sniperAimTimer = 1.45f;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, myPos, 0.55f);
            }
        }

        [HideFromIl2Cpp]
        private void TickEmpEngineer(float dt, GameController gc, BasicCharacterController target, BasicVehicle targetVeh, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir)
        {
            FaceDirection(dir, dt * 420f);
            Vector2 perp = new Vector2(-dir.y, dir.x) * _strafeSign;
            if (dist < 7.5f) MoveToward((-dir * 0.7f + perp * 0.7f).normalized, _def.MoveSpeed);
            else if (dist > 14.5f) MoveToward((dir * 0.8f + perp * 0.4f).normalized, _def.MoveSpeed);
            else MoveToward(perp, _def.MoveSpeed * 0.72f);

            int myCamp = _host.characterData != null ? _host.characterData.camp : NemesisCatalog.CampIronOrder;

            if (_secondaryCooldown <= 0f && Time.time >= _empBlockedUntil && dist <= 21f)
            {
                if (NemesisKamikazeDrone.ActiveDrones.Count < 4)
                {
                    _secondaryCooldown = 9.5f;
                    Vector2 launchPos = _rig != null ? _rig.AnchorDroneWorld : (myPos + new Vector2(0f, 1.5f));
                    NemesisKamikazeDrone.Spawn(launchPos, _host.standVz, _dmgScale, myCamp, _host, target);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, launchPos, 0.50f);
                }
                else
                {
                    _secondaryCooldown = 6.5f;
                    NemesisCombatEffects.SpawnEmpGrenade(myPos + new Vector2(0f, 1f), targetPos, _host.standVz, ZedZone.Net.NetZLayers.LocalZLevel(), _dmgScale, _cachedRenderLayer, _cachedSortingLayerId, myCamp, _host);
                }
            }
            else if (_attackCooldown <= 0f && dist <= 18f && HasClearLineOfSight(myPos, targetPos))
            {
                _attackCooldown = UnityEngine.Random.Range(0.22f, 1.25f);
                if (UnityEngine.Random.value < 0.28f && Time.time >= _empBlockedUntil && dist <= 15f)
                {
                    _attackCooldown = 3.4f;
                    NemesisCombatEffects.SpawnEmpGrenade(myPos + new Vector2(0f, 1f), targetPos, _host.standVz, ZedZone.Net.NetZLayers.LocalZLevel(), _dmgScale, _cachedRenderLayer, _cachedSortingLayerId, myCamp, _host);
                    return;
                }
                Vector2 muzzle = _rig != null ? _rig.AnchorMuzzleWorld : (myPos + new Vector2(0f, 0.85f));
                float jitter = UnityEngine.Random.Range(-6f, 6f) * Mathf.Deg2Rad;
                Vector2 shotDir = new Vector2(dir.x * Mathf.Cos(jitter) - dir.y * Mathf.Sin(jitter), dir.x * Mathf.Sin(jitter) + dir.y * Mathf.Cos(jitter));
                bool hit = CheckLineHitTarget(muzzle, shotDir, 18f, targetVeh, target, out Vector2 pt);
                NemesisCombatEffects.SpawnTracer(muzzle, pt, new Color(0.55f, 0.92f, 1f, 0.92f), new Color(1f, 0.86f, 0.42f, 0.85f), 0.045f, 0.10f, _cachedRenderLayer, _cachedSortingLayerId);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipP90Burst, muzzle, 0.42f);
                if (hit)
                {
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 55f * _dmgScale, 8f * _dmgScale, pt, shotDir * 85f, _host, 2);
                }
            }
        }

        [HideFromIl2Cpp]
        private static bool IsSolidWallCollider(Collider2D col)
        {
            if (col == null || col.isTrigger) return false;
            if (_buildingLayer == -2) _buildingLayer = LayerMask.NameToLayer("Building");
            if (_doorsLayer == -2) _doorsLayer = LayerMask.NameToLayer("Doors");
            int layer = col.gameObject.layer;
            return (layer >= 0 && layer == _buildingLayer) || (layer >= 0 && layer == _doorsLayer);
        }

        [HideFromIl2Cpp]
        private static float GetSurfaceDistance(Vector2 myPos, bool inVeh, BasicVehicle veh, float centerDist)
        {
            if (!inVeh || veh == null) return centerDist;
            try
            {
                Vector2 closest = veh.GetClosestBodyPoint(myPos);
                return Mathf.Min(centerDist, Vector2.Distance(myPos, closest));
            }
            catch { return centerDist; }
        }

        [HideFromIl2Cpp]
        private void TickRaiderWelder(float dt, GameController gc, BasicCharacterController target, BasicVehicle targetVeh, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir, bool inVeh)
        {
            FaceDirection(dir, dt * 460f);
            float surfDist = GetSurfaceDistance(myPos, inVeh, targetVeh, dist);
            float spd = (Time.time >= _guardBrokenUntil) ? (_def.MoveSpeed * 1.15f) : (_def.MoveSpeed * 0.75f);
            if (surfDist > 0.95f) MoveToward(dir, spd);
            else _desiredVel = Vector2.zero;

            if (surfDist <= 1.95f && _attackCooldown <= 0f)
            {
                _attackCooldown = 1.35f;
                Vector2 hitPt = _rig != null ? _rig.AnchorHammerWorld : targetPos;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipThermiteSlam, hitPt, 0.80f);
                if (inVeh && targetVeh != null)
                {
                    NemesisManager.ApplyThermiteBurn(targetVeh, 3.0f, 65f * _dmgScale);
                }
                NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 420f * _dmgScale, 26f * _dmgScale, hitPt, dir * 320f, _host, 4);
            }
        }

        [HideFromIl2Cpp]
        private void TickAcidSpitter(float dt, BasicCharacterController target, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir)
        {
            FaceDirection(dir, dt * 340f);
            Vector2 perp = new Vector2(-dir.y, dir.x) * _strafeSign;
            if (dist < 8.0f) MoveToward((-dir * 0.7f + perp * 0.6f).normalized, _def.MoveSpeed);
            else if (dist > 16.5f) MoveToward(dir, _def.MoveSpeed);
            else MoveToward(perp, _def.MoveSpeed * 0.45f);

            if (_attackCooldown <= 0f && dist <= 20f)
            {
                _attackCooldown = 3.6f;
                Vector2 mouth = _rig != null ? _rig.AnchorMouthWorld : (myPos + new Vector2(0f, 1.3f));
                Vector2 aimSpot = targetPos + UnityEngine.Random.insideUnitCircle * 0.75f;
                NemesisCombatEffects.SpawnAcidGlobule(mouth, aimSpot, _host.standVz, ZedZone.Net.NetZLayers.LocalZLevel(), _dmgScale, _cachedRenderLayer, _cachedSortingLayerId, NemesisCatalog.CampBiotech, _host);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipAcidSpit, mouth, 0.72f);
            }
        }

        [HideFromIl2Cpp]
        private void TickVoltHound(float dt, GameController gc, BasicCharacterController target, BasicVehicle targetVeh, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir, bool inVeh)
        {
            float surfDist = GetSurfaceDistance(myPos, inVeh, targetVeh, dist);
            if (_houndPouncing)
            {
                _houndPounceTimer -= dt;
                MoveToward(_desiredVel.sqrMagnitude > 0.01f ? _desiredVel.normalized : dir, 11.5f);
                if (surfDist <= 2.15f || _houndPounceTimer <= 0f)
                {
                    _houndPouncing = false;
                    if (surfDist <= 2.35f)
                    {
                        NemesisCombatEffects.SpawnVoltArc(myPos + new Vector2(0f, 0.55f), targetPos, 0.25f, _cachedRenderLayer, _cachedSortingLayerId);
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipVoltZap, myPos, 0.75f);
                        NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 220f * _dmgScale, 16f * _dmgScale, targetPos, dir * 240f, _host, 3);
                    }
                }
                return;
            }

            FaceDirection(dir, dt * 620f);
            Vector2 perp = new Vector2(-dir.y, dir.x) * Mathf.Sin(Time.time * 4.2f + GetInstanceID());
            if (surfDist > 1.45f)
            {
                Vector2 runDir = (dir + perp * 0.45f).normalized;
                MoveToward(runDir, _def.MoveSpeed);
            }
            else
            {
                MoveToward(perp.sqrMagnitude > 0.01f ? perp.normalized : dir, _def.MoveSpeed * 0.65f);
            }

            if (_secondaryCooldown <= 0f && surfDist > 3.2f && surfDist < 8.5f)
            {
                _secondaryCooldown = 4.2f;
                _houndPouncing = true;
                _houndPounceTimer = 0.52f;
                _desiredVel = dir * 11.5f;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipVoltZap, myPos, 0.55f);
                return;
            }

            if (surfDist <= 2.35f)
            {
                _houndVoltTick -= dt;
                if (_houndVoltTick <= 0f)
                {
                    _houndVoltTick = 0.65f;
                    Vector2 cPt = _rig != null ? _rig.AnchorCoilsWorld[1] : (myPos + new Vector2(0f, 0.6f));
                    NemesisCombatEffects.SpawnVoltArc(cPt, targetPos, 0.22f, _cachedRenderLayer, _cachedSortingLayerId);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipVoltZap, myPos, 0.58f);
                    if (inVeh && targetVeh != null)
                    {
                        NemesisManager.ApplyVoltDrain(targetVeh, 1.1f);
                    }
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 72f * _dmgScale, 11f * _dmgScale, targetPos, dir * 90f, _host, 2);
                }
            }
        }

        [HideFromIl2Cpp]
        private void TickIronBehemoth(float dt, GameController gc, BasicCharacterController target, BasicVehicle targetVeh, Vector2 myPos, Vector2 targetPos, float dist, Vector2 dir, bool inVeh)
        {
            if (Time.time < _overheatUntil)
            {
                _desiredVel = Vector2.zero;
                HideTelegraph();
                return;
            }

            float surfDist = GetSurfaceDistance(myPos, inVeh, targetVeh, dist);

            if (_behemothWindup)
            {
                _desiredVel = Vector2.zero;
                _behemothTimer -= dt;
                if (_telegraphLr != null)
                {
                    if (!_telegraphLr.gameObject.activeSelf) _telegraphLr.gameObject.SetActive(true);
                    _telegraphLr.SetPosition(0, myPos);
                    _telegraphLr.SetPosition(1, myPos + _behemothChargeDir * 13.5f);
                }
                if (_behemothTimer <= 0f)
                {
                    _behemothWindup = false;
                    _behemothCharging = true;
                    _behemothTimer = 1.25f;
                    HideTelegraph();
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipBehemothCharge, myPos, 0.92f);
                }
                return;
            }

            if (_behemothCharging)
            {
                _behemothTimer -= dt;
                MoveToward(_behemothChargeDir, 9.8f);
                FaceDirection(_behemothChargeDir, dt * 240f);
                if (surfDist <= 2.05f)
                {
                    _behemothCharging = false;
                    _overheatUntil = Time.time + 3.8f;
                    _attackCooldown = 6.2f;
                    try { CameraControl.instance?.SetCameraShake(0.65f); } catch { }
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipThermiteSlam, targetPos, 0.95f);
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 850f * _dmgScale, 46f * _dmgScale, targetPos, _behemothChargeDir * 680f, _host, 4);
                    if (!inVeh && target != null && !target.deadFlag)
                    {
                        try { target.TryEnterKnockdown(BasicCharacterController.KnockdownCause.Impact, 1.5f); } catch { }
                    }
                    return;
                }
                if (_behemothTimer <= 0f)
                {
                    _behemothCharging = false;
                    _overheatUntil = Time.time + 3.8f;
                    _attackCooldown = 5.5f;
                }
                return;
            }

            HideTelegraph();
            FaceDirection(dir, dt * 200f);
            if (surfDist > 1.65f) MoveToward(dir, _def.MoveSpeed);
            else _desiredVel = Vector2.zero;

            if (_attackCooldown <= 0f && surfDist >= 3.0f && dist <= 16.5f)
            {
                _behemothWindup = true;
                _behemothTimer = 1.25f;
                _behemothChargeDir = dir;
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipBehemothCharge, myPos, 0.72f);
            }
            else if (surfDist <= 2.05f && _secondaryCooldown <= 0f)
            {
                _secondaryCooldown = 1.75f;
                NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 340f * _dmgScale, 28f * _dmgScale, targetPos, dir * 340f, _host, 3);
            }
        }

        [HideFromIl2Cpp]
        private void HideTelegraph()
        {
            if (_telegraphLr != null && _telegraphLr.gameObject.activeSelf)
            {
                _telegraphLr.gameObject.SetActive(false);
            }
        }

        [HideFromIl2Cpp]
        private void MoveToward(Vector2 dir, float speed)
        {
            if (dir.sqrMagnitude < 1e-4f)
            {
                _desiredVel = Vector2.zero;
                return;
            }
            Vector2 d = dir.normalized;

            // 5-ray local steering obstacle avoidance so big mutants smoothly steer around corners/sandbags/wrecks
            try
            {
                Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.35f);
                float[] probeAngles = { 0f, 34f * _strafeSign, -34f * _strafeSign, 68f * _strafeSign, -68f * _strafeSign };
                float probeDist = 1.55f;
                Vector2 chosen = d;
                bool foundClear = false;
                bool centerBlocked = false;

                for (int a = 0; a < probeAngles.Length; a++)
                {
                    float rad = probeAngles[a] * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(rad);
                    float sin = Mathf.Sin(rad);
                    Vector2 testDir = new Vector2(d.x * cos - d.y * sin, d.x * sin + d.y * cos);

                    var hits = Physics2D.RaycastAll(origin, testDir, probeDist);
                    bool blocked = false;
                    if (hits != null)
                    {
                        for (int i = 0; i < hits.Length; i++)
                        {
                            var col = hits[i].collider;
                            if (col == null || col.isTrigger) continue;
                            if (_host != null && col.transform != null && col.transform.IsChildOf(_host.transform)) continue;
                            if (col.GetComponentInParent<TerrainObject>() != null)
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }

                    if (!blocked)
                    {
                        chosen = testDir;
                        foundClear = true;
                        break;
                    }
                    else if (a == 0)
                    {
                        centerBlocked = true;
                    }
                }

                if (centerBlocked)
                {
                    if (foundClear)
                    {
                        d = chosen.normalized;
                    }
                    else
                    {
                        _strafeSign = -_strafeSign;
                        d = new Vector2(-d.y, d.x) * _strafeSign;
                    }
                }
            }
            catch { }

            _desiredVel = d * speed;
        }

        [HideFromIl2Cpp]
        private void FaceDirection(Vector2 dir, float maxDegStep)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            // Convert world +Y up direction into Stage-1 aim_deg (+X=0, +Y_up=-90 back view, -Y_down=+90 front view!)
            float targetAimDeg = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
            _facingAngleDeg = Mathf.MoveTowardsAngle(_facingAngleDeg, targetAimDeg, maxDegStep);
            _aimDeg = _facingAngleDeg;
            try
            {
                if (_host != null) _host.lookDirection = dir;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private bool HasClearLineOfSight(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.5f) return true;
            try
            {
                var hits = Physics2D.RaycastAll(from + new Vector2(0f, 0.5f), d / dist, dist - 0.5f);
                if (hits != null)
                {
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var c = hits[i].collider;
                        if (IsSolidWallCollider(c)) return false;
                    }
                }
            }
            catch { }
            return true;
        }

        [HideFromIl2Cpp]
        private bool CheckLineHitTarget(
            Vector2 origin,
            Vector2 dir,
            float maxDist,
            BasicVehicle targetVeh,
            BasicCharacterController targetChar,
            out Vector2 hitPoint)
        {
            hitPoint = origin + dir * maxDist;
            Vector2 rayOrigin = _host != null
                ? ((Vector2)_host.transform.position + new Vector2(0f, targetVeh != null ? 0.15f : 0.75f))
                : origin;
            try
            {
                var hits = Physics2D.RaycastAll(rayOrigin, dir, maxDist);
                if (hits != null && hits.Length > 0)
                {
                    float bestDist = maxDist;
                    int bestKind = 0; // 1=solid wall, 2=target
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var h = hits[i];
                        var col = h.collider;
                        if (col == null) continue;
                        if (h.distance >= bestDist) continue;

                        if (targetVeh != null)
                        {
                            var v = col.GetComponentInParent<BasicVehicle>();
                            if (v == targetVeh)
                            {
                                bestDist = h.distance;
                                hitPoint = h.point;
                                bestKind = 2;
                                continue;
                            }
                        }
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch != null)
                        {
                            if (_host != null && ch.Pointer == _host.Pointer) continue;
                            if (targetChar != null && ch.Pointer == targetChar.Pointer)
                            {
                                bestDist = h.distance;
                                hitPoint = h.point;
                                bestKind = 2;
                                continue;
                            }
                        }
                        if (IsSolidWallCollider(col))
                        {
                            bestDist = h.distance;
                            hitPoint = h.point;
                            bestKind = 1;
                        }
                    }
                    if (bestKind == 2) return true;
                    if (bestKind == 1) return false;
                }
            }
            catch { }

            if (targetChar != null)
            {
                Vector2 tgt = targetVeh != null ? (Vector2)targetVeh.transform.position : (Vector2)targetChar.transform.position;
                Vector2 rel = tgt - rayOrigin;
                float proj = Vector2.Dot(rel, dir);
                if (proj > 0f && proj <= maxDist)
                {
                    float perp = Vector2.Distance(rayOrigin + dir * proj, tgt);
                    if (perp <= (targetVeh != null ? 1.35f : 0.65f))
                    {
                        hitPoint = tgt;
                        return true;
                    }
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal float FilterIncomingDamage(float rawDamage, Vector2 hitPoint, Vector2 hitForce, int armorPenetration)
        {
            if (_def == null || _deathHandled) return rawDamage;
            _tookCombatDamage = true;
            _hitFlashTimer = 0.12f;

            // Compute whether hit came from front or back relative to enemy's current facing!
            float rad = _aimDeg * Mathf.Deg2Rad;
            Vector2 faceDir = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad)).normalized;
            Vector2 attackApproach = hitForce.sqrMagnitude > 1e-3f ? (-hitForce.normalized) : ((hitPoint - (Vector2)transform.position).normalized);
            float frontDot = Vector2.Dot(faceDir, attackApproach); // > 0 means attacker hit FRONT, < 0 means attacker hit BACK
            bool hitFront = frontDot >= 0.10f;
            bool hitRear = frontDot <= -0.20f;

            float mult = 1.0f;
            switch (_def.Kind)
            {
                case NemesisKind.IronEmpEng:
                    if (hitRear)
                    {
                        mult = 1.80f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                        _empBlockedUntil = Time.time + 5.0f;
                        // Short-circuit any active drones when rear hive is hit!
                        for (int i = NemesisKamikazeDrone.ActiveDrones.Count - 1; i >= 0; i--)
                        {
                            NemesisKamikazeDrone.ActiveDrones[i]?.ShortCircuitDestroy();
                        }
                    }
                    break;

                case NemesisKind.RaiderWelder:
                    if (Time.time < _guardBrokenUntil)
                    {
                        mult = 1.65f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                    }
                    else if (hitFront && armorPenetration < 3)
                    {
                        mult = 0.38f;
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPoint, 0.55f);
                        NemesisCombatEffects.SpawnTracer(hitPoint, hitPoint + (attackApproach + UnityEngine.Random.insideUnitCircle * 0.4f).normalized * 1.4f, Color.yellow, Color.white, 0.04f, 0.09f, _cachedRenderLayer, _cachedSortingLayerId);
                    }
                    else if (hitRear)
                    {
                        mult = 1.50f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                    }
                    break;

                case NemesisKind.BioAcidSpitter:
                    if (hitRear && _sacsRupturedFlag <= 0f)
                    {
                        mult = 2.00f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                        _rearDamageAccum += rawDamage * mult;
                        if (_rearDamageAccum >= 750f * _hpScale)
                        {
                            TriggerAcidSacDetonation(hitPoint);
                        }
                    }
                    break;

                case NemesisKind.BioVoltHound:
                    if (Time.time < _stunUntil)
                    {
                        mult = 2.00f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                    }
                    break;

                case NemesisKind.IronWarHound:
                    // Light tactical K9 Kevlar vest softens low-penetration stray rounds
                    if (armorPenetration < 2)
                    {
                        mult = 0.80f;
                    }
                    break;

                case NemesisKind.BioIronBehemoth:
                    if (hitRear && Time.time < _overheatUntil)
                    {
                        mult = 2.60f * NemesisCombatEffects.GetWeakpointCataclysmComp();
                    }
                    else if (hitFront)
                    {
                        mult = armorPenetration >= 4 ? 0.55f : 0.28f;
                        if (armorPenetration < 4)
                        {
                            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPoint, 0.50f);
                        }
                    }
                    break;
            }

            float outDmg = Mathf.Max(1f, rawDamage * mult);
            float maxHp = (_host != null && _host.maxHP > 1f) ? _host.maxHP : Mathf.Max(500f, _def.BaseHp * _hpScale);
            bool weakBonus = mult > 1.35f;

            float singleCapRatio;
            float softPct;
            float hardPct;
            switch (_def.Kind)
            {
                case NemesisKind.BioIronBehemoth:
                    singleCapRatio = weakBonus ? 0.20f : 0.13f;
                    softPct = weakBonus ? (0.115f * 1.65f) : 0.115f;
                    hardPct = weakBonus ? (0.185f * 1.65f) : 0.185f;
                    break;

                case NemesisKind.BioAcidSpitter:
                    singleCapRatio = weakBonus ? 0.48f : 0.34f;
                    softPct = weakBonus ? (0.30f * 1.55f) : 0.30f;
                    hardPct = weakBonus ? (0.48f * 1.55f) : 0.48f;
                    break;

                case NemesisKind.IronWarHound:
                case NemesisKind.BioVoltHound:
                default:
                    singleCapRatio = weakBonus ? 0.55f : 0.40f;
                    softPct = weakBonus ? (0.38f * 1.55f) : 0.38f;
                    hardPct = weakBonus ? (0.58f * 1.55f) : 0.58f;
                    break;
            }

            outDmg = Mathf.Min(outDmg, maxHp * singleCapRatio);
            outDmg = NemesisCombatEffects.ApplySoftBurstWindowCap(
                ref _reactiveWinStart, ref _reactiveWinOut, outDmg, maxHp * softPct, maxHp * hardPct, 1.0f);
            return Mathf.Max(1f, outDmg);
        }

        [HideFromIl2Cpp]
        internal void OnExternalKnockdownRequested(BasicCharacterController.KnockdownCause cause, float duration)
        {
            if (_def == null || _deathHandled) return;
            bool heavyImpact = cause == BasicCharacterController.KnockdownCause.Impact || cause == BasicCharacterController.KnockdownCause.Vehicle;

            if (_def.Kind == NemesisKind.BioVoltHound && heavyImpact)
            {
                _houndPouncing = false;
                _stunUntil = Mathf.Max(_stunUntil, Time.time + 3.5f);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, transform.position, 0.72f);
                NemesisCombatEffects.SpawnVoltArc((Vector2)transform.position + new Vector2(0f, 0.5f), (Vector2)transform.position + new Vector2(0.8f, 0.9f), 0.35f, _cachedRenderLayer, _cachedSortingLayerId);
                NemesisManager.ShowAlertToast("【磁暴猎犬短路瘫痪】重击震伤高压线圈：3.5 秒内承受 2.0x 易伤！", false);
            }
            else if (_def.Kind == NemesisKind.RaiderWelder && heavyImpact)
            {
                _guardBrokenUntil = Mathf.Max(_guardBrokenUntil, Time.time + 4.0f);
                _stunUntil = Mathf.Max(_stunUntil, Time.time + 1.2f);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, transform.position, 0.78f);
                NemesisManager.ShowAlertToast("【焊甲狂徒破盾！】重踏震开防爆车门，4 秒内正面护甲失效！", false);
            }
            else if (_def.Kind == NemesisKind.BioIronBehemoth)
            {
                if (cause == BasicCharacterController.KnockdownCause.Impact)
                {
                    if (_behemothWindup || _behemothCharging)
                    {
                        _behemothWindup = false;
                        _behemothCharging = false;
                        HideTelegraph();
                        _overheatUntil = Mathf.Max(_overheatUntil, Time.time + 3.8f);
                        _stunUntil = Mathf.Max(_stunUntil, Time.time + 1.1f);
                        NemesisManager.ShowAlertToast("【破城巨犀冲锋被打断】背面赤热异肉核心强行暴露！", false);
                    }
                }
                // Immune to regular car/leg knockdown!
            }
            else if (heavyImpact)
            {
                _sniperAiming = false;
                HideTelegraph();
                _stunUntil = Mathf.Max(_stunUntil, Time.time + Mathf.Clamp(duration, 0.6f, 2.2f));
            }
        }

        [HideFromIl2Cpp]
        private void TriggerAcidSacDetonation(Vector2 center)
        {
            if (_sacsRupturedFlag > 0f) return;
            _sacsRupturedFlag = 1f;
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, center, 0.88f);
            NemesisAcidPool.Spawn(center, _host != null ? _host.standVz : 0, _dmgScale);

            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, center, null, 0.85f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.1f, false);
                }
            }
            catch { }

            // Chain acid damage to nearby hostile zombies/monsters (rewards weakpoint sniping!)
            try
            {
                var cols = Physics2D.OverlapCircleAll(center, 4.5f);
                if (cols != null)
                {
                    var hitSet = new HashSet<IntPtr>();
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var c = cols[i];
                        if (c == null) continue;
                        var ch = c.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || ch.isPlayer || ch.deadFlag || !hitSet.Add(ch.Pointer)) continue;
                        if (_host != null && ch.Pointer == _host.Pointer) continue;
                        try
                        {
                            var bp = NemesisCombatEffects.PickAnyBodyPart(ch);
                            ch.OnDirectedHit(420f, c.transform.position, ((Vector2)c.transform.position - center).normalized * 220f, bp, 1f, true, true, true, true, 4);
                            var player = GameController.instance?.playerCharacter;
                            if (player != null && Vector2.Distance(center, (Vector2)player.transform.position) <= 28f)
                            {
                                HitMarkerFX.OnCharacterHit(player, ch, c.transform.position, false, ch.deadFlag, 420f);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            NemesisManager.ShowAlertToast("【强酸背囊殉爆！】酸液引爆腐蚀周边敌群并留下强酸池！", true);
        }

        [HideFromIl2Cpp]
        internal void HandleDeathOnce(Vector2 hitPoint, Vector2 force)
        {
            if (_deathHandled) return;
            _deathHandled = true;
            _desiredVel = Vector2.zero;
            _curVel = Vector2.zero;
            HideTelegraph();
            if (_host != null) NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);

            if (_host != null)
            {
                _host.deadFlag = true;
                _host.hp = 0f;
                try
                {
                    if (_host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                    if (_host.physicalCollider != null) _host.physicalCollider.enabled = false;
                    if (_host.lowPrecisionCollider != null) _host.lowPrecisionCollider.enabled = false;
                }
                catch { }
            }

            if (_def.Kind == NemesisKind.IronWarHound)
            {
                if (_factionMarkerGo != null && _factionMarkerGo.activeSelf) _factionMarkerGo.SetActive(false);
                NemesisFactionDiplomacy.OnIronWarHoundKilled(this);
            }
            if (_def.Kind == NemesisKind.BioAcidSpitter && _sacsRupturedFlag <= 0f)
            {
                TriggerAcidSacDetonation(transform.position);
            }
            else if (_def.Kind == NemesisKind.BioIronBehemoth)
            {
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipSacDetonate, transform.position, 0.92f);
                try { CameraControl.instance?.SetCameraShake(0.45f); } catch { }
            }

            SpawnDeathLoot();
            _corpseFadeTimer = 1.6f;
        }

        [HideFromIl2Cpp]
        private void SpawnDeathLoot()
        {
            if (_def == null || _def.LootTable == null) return;
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || im == null) return;

                Vector2 basePos = transform.position;
                int standVz = _host != null ? _host.standVz : (gc.playerCharacter != null ? gc.playerCharacter.standVz : 0);
                SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();

                for (int i = 0; i < _def.LootTable.Length; i++)
                {
                    var spec = _def.LootTable[i];
                    if (UnityEngine.Random.value > spec.Probability) continue;

                    int itemId = NemesisCatalog.ResolveLootItemId(spec, im);
                    if (itemId < 0) continue; // Iron Law 1: itemId == 0 is Wood Log; only < 0 is invalid!

                    var attr = im.FindItemAttrById(itemId);
                    if (attr == null) continue;

                    var itemData = im.GetRandomDataByAttr(attr, false, false);
                    if (itemData == null) continue;

                    int count = UnityEngine.Random.Range(spec.MinCount, spec.MaxCount + 1);
                    if (attr.stackNumber > 1)
                    {
                        itemData.itemNumberFloat = Mathf.Clamp(count, 1, attr.stackNumber);
                    }
                    else
                    {
                        itemData.itemNumberFloat = 1f;
                    }

                    Vector2 offset = UnityEngine.Random.insideUnitCircle * 0.55f;
                    gc.DropItem(itemData, basePos + offset, offset.x * 1.4f, offset.y * 1.4f + 0.8f, false, 90f, zLevel, standVz);
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] Drop loot warning: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void CleanupAndDestroy()
        {
            LiveUnits.Remove(this);
            if (_factionMarkerGo != null)
            {
                Destroy(_factionMarkerGo);
                _factionMarkerGo = null;
                _factionMarkerSr = null;
            }
            if (_rig != null)
            {
                _rig.DestroyRig();
                _rig = null;
            }
            if (_host != null)
            {
                try
                {
                    var db = _host.dialogueBubbleUI;
                    if (db != null && db.gameObject != null) Destroy(db.gameObject);
                    _host.dialogueBubbleUI = null;
                }
                catch { }
                ByHostPtr.Remove(_host.Pointer);
                if (GameController.instance != null)
                {
                    try { GameController.instance.RemoveCharacter(_host); } catch { }
                }
                if (_host.gameObject != null)
                {
                    Destroy(_host.gameObject);
                }
            }
            else if (gameObject != null)
            {
                Destroy(gameObject);
            }
        }

        public void OnDestroy()
        {
            if (_host != null)
            {
                NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
                try
                {
                    var db = _host.dialogueBubbleUI;
                    if (db != null && db.gameObject != null) Destroy(db.gameObject);
                    _host.dialogueBubbleUI = null;
                }
                catch { }
            }
            if (_factionMarkerGo != null)
            {
                Destroy(_factionMarkerGo);
                _factionMarkerGo = null;
                _factionMarkerSr = null;
            }
            HideTelegraph();
            if (_telegraphLr != null && _telegraphLr.gameObject != null)
            {
                Destroy(_telegraphLr.gameObject);
            }
            if (_rig != null)
            {
                _rig.DestroyRig();
                _rig = null;
            }
            LiveUnits.Remove(this);
            if (_host != null) ByHostPtr.Remove(_host.Pointer);
        }
    }
}
