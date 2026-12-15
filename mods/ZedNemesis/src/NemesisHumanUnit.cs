using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    internal enum NemesisAlertState
    {
        White_Patrol = 0,
        Yellow_Suspicious = 1,
        Red_Combat = 2,
    }

    public sealed class NemesisHumanUnit : MonoBehaviour
    {
        internal static readonly Dictionary<IntPtr, NemesisHumanUnit> ByHostPtr = new Dictionary<IntPtr, NemesisHumanUnit>();
        internal static readonly List<NemesisHumanUnit> LiveHumans = new List<NemesisHumanUnit>(32);

        private HumanCharacterController _host;
        private GOAPAgent _agent;
        private NemesisEnemyDef _def;
        private NemesisSquadInstance _squad;
        private int _campId;
        private float _hpScale = 1.0f;
        private float _dmgScale = 1.0f;

        private bool _sniperAiming;
        private float _sniperAimTimer;
        private BasicCharacterController _sniperTarget;
        private LineRenderer _telegraphLr;

        private float _abilityCooldown;
        private float _secondaryCooldown;
        private float _tacticalMoveTimer;
        private float _weaponMaintTimer;
        private float _medicHealTimer;
        private float _healSmokeCooldown;
        private int _selfHealUsesLeft;
        private float _burstCooldown;
        private int _burstShotsLeft;
        private float _shotIntervalTimer;
        private float _reloadStallTimer;
        private float _vanillaFireStallTimer;
        private float _meleeSwingTimer;
        private int _postStartStabilizeFrames;
        private bool _tookCombatDamage;
        private float _stimUntil;
        private float _stunUntil;
        private float _guardBrokenUntil;
        private bool _deathHandled;

        private int _cachedLayer;
        private int _cachedSortLayerId;

        // v3.0.0 Citadel Stealth / Patrol / Cover / Boss Exo-Shield
        private string _siteId;
        private NemesisAlertState _alertState = NemesisAlertState.Red_Combat;
        private Vector2 _patrolOrigin;
        private float _patrolRadius = 5f;
        private Vector2 _patrolWaypoint;
        private float _patrolWaitTimer;
        private Vector2 _suspiciousPos;
        private float _suspiciousTimer;
        private float _sightScanTimer;
        private float _retreatCoverTimer;
        private Vector2 _playerTurtlePos;
        private float _playerTurtleTimer;
        private float _throwCooldown;
        private float _exoShieldHp;
        private float _exoShieldMaxHp;
        private int _bossPhase = 1;
        private bool _bossPowerCutWeakened;
        private float _bossShieldRegenDelay;
        private float _bossPhaseInvulnUntil;
        private float _vulcanWindupTimer;
        private int _vulcanBurstShotsLeft;
        private float _vulcanShotStepTimer;
        private float _vulcanCooldown;
        private float _tradePauseUntil;
        private float _holsterCooldown;
        private float _reloadRetryCooldown;
        private float _malfunctionClearCooldown;
        private float _weaponSwitchCooldown;
        private float _lastPullOutAllowedTime = -99f;
        private bool _isMercStandoffHold;
        private Vector2 _standoffLookPos;
        private float _standoffHoldStopTimer;
        private bool _controllingDrone;
        private NemesisKamikazeDrone _controlledDrone;
        private float _droneControlStartTime;
        private bool _pausedGoapForDrone;
        private LineRenderer _droneLinkLr;
        private GameObject _dronePadGo;
        private SpriteRenderer _dronePadSr;
        private static float _globalLastBubbleTime = -99f;
        private float _nextBubbleAllowedTime = -99f;
        private float _lastBubbleAt = -99f;
        private bool _saidTradeGreet;
        private Vector2 _unstuckAnchorPos;
        private float _unstuckStallTimer;
        private float _unstuckCooldown;
        private bool _unstuckAnchorInit;
        private float _lastCombatFireTime = -99f;
        private float _pathProbeTimer;
        private bool _lastPathProbeBlocked;
        private float _reactiveWinStart = -99f;
        private float _reactiveWinOut;

        public NemesisHumanUnit(IntPtr ptr) : base(ptr) { }

        internal HumanCharacterController Host { [HideFromIl2Cpp] get => _host; }
        internal GOAPAgent Agent { [HideFromIl2Cpp] get => _agent; }
        internal NemesisEnemyDef Def { [HideFromIl2Cpp] get => _def; }
        internal NemesisSquadInstance Squad { [HideFromIl2Cpp] get => _squad; }
        internal float DamageScale { [HideFromIl2Cpp] get => _dmgScale; }
        internal string SiteId { [HideFromIl2Cpp] get => _siteId; }
        internal NemesisAlertState AlertState { [HideFromIl2Cpp] get => _alertState; }
        internal bool HasSaidTradeGreet { [HideFromIl2Cpp] get => _saidTradeGreet; [HideFromIl2Cpp] set => _saidTradeGreet = value; }

        [HideFromIl2Cpp]
        internal bool TryShowStatusBubble(
            string line,
            float duration = 3.2f,
            float unitCooldown = 14f,
            float squadCooldown = 7.5f,
            bool urgent = false)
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
            if (Vector2.Distance((Vector2)_host.transform.position, pPos) > 24.5f)
                return false;

            float now = Time.unscaledTime;
            if (urgent)
            {
                if (now - _lastBubbleAt < 2.2f) return false;
                if (_squad != null && now - _squad.LastBubbleAt < 2.6f) return false;
            }
            else
            {
                if (now < _nextBubbleAllowedTime) return false;
                if (_squad != null && now < _squad.NextBubbleAllowedTime) return false;
                if (now - _globalLastBubbleTime < 2.6f) return false;
            }

            try
            {
                _host.ShowDialogueBubble(line, Mathf.Clamp(duration, 2.0f, 4.5f));
            }
            catch
            {
                return false;
            }

            _lastBubbleAt = now;
            _nextBubbleAllowedTime = now + unitCooldown;
            if (_squad != null)
            {
                _squad.LastBubbleAt = now;
                _squad.NextBubbleAllowedTime = now + squadCooldown;
            }
            _globalLastBubbleTime = now;
            return true;
        }

        [HideFromIl2Cpp]
        internal int GetCampId() => _campId;

        internal int CampId { [HideFromIl2Cpp] get => _campId; }
        internal bool IsAlive { [HideFromIl2Cpp] get => !_deathHandled && _host != null && !_host.deadFlag; }

        [HideFromIl2Cpp]
        internal bool IsDeadOrDying() => _deathHandled || _host == null || _host.deadFlag;

        [HideFromIl2Cpp]
        internal bool ShouldStayHolstered()
        {
            return !IsDeadOrDying() && _def != null &&
                   _def.Faction == NemesisFaction.IronOrder &&
                   _alertState != NemesisAlertState.Red_Combat &&
                   NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(this);
        }

        [HideFromIl2Cpp]
        internal bool ShouldThrottlePullOutWeapon(bool weaponAlreadyVisible)
        {
            float now = Time.time;
            if (weaponAlreadyVisible) return true;
            if (now - _lastPullOutAllowedTime < 0.45f) return true;
            _lastPullOutAllowedTime = now;
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool TryGet(BasicCharacterController ch, out NemesisHumanUnit unit)
        {
            unit = null;
            if (ch == null) return false;
            return ByHostPtr.TryGetValue(ch.Pointer, out unit) && unit != null;
        }

        [HideFromIl2Cpp]
        internal static void PruneDeadOrNull()
        {
            for (int i = LiveHumans.Count - 1; i >= 0; i--)
            {
                var u = LiveHumans[i];
                if (u == null || u._host == null || u._host.deadFlag || u._deathHandled)
                {
                    if (u != null && u._host != null)
                    {
                        ByHostPtr.Remove(u._host.Pointer);
                    }
                    LiveHumans.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void ClearAll()
        {
            _globalLastBubbleTime = -99f;
            var copy = new List<NemesisHumanUnit>(LiveHumans);
            LiveHumans.Clear();
            ByHostPtr.Clear();

            for (int i = 0; i < copy.Count; i++)
            {
                var u = copy[i];
                if (u == null) continue;
                u.CleanupVisuals();
                u.UnregisterTransientNpcData();

                var host = u._host;
                if (host != null)
                {
                    try { GameController.instance?.RemoveCharacter(host); } catch { }
                    if (host.gameObject != null)
                    {
                        try { Destroy(host.gameObject); } catch { }
                    }
                }
                else if (u.gameObject != null)
                {
                    try { Destroy(u.gameObject); } catch { }
                }
            }
        }

        [HideFromIl2Cpp]
        internal void Bind(
            HumanCharacterController host,
            GOAPAgent agent,
            NemesisEnemyDef def,
            float hpScale,
            float dmgScale,
            NemesisSquadInstance squad)
        {
            _host = host;
            _agent = agent;
            _def = def;
            _squad = squad;
            _campId = NemesisCatalog.GetCampId(def.Faction);
            _hpScale = Mathf.Clamp(hpScale, 0.15f, 5.0f);
            _dmgScale = Mathf.Clamp(dmgScale, 0.25f, 5.0f);
            _deathHandled = false;

            _abilityCooldown = UnityEngine.Random.Range(1.8f, 3.6f);
            _secondaryCooldown = UnityEngine.Random.Range(2.2f, 4.8f);
            _tacticalMoveTimer = UnityEngine.Random.Range(0.25f, 0.85f);
            _weaponMaintTimer = UnityEngine.Random.Range(0.2f, 0.6f);
            _medicHealTimer = UnityEngine.Random.Range(0.5f, 1.2f);
            _healSmokeCooldown = 0f;
            _selfHealUsesLeft = (def.Kind == NemesisKind.IronCommanderBoss) ? 2 : 1;
            _burstCooldown = UnityEngine.Random.Range(0.18f, 0.48f);
            _burstShotsLeft = 0;
            _shotIntervalTimer = 0f;
            _reloadStallTimer = 0f;
            _vanillaFireStallTimer = 0f;
            _meleeSwingTimer = 0.25f;
            _postStartStabilizeFrames = 0;
            _tookCombatDamage = false;

            _siteId = null;
            _patrolRadius = 9f;
            bool startNeutral =
                (def.Faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(this)) ||
                (def.Faction == NemesisFaction.ObsidianMercs &&
                 (ZedNemesisPlugin.CfgEnableLivingFactionEcology == null || ZedNemesisPlugin.CfgEnableLivingFactionEcology.Value));
            _alertState = startNeutral ? NemesisAlertState.White_Patrol : NemesisAlertState.Red_Combat;
            _patrolOrigin = host != null ? (Vector2)host.transform.position : Vector2.zero;
            _patrolWaypoint = _patrolOrigin;
            _throwCooldown = UnityEngine.Random.Range(3.0f, 6.0f);
            _bossPhase = 1;
            _bossPhaseInvulnUntil = 0f;
            _vulcanWindupTimer = 0f;
            _vulcanBurstShotsLeft = 0;
            _vulcanShotStepTimer = 0f;
            _vulcanCooldown = 3.2f;
            _tradePauseUntil = 0f;
            _holsterCooldown = 0f;
            _reloadRetryCooldown = 0f;
            _malfunctionClearCooldown = 0f;
            _weaponSwitchCooldown = 0f;
            _lastPullOutAllowedTime = -99f;
            _nextBubbleAllowedTime = -99f;
            _lastBubbleAt = -99f;
            _saidTradeGreet = false;
            _isMercStandoffHold = false;
            _standoffLookPos = Vector2.zero;
            _standoffHoldStopTimer = 0f;
            _controllingDrone = false;
            _controlledDrone = null;
            _droneControlStartTime = 0f;
            _pausedGoapForDrone = false;
            _reactiveWinStart = -99f;
            _reactiveWinOut = 0f;
            if (def.Kind == NemesisKind.IronCommanderBoss)
            {
                _exoShieldMaxHp = 28000f * _hpScale;
                _exoShieldHp = _exoShieldMaxHp;
                _bossPowerCutWeakened = false;
                _bossShieldRegenDelay = 0f;
            }
            else
            {
                _exoShieldMaxHp = 0f;
                _exoShieldHp = 0f;
            }

            ByHostPtr[_host.Pointer] = this;
            if (!LiveHumans.Contains(this)) LiveHumans.Add(this);
            if (_squad != null) NemesisSquadDirector.RegisterMember(_squad, this);

            if (startNeutral && _agent != null)
            {
                try
                {
                    _agent.mostThreateningCharacter = null;
                    _agent.threatDataDic?.Clear();
                }
                catch { }
            }

            SanitizeNpcLights(_host);
            SanitizeAllChildLights(_host);
            try { NemesisRenderHelper.ResolveFxLayerAndSorting(out _cachedLayer, out _cachedSortLayerId, out _); } catch { }
        }

        [HideFromIl2Cpp]
        internal void ConfigureCitadelPost(string siteId, Vector2 patrolCenter, float patrolRadius, bool powerCut)
        {
            _siteId = siteId;
            _patrolOrigin = patrolCenter;
            _patrolWaypoint = patrolCenter;
            _patrolRadius = Mathf.Max(2.5f, patrolRadius);
            _alertState = NemesisAlertState.White_Patrol;
            _patrolWaitTimer = UnityEngine.Random.Range(0.4f, 2.0f);

            // Clear immediate aggro so citadel garrison starts in stealth patrol
            try
            {
                if (_agent != null)
                {
                    _agent.mostThreateningCharacter = null;
                    _agent.threatDataDic?.Clear();
                }
            }
            catch { }

            if (powerCut)
            {
                OnSitePowerBlackout();
            }
        }

        [HideFromIl2Cpp]
        internal void ShowYellowSuspiciousStandoff(Vector2 lookPos)
        {
            if (IsDeadOrDying() || _host == null) return;
            Vector2 myPos = _host.transform.position;
            if (_alertState != NemesisAlertState.Red_Combat)
            {
                _alertState = NemesisAlertState.Yellow_Suspicious;
                _isMercStandoffHold = true;
                _standoffLookPos = lookPos;
                _suspiciousPos = myPos; // Hold position instead of walking into the player!
                _suspiciousTimer = 2.6f;
                if (_agent != null && _standoffHoldStopTimer <= 0f)
                {
                    _standoffHoldStopTimer = 0.45f;
                    try { _agent.MoveTo(myPos, 0.35f, false); } catch { }
                }
            }
            Vector2 delta = lookPos - myPos;
            if (delta.sqrMagnitude > 1e-4f)
            {
                _host.lookDirection = delta.normalized;
            }
        }

        [HideFromIl2Cpp]
        internal void LookSuspiciouslyAtCitadelIntruder(Vector2 intrudePos)
        {
            if (IsDeadOrDying() || _host == null || _alertState == NemesisAlertState.Red_Combat) return;
            Vector2 myPos = _host.transform.position;
            _alertState = NemesisAlertState.Yellow_Suspicious;
            _isMercStandoffHold = false;
            _suspiciousPos = intrudePos;
            _suspiciousTimer = Mathf.Max(_suspiciousTimer, 5.5f);
            Vector2 delta = intrudePos - myPos;
            if (delta.sqrMagnitude > 1e-4f)
            {
                _host.lookDirection = delta.normalized;
            }
            TryShowStatusBubble("站住！军事禁区不明人员！", 3.2f, 10f, 18f, urgent: true);
        }

        [HideFromIl2Cpp]
        internal void CalmDownIronOrderTowardPlayer(BasicCharacterController player)
        {
            if (IsDeadOrDying()) return;
            try
            {
                if (_agent != null)
                {
                    if (player != null) _agent.threatDataDic?.Remove(player);
                    if (_agent.mostThreateningCharacter != null && player != null &&
                        _agent.mostThreateningCharacter.Pointer == player.Pointer)
                    {
                        _agent.mostThreateningCharacter = null;
                    }
                }
            }
            catch { }

            if (_squad != null && _squad.SharedTarget != null && player != null &&
                _squad.SharedTarget.Pointer == player.Pointer)
            {
                _squad.SharedTarget = null;
            }

            if (_alertState == NemesisAlertState.Red_Combat && _host != null)
            {
                var alt = NemesisSquadDirector.FindClosestHostileForCamp(
                    _campId, _host.transform.position, _host.standVz, 26f, _host, false, this, requireLineOfSight: true);
                if (alt == null)
                {
                    _alertState = NemesisAlertState.White_Patrol;
                    _patrolWaitTimer = 0.6f;
                }
            }
        }

        [HideFromIl2Cpp]
        internal void CalmDownMercAfterIceBreak(BasicCharacterController player)
        {
            _isMercStandoffHold = false;
            CalmDownIronOrderTowardPlayer(player);
        }

        [HideFromIl2Cpp]
        internal void PausePatrolForTrade(float duration)
        {
            if (IsDeadOrDying() || _host == null) return;
            _tradePauseUntil = Mathf.Max(_tradePauseUntil, Time.time + Mathf.Max(0.5f, duration));
            _patrolWaitTimer = Mathf.Max(_patrolWaitTimer, duration);
            if (ShouldStayHolstered() && !_host.holsterWeapon && !_host.hosterRangedWeapon && _holsterCooldown <= 0f)
            {
                try { _host.HolsterWeapon(true, false); } catch { }
                _holsterCooldown = 0.85f;
            }
            var player = GameController.instance?.playerCharacter;
            Vector2 myPos = _host.transform.position;
            if (player != null)
            {
                Vector2 delta = (Vector2)player.transform.position - myPos;
                if (delta.sqrMagnitude > 1e-4f) _host.lookDirection = delta.normalized;
            }
            if (_agent != null)
            {
                try { _agent.MoveTo(myPos, 0.35f, false); } catch { }
            }
        }

        [HideFromIl2Cpp]
        internal void OnSitePowerBlackout()
        {
            if (_def != null && _def.Kind == NemesisKind.IronCommanderBoss && !_bossPowerCutWeakened)
            {
                _bossPowerCutWeakened = true;
                _exoShieldMaxHp *= 0.40f;
                _exoShieldHp = Mathf.Min(_exoShieldHp, _exoShieldMaxHp);
            }
        }

        [HideFromIl2Cpp]
        internal void TriggerRedCombatFromAlarm(BasicCharacterController target, Vector2 intrudePos)
        {
            if (IsDeadOrDying()) return;
            _isMercStandoffHold = false;
            _alertState = NemesisAlertState.Red_Combat;
            _suspiciousPos = intrudePos;
            if (target != null && !target.deadFlag && NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, target))
            {
                AlertTarget(target);
            }
        }

        [HideFromIl2Cpp]
        internal static bool TryGetBossHudInfo(
            Vector2 playerPos,
            out string title,
            out float hp,
            out float maxHp,
            out float shieldHp,
            out float shieldMaxHp,
            out int phase,
            out bool powerCut)
        {
            title = string.Empty;
            hp = 0f;
            maxHp = 1f;
            shieldHp = 0f;
            shieldMaxHp = 0f;
            phase = 1;
            powerCut = false;

            float bestDist = 95f;
            NemesisHumanUnit best = null;
            for (int i = 0; i < LiveHumans.Count; i++)
            {
                var hu = LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Kind != NemesisKind.IronCommanderBoss) continue;
                float d = Vector2.Distance(playerPos, hu.Host.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = hu;
                }
            }

            if (best == null) return false;
            title = best.Def.NameCn;
            hp = Mathf.Max(0f, best.Host.hp);
            maxHp = Mathf.Max(1f, best.Host.maxHP);
            shieldHp = Mathf.Max(0f, best._exoShieldHp);
            shieldMaxHp = Mathf.Max(0f, best._exoShieldMaxHp);
            phase = best._bossPhase;
            powerCut = best._bossPowerCutWeakened;
            return true;
        }

        [HideFromIl2Cpp]
        internal static void EnsureValidLight2DSortingLayers(Light2D l2d)
        {
            if (l2d == null) return;
            try
            {
                if (l2d.m_ApplyToSortingLayers == null || l2d.m_ApplyToSortingLayers.Length == 0)
                {
                    var playerFlash = GameController.instance?.playerCharacter?.handFlashLight;
                    if (playerFlash != null && playerFlash.m_ApplyToSortingLayers != null && playerFlash.m_ApplyToSortingLayers.Length > 0)
                    {
                        l2d.m_ApplyToSortingLayers = playerFlash.m_ApplyToSortingLayers;
                        return;
                    }

                    NemesisRenderHelper.ResolveFxLayerAndSorting(out _, out int sortId, out _);
                    l2d.m_ApplyToSortingLayers = sortId != 0
                        ? new Il2CppStructArray<int>(new[] { 0, sortId })
                        : new Il2CppStructArray<int>(new[] { 0 });
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void SanitizeNpcLights(HumanCharacterController human)
        {
            if (human == null) return;
            try
            {
                human.isFlashLightOn = false;
                if (human.handFlashLight != null)
                {
                    EnsureValidLight2DSortingLayers(human.handFlashLight);
                    if (human.handFlashLight.enabled) human.handFlashLight.enabled = false;
                }

                var rw = human.rangedWeapon;
                if (rw != null)
                {
                    if (rw.weaponData != null && rw.weaponData.GetProperty("za_ub_light") == "1")
                    {
                        rw.weaponData.SetProperty("za_ub_light", "0");
                    }

                    var x400 = rw.transform.Find("ZedArsenal_X400Light");
                    if (x400 != null)
                    {
                        var l2d = x400.GetComponent<Light2D>();
                        EnsureValidLight2DSortingLayers(l2d);
                        if (l2d != null && l2d.enabled) l2d.enabled = false;
                        if (x400.gameObject.activeSelf) x400.gameObject.SetActive(false);
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void SanitizeAllChildLights(HumanCharacterController human)
        {
            if (human == null) return;
            try
            {
                var lights = human.GetComponentsInChildren<Light2D>(true);
                if (lights != null)
                {
                    for (int i = 0; i < lights.Length; i++)
                    {
                        var l2d = lights[i];
                        if (l2d == null) continue;
                        EnsureValidLight2DSortingLayers(l2d);
                        l2d.enabled = false;
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal void AlertTarget(BasicCharacterController target)
        {
            if (IsDeadOrDying() || target == null || target.deadFlag) return;
            if (!NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, target)) return;
            _isMercStandoffHold = false;
            _alertState = NemesisAlertState.Red_Combat;

            if (_agent != null)
            {
                try
                {
                    var dic = _agent.threatDataDic;
                    if (dic != null && dic.TryGetValue(target, out var existing))
                    {
                        if (existing != null)
                        {
                            existing.position = GetTargetWorldPoint(target, _host.transform.position);
                            existing.zLevel = target.standVz;
                            existing.memoryExpirationTimeFlag = Mathf.Max(existing.memoryExpirationTimeFlag, Time.time + 15f);
                            if (_agent.mostThreateningCharacter == null || _agent.mostThreateningCharacter.deadFlag)
                            {
                                _agent.mostThreateningCharacter = target;
                            }
                            return;
                        }
                        dic.Remove(target);
                    }
                    _agent.SetThreatData(target);
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static float GetArmorMitigationFactor(NemesisKind kind, int ap)
        {
            switch (kind)
            {
                case NemesisKind.IronJuggernaut:
                    if (ap <= 1) return 0.25f;
                    if (ap == 2) return 0.42f;
                    if (ap == 3) return 0.60f;
                    return 0.82f;

                case NemesisKind.IronCommanderBoss:
                    if (ap <= 1) return 0.22f;
                    if (ap == 2) return 0.35f;
                    if (ap == 3) return 0.50f;
                    return 0.68f;

                case NemesisKind.IronShieldTrooper:
                    if (ap <= 1) return 0.36f;
                    if (ap == 2) return 0.52f;
                    if (ap == 3) return 0.70f;
                    return 0.88f;

                case NemesisKind.IronSniper:
                case NemesisKind.MercMarksman:
                case NemesisKind.RaiderMarksman:
                    if (ap <= 1) return 0.58f;
                    if (ap == 2) return 0.72f;
                    if (ap == 3) return 0.86f;
                    return 0.98f;

                case NemesisKind.RaiderWelder:
                    if (ap <= 1) return 0.36f;
                    if (ap == 2) return 0.54f;
                    if (ap == 3) return 0.68f;
                    return 0.88f;

                default: // 标准战术插板精锐 (特战队长/磁暴工兵/榴弹兵/幽灵突击手/战地医护/破城手)
                    if (ap <= 1) return 0.40f;
                    if (ap == 2) return 0.56f;
                    if (ap == 3) return 0.72f;
                    return 0.88f;
            }
        }

        [HideFromIl2Cpp]
        private float ApplyPostPartDamageCap(float prePartDamage, float partDmgFloat, int ap, bool isWeakpointOrGuardBreak)
        {
            if (prePartDamage <= 0.05f) return prePartDamage;
            float pMul = partDmgFloat > 0.05f ? partDmgFloat : 1.0f;
            bool isHead = pMul > 1.15f;
            float maxHp = (_host != null && _host.maxHP > 1f) ? _host.maxHP : 1000f;

            float capRatio;
            float softPct;
            float hardPct;
            switch (_def.Kind)
            {
                case NemesisKind.IronCommanderBoss:
                    capRatio = ap >= 4 ? (isHead ? 0.065f : 0.048f) : (isHead ? 0.045f : 0.032f);
                    softPct = 0.038f;
                    hardPct = 0.062f;
                    break;

                case NemesisKind.IronJuggernaut:
                case NemesisKind.IronShieldTrooper:
                case NemesisKind.RaiderWelder:
                    if (ap >= 4)
                    {
                        capRatio = isHead ? 0.32f : 0.24f;
                    }
                    else if (isWeakpointOrGuardBreak)
                    {
                        capRatio = isHead ? 0.26f : 0.19f;
                    }
                    else
                    {
                        capRatio = isHead ? 0.18f : 0.13f;
                    }
                    softPct = isWeakpointOrGuardBreak ? (0.20f * 1.55f) : 0.20f;
                    hardPct = isWeakpointOrGuardBreak ? (0.32f * 1.55f) : 0.32f;
                    break;

                case NemesisKind.IronSniper:
                case NemesisKind.MercMarksman:
                case NemesisKind.RaiderMarksman:
                    capRatio = ap >= 4 ? (isHead ? 0.60f : 0.45f) : (isHead ? 0.38f : 0.28f);
                    softPct = 0.42f;
                    hardPct = 0.62f;
                    break;

                default:
                    if (ap >= 4)
                    {
                        capRatio = isHead ? 0.48f : 0.36f;
                    }
                    else if (isWeakpointOrGuardBreak)
                    {
                        capRatio = isHead ? 0.38f : 0.28f;
                    }
                    else
                    {
                        capRatio = isHead ? 0.28f : 0.20f;
                    }
                    softPct = isWeakpointOrGuardBreak ? (0.32f * 1.55f) : 0.32f;
                    hardPct = isWeakpointOrGuardBreak ? (0.50f * 1.55f) : 0.50f;
                    break;
            }

            float actualCap = maxHp * capRatio;
            float actualDmg = Mathf.Min(prePartDamage * pMul, actualCap);
            actualDmg = NemesisCombatEffects.ApplySoftBurstWindowCap(
                ref _reactiveWinStart, ref _reactiveWinOut, actualDmg, maxHp * softPct, maxHp * hardPct, 1.0f);
            return actualDmg / pMul;
        }

        [HideFromIl2Cpp]
        internal float FilterIncomingDamage(float incomingDmg, Vector2 hitPoint, Vector2 force, int armorPenetration, float partDmgFloat = 1.0f)
        {
            if (IsDeadOrDying()) return 0f;
            _tookCombatDamage = true;
            if (_alertState != NemesisAlertState.Red_Combat && _host != null)
            {
                _alertState = NemesisAlertState.Red_Combat;
                var pl = GameController.instance?.playerCharacter;
                BasicCharacterController propagateTarget =
                    (pl != null && NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, pl)) ? pl : null;
                PropagateRedCombatAlert(_host.transform.position, propagateTarget);
            }
            if (_def == null || _host == null) return incomingDmg;

            if (_def.Kind == NemesisKind.IronCommanderBoss && Time.time < _bossPhaseInvulnUntil)
            {
                incomingDmg *= 0.12f;
            }

            Vector2 myPos = _host.transform.position;
            Vector2 faceDir = ResolveApproxFacingVector(myPos);
            Vector2 toHit = (hitPoint - myPos).sqrMagnitude > 1e-4f
                ? (hitPoint - myPos).normalized
                : (force.sqrMagnitude > 1e-4f ? (-force.normalized) : -faceDir);
            float dot = Vector2.Dot(faceDir, toHit);

            // 铁壁盾卫防爆盾：正面格挡75%伤害；仅 AP>=4 重穿甲、重冲量 >=340（反器材/重爆）或外部倒地/手雷破盾
            if (_def.Kind == NemesisKind.IronShieldTrooper)
            {
                if (Time.time >= _guardBrokenUntil && (armorPenetration >= 4 || force.magnitude >= 340f))
                {
                    _guardBrokenUntil = Time.time + 4.0f;
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, myPos, 0.75f);
                    if (_squad != null)
                    {
                        NemesisSquadDirector.BroadcastRadioAlert(_squad, "【破盾硬直】铁壁盾卫防爆盾被重击震裂，4秒内失去正面防御！", false);
                    }
                    TryShowStatusBubble("盾裂了！掩护我！", 2.8f, 16f, 10f, false);
                    float breakOut = incomingDmg * 1.05f;
                    return ApplyPostPartDamageCap(breakOut, partDmgFloat, armorPenetration, true);
                }

                if (Time.time < _guardBrokenUntil)
                {
                    float brokenOut = incomingDmg * 1.15f;
                    return ApplyPostPartDamageCap(brokenOut, partDmgFloat, armorPenetration, true);
                }

                float shieldOut;
                if (dot > 0.15f && armorPenetration < 4)
                {
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPoint, 0.55f);
                    NemesisCombatEffects.SpawnTracer(
                        hitPoint,
                        hitPoint + (faceDir + new Vector2(UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(-0.4f, 0.4f))) * 0.85f,
                        new Color(0.75f, 0.92f, 1.0f, 0.95f),
                        new Color(0.45f, 0.72f, 0.98f, 0.12f),
                        0.05f, 0.14f, _cachedLayer, _cachedSortLayerId);
                    shieldOut = incomingDmg * (armorPenetration == 3 ? 0.42f : 0.25f);
                }
                else
                {
                    shieldOut = incomingDmg * GetArmorMitigationFactor(_def.Kind, armorPenetration);
                }
                return ApplyPostPartDamageCap(shieldOut, partDmgFloat, armorPenetration, false);
            }

            // 爆破榴弹兵背部弹鼓弱点
            if (_def.Kind == NemesisKind.IronGrenadier && dot < -0.32f)
            {
                NemesisCombatEffects.SpawnTracer(
                    hitPoint, hitPoint + new Vector2(0f, 0.7f),
                    new Color(1f, 0.55f, 0.15f, 0.95f), new Color(1f, 0.25f, 0.08f, 0.2f),
                    0.07f, 0.16f, _cachedLayer, _cachedSortLayerId);
                float rearOut = incomingDmg * 1.45f;
                return ApplyPostPartDamageCap(rearOut, partDmgFloat, armorPenetration, true);
            }

            // 焊甲狂徒正面重焊接车门盾牌：弹开低穿弹，可用重爆/重踏破盾 4 秒
            if (_def.Kind == NemesisKind.RaiderWelder)
            {
                if (Time.time < _guardBrokenUntil)
                {
                    float brokenOut = incomingDmg * 1.20f;
                    return ApplyPostPartDamageCap(brokenOut, partDmgFloat, armorPenetration, true);
                }

                float welderOut;
                if (dot > 0.12f && armorPenetration < 4)
                {
                    if (armorPenetration < 3)
                    {
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, hitPoint, 0.55f);
                        NemesisCombatEffects.SpawnTracer(
                            hitPoint,
                            hitPoint + (faceDir + new Vector2(UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(-0.4f, 0.4f))) * 0.85f,
                            new Color(1f, 0.82f, 0.25f, 0.95f),
                            new Color(1f, 0.4f, 0.1f, 0.1f),
                            0.05f, 0.14f, _cachedLayer, _cachedSortLayerId);
                        welderOut = incomingDmg * 0.22f;
                    }
                    else
                    {
                        NemesisCombatEffects.SpawnTracer(
                            hitPoint,
                            hitPoint + (faceDir + new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(-0.35f, 0.35f))) * 0.65f,
                            new Color(1f, 0.86f, 0.40f, 0.85f),
                            new Color(1f, 0.5f, 0.15f, 0.1f),
                            0.04f, 0.11f, _cachedLayer, _cachedSortLayerId);
                        welderOut = incomingDmg * 0.50f;
                    }
                }
                else
                {
                    welderOut = incomingDmg * GetArmorMitigationFactor(_def.Kind, armorPenetration);
                }
                return ApplyPostPartDamageCap(welderOut, partDmgFloat, armorPenetration, false);
            }

            // 磁暴工兵背部电池短路弱点
            if (_def.Kind == NemesisKind.IronEmpEng && dot < -0.25f && Time.time >= _stunUntil)
            {
                _stunUntil = Time.time + 2.2f;
                HideTelegraph();
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, myPos, 0.65f);
                NemesisCombatEffects.SpawnVoltArc(myPos, myPos + new Vector2(0f, 0.6f), 0.25f, _cachedLayer, _cachedSortLayerId);

                int killed = NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
                if (killed < 2)
                {
                    for (int i = NemesisKamikazeDrone.ActiveDrones.Count - 1; i >= 0; i--)
                    {
                        var d = NemesisKamikazeDrone.ActiveDrones[i];
                        if (d != null && d.IsAlive && killed < 2)
                        {
                            d.ShortCircuitDestroy();
                            killed++;
                        }
                    }
                }
                if (_controllingDrone)
                {
                    ExitDroneControl(shotDown: true);
                }
                if (_squad != null)
                {
                    NemesisSquadDirector.BroadcastRadioAlert(_squad, "【弱点击穿】铁幕机械师背部电池短路，在飞巡飞弹失控炸毁！", false);
                }
                float empRearOut = incomingDmg * 1.45f;
                return ApplyPostPartDamageCap(empRearOut, partDmgFloat, armorPenetration, true);
            }

            float mitigated = incomingDmg * GetArmorMitigationFactor(_def.Kind, armorPenetration);
            float cappedPrePart = ApplyPostPartDamageCap(mitigated, partDmgFloat, armorPenetration, false);

            // 铁幕总司令外骨骼能源护盾吸收：按乘完部位倍率后的实际冲击值扣减并同步防穿透溢出绕过封顶
            if (_def.Kind == NemesisKind.IronCommanderBoss && _exoShieldHp > 0f)
            {
                float pMul = partDmgFloat > 0.05f ? partDmgFloat : 1.0f;
                float postPartStrike = cappedPrePart * pMul;
                _bossShieldRegenDelay = 5.5f;
                float absorbed = Mathf.Min(_exoShieldHp, postPartStrike);
                _exoShieldHp -= absorbed;
                float overflowPostPart = postPartStrike - absorbed;
                NemesisCombatEffects.SpawnVoltArc(
                    hitPoint, myPos + new Vector2(0f, 0.6f), 0.14f, _cachedLayer, _cachedSortLayerId);
                if (_exoShieldHp <= 0.1f)
                {
                    _exoShieldHp = 0f;
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, myPos, 0.85f);
                    NemesisManager.ShowAlertToast("【BOSS 破盾】铁幕总司令的外骨骼能源护盾已被击穿！快趁现在集中倾泻火力！", true);
                }
                return overflowPostPart / pMul;
            }
            return cappedPrePart;
        }

        [HideFromIl2Cpp]
        internal void OnExternalKnockdownRequested(BasicCharacterController.KnockdownCause cause, float duration)
        {
            if (IsDeadOrDying() || _def == null) return;
            if (_def.Kind == NemesisKind.RaiderWelder || _def.Kind == NemesisKind.IronShieldTrooper)
            {
                _guardBrokenUntil = Time.time + Mathf.Max(4.0f, duration + 1.5f);
                _stimUntil = 0f;
                if (_host != null)
                {
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, _host.transform.position, 0.7f);
                }
                if (_squad != null)
                {
                    string nameTag = _def.Kind == NemesisKind.IronShieldTrooper ? "铁壁盾卫防爆盾" : "疯狗重装焊卫的重盾";
                    NemesisSquadDirector.BroadcastRadioAlert(_squad, "【破防硬直】" + nameTag + "被击震破防，4秒内失去正面防弹掩护！", false);
                }
                TryShowStatusBubble("盾裂了！掩护我！", 2.8f, 16f, 10f, false);
            }
        }

        [HideFromIl2Cpp]
        internal static void ApplyExplosionGuardBreak(Vector2 center, float radius, float explodeDamage)
        {
            if (explodeDamage < 35f || LiveHumans.Count == 0) return;
            float reach = Mathf.Max(1.8f, radius) + 0.65f;
            float reachSq = reach * reach;
            for (int i = LiveHumans.Count - 1; i >= 0; i--)
            {
                var u = LiveHumans[i];
                if (u == null || u.IsDeadOrDying() || u._host == null || u._def == null) continue;
                if (u._def.Kind != NemesisKind.IronShieldTrooper && u._def.Kind != NemesisKind.RaiderWelder) continue;
                if (Time.time < u._guardBrokenUntil) continue;
                Vector2 delta = (Vector2)u._host.transform.position - center;
                if (delta.sqrMagnitude <= reachSq)
                {
                    u.OnExternalKnockdownRequested(BasicCharacterController.KnockdownCause.Impact, 2.5f);
                }
            }
        }

        [HideFromIl2Cpp]
        private Vector2 ResolveApproxFacingVector(Vector2 myPos)
        {
            var t = ResolveCombatTarget(myPos);
            if (t != null && !t.deadFlag)
            {
                Vector2 tPos = GetTargetWorldPoint(t, myPos);
                Vector2 diff = tPos - myPos;
                if (diff.sqrMagnitude > 1e-4f) return diff.normalized;
            }
            if (_host != null && _host.m_rigidbody != null && _host.m_rigidbody.velocity.sqrMagnitude > 0.05f)
            {
                return _host.m_rigidbody.velocity.normalized;
            }
            return Vector2.right;
        }

        public void Update()
        {
            if (_deathHandled) return;
            if (_host == null || _host.deadFlag)
            {
                HandleExternalOrLateCleanup();
                return;
            }
            if (Time.timeScale <= 0.001f) return;

            float dt = Time.deltaTime;
            if (_abilityCooldown > 0f) _abilityCooldown = Mathf.Max(0f, _abilityCooldown - dt);
            if (_secondaryCooldown > 0f) _secondaryCooldown = Mathf.Max(0f, _secondaryCooldown - dt);
            if (_tacticalMoveTimer > 0f) _tacticalMoveTimer -= dt;
            if (_weaponMaintTimer > 0f) _weaponMaintTimer -= dt;
            if (_medicHealTimer > 0f) _medicHealTimer -= dt;
            if (_meleeSwingTimer > 0f) _meleeSwingTimer = Mathf.Max(0f, _meleeSwingTimer - dt);

            if (_def != null && _postStartStabilizeFrames < 8 && (_agent == null || _agent.agentStartedFlag))
            {
                _postStartStabilizeFrames++;
                NemesisFactionAndGear.EnsurePostStartLoadoutAndStats(_host, _agent, _def, _hpScale, _tookCombatDamage);
                if (_postStartStabilizeFrames == 1)
                {
                    NemesisHumanVisuals.ApplyAllVisualOverrides(_host, _def.Id);
                }
                if (_postStartStabilizeFrames <= 2)
                {
                    SanitizeAllChildLights(_host);
                }
            }

            if (_def == null) return;

            if (_agent != null)
            {
                try
                {
                    var mt = _agent.mostThreateningCharacter;
                    if (mt != null && (mt.deadFlag || !NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, mt)))
                    {
                        _agent.threatDataDic?.Remove(mt);
                        _agent.mostThreateningCharacter = null;
                    }
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && !NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, p))
                    {
                        _agent.threatDataDic?.Remove(p);
                    }
                }
                catch { }
            }

            // Speed boost for stim or Boss Phase 3 overdrive
            float speedMul = (Time.time < _stimUntil) ? 1.48f : (_def.Kind == NemesisKind.IronCommanderBoss && _bossPhase >= 3 ? 1.28f : 1.0f);
            _host.defaultMoveSpeed = _def.MoveSpeed * speedMul;

            // Boss Exo-Shield slow recharge when not blacked out and out of recent fire
            if (_def.Kind == NemesisKind.IronCommanderBoss)
            {
                if (_bossShieldRegenDelay > 0f) _bossShieldRegenDelay -= dt;
                else if (!_bossPowerCutWeakened && _exoShieldHp > 0f && _exoShieldHp < _exoShieldMaxHp)
                {
                    _exoShieldHp = Mathf.Min(_exoShieldMaxHp, _exoShieldHp + (_exoShieldMaxHp * 0.008f) * dt);
                }
            }

            if (_throwCooldown > 0f) _throwCooldown = Mathf.Max(0f, _throwCooldown - dt);
            if (_retreatCoverTimer > 0f) _retreatCoverTimer = Mathf.Max(0f, _retreatCoverTimer - dt);
            if (_holsterCooldown > 0f) _holsterCooldown = Mathf.Max(0f, _holsterCooldown - dt);
            if (_reloadRetryCooldown > 0f) _reloadRetryCooldown = Mathf.Max(0f, _reloadRetryCooldown - dt);
            if (_malfunctionClearCooldown > 0f) _malfunctionClearCooldown = Mathf.Max(0f, _malfunctionClearCooldown - dt);
            if (_weaponSwitchCooldown > 0f) _weaponSwitchCooldown = Mathf.Max(0f, _weaponSwitchCooldown - dt);
            if (_standoffHoldStopTimer > 0f) _standoffHoldStopTimer = Mathf.Max(0f, _standoffHoldStopTimer - dt);

            if (Time.time < _stunUntil)
            {
                if (_controllingDrone)
                {
                    NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
                    ExitDroneControl(shotDown: true);
                }
                HideTelegraph();
                return;
            }

            Vector2 myPos = _host.transform.position;

            if (_controllingDrone && TickDroneControl(dt, myPos))
            {
                return;
            }

            if (Time.time < _tradePauseUntil && _alertState != NemesisAlertState.Red_Combat)
            {
                var p = GameController.instance?.playerCharacter;
                if (p != null)
                {
                    Vector2 look = (Vector2)p.transform.position - myPos;
                    if (look.sqrMagnitude > 1e-4f) _host.lookDirection = look.normalized;
                }
                return;
            }

            // Stealth / Patrol / Suspicious state machine for garrisoned / neutral units
            if (_alertState != NemesisAlertState.Red_Combat)
            {
                TickPatrolAndStealthAwareness(dt, myPos);
                if (_alertState != NemesisAlertState.Red_Combat) return;
            }

            var target = ResolveCombatTarget(myPos);

            // Low-HP self-first-aid & MercMedic squad triage
            if (_medicHealTimer <= 0f)
            {
                _medicHealTimer = 0.85f;
                TickMedicalAndSurvival(myPos);
            }

            // Weapon reload & CQB sidearm switching
            if (_weaponMaintTimer <= 0f)
            {
                _weaponMaintTimer = 0.45f;
                TickWeaponDiscipline(myPos, target);
            }

            if (target == null || target.deadFlag)
            {
                if (_sniperAiming)
                {
                    _sniperAiming = false;
                    _sniperTarget = null;
                    HideTelegraph();
                }
                if ((_def.Faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(this)) ||
                    (_def.Faction == NemesisFaction.ObsidianMercs && !NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, GameController.instance?.playerCharacter)))
                {
                    _alertState = NemesisAlertState.White_Patrol;
                    _patrolWaitTimer = 0.5f;
                }
                return;
            }

            Vector2 targetPos = GetTargetWorldPoint(target, myPos);
            float dist = Vector2.Distance(myPos, targetPos);

            // Signature elite abilities
            TickSignatureAbilities(dt, myPos, target, targetPos, dist);
            if (_controllingDrone) return;

            // Active combat weapon fire against ALL hostile targets (on foot, in vehicles/mechs, rival squads, mutants)
            if (!_sniperAiming && !_controllingDrone)
            {
                TickActiveWeaponCombat(dt, myPos, target, targetPos, dist);
            }

            // Tactical squad movement adjustments (skip overwrite while retreating to cover)
            if (!_sniperAiming && !_controllingDrone && _retreatCoverTimer <= 0f)
            {
                Vector2 desiredPos = NemesisSquadDirector.ComputeTacticalDesiredPosition(_squad, this, myPos, targetPos, dist);
                bool commanderHoldFire = _def != null && _def.Kind == NemesisKind.IronCommanderBoss &&
                    (_vulcanBurstShotsLeft > 0 || (Time.time - _lastCombatFireTime) < 1.2f) &&
                    dist >= 8.0f && dist <= 25.0f &&
                    NemesisCombatEffects.HasLineOfSight(myPos, targetPos) &&
                    (NemesisBossEntities.ActiveWreck == null || Vector2.Distance(myPos, NemesisBossEntities.ActiveWreck.Pos) >= 5.2f);
                bool needReposition = !commanderHoldFire &&
                    (Vector2.Distance(myPos, desiredPos) > 2.4f ||
                     (_def.TacticalSlot == SquadTacticalSlot.OverwatchSniper && dist < 11f));
                bool attemptedMove = _agent != null && dist <= _def.SightRange + 14f && needReposition;

                TickCombatUnstuck(dt, myPos, target, targetPos, dist, desiredPos, attemptedMove);
                if (_tacticalMoveTimer <= 0f)
                {
                    _tacticalMoveTimer = 0.70f;
                    if (attemptedMove)
                    {
                        try { _agent.MoveTo(desiredPos, 1.5f, true); } catch { }
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private bool ProbeTrulyPathBlocked(Vector2 myPos, Vector2 moveGoal, bool inWreck)
        {
            if (inWreck) return true;

            int openDirs = CountOpenWalkDirsAround(myPos, 1.35f);
            if (openDirs <= 2) return true;

            bool agentBlocked = false;
            bool reachable = true;
            Vector2 probeGoal = moveGoal;
            if (_agent != null)
            {
                try
                {
                    agentBlocked = _agent.cantFindPath ||
                                   _agent.pathfindingFailedCounter >= 2 ||
                                   _agent.lastPathFindingStalled ||
                                   _agent.isStuck;
                    if (_agent.hasNavigationTarget && (Vector2.Distance(_agent.navigationTarget, myPos) > 1.2f))
                    {
                        probeGoal = _agent.navigationTarget;
                    }
                    reachable = _agent.CheckPathReachable(probeGoal);
                }
                catch { }
            }

            bool waypointsEmpty = false;
            try
            {
                var nav = NavigateManager.instance;
                if (nav != null && Vector2.Distance(myPos, probeGoal) > 1.6f)
                {
                    var wps = nav.GetWaypoints(
                        new Vector3(myPos.x, myPos.y, 0f),
                        new Vector3(probeGoal.x, probeGoal.y, 0f),
                        true,
                        false,
                        ZedZone.Net.NetZLayers.LocalZLevel());
                    waypointsEmpty = (wps == null || wps.Count == 0);
                }
            }
            catch { }

            if (!reachable && agentBlocked) return true;
            if (waypointsEmpty && (agentBlocked || !reachable || openDirs <= 4)) return true;
            return false;
        }

        private static int CountOpenWalkDirsAround(Vector2 center, float probeDist)
        {
            int open = 0;
            for (int r = 0; r < 8; r++)
            {
                float ang = r * (Mathf.PI * 0.25f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 probe = center + dir * probeDist;
                if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(probe, 0)) continue;
                if (NemesisCitadelBuildings.IsPointInsideAnyClosedBuilding(probe)) continue;
                if (NemesisBossEntities.ActiveWreck != null &&
                    Vector2.Distance(probe, NemesisBossEntities.ActiveWreck.Pos) < 4.8f)
                    continue;
                if (NemesisCombatEffects.TraceSightWallHit(center, probe, out _)) continue;

                bool hitSolid = false;
                try
                {
                    var hits = Physics2D.RaycastAll(center, dir, probeDist);
                    if (hits != null)
                    {
                        for (int i = 0; i < hits.Length; i++)
                        {
                            var col = hits[i].collider;
                            if (col == null || col.isTrigger) continue;
                            if (NemesisTacticalProps.IsOurSandbagCollider(col)) continue;
                            if (col.GetComponentInParent<BasicCharacterController>() != null) continue;
                            hitSolid = true;
                            break;
                        }
                    }
                    if (!hitSolid)
                    {
                        var overlap = Physics2D.OverlapCircleAll(probe, 0.42f);
                        if (overlap != null)
                        {
                            for (int i = 0; i < overlap.Length; i++)
                            {
                                var col = overlap[i];
                                if (col == null || col.isTrigger) continue;
                                if (NemesisTacticalProps.IsOurSandbagCollider(col)) continue;
                                if (col.GetComponentInParent<BasicCharacterController>() != null) continue;
                                hitSolid = true;
                                break;
                            }
                        }
                    }
                }
                catch { }

                if (!hitSolid) open++;
            }
            return open;
        }

        [HideFromIl2Cpp]
        private void TickCombatUnstuck(
            float dt,
            Vector2 myPos,
            BasicCharacterController target,
            Vector2 targetPos,
            float dist,
            Vector2 desiredPos,
            bool attemptedMove)
        {
            if (_def == null || _host == null || _host.deadFlag) return;
            if (_unstuckCooldown > 0f) _unstuckCooldown = Mathf.Max(0f, _unstuckCooldown - dt);

            if (!_unstuckAnchorInit || Vector2.Distance(myPos, _unstuckAnchorPos) >= 0.78f)
            {
                _unstuckAnchorPos = myPos;
                _unstuckStallTimer = 0f;
                _lastPathProbeBlocked = false;
                _unstuckAnchorInit = true;
                return;
            }

            if (_unstuckCooldown > 0f) return;

            bool isCommander = _def.Kind == NemesisKind.IronCommanderBoss;
            bool isBossFightUnit = isCommander ||
                (NemesisBossDirector.IsEncounterActive && _def.Faction == NemesisFaction.IronOrder);
            if (!isBossFightUnit) return;

            bool hasLos = NemesisCombatEffects.HasLineOfSight(myPos, targetPos);
            bool inWreck = NemesisBossEntities.ActiveWreck != null &&
                Vector2.Distance(myPos, NemesisBossEntities.ActiveWreck.Pos) < 5.2f;
            bool recentlyFired = (Time.time - _lastCombatFireTime) < 3.6f;

            // Never warp/teleport when standing ground in valid LOS fighting position or while actively shooting
            bool holdingCombatFire = hasLos && !inWreck && dist >= 7.5f && dist <= 26.5f &&
                (recentlyFired || _vulcanBurstShotsLeft > 0 || _burstShotsLeft > 0);
            if (holdingCombatFire)
            {
                _unstuckStallTimer = 0f;
                _lastPathProbeBlocked = false;
                return;
            }

            bool mustRelocate = inWreck || !hasLos || dist > 26.5f || dist < 7.5f;
            bool isTryingToMove = attemptedMove || (_agent != null && _agent.hasNavigationTarget);
            if (!mustRelocate && !isTryingToMove)
            {
                _unstuckStallTimer = Mathf.Max(0f, _unstuckStallTimer - dt * 1.5f);
                _lastPathProbeBlocked = false;
                return;
            }

            _pathProbeTimer -= dt;
            if (_pathProbeTimer <= 0f)
            {
                _pathProbeTimer = 0.45f;
                Vector2 goalPt = (!hasLos || dist > 26.5f)
                    ? Vector2.Lerp(myPos, targetPos, 0.55f)
                    : desiredPos;
                _lastPathProbeBlocked = ProbeTrulyPathBlocked(myPos, goalPt, inWreck);
            }

            if (!_lastPathProbeBlocked)
            {
                _unstuckStallTimer = Mathf.Max(0f, _unstuckStallTimer - dt * 1.5f);
                return;
            }

            _unstuckStallTimer += dt * (inWreck ? 1.65f : 1.0f);
            float threshold = isCommander ? 3.80f : 4.80f;
            if (_unstuckStallTimer < threshold) return;

            var site = NemesisIronCitadel.GetSiteById(_siteId);
            if (!NemesisIronCitadel.TryFindOpenBossRelocatePoint(
                site, targetPos, myPos, 12.5f, 22.0f, 2.6f, true, out Vector2 escapePos))
            {
                return;
            }

            _unstuckStallTimer = 0f;
            _lastPathProbeBlocked = false;
            _unstuckCooldown = isCommander ? 9.5f : 11.0f;
            _unstuckAnchorPos = escapePos;
            _unstuckAnchorInit = true;

            ResolveHostBodySorting(out int layer, out int sortId, out _);
            NemesisCombatEffects.SpawnVoltArc(myPos, myPos + new Vector2(0f, 1.35f), 0.36f, layer, sortId);
            NemesisCombatEffects.SpawnVoltArc(escapePos + new Vector2(0f, 1.35f), escapePos, 0.36f, layer, sortId);

            try
            {
                _host.transform.position = new Vector3(escapePos.x, escapePos.y, _host.transform.position.z);
                if (_host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                _agent?.ResetStuckDetection();
                _agent?.MoveTo(desiredPos, 1.5f, true);
            }
            catch { }

            if (isCommander)
            {
                NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipMechLand, escapePos, 0.72f);
                TryShowStatusBubble("地形彻底封堵，推进器强制突围转移！", 2.8f, 4f, 6f, true);
            }
        }

        [HideFromIl2Cpp]
        private void TickPatrolAndStealthAwareness(float dt, Vector2 myPos)
        {
            _sightScanTimer -= dt;
            if (_sightScanTimer <= 0f)
            {
                _sightScanTimer = 0.18f;

                var player = GameController.instance?.playerCharacter;
                bool canAttackPlayer = player != null && !player.deadFlag &&
                                       NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_campId, player, this);
                bool isNight = NemesisCitadelRuntime.IsNightOrDusk();
                float visionDist = isNight ? 11.5f : 21.5f;
                float halfConeCos = _alertState == NemesisAlertState.Yellow_Suspicious
                    ? Mathf.Cos(65f * Mathf.Deg2Rad)
                    : Mathf.Cos(55f * Mathf.Deg2Rad);

                if (canAttackPlayer)
                {
                    Vector2 pPos = GetTargetWorldPoint(player, myPos);
                    Vector2 delta = pPos - myPos;
                    float dist = delta.magnitude;

                    if (dist <= visionDist && dist > 0.2f)
                    {
                        Vector2 look = _host.lookDirection.sqrMagnitude > 1e-4f
                            ? _host.lookDirection.normalized
                            : ResolveApproxFacingVector(myPos);
                        float dot = Vector2.Dot(look, delta / dist);
                        if ((dot >= halfConeCos || dist <= 2.6f) && NemesisCombatEffects.HasLineOfSight(myPos, pPos))
                        {
                            _alertState = NemesisAlertState.Red_Combat;
                            AlertTarget(player);
                            PropagateRedCombatAlert(myPos, player);
                            return;
                        }
                    }

                    // Gunfire noise awareness: un-silenced gunfire near outpost wakes yellow suspicion (damped through closed walls)
                    bool noisyGunfire = false;
                    try
                    {
                        bool closedWallGap = NemesisCitadelBuildings.AreSeparatedByClosedBuilding(myPos, pPos);
                        float hearDist = closedWallGap ? 12f : 22f;
                        if (player.rangedWeapon != null && player.isRangedWeaponAiming && dist <= hearDist && Input.GetMouseButton(0))
                        {
                            noisyGunfire = true;
                        }
                    }
                    catch { }

                    if (noisyGunfire && _alertState == NemesisAlertState.White_Patrol)
                    {
                        _alertState = NemesisAlertState.Yellow_Suspicious;
                        _suspiciousPos = pPos;
                        _suspiciousTimer = 14f;
                    }
                }

                // Active living-world scan: even peaceful Iron Order / Merc patrols sweep zombies, mutants, bandits & Mad Dog Raiders!
                var ambientHostile = NemesisSquadDirector.FindClosestHostileForCamp(
                    _campId, myPos, _host.standVz, 25f, _host, false, this, requireLineOfSight: true);
                if (ambientHostile != null && !ambientHostile.deadFlag)
                {
                    Vector2 hPos = GetTargetWorldPoint(ambientHostile, myPos);
                    if (Vector2.Distance(myPos, hPos) <= visionDist + 2f &&
                        NemesisCombatEffects.HasLineOfSight(myPos, hPos))
                    {
                        _alertState = NemesisAlertState.Red_Combat;
                        AlertTarget(ambientHostile);
                        PropagateRedCombatAlert(myPos, ambientHostile);
                        int aCamp = ambientHostile.characterData != null ? ambientHostile.characterData.camp : 1;
                        bool isOutlaw = aCamp == NemesisCatalog.CampMadDogRaiders ||
                                        NemesisCombatEffects.IsVanillaHostileHuman(ambientHostile);
                        if (_def.Faction == NemesisFaction.IronOrder)
                        {
                            string line = isOutlaw
                                ? (UnityEngine.Random.value < 0.5f ? "发现武装匪徒，开火！" : "压制前方匪帮！")
                                : (UnityEngine.Random.value < 0.5f ? "发现感染体，清扫街区！" : "清除前方感染体！");
                            TryShowStatusBubble(line, 3.0f, 24f, 14f, false);
                        }
                        else if (_def.Faction == NemesisFaction.ObsidianMercs)
                        {
                            string line = UnityEngine.Random.value < 0.5f ? "有脏东西，清理掉！" : "接敌！别挡道！";
                            TryShowStatusBubble(line, 3.0f, 24f, 15f, false);
                        }
                        else if (_def.Faction == NemesisFaction.MadDogRaiders)
                        {
                            string line = UnityEngine.Random.value < 0.5f ? "肥羊来了，上！" : "抢光这儿！一个不留！";
                            TryShowStatusBubble(line, 3.0f, 22f, 14f, false);
                        }
                        return;
                    }
                }
            }

            if (_alertState == NemesisAlertState.Yellow_Suspicious)
            {
                _suspiciousTimer -= dt;
                if (_suspiciousTimer <= 0f)
                {
                    _isMercStandoffHold = false;
                    _alertState = NemesisAlertState.White_Patrol;
                    _patrolWaitTimer = 0.5f;
                    return;
                }
                if (_isMercStandoffHold)
                {
                    Vector2 look = _standoffLookPos - myPos;
                    if (look.sqrMagnitude > 1e-4f) _host.lookDirection = look.normalized;
                    if (_agent != null && _standoffHoldStopTimer <= 0f)
                    {
                        _standoffHoldStopTimer = 0.55f;
                        try { _agent.MoveTo(myPos, 0.35f, false); } catch { }
                    }
                    return;
                }
                if (_agent != null && Vector2.Distance(myPos, _suspiciousPos) > 1.8f && _tacticalMoveTimer <= 0f)
                {
                    _tacticalMoveTimer = 0.8f;
                    try { _agent.MoveTo(_suspiciousPos, 1.5f, true); } catch { }
                }
                return;
            }

            // White_Patrol gentle guard patrol around assigned post (or escort follow around player)
            if (ShouldStayHolstered() && !_host.holsterWeapon && !_host.hosterRangedWeapon && _holsterCooldown <= 0f)
            {
                try { _host.HolsterWeapon(true, false); } catch { }
                _holsterCooldown = 0.85f;
            }

            if (_squad != null && _squad.IsPlayerEscort)
            {
                _patrolWaitTimer -= dt;
                if (_patrolWaitTimer <= 0f)
                {
                    _patrolWaitTimer = 0.85f;
                    var ep = GameController.instance?.playerCharacter;
                    if (ep != null && !ep.deadFlag)
                    {
                        Vector2 pWorld = (ep.isDriving && ep.drivingVehicle != null)
                            ? (Vector2)ep.drivingVehicle.transform.position
                            : (Vector2)ep.transform.position;
                        Vector2 followPos = NemesisSquadDirector.ComputeEscortFollowPos(_squad, this, pWorld);
                        _patrolOrigin = followPos;
                        _patrolWaypoint = followPos;
                        Vector2 fDir = followPos - myPos;
                        if (fDir.sqrMagnitude > 0.04f) _host.lookDirection = fDir.normalized;
                        if (_agent != null && fDir.magnitude > 2.2f)
                        {
                            try { _agent.MoveTo(followPos, 1.5f, true); } catch { }
                        }
                    }
                }
                return;
            }

            _patrolWaitTimer -= dt;
            if (_patrolWaitTimer <= 0f)
            {
                if (Vector2.Distance(myPos, _patrolWaypoint) <= 1.8f || Vector2.Distance(myPos, _patrolOrigin) > _patrolRadius + 4f)
                {
                    Vector2 nextWp = _patrolOrigin + UnityEngine.Random.insideUnitCircle * Mathf.Min(4.5f, _patrolRadius);
                    if (_def.Faction == NemesisFaction.ObsidianMercs)
                    {
                        var p = GameController.instance?.playerCharacter;
                        if (p != null && !p.deadFlag && !NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(_campId, p, this))
                        {
                            Vector2 pp = GetTargetWorldPoint(p, myPos);
                            float curD = Vector2.Distance(myPos, pp);
                            float wpD = Vector2.Distance(nextWp, pp);
                            if (wpD < 22f && wpD < curD)
                            {
                                Vector2 away = (myPos - pp).sqrMagnitude > 1e-4f ? (myPos - pp).normalized : Vector2.right;
                                nextWp = myPos + away * 2.2f;
                            }
                        }
                    }
                    _patrolWaypoint = nextWp;
                    _patrolWaitTimer = UnityEngine.Random.Range(3.2f, 5.5f);
                }
                else
                {
                    _patrolWaitTimer = 1.4f;
                }
                Vector2 moveDir = _patrolWaypoint - myPos;
                if (moveDir.sqrMagnitude > 0.04f)
                {
                    _host.lookDirection = moveDir.normalized;
                }
                if (_agent != null)
                {
                    try { _agent.MoveTo(_patrolWaypoint, 1.2f, true); } catch { }
                }
            }
        }

        [HideFromIl2Cpp]
        private void PropagateRedCombatAlert(Vector2 origin, BasicCharacterController target)
        {
            for (int i = 0; i < LiveHumans.Count; i++)
            {
                var other = LiveHumans[i];
                if (other == null || other == this || !other.IsAlive || other.Host == null) continue;
                if (other.CampId != _campId) continue;
                if (Vector2.Distance(origin, other.Host.transform.position) <= 18f)
                {
                    if (other._alertState != NemesisAlertState.Red_Combat)
                    {
                        other._alertState = NemesisAlertState.Red_Combat;
                        if (target != null && !target.deadFlag &&
                            NemesisFactionDiplomacy.ShouldUnitAttackTarget(other, target))
                        {
                            other.AlertTarget(target);
                        }
                    }
                }
            }
        }

        public void LateUpdate()
        {
            if (_deathHandled || _host == null || _host.deadFlag) return;
            SanitizeNpcLights(_host);
            if (_def != null)
            {
                NemesisHumanVisuals.EnforcePersistentAccessories(_host, _def.Id);
            }
            if (_controllingDrone)
            {
                try
                {
                    _host.movementInput = Vector2.zero;
                    if (_host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                    _host.stealthFlag = true;
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private BasicCharacterController ResolveCombatTarget(Vector2 myPos)
        {
            if (_agent != null)
            {
                try
                {
                    var t = _agent.GetMostThreatCharacter();
                    if (t != null && !t.deadFlag && NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, t))
                    {
                        Vector2 tPos = GetTargetWorldPoint(t, myPos);
                        if (NemesisCombatEffects.HasLineOfSight(myPos, tPos))
                        {
                            return t;
                        }
                    }
                }
                catch { }
            }

            var losTarget = NemesisSquadDirector.FindClosestHostileForCamp(
                _campId, myPos, _host.standVz, _def != null ? _def.SightRange + 10f : 30f, _host, false, this, requireLineOfSight: true);
            if (losTarget != null)
            {
                return losTarget;
            }

            if (_squad != null && _squad.SharedTarget != null && !_squad.SharedTarget.deadFlag &&
                _squad.TargetMemoryLeft > 0f &&
                NemesisFactionDiplomacy.ShouldUnitAttackTarget(this, _squad.SharedTarget))
            {
                Vector2 sPos = GetTargetWorldPoint(_squad.SharedTarget, myPos);
                if (!NemesisCitadelBuildings.AreSeparatedByClosedBuilding(myPos, sPos))
                {
                    return _squad.SharedTarget;
                }
            }

            return null;
        }

        [HideFromIl2Cpp]
        private static Vector2 GetTargetWorldPoint(BasicCharacterController target, Vector2 fromPos)
        {
            if (target == null) return fromPos;
            var hum = target.TryCast<HumanCharacterController>();
            if (hum != null && hum.isDriving && hum.drivingVehicle != null)
            {
                try { return hum.drivingVehicle.GetClosestBodyPoint(fromPos); }
                catch { return hum.drivingVehicle.transform.position; }
            }
            return target.transform.position;
        }

        [HideFromIl2Cpp]
        private void TickMedicalAndSurvival(Vector2 myPos)
        {
            // Self retreat-to-cover + smoke-screen + emergency field dressing on low HP (<40%) with limited uses
            if (_selfHealUsesLeft > 0 && _host.maxHP > 1f && _host.hp < _host.maxHP * 0.40f && Time.time >= _healSmokeCooldown)
            {
                _selfHealUsesLeft--;
                _healSmokeCooldown = Time.time + 26f;

                var tgt = ResolveCombatTarget(myPos);
                if (!string.IsNullOrEmpty(_siteId) && tgt != null && _agent != null)
                {
                    Vector2 tPos = GetTargetWorldPoint(tgt, myPos);
                    if (NemesisIronCitadel.FindBestCoverNear(_siteId, myPos, tPos, 18f, out Vector2 coverPos))
                    {
                        _retreatCoverTimer = 2.6f;
                        try { _agent.MoveTo(coverPos, 1.5f, true); } catch { }
                    }
                }

                // Pop tactical smoke directly at feet/cover
                SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                NemesisCombatEffects.SpawnTacticalSmoke(
                    myPos + new Vector2(0f, 0.3f), myPos + UnityEngine.Random.insideUnitCircle * 1.4f,
                    _host.standVz, zLevel, _cachedLayer, _cachedSortLayerId, _campId, _host);

                float healAmt = _host.maxHP * 0.18f;
                _host.hp = Mathf.Min(_host.maxHP, _host.hp + healAmt);
                try { GameController.instance?.SonarWaveEffect(myPos, 2.4f, 10f, 3f, 0.35f, 0.25f, true); } catch { }
                NemesisCombatEffects.SpawnTracer(
                    myPos, myPos + new Vector2(0f, 0.9f),
                    new Color(0.75f, 0.88f, 0.78f, 0.7f), new Color(0.85f, 0.95f, 0.88f, 0.1f),
                    0.45f, 0.55f, _cachedLayer, _cachedSortLayerId);
            }

            // MercMedic field triage heals hurt squadmates
            if (_def.Kind == NemesisKind.MercMedic && _squad != null && _secondaryCooldown <= 0f)
            {
                NemesisHumanUnit neediest = null;
                float lowestRatio = 0.74f;
                for (int i = 0; i < _squad.Members.Count; i++)
                {
                    var m = _squad.Members[i];
                    if (m == null || m == this || !m.IsAlive || m.Host == null) continue;
                    if (m.Host.maxHP <= 1f) continue;
                    float ratio = m.Host.hp / m.Host.maxHP;
                    if (ratio < lowestRatio && Vector2.Distance(myPos, (Vector2)m.Host.transform.position) <= 6.8f)
                    {
                        lowestRatio = ratio;
                        neediest = m;
                    }
                }

                if (neediest != null)
                {
                    _secondaryCooldown = 7.5f;
                    float heal = Mathf.Max(45f, neediest.Host.maxHP * 0.22f);
                    neediest.Host.hp = Mathf.Min(neediest.Host.maxHP, neediest.Host.hp + heal);
                    Vector2 allyPos = neediest.Host.transform.position;
                    NemesisCombatEffects.SpawnTracer(
                        myPos + new Vector2(0f, 0.45f), allyPos + new Vector2(0f, 0.45f),
                        new Color(0.28f, 0.95f, 0.65f, 0.92f), new Color(0.55f, 1.0f, 0.78f, 0.40f),
                        0.08f, 0.35f, _cachedLayer, _cachedSortLayerId);
                    NemesisSquadDirector.BroadcastRadioAlert(_squad, "【战场电台】[黑曜雇佣兵团] 战地医护官正在对受伤队友进行紧急救治！", false);
                    TryShowStatusBubble("撑住，给你打一针！", 2.8f, 18f, 12f, false);
                }
            }
        }

        [HideFromIl2Cpp]
        private void TickWeaponDiscipline(Vector2 myPos, BasicCharacterController target)
        {
            var cd = _host.characterData;
            var eq = cd != null ? cd.characterEquipmentData : null;
            var rw = _host.rangedWeapon;

            if (rw != null && rw.weaponData != null && !rw.isReloading && !rw.isMalfunction)
            {
                int loaded = 0;
                try { loaded = BasicRangedWeapon.GetLoadedAmmo(rw.weaponData); } catch { }
                if (loaded <= 0 && _reloadRetryCooldown <= 0f)
                {
                    _reloadRetryCooldown = 0.95f;
                    int invAmmo = 0;
                    try { invAmmo = BasicRangedWeapon.GetInventoryAmmoTotal(_host, rw.weaponData, -1); } catch { }
                    if (invAmmo > 0)
                    {
                        bool started = false;
                        try { started = rw.Reload(); } catch { }
                        if (!started || !rw.isReloading)
                        {
                            NemesisFactionAndGear.RefillWeaponMagazine(_host, rw);
                        }
                        return;
                    }
                    else
                    {
                        NemesisFactionAndGear.RefillWeaponMagazine(_host, rw);
                        return;
                    }
                }
            }

            if (eq == null || eq.weaponItemDataAry == null || target == null) return;
            if (_sniperAiming || _weaponSwitchCooldown > 0f) return;

            float dist = Vector2.Distance(myPos, GetTargetWorldPoint(target, myPos));
            int curSlot = eq.currentWeaponIndex;

            if (_def.Kind == NemesisKind.RaiderWelder)
            {
                bool wantShotgun = dist >= 6.8f && eq.weaponItemDataAry.Length > 1 && eq.weaponItemDataAry[1] != null;
                bool wantHammer = dist <= 3.8f && eq.weaponItemDataAry.Length > 0 && eq.weaponItemDataAry[0] != null;
                if (wantShotgun && curSlot != 1)
                {
                    try
                    {
                        _host.EquipWeapon_WeaponSlot(1);
                        if (_host.holsterWeapon || _host.hosterRangedWeapon)
                        {
                            _host.PullOutWeapon();
                            _host.FinishEquipWeaponDraw();
                            _host.holsterWeapon = false;
                            _host.hosterRangedWeapon = false;
                        }
                        _weaponSwitchCooldown = 1.50f;
                    }
                    catch { }
                }
                else if (wantHammer && curSlot != 0)
                {
                    try
                    {
                        _host.EquipWeapon_WeaponSlot(0);
                        if (_host.holsterWeapon || _host.hosterRangedWeapon)
                        {
                            _host.PullOutWeapon();
                            _host.FinishEquipWeaponDraw();
                            _host.holsterWeapon = false;
                            _host.hosterRangedWeapon = false;
                        }
                        _weaponSwitchCooldown = 1.50f;
                    }
                    catch { }
                }
                return;
            }

            bool wantsCqbBackup = dist <= 2.7f && _def.Kind != NemesisKind.RaiderBreacher;

            if (wantsCqbBackup && curSlot == 0 && eq.weaponItemDataAry.Length > 1 && eq.weaponItemDataAry[1] != null)
            {
                try
                {
                    _host.EquipWeapon_WeaponSlot(1);
                    if (_host.holsterWeapon || _host.hosterRangedWeapon)
                    {
                        _host.PullOutWeapon();
                        _host.holsterWeapon = false;
                        _host.hosterRangedWeapon = false;
                    }
                    _weaponSwitchCooldown = 1.50f;
                }
                catch { }
            }
            else if (!wantsCqbBackup && curSlot != 0 && eq.weaponItemDataAry.Length > 0 && eq.weaponItemDataAry[0] != null)
            {
                if (dist >= 4.4f)
                {
                    try
                    {
                        _host.EquipWeapon_WeaponSlot(0);
                        if (_host.holsterWeapon || _host.hosterRangedWeapon)
                        {
                            _host.PullOutWeapon();
                            _host.holsterWeapon = false;
                            _host.hosterRangedWeapon = false;
                        }
                        _weaponSwitchCooldown = 1.50f;
                    }
                    catch { }
                }
            }
        }

        [HideFromIl2Cpp]
        private void TickSignatureAbilities(
            float dt,
            Vector2 myPos,
            BasicCharacterController target,
            Vector2 targetPos,
            float dist)
        {
            // 1. IronSniper: 1.65s crimson laser lock -> .50 heavy AP round (strict wall-LOS clamp & cancel)
            if (_def.Kind == NemesisKind.IronSniper)
            {
                if (_sniperAiming)
                {
                    if (_sniperTarget != null && _sniperTarget.deadFlag)
                    {
                        _sniperAiming = false;
                        _sniperAimTimer = 0f;
                        _sniperTarget = null;
                        HideTelegraph();
                        _abilityCooldown = 2.0f;
                        return;
                    }
                    Vector2 lockPos = _sniperTarget != null
                        ? GetTargetWorldPoint(_sniperTarget, myPos)
                        : targetPos;
                    Vector2 muzzle = GetWeaponMuzzleWorld(myPos, lockPos);
                    if (!NemesisCombatEffects.HasLineOfSight(muzzle, lockPos))
                    {
                        _sniperAiming = false;
                        _sniperAimTimer = 0f;
                        _sniperTarget = null;
                        HideTelegraph();
                        _abilityCooldown = 2.5f;
                        return;
                    }

                    try
                    {
                        _host.AimProjectileAtPositionSmooth(lockPos, 14f);
                        _agent?.LookAtPositionSmoothCompat(lockPos, 14f);
                    }
                    catch { }

                    NemesisCombatEffects.TraceSightWallHit(muzzle, lockPos, out Vector2 laserEnd);
                    ShowOrUpdateLaser(muzzle, laserEnd);

                    _sniperAimTimer += dt;
                    if (_sniperAimTimer >= 1.65f)
                    {
                        _sniperAiming = false;
                        _sniperAimTimer = 0f;
                        HideTelegraph();
                        _abilityCooldown = 8.5f;

                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipBarrettBoom, myPos, 0.90f);
                        bool wallBlockedFinal = NemesisCombatEffects.TraceSightWallHit(muzzle, lockPos, out Vector2 impactPos);
                        Vector2 tracerEnd = wallBlockedFinal ? impactPos : lockPos;
                        NemesisCombatEffects.SpawnTracer(
                            muzzle, tracerEnd,
                            new Color(1f, 0.92f, 0.45f, 0.98f),
                            new Color(1f, 0.25f, 0.12f, 0.95f),
                            0.12f, 0.24f, _cachedLayer, _cachedSortLayerId);

                        if (!wallBlockedFinal)
                        {
                            var hitChar = (_sniperTarget != null && !_sniperTarget.deadFlag) ? _sniperTarget : target;
                            Vector2 push = (lockPos - myPos).sqrMagnitude > 1e-4f ? (lockPos - myPos).normalized : Vector2.right;
                            NemesisCombatEffects.ApplyDamageToAnyCharacter(
                                hitChar, 380f * _dmgScale, 22f * _dmgScale, lockPos, push * 260f, _host, 5);
                        }
                        _sniperTarget = null;
                    }
                    return;
                }

                if (_abilityCooldown <= 0f && dist >= 7.5f && dist <= 32f)
                {
                    bool canTrigger = (_host.rangedWeapon == null || !_host.rangedWeapon.isReloading) &&
                                      NemesisCombatEffects.HasLineOfSight(GetWeaponMuzzleWorld(myPos, targetPos), targetPos);
                    if (canTrigger)
                    {
                        _sniperAiming = true;
                        _sniperAimTimer = 0f;
                        _sniperTarget = target;
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, myPos, 0.65f);
                        var player = GameController.instance?.playerCharacter;
                        if (player != null && target.Pointer == player.Pointer && _squad != null)
                        {
                            NemesisSquadDirector.BroadcastRadioAlert(_squad, "【危险瞄准】铁幕精确狙击手已开启红外锁敌激光！注意找掩体规避！", true);
                        }
                    }
                }
                return;
            }

            bool closedBldgSep = NemesisCitadelBuildings.AreSeparatedByClosedBuilding(myPos, targetPos);
            bool directLos = NemesisCombatEffects.HasLineOfSight(myPos, targetPos);

            // 2. IronEmpEng: launch kamikaze drone and kneel stationary to pilot it until destroyed/detonated
            if (_def.Kind == NemesisKind.IronEmpEng)
            {
                if (!_controllingDrone && _abilityCooldown <= 0f && dist <= 26f &&
                    NemesisKamikazeDrone.ActiveDrones.Count < 8 &&
                    directLos && !closedBldgSep)
                {
                    Vector2 dir = (targetPos - myPos).sqrMagnitude > 1e-4f ? (targetPos - myPos).normalized : Vector2.right;
                    Vector2 rawSpawnPos = myPos + dir * 0.95f + new Vector2(0f, 0.35f);
                    Vector2 spawnPos = NemesisCombatEffects.TraceSightWallHit(myPos, rawSpawnPos, out _)
                        ? myPos + dir * 0.30f + new Vector2(0f, 0.25f)
                        : rawSpawnPos;
                    var drone = NemesisKamikazeDrone.Spawn(spawnPos, _host.standVz, _dmgScale, _campId, _host, target);
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, spawnPos, 0.45f);
                    if (drone != null)
                    {
                        EnterDroneControl(drone);
                        return;
                    }
                    _abilityCooldown = 10.5f;
                }

                if (_controllingDrone) return;

                var hTgt = target.TryCast<HumanCharacterController>();
                bool targetIsVehicle = hTgt != null && hTgt.isDriving && hTgt.drivingVehicle != null;
                if (_secondaryCooldown <= 0f && directLos && !closedBldgSep &&
                    ((targetIsVehicle && dist >= 4.0f && dist <= 16.5f) || (dist >= 6.0f && dist <= 13.5f)))
                {
                    _secondaryCooldown = targetIsVehicle ? 7.8f : 13.5f;
                    SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                    NemesisCombatEffects.SpawnEmpGrenade(
                        myPos + new Vector2(0f, 0.35f), targetPos, _host.standVz, zLevel, _dmgScale,
                        _cachedLayer, _cachedSortLayerId, _campId, _host);
                }
                return;
            }

            // 3. RaiderWelder: stim rush + CQB thermite breaching slam
            if (_def.Kind == NemesisKind.RaiderWelder)
            {
                if (_secondaryCooldown <= 0f && dist > 3.6f && dist <= 17f)
                {
                    _secondaryCooldown = 9.0f;
                    _stimUntil = Time.time + 3.2f;
                    try { GameController.instance?.SonarWaveEffect(myPos, 2.0f, 8f, 3f, 0.35f, 0.2f, true); } catch { }
                    TryShowStatusBubble("吃老子一锤！", 2.6f, 18f, 12f, false);
                }

                if (_abilityCooldown <= 0f && dist <= 3.0f && directLos)
                {
                    _abilityCooldown = 3.4f;
                    Vector2 dir = (targetPos - myPos).sqrMagnitude > 1e-4f ? (targetPos - myPos).normalized : Vector2.right;
                    Vector2 slamPos = myPos + dir * Mathf.Min(1.6f, dist);

                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipThermiteSlam, slamPos, 0.85f);
                    NemesisCombatEffects.SpawnTracer(
                        myPos, slamPos,
                        new Color(1f, 0.58f, 0.14f, 0.98f), new Color(1f, 0.28f, 0.06f, 0.85f),
                        0.28f, 0.25f, _cachedLayer, _cachedSortLayerId);
                    try { GameController.instance?.SonarWaveEffect(slamPos, 2.8f, 16f, 4f, 0.45f, 0.25f, true); } catch { }

                    var hum = target.TryCast<HumanCharacterController>();
                    if (hum != null && hum.isDriving && hum.drivingVehicle != null)
                    {
                        NemesisManager.ApplyThermiteBurn(hum.drivingVehicle, 4.0f, 45f * _dmgScale);
                    }
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(
                        target, 280f * _dmgScale, 16f * _dmgScale, slamPos, dir * 240f, _host, 4);
                }
                return;
            }

            // 4. IronGrenadier: 40mm lobbed frag barrage with ground blast warning ring (blocked across closed buildings)
            if (_def.Kind == NemesisKind.IronGrenadier)
            {
                if (_abilityCooldown <= 0f && dist >= 4.5f && dist <= 23.0f && !closedBldgSep)
                {
                    _abilityCooldown = 9.2f;
                    SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                    Vector2 aimSpot = targetPos + UnityEngine.Random.insideUnitCircle * 1.0f;
                    NemesisCombatEffects.SpawnFragGrenade(
                        myPos + new Vector2(0f, 0.4f), aimSpot, _host.standVz, zLevel, _dmgScale * 1.15f,
                        _cachedLayer, _cachedSortLayerId, _campId, _host, 1.10f, 3.4f);
                }
                return;
            }

            // 5. IronCommanderBoss: Vulcan Gatling Barrage + Overdrive Citadel Commander mechanics
            if (_def.Kind == NemesisKind.IronCommanderBoss)
            {
                float hpRatio = _host.maxHP > 1f ? (_host.hp / _host.maxHP) : 1f;
                if (_bossPhase < 2 && hpRatio <= 0.65f)
                {
                    _bossPhase = 2;
                    _bossPhaseInvulnUntil = Time.time + 1.40f;
                    _host.hp = Mathf.Max(_host.hp, _host.maxHP * 0.64f);
                    if (_exoShieldMaxHp > 0f)
                    {
                        float p2ShieldAdd = _exoShieldMaxHp * (_bossPowerCutWeakened ? 0.10f : 0.28f);
                        _exoShieldHp = Mathf.Min(_exoShieldMaxHp, _exoShieldHp + p2ShieldAdd);
                        NemesisCombatEffects.SpawnVoltArc(myPos, myPos + new Vector2(0f, 1.3f), 0.38f, _cachedLayer, _cachedSortLayerId);
                    }
                    NemesisManager.ShowAlertToast("【总司令重装强化】外骨骼能量护盾重铸并开启双频增援！召唤自爆无人机并齐射40mm榴弹！", true);
                    var site = NemesisIronCitadel.GetSiteById(_siteId);
                    if (site != null) NemesisCitadelRuntime.TriggerSiteAlarm(site, targetPos);
                    for (int d = 0; d < 2; d++)
                    {
                        Vector2 off = new Vector2(d == 0 ? -3.5f : 3.5f, 2.2f);
                        Vector2 dSpawn = NemesisCombatEffects.TraceSightWallHit(myPos, myPos + off, out _)
                            ? myPos + off * 0.25f
                            : myPos + off;
                        NemesisKamikazeDrone.Spawn(dSpawn, _host.standVz, _dmgScale * 1.1f, _campId, _host, closedBldgSep ? null : target);
                    }
                    if (!closedBldgSep)
                    {
                        SByte zl = ZedZone.Net.NetZLayers.LocalZLevel();
                        for (int g = -1; g <= 1; g += 2)
                        {
                            NemesisCombatEffects.SpawnFragGrenade(
                                myPos + new Vector2(0f, 0.5f), targetPos + new Vector2(g * 2.1f, 0f),
                                _host.standVz, zl, _dmgScale * 1.15f, _cachedLayer, _cachedSortLayerId, _campId, _host, 1.0f, 3.3f);
                        }
                    }
                }
                else if (_bossPhase < 3 && hpRatio <= 0.30f)
                {
                    _bossPhase = 3;
                    _bossPhaseInvulnUntil = Time.time + 1.40f;
                    _host.hp = Mathf.Max(_host.hp, _host.maxHP * 0.29f);
                    if (_exoShieldMaxHp > 0f)
                    {
                        float p3ShieldAdd = _exoShieldMaxHp * (_bossPowerCutWeakened ? 0.12f : 0.35f);
                        _exoShieldHp = Mathf.Min(_exoShieldMaxHp, _exoShieldHp + p3ShieldAdd);
                    }
                    _stimUntil = Time.time + 12f;
                    NemesisBossDirector.OnCommanderEnteredOverdrivePhase3();
                    NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, myPos, 0.9f);
                    NemesisCombatEffects.SpawnVoltArc(myPos, myPos + new Vector2(0f, 1.4f), 0.45f, _cachedLayer, _cachedSortLayerId);
                    NemesisManager.ShowAlertToast("【总司令极限过载】外骨骼护盾紧急重铸，火神加特林强行解禁全速压制！", true);
                }

                // Dedicated Vulcan Minigun Rotary Suppression Barrage
                if (_vulcanBurstShotsLeft > 0)
                {
                    if (_vulcanWindupTimer > 0f)
                    {
                        _vulcanWindupTimer -= dt;
                    }
                    else
                    {
                        _vulcanShotStepTimer -= dt;
                        if (_vulcanShotStepTimer <= 0f)
                        {
                            _vulcanBurstShotsLeft--;
                            _vulcanShotStepTimer = _bossPhase >= 3 ? 0.095f : 0.115f;
                            if (directLos && !closedBldgSep)
                            {
                                Vector2 muz = GetWeaponMuzzleWorld(myPos, targetPos);
                                Vector2 baseDir = (targetPos - muz).sqrMagnitude > 1e-4f ? (targetPos - muz).normalized : Vector2.right;
                                float sp = UnityEngine.Random.Range(-9.0f, 9.0f) * Mathf.Deg2Rad;
                                float cs = Mathf.Cos(sp), sn = Mathf.Sin(sp);
                                Vector2 dir = new Vector2(baseDir.x * cs - baseDir.y * sn, baseDir.x * sn + baseDir.y * cs);
                                Vector2 endPt = muz + dir * 27f;
                                bool hitWall = NemesisCombatEffects.TraceSightWallHit(muz, endPt, out Vector2 wPt);
                                if (hitWall) endPt = wPt;

                                _lastCombatFireTime = Time.time;
                                NemesisBossAudio.PlayVulcanFire(muz, 0.64f);
                                NemesisCombatEffects.SpawnTracer(
                                    muz, endPt,
                                    new Color(1.0f, 0.88f, 0.36f, 0.98f),
                                    new Color(1.0f, 0.26f, 0.12f, 0.28f),
                                    0.072f, 0.13f, _cachedLayer, _cachedSortLayerId);

                                if (!hitWall && target != null && !target.deadFlag)
                                {
                                    Vector2 toT = targetPos - muz;
                                    float proj = Vector2.Dot(toT, dir);
                                    if (proj > 0f && proj <= 27f)
                                    {
                                        Vector2 closest = muz + dir * proj;
                                        var th = target.TryCast<HumanCharacterController>();
                                        float hitRad = (th != null && th.isDriving && th.drivingVehicle != null) ? 1.60f : 0.78f;
                                        if (Vector2.Distance(closest, targetPos) <= hitRad)
                                        {
                                            NemesisCombatEffects.ApplyDamageToAnyCharacter(
                                                target, 21f * _dmgScale, 3.9f * _dmgScale, closest, dir * 100f, _host, 3);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    if (_vulcanCooldown > 0f) _vulcanCooldown -= dt;
                    if (_vulcanCooldown <= 0f && dist <= 26f && directLos && !closedBldgSep)
                    {
                        _vulcanBurstShotsLeft = _bossPhase >= 3 ? 14 : 11;
                        _vulcanWindupTimer = 0.95f;
                        _vulcanShotStepTimer = 0f;
                        _vulcanCooldown = _bossPhase >= 3 ? 5.8f : 7.4f;
                        _lastCombatFireTime = Time.time;
                        NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipLaserLock, myPos, 0.75f);
                        TryShowStatusBubble("火神加特林枪管预热——准备压制！", 2.4f, 12f, 6f, true);
                    }
                }

                if (_abilityCooldown <= 0f && _vulcanBurstShotsLeft <= 0 && dist >= 4.0f && dist <= 24.0f && !closedBldgSep)
                {
                    _abilityCooldown = _bossPhase >= 3 ? 8.5f : 10.5f;
                    SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                    NemesisCombatEffects.SpawnFragGrenade(
                        myPos + new Vector2(0f, 0.45f), targetPos, _host.standVz, zLevel, _dmgScale * 1.10f,
                        _cachedLayer, _cachedSortLayerId, _campId, _host, 1.15f, 3.4f);
                }
                if (_bossPhase >= 2 && _secondaryCooldown <= 0f && NemesisKamikazeDrone.ActiveDrones.Count < 5 && !closedBldgSep && directLos)
                {
                    _secondaryCooldown = 20.0f;
                    Vector2 rawBSpawn = myPos + new Vector2(0f, 1.8f);
                    Vector2 bSpawn = NemesisCombatEffects.TraceSightWallHit(myPos, rawBSpawn, out _)
                        ? myPos + new Vector2(0f, 0.45f)
                        : rawBSpawn;
                    NemesisKamikazeDrone.Spawn(bSpawn, _host.standVz, _dmgScale, _campId, _host, target);
                }
                return;
            }

            // 6. Anti-Turtle Active Throwable: break outdoor cover/stationary vehicle campers with Frag or Smoke (never throw through closed buildings)
            var tHum = target.TryCast<HumanCharacterController>();
            bool isStationaryVeh = tHum != null && tHum.isDriving && tHum.drivingVehicle != null;
            if (Vector2.Distance(targetPos, _playerTurtlePos) <= 1.8f)
            {
                _playerTurtleTimer += dt;
            }
            else
            {
                _playerTurtlePos = targetPos;
                _playerTurtleTimer = 0f;
            }

            bool noLos = !directLos;
            if (_throwCooldown <= 0f && dist >= 5.5f && dist <= 18.5f && !closedBldgSep &&
                (_playerTurtleTimer >= 3.2f || (noLos && dist <= 14.5f) || isStationaryVeh))
            {
                _throwCooldown = UnityEngine.Random.Range(11.5f, 16.5f);
                _playerTurtleTimer = 0f;
                SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
                if (UnityEngine.Random.value < 0.72f)
                {
                    NemesisCombatEffects.SpawnFragGrenade(
                        myPos + new Vector2(0f, 0.35f), targetPos, _host.standVz, zLevel, _dmgScale * 0.95f,
                        _cachedLayer, _cachedSortLayerId, _campId, _host, 1.15f, 3.0f);
                }
                else
                {
                    NemesisCombatEffects.SpawnTacticalSmoke(
                        myPos + new Vector2(0f, 0.35f), Vector2.Lerp(myPos, targetPos, 0.5f),
                        _host.standVz, zLevel, _cachedLayer, _cachedSortLayerId, _campId, _host);
                }
            }
        }

        [HideFromIl2Cpp]
        private void TickActiveWeaponCombat(
            float dt,
            Vector2 myPos,
            BasicCharacterController target,
            Vector2 targetPos,
            float dist)
        {
            if (_def == null || _host == null || target == null || target.deadFlag) return;
            if (Time.time < _stunUntil) return;

            // BossCommander weapon exclusivity: never stack standard gun burst while Vulcan Gatling is firing or cooling down freshly
            if (_def.Kind == NemesisKind.IronCommanderBoss &&
                (_vulcanBurstShotsLeft > 0 || _vulcanCooldown > (_bossPhase >= 3 ? 4.0f : 5.4f)))
            {
                return;
            }

            if (_burstCooldown > 0f) _burstCooldown = Mathf.Max(0f, _burstCooldown - dt);
            if (_shotIntervalTimer > 0f) _shotIntervalTimer = Mathf.Max(0f, _shotIntervalTimer - dt);

            var rw = _host.rangedWeapon;
            if (rw == null)
            {
                if (!NemesisCombatEffects.HasLineOfSight(myPos, targetPos)) return;
                // Melee close-quarters combat (e.g., RaiderWelder hammer strike or sidearm knife)
                var humT = target.TryCast<HumanCharacterController>();
                float meleeReach = (humT != null && humT.isDriving && humT.drivingVehicle != null) ? 3.5f : 2.65f;
                if (dist <= meleeReach && _meleeSwingTimer <= 0f)
                {
                    _meleeSwingTimer = 1.15f;
                    try
                    {
                        _host.AimProjectileAtPositionSmooth(targetPos, 18f);
                        _agent?.LookAtPositionSmoothCompat(targetPos, 18f);
                        _host.Fire(target);
                    }
                    catch { }
                    Vector2 push = (targetPos - myPos).sqrMagnitude > 1e-4f ? (targetPos - myPos).normalized : Vector2.right;
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(target, 85f * _dmgScale, 10f * _dmgScale, targetPos, push * 120f, _host, 3);
                }
                return;
            }

            float engageRange = 16.5f;
            switch (_def.TacticalSlot)
            {
                case SquadTacticalSlot.OverwatchSniper: engageRange = 24.5f; break;
                case SquadTacticalSlot.BossCommander: engageRange = 22.5f; break;
                case SquadTacticalSlot.HeavySuppressor: engageRange = 19.5f; break;
                case SquadTacticalSlot.LeaderFlanker: engageRange = 16.5f; break;
                case SquadTacticalSlot.TechSupport: engageRange = 15.5f; break;
                case SquadTacticalSlot.ShieldVanguard: engageRange = 14.5f; break;
                case SquadTacticalSlot.FieldMedic:
                case SquadTacticalSlot.VanguardRusher: engageRange = 13.5f; break;
            }
            if (dist > engageRange) return;
            if (!NemesisCombatEffects.HasLineOfSight(myPos, targetPos)) return;

            _host.weaponHolsteredByRunning = false;
            if (_host.holsterWeapon || _host.hosterRangedWeapon)
            {
                try
                {
                    _host.PullOutWeapon();
                    _host.FinishEquipWeaponDraw();
                }
                catch { }
                _host.holsterWeapon = false;
                _host.hosterRangedWeapon = false;
            }

            bool isMalfunction = false;
            try { isMalfunction = rw.isMalfunction; } catch { }
            if (isMalfunction)
            {
                if (_malfunctionClearCooldown <= 0f)
                {
                    _malfunctionClearCooldown = 1.25f;
                    _shotIntervalTimer = 0.85f;
                    try
                    {
                        BasicRangedWeapon.CoolDownOnMalfunctionCleared(rw.weaponData);
                        _host.ClearWeaponMalfunction(rw);
                    }
                    catch { NemesisFactionAndGear.RefillWeaponMagazine(_host, rw); }
                }
                return;
            }

            if (rw.isReloading)
            {
                _reloadStallTimer += dt;
                if (_reloadStallTimer >= 2.6f)
                {
                    _reloadStallTimer = 0f;
                    NemesisFactionAndGear.RefillWeaponMagazine(_host, rw);
                }
                return;
            }
            _reloadStallTimer = 0f;

            int ammoNow = 1;
            try { if (rw.weaponData != null) ammoNow = BasicRangedWeapon.GetLoadedAmmo(rw.weaponData); } catch { }
            if (ammoNow <= 0)
            {
                if (_reloadRetryCooldown > 0f) return;
                _reloadRetryCooldown = 0.95f;
                int invTotal = 0;
                try { if (rw.weaponData != null) invTotal = BasicRangedWeapon.GetInventoryAmmoTotal(_host, rw.weaponData, -1); } catch { }
                if (invTotal > 0)
                {
                    bool started = false;
                    try { started = rw.Reload(); } catch { }
                    if (!started || !rw.isReloading)
                    {
                        NemesisFactionAndGear.RefillWeaponMagazine(_host, rw);
                    }
                }
                else
                {
                    NemesisFactionAndGear.RefillWeaponMagazine(_host, rw);
                }
                return;
            }

            Vector2 aimPos = targetPos + UnityEngine.Random.insideUnitCircle * Mathf.Clamp(dist * 0.042f, 0.14f, 0.72f);
            try
            {
                rw.SetNpcAimPoint(aimPos);
                _host.lookDirection = (aimPos - myPos).sqrMagnitude > 1e-4f ? (aimPos - myPos).normalized : Vector2.right;
                _host.AimProjectileAtPositionSmooth(aimPos, 18f);
                _agent?.LookAtPositionSmoothCompat(aimPos, 18f);
            }
            catch { }

            if (_burstShotsLeft <= 0)
            {
                if (_burstCooldown > 0f) return;
                switch (_def.TacticalSlot)
                {
                    case SquadTacticalSlot.HeavySuppressor:
                        _burstShotsLeft = UnityEngine.Random.Range(3, 6);
                        _burstCooldown = 2.35f;
                        break;
                    case SquadTacticalSlot.BossCommander:
                        _burstShotsLeft = _bossPhase >= 3 ? UnityEngine.Random.Range(4, 7) : UnityEngine.Random.Range(3, 6);
                        _burstCooldown = _bossPhase >= 3 ? 2.15f : 2.65f;
                        break;
                    case SquadTacticalSlot.ShieldVanguard:
                        _burstShotsLeft = UnityEngine.Random.Range(2, 5);
                        _burstCooldown = 2.15f;
                        break;
                    case SquadTacticalSlot.TechSupport:
                        _burstShotsLeft = UnityEngine.Random.Range(2, 5);
                        _burstCooldown = 2.35f;
                        break;
                    case SquadTacticalSlot.OverwatchSniper:
                        _burstShotsLeft = 1;
                        _burstCooldown = 2.85f;
                        break;
                    case SquadTacticalSlot.FieldMedic:
                    case SquadTacticalSlot.VanguardRusher:
                        _burstShotsLeft = UnityEngine.Random.Range(1, 3);
                        _burstCooldown = 2.35f;
                        break;
                    case SquadTacticalSlot.LeaderFlanker:
                    default:
                        _burstShotsLeft = UnityEngine.Random.Range(2, 4);
                        _burstCooldown = 2.15f;
                        break;
                }
            }

            if (_shotIntervalTimer > 0f) return;

            float shotStep = 0.185f;
            switch (_def.TacticalSlot)
            {
                case SquadTacticalSlot.HeavySuppressor: shotStep = 0.175f; break;
                case SquadTacticalSlot.BossCommander: shotStep = _bossPhase >= 3 ? 0.145f : 0.165f; break;
                case SquadTacticalSlot.ShieldVanguard: shotStep = 0.165f; break;
                case SquadTacticalSlot.TechSupport: shotStep = 0.175f; break;
                case SquadTacticalSlot.OverwatchSniper: shotStep = 0.56f; break;
                case SquadTacticalSlot.VanguardRusher:
                case SquadTacticalSlot.FieldMedic: shotStep = 0.58f; break;
            }

            int beforeAmmo = ammoNow;
            bool firedVanillaBullet = false;
            try
            {
                _host.Fire(target);
                int afterAmmo = rw.weaponData != null ? BasicRangedWeapon.GetLoadedAmmo(rw.weaponData) : beforeAmmo;
                if (afterAmmo < beforeAmmo)
                {
                    firedVanillaBullet = true;
                }
                else if (rw.CanFire())
                {
                    _host.Fire_Gun(_dmgScale);
                    int afterGun = rw.weaponData != null ? BasicRangedWeapon.GetLoadedAmmo(rw.weaponData) : beforeAmmo;
                    firedVanillaBullet = (afterGun < beforeAmmo);
                }
            }
            catch { }

            if (firedVanillaBullet)
            {
                _lastCombatFireTime = Time.time;
                _vanillaFireStallTimer = 0f;
                _burstShotsLeft = Mathf.Max(0, _burstShotsLeft - 1);
                _shotIntervalTimer = shotStep;
                return;
            }

            _shotIntervalTimer = Mathf.Max(0.15f, shotStep * 0.55f);
            _vanillaFireStallTimer += Mathf.Max(dt, 0.15f);
            if (_vanillaFireStallTimer >= 0.30f)
            {
                _lastCombatFireTime = Time.time;
                _vanillaFireStallTimer = 0f;
                _burstShotsLeft = Mathf.Max(0, _burstShotsLeft - 1);
                _shotIntervalTimer = shotStep;
                Vector2 muzzle = GetWeaponMuzzleWorld(myPos, aimPos);
                NemesisCombatEffects.FireBallisticFallbackShot(
                    _host, rw, muzzle, aimPos, target, _def, _dmgScale, _cachedLayer, _cachedSortLayerId);
            }
        }

        [HideFromIl2Cpp]
        private Vector2 GetWeaponMuzzleWorld(Vector2 myPos, Vector2 aimPos)
        {
            try
            {
                if (_host.rangedWeapon != null && _host.rangedWeapon.gunPoint != null)
                {
                    return _host.rangedWeapon.gunPoint.position;
                }
            }
            catch { }
            Vector2 dir = (aimPos - myPos).sqrMagnitude > 1e-4f ? (aimPos - myPos).normalized : Vector2.right;
            return myPos + dir * 0.72f + new Vector2(0f, 0.45f);
        }

        [HideFromIl2Cpp]
        private void ShowOrUpdateLaser(Vector2 from, Vector2 to)
        {
            if (_telegraphLr == null)
            {
                _telegraphLr = NemesisCombatEffects.CreateWorldLine(
                    "NemesisHumanSniperLaser",
                    new Color(1f, 0.12f, 0.12f, 0.92f),
                    new Color(1f, 0.35f, 0.18f, 0.85f),
                    0.045f, _cachedSortLayerId, _cachedLayer, 455);
            }
            _telegraphLr.enabled = true;
            _telegraphLr.SetPosition(0, new Vector3(from.x, from.y, 0f));
            _telegraphLr.SetPosition(1, new Vector3(to.x, to.y, 0f));
        }

        [HideFromIl2Cpp]
        private void HideTelegraph()
        {
            if (_telegraphLr != null)
            {
                _telegraphLr.enabled = false;
            }
        }

        [HideFromIl2Cpp]
        private void ResolveHostBodySorting(out int layer, out int sortLayerId, out int sortOrder)
        {
            NemesisRenderHelper.ResolveFxLayerAndSorting(out layer, out sortLayerId, out sortOrder);
            if (_host == null) return;
            try
            {
                int rootLayer = _host.gameObject.layer;
                var srs = _host.GetComponentsInChildren<SpriteRenderer>(true);
                if (srs != null)
                {
                    for (int i = 0; i < srs.Length; i++)
                    {
                        var sr = srs[i];
                        if (sr == null || sr == _host.shadowSprite || sr == _host.shadowMaskClone) continue;
                        if (sr.gameObject.layer == rootLayer) continue;
                        layer = sr.gameObject.layer;
                        sortLayerId = sr.sortingLayerID;
                        sortOrder = sr.sortingOrder + 5;
                        break;
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void EnterDroneControl(NemesisKamikazeDrone drone)
        {
            if (_host == null || drone == null) return;
            _controllingDrone = true;
            _controlledDrone = drone;
            _droneControlStartTime = Time.time;

            if (_agent != null && !_pausedGoapForDrone)
            {
                try { _agent.PauseGOAP(); } catch { }
                _pausedGoapForDrone = true;
            }

            try
            {
                _host.movementInput = Vector2.zero;
                if (_host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                _host.stealthFlag = true;
                _host.weaponHolsteredByAid = true;
                _host.NetSetAidVisual(true);
            }
            catch { }

            Vector2 myPos = _host.transform.position;
            Vector2 toD = (Vector2)drone.transform.position - myPos;
            Vector2 look = toD.sqrMagnitude > 1e-4f ? toD.normalized : (_host.lookDirection.sqrMagnitude > 1e-4f ? _host.lookDirection.normalized : Vector2.right);
            _host.lookDirection = look;

            ResolveHostBodySorting(out int layer, out int sortId, out int order);
            if (_droneLinkLr == null)
            {
                _droneLinkLr = NemesisCombatEffects.CreateWorldLine(
                    "NemesisDronePilotLink",
                    new Color(0.28f, 0.92f, 1.0f, 0.56f),
                    new Color(0.18f, 0.72f, 1.0f, 0.14f),
                    0.030f, sortId, layer, order - 1);
            }
            if (_dronePadGo == null && NemesisAssets.DroneControlPadSprite != null)
            {
                _dronePadGo = new GameObject("NemesisDroneControlPad");
                _dronePadGo.hideFlags = HideFlags.HideAndDontSave;
                _dronePadSr = _dronePadGo.AddComponent<SpriteRenderer>();
                _dronePadSr.sprite = NemesisAssets.DroneControlPadSprite;
            }
            if (_dronePadGo != null)
            {
                _dronePadGo.SetActive(true);
                _dronePadGo.layer = layer;
                _dronePadGo.transform.position = new Vector3(myPos.x + look.x * 0.34f, myPos.y + look.y * 0.16f + 0.24f, 0f);
                if (_dronePadSr != null)
                {
                    _dronePadSr.sortingLayerID = sortId;
                    _dronePadSr.sortingOrder = order;
                }
            }

            UpdateDroneControlVisuals(myPos, look, drone.transform.position);
            TryShowStatusBubble("巡飞弹升空！蹲姿遥控锁定中！", 3.0f, 10f, 7f, false);
        }

        [HideFromIl2Cpp]
        private bool TickDroneControl(float dt, Vector2 myPos)
        {
            if (!_controllingDrone) return false;
            if (_controlledDrone == null || !_controlledDrone.IsAlive || Time.time - _droneControlStartTime > 15.0f)
            {
                bool shotDown = _controlledDrone != null && _controlledDrone.WasDestroyedByAttack;
                ExitDroneControl(shotDown);
                return false;
            }

            try
            {
                if (_agent != null && !_pausedGoapForDrone)
                {
                    _agent.PauseGOAP();
                    _pausedGoapForDrone = true;
                }
                _host.movementInput = Vector2.zero;
                if (_host.m_rigidbody != null) _host.m_rigidbody.velocity = Vector2.zero;
                _host.stealthFlag = true;
                _host.weaponHolsteredByAid = true;
                if (!_host.netAidPoseFlag)
                {
                    _host.NetSetAidVisual(true);
                }
            }
            catch { }

            Vector2 dPos = _controlledDrone.transform.position;
            Vector2 delta = dPos - myPos;
            Vector2 look = delta.sqrMagnitude > 1e-4f ? delta.normalized : Vector2.right;
            _host.lookDirection = look;
            UpdateDroneControlVisuals(myPos, look, dPos);
            return true;
        }

        [HideFromIl2Cpp]
        private void UpdateDroneControlVisuals(Vector2 myPos, Vector2 look, Vector2 dronePos)
        {
            ResolveHostBodySorting(out int layer, out int sortId, out int order);
            Vector2 padPos = new Vector2(myPos.x + look.x * 0.34f, myPos.y + look.y * 0.16f + 0.24f);
            if (_dronePadGo != null)
            {
                if (!_dronePadGo.activeSelf) _dronePadGo.SetActive(true);
                _dronePadGo.layer = layer;
                _dronePadGo.transform.position = new Vector3(padPos.x, padPos.y, 0f);
                if (_dronePadSr != null)
                {
                    _dronePadSr.sortingLayerID = sortId;
                    _dronePadSr.sortingOrder = order;
                }
            }
            if (_droneLinkLr != null)
            {
                if (!_droneLinkLr.enabled) _droneLinkLr.enabled = true;
                _droneLinkLr.gameObject.layer = layer;
                _droneLinkLr.sortingLayerID = sortId;
                _droneLinkLr.sortingOrder = order - 1;
                float pulseW = 0.028f + 0.014f * Mathf.Abs(Mathf.Sin(Time.time * 14f));
                _droneLinkLr.startWidth = pulseW;
                _droneLinkLr.endWidth = pulseW * 0.45f;
                _droneLinkLr.SetPosition(0, new Vector3(padPos.x, padPos.y + 0.12f, 0f));
                _droneLinkLr.SetPosition(1, new Vector3(dronePos.x, dronePos.y, 0f));
            }
        }

        [HideFromIl2Cpp]
        private void ExitDroneControl(bool shotDown, bool skipResumeOnDeath = false)
        {
            _controllingDrone = false;
            _controlledDrone = null;
            _abilityCooldown = 11.5f;

            if (_droneLinkLr != null) _droneLinkLr.enabled = false;
            if (_dronePadGo != null) _dronePadGo.SetActive(false);

            if (_host != null)
            {
                try
                {
                    _host.stealthFlag = false;
                    _host.weaponHolsteredByAid = false;
                    _host.NetSetAidVisual(false);
                }
                catch { }

                if (!skipResumeOnDeath && !_host.deadFlag)
                {
                    try
                    {
                        _host.holsterWeapon = false;
                        _host.hosterRangedWeapon = false;
                        _host.weaponHolsteredByRunning = false;
                        _host.PullOutWeapon();
                        _host.FinishEquipWeaponDraw();
                    }
                    catch { }
                }
            }

            if (_pausedGoapForDrone)
            {
                if (!skipResumeOnDeath && _agent != null)
                {
                    try { _agent.ResumeGOAP(); } catch { }
                }
                _pausedGoapForDrone = false;
            }

            if (!skipResumeOnDeath && _host != null && !_host.deadFlag)
            {
                TryShowStatusBubble(shotDown ? "无人机被击毁！起身切回实弹！" : "巡飞弹任务结束，起身接敌！", 2.8f, 10f, 7f, false);
            }
        }

        [HideFromIl2Cpp]
        internal void OnBeforeVanillaDeath(Vector2 hitPoint, Vector2 force)
        {
            if (_deathHandled) return;
            _deathHandled = true;
            _sniperAiming = false;
            if (_host != null) NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
            if (_controllingDrone || _pausedGoapForDrone) ExitDroneControl(false, skipResumeOnDeath: true);

            CleanupVisuals();
            NemesisFactionDiplomacy.OnNemesisHumanKilled(this);
            LiveHumans.Remove(this);
            if (_host != null) ByHostPtr.Remove(_host.Pointer);

            if (_def != null && _def.Kind == NemesisKind.IronCommanderBoss && !string.IsNullOrEmpty(_siteId))
            {
                NemesisIronCitadel.MarkSiteBossDefeated(_siteId);
                NemesisManager.ShowAlertToast("【重大胜利】铁幕总司令已击毙！司令部特级密码金库现已全部解锁！", true);
            }

            try
            {
                NemesisFactionAndGear.PrepareCorpseLootBeforeDeath(_host, _def);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] PrepareCorpseLoot warning: " + ex.Message);
            }

            UnregisterTransientNpcData();
        }

        [HideFromIl2Cpp]
        private void HandleExternalOrLateCleanup()
        {
            if (_deathHandled) return;
            _deathHandled = true;
            if (_host != null) NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
            if (_controllingDrone || _pausedGoapForDrone) ExitDroneControl(false, skipResumeOnDeath: true);
            CleanupVisuals();
            NemesisFactionDiplomacy.UnregisterTradeInteract(_host);
            LiveHumans.Remove(this);
            if (_host != null) ByHostPtr.Remove(_host.Pointer);
            UnregisterTransientNpcData();
        }

        [HideFromIl2Cpp]
        internal void DespawnSafelyWithoutCorpse()
        {
            if (_deathHandled) return;
            _deathHandled = true;
            _sniperAiming = false;
            if (_host != null) NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
            if (_controllingDrone || _pausedGoapForDrone) ExitDroneControl(false, skipResumeOnDeath: true);
            CleanupVisuals();
            NemesisFactionDiplomacy.UnregisterTradeInteract(_host);
            LiveHumans.Remove(this);
            if (_host != null) ByHostPtr.Remove(_host.Pointer);
            UnregisterTransientNpcData();

            var host = _host;
            if (host != null)
            {
                try { GameController.instance?.RemoveCharacter(host); } catch { }
                if (host.gameObject != null)
                {
                    try { Destroy(host.gameObject); } catch { }
                }
            }
            else if (gameObject != null)
            {
                try { Destroy(gameObject); } catch { }
            }
        }

        [HideFromIl2Cpp]
        private void UnregisterTransientNpcData()
        {
            try
            {
                string guid = (_agent != null && _agent.npcData != null) ? _agent.npcData.npcGUID : null;
                if (!string.IsNullOrEmpty(guid) && NemesisCatalog.IsNemesisNpcGuid(guid))
                {
                    var npcMgr = GOAPNPCManager.instance;
                    if (npcMgr != null)
                    {
                        try { npcMgr.UnregisterNPC(guid); } catch { }
                        try { npcMgr.RemoveNPC(guid); } catch { }
                    }

                    var list = GameController.instance?.gameData?.npcList;
                    if (list != null)
                    {
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var n = list[i];
                            if (n != null && n.npcGUID == guid)
                            {
                                list.RemoveAt(i);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void CleanupVisuals()
        {
            HideTelegraph();
            if (_telegraphLr != null && _telegraphLr.gameObject != null)
            {
                try { Destroy(_telegraphLr.gameObject); } catch { }
                _telegraphLr = null;
            }
            if (_droneLinkLr != null && _droneLinkLr.gameObject != null)
            {
                try { Destroy(_droneLinkLr.gameObject); } catch { }
                _droneLinkLr = null;
            }
            if (_dronePadGo != null)
            {
                try { Destroy(_dronePadGo); } catch { }
                _dronePadGo = null;
                _dronePadSr = null;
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
            }
        }

        public void OnDestroy()
        {
            if (_host != null) NemesisKamikazeDrone.DestroyAllOwnedBy(_host, destroyedByAttack: true);
            _controllingDrone = false;
            _controlledDrone = null;
            CleanupVisuals();
            NemesisFactionDiplomacy.UnregisterTradeInteract(_host);
            LiveHumans.Remove(this);
            if (_host != null) ByHostPtr.Remove(_host.Pointer);
        }
    }
}
