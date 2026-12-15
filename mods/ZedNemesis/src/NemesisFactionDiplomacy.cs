using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    /// <summary>
    /// v0.4.0 Three-Faction Living Wasteland Diplomacy, GTA-Style Iron Order Wanted Stars,
    /// Native Iron Order Military Trading, Obsidian Merc Standoff & Mad Dog Home Raids.
    /// </summary>
    internal static class NemesisFactionDiplomacy
    {
        private sealed class MercStandoffState
        {
            public bool HostileToPlayer;
            public bool WarnedInCurrentPass;
            public float LingerTimer;
            public float WarningElapsed;
            public float PrevClosestDist = 999f;
            public float LastWarnToastTime = -99f;
            public Vector2 LastSeenPlayerPos;
            public Vector2 WarningStartPlayerPos;
        }

        private const int MAX_WANTED_STARS = 5;
        private static readonly float[] StarDecayDurations = { 0f, 35f, 60f, 85f, 110f, 140f };

        // ---- GTA Wanted System State ----
        internal static int WantedStars { get; private set; }
        internal static float WantedHeat { get; private set; }
        internal static float WantedDecayTimer { get; private set; }
        internal static float WantedDecayDuration { get; private set; }
        internal static bool IsCoolingDown { get; private set; }
        internal static string LastCrimeReason { get; private set; } = string.Empty;

        internal static float CitadelStealthExposure { get; private set; }
        internal static string CitadelStealthSpotterLabel { get; private set; } = string.Empty;

        private static int _ironKillCount;
        private static float _crimeDebounceUntil;
        private static float _responseSquadCooldown = 12f;
        private static float _stealthWarnToastCooldown = -99f;
        private static bool _fiveStarBossTriggeredThisWanted;

        // ---- Per-Squad Diplomatic Memory ----
        private static readonly HashSet<string> _hostileIronSquadIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<IntPtr> _mercAggroByVanillaPtr = new HashSet<IntPtr>();
        private static readonly HashSet<string> _ironHostileToMercSquadIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<IntPtr> _hostileMercUnitPtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, float> _lastPlayerDamagedIronAt = new Dictionary<IntPtr, float>();
        private static float _lastIronSupportToastTime = -99f;
        private static readonly Dictionary<string, MercStandoffState> _mercStandoffs =
            new Dictionary<string, MercStandoffState>(StringComparer.Ordinal);

        // ---- Iron Order Officer Trading State (Zero GCHandle Leak Cache) ----
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _tradeActionCache =
            new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, HumanCharacterController> _registeredOfficers =
            new Dictionary<IntPtr, HumanCharacterController>();
        private static readonly Dictionary<IntPtr, List<ItemData>> _officerStockCache =
            new Dictionary<IntPtr, List<ItemData>>();
        private static float _tradeScanTimer = 0.35f;
        private static IntPtr _pendingTradeOfficerPtr = IntPtr.Zero;
        private static readonly HashSet<IntPtr> _reportedKillEntityPtrs = new HashSet<IntPtr>();

        // ---- Living Ecology & Mad Dog Home Raid Timers ----
        private static float _cityEcologyTimer = 28f;
        private static float _raiderHomeRaidTimer = 480f;
        private static int _localPlayerCampCache = -1;

        // ---- Progressive Raider Raid Director & Win/Loss Escalation ----
        private static string _loadedDirectorMapId = string.Empty;
        internal static int RaidThreatLevel { get; private set; } = 1;
        internal static float RaidCurrentChance { get; private set; } = 0.12f;
        private static int _raidLastDay;
        private static int _raidConsecutiveMisses;
        internal static bool RaidBaseSuppressed { get; private set; }
        internal static int RaidBaseSuppressedUntilDay { get; private set; }
        private static string _suppressedBaseId = string.Empty;

        private static bool _activeRaidActive;
        private static string _activeRaidSquadId = string.Empty;
        private static readonly HashSet<IntPtr> _activeRaidMemberPtrs = new HashSet<IntPtr>();
        private static int _activeRaidLevel = 1;
        private static bool _activeRaidPlayerDied;
        private static float _activeRaidStartTime;

        // ---- Cached Wanted HUD Styles (ZERO GUI.DrawTexture, ZERO new RectOffset) ----
        private static bool _hudStylesReady;
        private static Texture2D _texHudBg;
        private static Texture2D _texHudAccent;
        private static Texture2D _texStarActive;
        private static Texture2D _texStarCoolFlash;
        private static Texture2D _texStarDim;
        private static Texture2D _texStarLocked;
        private static Texture2D _texBarTrack;
        private static Texture2D _texBarFill;
        private static GUIStyle _styleBoxBg;
        private static GUIStyle _styleAccent;
        private static GUIStyle _styleStarOn;
        private static GUIStyle _styleStarCool;
        private static GUIStyle _styleStarOff;
        private static GUIStyle _styleStarLocked;
        private static GUIStyle _styleBarTrack;
        private static GUIStyle _styleBarFill;
        private static GUIStyle _styleHudTitle;
        private static GUIStyle _styleHudSub;
        private static readonly Il2CppStructArray<Vector3> _minimapCorners = new Il2CppStructArray<Vector3>(4);

        internal static void ResetAllState()
        {
            ClearAllTradeInteracts();
            NemesisTradeHallUI.Close(silent: true);
            NemesisFactionTradeSystem.ResetSession();
            _reportedKillEntityPtrs.Clear();
            WantedStars = 0;
            WantedHeat = 0f;
            WantedDecayTimer = 0f;
            WantedDecayDuration = 0f;
            IsCoolingDown = false;
            LastCrimeReason = string.Empty;
            _ironKillCount = 0;
            _crimeDebounceUntil = 0f;
            _responseSquadCooldown = 12f;
            CitadelStealthExposure = 0f;
            CitadelStealthSpotterLabel = string.Empty;
            _stealthWarnToastCooldown = -99f;
            _fiveStarBossTriggeredThisWanted = false;

            _hostileIronSquadIds.Clear();
            _mercAggroByVanillaPtr.Clear();
            _ironHostileToMercSquadIds.Clear();
            _hostileMercUnitPtrs.Clear();
            _lastPlayerDamagedIronAt.Clear();
            _lastIronSupportToastTime = -99f;
            _mercStandoffs.Clear();
            _tradeActionCache.Clear();
            _officerStockCache.Clear();
            _pendingTradeOfficerPtr = IntPtr.Zero;

            _cityEcologyTimer = 28f;
            _raiderHomeRaidTimer = 480f;
            _tradeScanTimer = 0.35f;

            _loadedDirectorMapId = string.Empty;
            NemesisBossDirector.ResetAll();
            RaidThreatLevel = 1;
            RaidCurrentChance = GetRaidStartChance();
            _raidLastDay = 0;
            _raidConsecutiveMisses = 0;
            RaidBaseSuppressed = false;
            RaidBaseSuppressedUntilDay = 0;
            _suppressedBaseId = string.Empty;

            _activeRaidActive = false;
            _activeRaidSquadId = string.Empty;
            _activeRaidMemberPtrs.Clear();
            _activeRaidLevel = 1;
            _activeRaidPlayerDied = false;
            _activeRaidStartTime = 0f;
        }

        internal static bool IsIronOrderEnabled =>
            ZedNemesisPlugin.CfgEnableIronOrderWantedSystem == null || ZedNemesisPlugin.CfgEnableIronOrderWantedSystem.Value;

        internal static float GetWantedDecayProgress01()
        {
            if (WantedStars <= 0 || WantedDecayDuration <= 0.01f) return 0f;
            return Mathf.Clamp01(1f - WantedDecayTimer / WantedDecayDuration);
        }

        internal static bool IsPlayerFriendlyToIronOrder(NemesisHumanUnit unit = null)
        {
            if (unit != null && unit.Squad != null && unit.Squad.IsPlayerEscort) return true;
            if (WantedStars > 0) return false;
            if (unit != null)
            {
                if (!string.IsNullOrEmpty(unit.SiteId))
                {
                    var site = NemesisIronCitadel.GetSiteById(unit.SiteId);
                    if (site != null && site.AlarmActive) return false;
                }
                if (unit.Squad != null && _hostileIronSquadIds.Contains(unit.Squad.SquadId))
                    return false;
            }
            return true;
        }

        internal static bool IsCharacterDataHostileToPlayer(CharacterData cd)
        {
            if (cd == null) return false;
            if (cd.camp == NemesisCatalog.CampMadDogRaiders) return true;

            var player = GameController.instance?.playerCharacter;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || hu.Host == null || hu.Host.characterData == null) continue;
                if (hu.Host.characterData.Pointer != cd.Pointer) continue;

                if (player != null) return ShouldUnitAttackTarget(hu, player);
                if (hu.CampId == NemesisCatalog.CampIronOrder) return !IsPlayerFriendlyToIronOrder(hu);
                if (hu.CampId == NemesisCatalog.CampObsidianMercs) return IsMercSquadHostileToPlayer(hu.Squad);
                return false;
            }

            for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
            {
                var mut = NemesisUnitController.LiveUnits[i];
                if (mut == null || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                var mHost = mut.GetHost();
                if (mHost == null || mHost.characterData == null) continue;
                if (mHost.characterData.Pointer == cd.Pointer)
                {
                    return mut.IsIronHoundHostileToPlayer();
                }
            }

            if (cd.camp == NemesisCatalog.CampIronOrder) return WantedStars > 0;
            if (cd.camp == NemesisCatalog.CampObsidianMercs) return false;
            return false;
        }

        internal static bool TryResolveFactionMarkerKind(BasicCharacterController ch, out CharacterFactionMarker.Kind resolvedKind)
        {
            resolvedKind = CharacterFactionMarker.Kind.None;
            if (ch == null) return false;

            if (NemesisHumanUnit.TryGet(ch, out var hu))
            {
                var player = GameController.instance?.playerCharacter;
                bool hostile;
                if (hu.CampId == NemesisCatalog.CampMadDogRaiders)
                {
                    hostile = true;
                }
                else if (player != null)
                {
                    hostile = ShouldUnitAttackTarget(hu, player);
                }
                else if (hu.CampId == NemesisCatalog.CampIronOrder)
                {
                    hostile = !IsPlayerFriendlyToIronOrder(hu);
                }
                else if (hu.CampId == NemesisCatalog.CampObsidianMercs)
                {
                    hostile = IsMercSquadHostileToPlayer(hu.Squad);
                }
                else
                {
                    return false;
                }

                resolvedKind = hostile ? CharacterFactionMarker.Kind.Hostile : CharacterFactionMarker.Kind.Neutral;
                return true;
            }

            if (NemesisUnitController.TryGet(ch, out var mutCtrl) && mutCtrl.GetDef()?.Kind == NemesisKind.IronWarHound)
            {
                resolvedKind = mutCtrl.IsIronHoundHostileToPlayer()
                    ? CharacterFactionMarker.Kind.Hostile
                    : CharacterFactionMarker.Kind.Neutral;
                return true;
            }

            var cd = ch.characterData;
            if (cd != null && NemesisCatalog.IsNemesisCustomCamp(cd.camp))
            {
                bool hostile = cd.camp == NemesisCatalog.CampMadDogRaiders ||
                               (cd.camp == NemesisCatalog.CampIronOrder && WantedStars > 0);
                resolvedKind = hostile ? CharacterFactionMarker.Kind.Hostile : CharacterFactionMarker.Kind.Neutral;
                return true;
            }
            return false;
        }

        private static void TryClosestFactionUnitBubble(
            NemesisFaction faction,
            Vector2 focusPos,
            float maxDist,
            string line,
            float duration,
            float squadCooldown,
            bool urgent,
            bool requireFriendlyIron = false)
        {
            if (string.IsNullOrEmpty(line)) return;
            NemesisHumanUnit best = null;
            float bestD2 = maxDist * maxDist;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction != faction) continue;
                if (requireFriendlyIron && faction == NemesisFaction.IronOrder && !IsPlayerFriendlyToIronOrder(hu)) continue;

                float d2 = ((Vector2)hu.Host.transform.position - focusPos).sqrMagnitude;
                if (d2 <= bestD2)
                {
                    bestD2 = d2;
                    best = hu;
                }
            }
            best?.TryShowStatusBubble(line, duration, unitCooldown: 12f, squadCooldown: squadCooldown, urgent: urgent);
        }

        // =========================================================================
        // Authoritative Multi-Faction Relationship & Target Selection Rules
        // =========================================================================
        internal static bool IsVanillaNeutralHuman(BasicCharacterController ch)
        {
            if (ch == null || ch.deadFlag) return false;
            var player = GameController.instance?.playerCharacter;
            if (player != null && ch.Pointer == player.Pointer) return false;
            var hum = ch.TryCast<HumanCharacterController>();
            if (hum == null || hum.isPlayer) return false;
            if (NemesisHumanUnit.TryGet(hum, out _) || NemesisUnitController.TryGet(hum, out _)) return false;
            if (NemesisCombatEffects.IsVanillaHostileHuman(hum)) return false;
            return true;
        }

        private static bool IsMercSquadHostileToPlayer(NemesisSquadInstance sq)
        {
            if (sq == null) return false;
            return _mercStandoffs.TryGetValue(sq.SquadId, out var st) && st.HostileToPlayer;
        }

        private static bool IsMercHostileToPlayerOrCivilians(BasicCharacterController target)
        {
            if (target == null) return false;
            if (_hostileMercUnitPtrs.Contains(target.Pointer)) return true;
            if (NemesisHumanUnit.TryGet(target, out var mu) && mu.Def != null &&
                mu.Def.Faction == NemesisFaction.ObsidianMercs &&
                mu.Squad != null && IsMercSquadHostileToPlayer(mu.Squad))
            {
                return true;
            }
            return false;
        }

        internal static void NotifyIronOrderToDefendPlayerFromMercs(
            NemesisSquadInstance mercSquad, BasicCharacterController mercAttacker, Vector2 fightPos)
        {
            if (mercAttacker != null) _hostileMercUnitPtrs.Add(mercAttacker.Pointer);
            if (mercSquad != null)
            {
                for (int i = 0; i < mercSquad.Members.Count; i++)
                {
                    var mm = mercSquad.Members[i];
                    if (mm != null && mm.Host != null) _hostileMercUnitPtrs.Add(mm.Host.Pointer);
                }
            }

            if (WantedStars > 0) return;

            BasicCharacterController primaryTarget = (mercAttacker != null && !mercAttacker.deadFlag) ? mercAttacker : null;
            if (primaryTarget == null && mercSquad != null)
            {
                for (int i = 0; i < mercSquad.Members.Count; i++)
                {
                    var mm = mercSquad.Members[i];
                    if (mm != null && mm.IsAlive && mm.Host != null)
                    {
                        primaryTarget = mm.Host;
                        break;
                    }
                }
            }
            if (primaryTarget == null) return;

            if (mercSquad != null) _ironHostileToMercSquadIds.Add(mercSquad.SquadId);

            int alerted = 0;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction != NemesisFaction.IronOrder) continue;
                if (!IsPlayerFriendlyToIronOrder(hu)) continue;

                float dist = Vector2.Distance((Vector2)hu.Host.transform.position, fightPos);
                if (dist > 38f) continue;

                if (hu.Squad != null) _ironHostileToMercSquadIds.Add(hu.Squad.SquadId);
                hu.AlertTarget(primaryTarget);
                alerted++;
            }

            if (alerted > 0 && Time.unscaledTime - _lastIronSupportToastTime >= 12f)
            {
                _lastIronSupportToastTime = Time.unscaledTime;
                NemesisManager.ShowAlertToast(
                    "【铁幕维和介入】附近钢铁秩序发现黑曜雇佣兵当街袭击公民，已拔枪开火支援！",
                    true);
                TryClosestFactionUnitBubble(
                    NemesisFaction.IronOrder, fightPos, 38f, "平民遇袭！铁幕介入！",
                    3.4f, 10f, urgent: true, requireFriendlyIron: true);
            }
        }

        internal static bool ShouldUnitAttackTarget(NemesisHumanUnit attackerUnit, BasicCharacterController target)
        {
            if (attackerUnit == null || target == null || target.deadFlag) return false;
            if (attackerUnit.Host != null && attackerUnit.Host.Pointer == target.Pointer) return false;

            int myCamp = attackerUnit.CampId;
            return ShouldCampMemberAttackTarget(myCamp, target, attackerUnit);
        }

        internal static bool ShouldCampMemberAttackTarget(int attackerCamp, BasicCharacterController target, NemesisHumanUnit unit = null)
        {
            if (target == null || target.deadFlag) return false;

            var player = GameController.instance?.playerCharacter;
            bool targetIsPlayer = player != null && target.Pointer == player.Pointer;
            int targetCamp = target.characterData != null ? target.characterData.camp : 1;

            if (targetCamp == attackerCamp && NemesisCatalog.IsNemesisCustomCamp(attackerCamp))
                return false;

            // ---- 1. IRON ORDER (7101): Neutral city defenders, fight zombies/mutants/bandits/raiders ----
            if (attackerCamp == NemesisCatalog.CampIronOrder)
            {
                if (targetIsPlayer)
                {
                    if (unit?.Squad != null && unit.Squad.IsPlayerEscort) return false;
                    if (WantedStars > 0) return true;
                    if (unit != null)
                    {
                        if (!string.IsNullOrEmpty(unit.SiteId))
                        {
                            var site = NemesisIronCitadel.GetSiteById(unit.SiteId);
                            if (site != null && site.AlarmActive) return true;
                        }
                        if (unit.Squad != null && _hostileIronSquadIds.Contains(unit.Squad.SquadId))
                            return true;
                    }
                    return false;
                }

                if (IsVanillaNeutralHuman(target)) return false;

                if (targetCamp == NemesisCatalog.CampObsidianMercs)
                {
                    if (unit?.Squad != null && _ironHostileToMercSquadIds.Contains(unit.Squad.SquadId))
                        return true;
                    return IsPlayerFriendlyToIronOrder(unit) && IsMercHostileToPlayerOrCivilians(target);
                }

                // Always engage zombies, biotech mutants (1), vanilla bandits, and Mad Dog Raiders (7103)
                return true;
            }

            // ---- 2. OBSIDIAN MERCS (7102): Cold professionals with standoff zone ----
            if (attackerCamp == NemesisCatalog.CampObsidianMercs)
            {
                if (targetIsPlayer)
                {
                    if (unit?.Squad != null && unit.Squad.IsPlayerEscort) return false;
                    if (unit?.Squad != null && IsMercSquadHostileToPlayer(unit.Squad))
                        return true;
                    return false;
                }

                if (IsVanillaNeutralHuman(target))
                {
                    return _mercAggroByVanillaPtr.Contains(target.Pointer);
                }

                if (targetCamp == NemesisCatalog.CampIronOrder)
                {
                    if (unit?.Squad != null && _ironHostileToMercSquadIds.Contains(unit.Squad.SquadId))
                        return true;
                    return WantedStars == 0 && unit?.Squad != null && IsMercSquadHostileToPlayer(unit.Squad);
                }

                // Engage zombies, mutants, vanilla bandits, Mad Dog Raiders
                return true;
            }

            // ---- 3. MAD DOG RAIDERS (7103): Allied with vanilla bandits, attack everyone else ----
            if (attackerCamp == NemesisCatalog.CampMadDogRaiders)
            {
                if (NemesisCombatEffects.IsVanillaHostileHuman(target))
                    return false; // Allied with vanilla bandits/looters!
                return true;
            }

            // ---- 4. BIOTECH MUTANTS (1) & others ----
            return targetCamp != attackerCamp;
        }

        internal static bool ShouldAllowAttackOnTarget(BasicCharacterController attacker, BasicCharacterController target)
        {
            if (attacker == null || target == null) return true;
            var player = GameController.instance?.playerCharacter;
            if (player != null && attacker.Pointer == player.Pointer) return true;

            if (NemesisHumanUnit.TryGet(attacker, out var hUnit))
            {
                return ShouldUnitAttackTarget(hUnit, target);
            }

            if (NemesisUnitController.TryGet(attacker, out var mutCtrl) && mutCtrl.GetDef()?.Kind == NemesisKind.IronWarHound)
            {
                if (player != null && target.Pointer == player.Pointer)
                {
                    return mutCtrl.IsIronHoundHostileToPlayer();
                }
                if (IsVanillaNeutralHuman(target)) return false;
                return ShouldCampMemberAttackTarget(NemesisCatalog.CampIronOrder, target, null);
            }

            int aCamp = attacker.characterData != null ? attacker.characterData.camp : 1;
            int tCamp = target.characterData != null ? target.characterData.camp : 1;
            if (aCamp == tCamp && NemesisCatalog.IsNemesisCustomCamp(aCamp))
                return false;

            if (aCamp == NemesisCatalog.CampIronOrder && IsVanillaNeutralHuman(target))
                return false;
            if (aCamp == NemesisCatalog.CampMadDogRaiders && NemesisCombatEffects.IsVanillaHostileHuman(target))
                return false;

            return true;
        }

        internal static bool ComputeIsSameSideForDamage(BasicCharacterController a, BasicCharacterController b, ref bool result)
        {
            if (a == null || b == null) return false;

            var player = GameController.instance?.playerCharacter;
            bool aIsPlayer = player != null && a.Pointer == player.Pointer;
            bool bIsPlayer = player != null && b.Pointer == player.Pointer;

            // Player may always shoot ANY faction (so player can trigger Iron Order Wanted stars or ambush Mercs)
            if (aIsPlayer)
            {
                if (NemesisHumanUnit.TryGet(b, out _) || NemesisUnitController.TryGet(b, out _))
                {
                    result = false;
                    return true;
                }
                return false;
            }

            // Rival AI hitting player respects diplomacy
            if (bIsPlayer && NemesisHumanUnit.TryGet(a, out var huA))
            {
                result = !ShouldUnitAttackTarget(huA, b);
                return true;
            }
            if (bIsPlayer && NemesisUnitController.TryGet(a, out var mutA) && mutA.GetDef()?.Kind == NemesisKind.IronWarHound)
            {
                result = !mutA.IsIronHoundHostileToPlayer();
                return true;
            }

            bool nemA = NemesisHumanUnit.TryGet(a, out var unitA) || NemesisUnitController.TryGet(a, out _);
            bool nemB = NemesisHumanUnit.TryGet(b, out var unitB) || NemesisUnitController.TryGet(b, out _);
            if (!nemA && !nemB) return false;

            int campA = a.characterData != null ? a.characterData.camp : 1;
            int campB = b.characterData != null ? b.characterData.camp : 1;

            if (campA == campB)
            {
                result = true;
                return true;
            }

            // Iron Order <-> Vanilla Neutral Survivors are peaceful allies
            if ((campA == NemesisCatalog.CampIronOrder && IsVanillaNeutralHuman(b)) ||
                (campB == NemesisCatalog.CampIronOrder && IsVanillaNeutralHuman(a)))
            {
                result = true;
                return true;
            }

            // Mad Dog Raiders <-> Vanilla Bandits are allies
            if ((campA == NemesisCatalog.CampMadDogRaiders && NemesisCombatEffects.IsVanillaHostileHuman(b)) ||
                (campB == NemesisCatalog.CampMadDogRaiders && NemesisCombatEffects.IsVanillaHostileHuman(a)))
            {
                result = true;
                return true;
            }

            // Peaceful Obsidian Mercs <-> Vanilla Neutral Survivors
            if (campA == NemesisCatalog.CampObsidianMercs && IsVanillaNeutralHuman(b) && !_mercAggroByVanillaPtr.Contains(b.Pointer))
            {
                result = true;
                return true;
            }
            if (campB == NemesisCatalog.CampObsidianMercs && IsVanillaNeutralHuman(a) && !_mercAggroByVanillaPtr.Contains(a.Pointer))
            {
                result = true;
                return true;
            }

            if (unitA != null && !ShouldUnitAttackTarget(unitA, b))
            {
                result = true;
                return true;
            }
            if (unitB != null && !ShouldUnitAttackTarget(unitB, a))
            {
                result = true;
                return true;
            }

            result = false;
            return true;
        }

        internal static bool ShouldAllowGoapThreat(GOAPAgent agent, BasicCharacterController target)
        {
            if (agent == null || target == null || target.deadFlag) return true;
            var me = agent.humanCharacter;

            // Our own custom human soldier evaluating threat (or during early Instantiate before humanCharacter is bound)
            if (me != null && NemesisHumanUnit.TryGet(me, out var myUnit))
            {
                return ShouldUnitAttackTarget(myUnit, target);
            }

            CharacterData myCd = me != null ? me.characterData : agent.npcData?.characterData;
            if (myCd != null && (NemesisCatalog.IsNemesisCustomCamp(myCd.camp) || NemesisCatalog.IsNemesisName(myCd.characterName)))
            {
                int myCamp = myCd.camp;
                if (!NemesisCatalog.IsNemesisCustomCamp(myCamp) &&
                    NemesisCatalog.TryParseNemesisId(myCd.characterName, out string eid) &&
                    NemesisCatalog.ById.TryGetValue(eid, out var eDef))
                {
                    myCamp = NemesisCatalog.GetCampId(eDef.Faction);
                }
                return ShouldCampMemberAttackTarget(myCamp, target, null);
            }

            if (me == null) return true;

            // Vanilla NPC evaluating one of our custom soldiers -> enforce peaceful diplomacy!
            if (NemesisHumanUnit.TryGet(target, out var tgtUnit))
            {
                bool meIsBandit = NemesisCombatEffects.IsVanillaHostileHuman(me);
                if (meIsBandit)
                {
                    // Bandits NEVER target Mad Dog Raiders
                    if (tgtUnit.CampId == NemesisCatalog.CampMadDogRaiders) return false;
                    return true;
                }
                else
                {
                    // Vanilla Neutral Survivors/Merchants NEVER pick fights with Iron Order or peaceful Mercs
                    if (tgtUnit.CampId == NemesisCatalog.CampIronOrder) return false;
                    if (tgtUnit.CampId == NemesisCatalog.CampObsidianMercs && !_mercAggroByVanillaPtr.Contains(me.Pointer))
                        return false;
                }
            }
            else if (NemesisUnitController.TryGet(target, out var tgtMut) && tgtMut.GetDef()?.Kind == NemesisKind.IronWarHound)
            {
                // Vanilla Neutral Survivors/Merchants NEVER mistake Iron Order K9 war hounds for feral zombies!
                if (!NemesisCombatEffects.IsVanillaHostileHuman(me)) return false;
            }

            return true;
        }

        // =========================================================================
        // Crime Reporting, Wanted Stars & Merc Aggro Escalation
        // =========================================================================
        internal static void MarkIronUnitDamagedByPlayer(BasicCharacterController victim)
        {
            if (victim == null) return;
            var cd = victim.characterData;
            if (cd != null && cd.camp == NemesisCatalog.CampIronOrder)
            {
                _lastPlayerDamagedIronAt[victim.Pointer] = Time.time;
            }
            if (NemesisUnitController.TryGet(victim, out var mut) && mut.GetDef()?.Kind == NemesisKind.IronWarHound)
            {
                _lastPlayerDamagedIronAt[victim.Pointer] = Time.time;
                mut.NotifyDamagedByPlayer();
            }
        }

        internal static void MarkIronUnitsDamagedByPlayerExplosion(Vector2 center, float radius)
        {
            float r = Mathf.Max(1.0f, radius + 1.2f);
            float r2 = r * r;
            var player = GameController.instance?.playerCharacter;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                if (hu.CampId != NemesisCatalog.CampIronOrder) continue;
                if (((Vector2)hu.Host.transform.position - center).sqrMagnitude <= r2)
                {
                    _lastPlayerDamagedIronAt[hu.Host.Pointer] = Time.time;
                }
            }
            for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
            {
                var mut = NemesisUnitController.LiveUnits[i];
                if (mut == null || mut.IsDeadOrDying() || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                var mHost = mut.GetHost();
                if (mHost == null) continue;
                if (((Vector2)mHost.transform.position - center).sqrMagnitude <= r2)
                {
                    _lastPlayerDamagedIronAt[mHost.Pointer] = Time.time;
                    mut.NotifyDamagedByPlayer();
                    if (player != null) ReportPlayerHitOnIronWarHound(mut, player, 45f);
                }
            }
        }

        internal static void ReportPlayerHitOnIronWarHound(
            NemesisUnitController hound,
            BasicCharacterController attacker,
            float damage)
        {
            if (hound == null || attacker == null || damage <= 0.1f) return;
            if (hound.GetDef()?.Kind != NemesisKind.IronWarHound) return;

            var player = GameController.instance?.playerCharacter;
            bool byPlayer = player != null && attacker.Pointer == player.Pointer;
            if (!byPlayer) return;

            var host = hound.GetHost();
            if (host != null) _lastPlayerDamagedIronAt[host.Pointer] = Time.time;
            hound.NotifyDamagedByPlayer();

            if (damage >= 8f)
            {
                Vector2 pos = host != null ? (Vector2)host.transform.position : Vector2.zero;
                int targetMinStars = WantedStars >= 1 ? 2 : 1;
                ReportPlayerCrimeAgainstIronOrder(
                    targetMinStars,
                    targetMinStars >= 2 ? 18 : 12,
                    "袭击钢铁秩序军犬",
                    pos,
                    bypassDebounce: false);
            }
        }

        internal static void OnIronWarHoundKilled(NemesisUnitController hound)
        {
            if (hound == null || hound.GetDef()?.Kind != NemesisKind.IronWarHound) return;
            var host = hound.GetHost();
            bool hitByPlayerRecently = false;
            if (host != null)
            {
                IntPtr vPtr = host.Pointer;
                if (_lastPlayerDamagedIronAt.TryGetValue(vPtr, out float hitAt))
                {
                    hitByPlayerRecently = (Time.time - hitAt) <= 10.0f;
                    _lastPlayerDamagedIronAt.Remove(vPtr);
                }
            }
            if (!hitByPlayerRecently) return;

            Vector2 pos = host != null ? (Vector2)host.transform.position : Vector2.zero;
            int minStars = Mathf.Max(WantedStars >= 2 ? 3 : 2, 2);
            ReportPlayerCrimeAgainstIronOrder(
                minStars,
                26,
                "击毙钢铁秩序战犬",
                pos,
                bypassDebounce: true);
        }

        internal static void ReportPlayerHitOnNemesisHuman(
            NemesisHumanUnit victim,
            BasicCharacterController attacker,
            float damage)
        {
            if (victim == null || attacker == null || damage <= 0.1f) return;

            var player = GameController.instance?.playerCharacter;
            bool byPlayer = player != null && attacker.Pointer == player.Pointer;

            if (victim.CampId == NemesisCatalog.CampIronOrder)
            {
                if (byPlayer)
                {
                    if (victim.Host != null) _lastPlayerDamagedIronAt[victim.Host.Pointer] = Time.time;
                    if (victim.Squad != null) _hostileIronSquadIds.Add(victim.Squad.SquadId);
                    UnregisterTradeInteract(victim.Host);

                    if (damage >= 12f)
                    {
                        Vector2 pos = victim.Host != null ? (Vector2)victim.Host.transform.position : Vector2.zero;
                        int targetMinStars = WantedStars >= 1 ? 2 : 1;
                        ReportPlayerCrimeAgainstIronOrder(
                            targetMinStars,
                            targetMinStars >= 2 ? 22 : 14,
                            "袭击钢铁秩序执法人员",
                            pos,
                            bypassDebounce: false);
                    }
                }
                else if (attacker.characterData != null && attacker.characterData.camp == NemesisCatalog.CampObsidianMercs)
                {
                    if (victim.Squad != null) _ironHostileToMercSquadIds.Add(victim.Squad.SquadId);
                }
            }
            else if (victim.CampId == NemesisCatalog.CampObsidianMercs)
            {
                if (byPlayer)
                {
                    NotifyMercSquadAttacked(victim.Squad, attacker);
                }
                else if (IsVanillaNeutralHuman(attacker))
                {
                    _mercAggroByVanillaPtr.Add(attacker.Pointer);
                }
                else if (attacker.characterData != null && attacker.characterData.camp == NemesisCatalog.CampIronOrder)
                {
                    if (NemesisHumanUnit.TryGet(attacker, out var attIron) && attIron.Squad != null)
                        _ironHostileToMercSquadIds.Add(attIron.Squad.SquadId);
                    if (victim.Squad != null)
                        _ironHostileToMercSquadIds.Add(victim.Squad.SquadId);
                }
            }
        }

        internal static void OnNemesisHumanKilled(NemesisHumanUnit victim)
        {
            if (victim == null) return;
            UnregisterTradeInteract(victim.Host);

            if (victim.CampId == NemesisCatalog.CampMadDogRaiders && victim.Host != null)
            {
                if (_reportedKillEntityPtrs.Count > 2048) _reportedKillEntityPtrs.Clear();
                if (_reportedKillEntityPtrs.Add(victim.Host.Pointer))
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && !p.deadFlag && Vector2.Distance((Vector2)p.transform.position, (Vector2)victim.Host.transform.position) <= 55f)
                    {
                        NemesisFactionTradeSystem.NotifyKill(BountyKillCategory.MadDogSpecific);
                    }
                }
            }

            bool hitByPlayerRecently = false;
            if (victim.Host != null)
            {
                IntPtr vPtr = victim.Host.Pointer;
                if (_lastPlayerDamagedIronAt.TryGetValue(vPtr, out float hitAt))
                {
                    hitByPlayerRecently = (Time.time - hitAt) <= 10.0f;
                    _lastPlayerDamagedIronAt.Remove(vPtr);
                }
            }

            if (victim.CampId != NemesisCatalog.CampIronOrder || victim.Def == null) return;
            if (!hitByPlayerRecently) return;

            Vector2 pos = victim.Host != null ? (Vector2)victim.Host.transform.position : Vector2.zero;
            if (victim.Def.Kind == NemesisKind.IronCommanderBoss)
            {
                NemesisBossDirector.OnCommanderBossKilled();
                ReportPlayerCrimeAgainstIronOrder(5, 100, "击毙钢铁秩序最高统帅", pos, bypassDebounce: true);
                return;
            }

            _ironKillCount++;
            int killMinStars = _ironKillCount >= 7 ? 5 : (_ironKillCount >= 4 ? 4 : (_ironKillCount >= 2 ? 3 : 2));
            ReportPlayerCrimeAgainstIronOrder(
                killMinStars,
                35,
                $"杀害钢铁秩序士兵 (累计 {_ironKillCount} 名)",
                pos,
                bypassDebounce: true);
        }

        internal static void NotifyWorldEntityKilled(BasicCharacterController victim)
        {
            if (victim == null || victim.Pointer == IntPtr.Zero) return;
            if (_reportedKillEntityPtrs.Count > 2048) _reportedKillEntityPtrs.Clear();
            if (!_reportedKillEntityPtrs.Add(victim.Pointer)) return;

            var player = GameController.instance?.playerCharacter;
            if (player == null || player.deadFlag) return;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            if (Vector2.Distance(pPos, (Vector2)victim.transform.position) > 52f) return;

            if (NemesisHumanUnit.TryGet(victim, out var hu))
            {
                if (hu.CampId == NemesisCatalog.CampMadDogRaiders)
                {
                    NemesisFactionTradeSystem.NotifyKill(BountyKillCategory.MadDogSpecific);
                }
                return;
            }

            if (NemesisUnitController.TryGet(victim, out var nu))
            {
                if (nu.GetDef()?.Faction == NemesisFaction.BiotechMutants)
                {
                    NemesisFactionTradeSystem.NotifyKill(BountyKillCategory.BiotechMutant);
                }
                return;
            }

            var hum = victim.TryCast<HumanCharacterController>();
            if (hum != null)
            {
                if (!hum.isPlayer && NemesisCombatEffects.IsVanillaHostileHuman(hum))
                {
                    NemesisFactionTradeSystem.NotifyKill(BountyKillCategory.BanditOrRaider);
                }
                return;
            }

            if (victim.TryCast<ZombieController>() != null)
            {
                NemesisFactionTradeSystem.NotifyKill(BountyKillCategory.Zombie);
            }
        }

        internal static void NotifyMercSquadAttacked(NemesisSquadInstance squad, BasicCharacterController attacker)
        {
            if (squad == null) return;
            if (!_mercStandoffs.TryGetValue(squad.SquadId, out var st))
            {
                st = new MercStandoffState();
                _mercStandoffs[squad.SquadId] = st;
            }
            if (!st.HostileToPlayer)
            {
                st.HostileToPlayer = true;
                st.WarnedInCurrentPass = true;
                NemesisSquadDirector.BroadcastRadioAlert(squad, "【黑曜雇佣兵】遭玩家偷袭，解除中立，全员反击歼灭目标！", true);
                Vector2 focus = attacker != null ? (Vector2)attacker.transform.position : squad.AnchorPos;
                NemesisSquadDirector.TrySquadBubble(squad, focus, "有埋伏！全员反击！", 3.4f, 6f, urgent: true);
            }
            if (attacker != null)
            {
                NemesisSquadDirector.NotifySquadUnderFire(squad, attacker);
            }
            NotifyIronOrderToDefendPlayerFromMercs(squad, null, squad.AnchorPos);
        }

        internal static int GetCurrentWantedStarCap(
            GameController gc, Vector2 playerPos, out IronCitadelSite hqSite, out string capTag)
        {
            hqSite = null;
            if (!NemesisZoneSpawner.IsSecondIsland(gc))
            {
                capTag = "一岛上限3★";
                return 3;
            }
            hqSite = NemesisIronCitadel.FindSecondIslandHqContaining(playerPos);
            if (hqSite != null)
            {
                capTag = "总司令部5★";
                return 5;
            }
            capTag = "二岛上限4★";
            return 4;
        }

        internal static void ReportPlayerCrimeAgainstIronOrder(
            int minStars,
            int addHeat,
            string reason,
            Vector2 crimePos,
            bool bypassDebounce = false)
        {
            if (!IsIronOrderEnabled) return;

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            Vector2 pPos = (player != null && !player.deadFlag)
                ? ((player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position)
                : crimePos;

            int starCap = GetCurrentWantedStarCap(gc, pPos, out var hqSite, out string capTag);
            minStars = Mathf.Clamp(minStars, 1, starCap);

            if (!bypassDebounce && Time.unscaledTime < _crimeDebounceUntil && WantedStars >= minStars)
            {
                // Still reset decay timer cleanly because an active offense happened
                WantedDecayTimer = 0f;
                IsCoolingDown = false;
                return;
            }
            _crimeDebounceUntil = Time.unscaledTime + 0.70f;

            int prevStars = WantedStars;
            float maxHeatForCap = starCap <= 3 ? 115f : (starCap == 4 ? 195f : 320f);
            WantedHeat = Mathf.Min(WantedHeat + addHeat, maxHeatForCap);
            int heatStars = WantedHeat >= 220f ? 5 : (WantedHeat >= 135f ? 4 : (WantedHeat >= 72f ? 3 : (WantedHeat >= 28f ? 2 : 1)));
            int cappedTarget = Mathf.Clamp(Mathf.Max(minStars, heatStars), 1, starCap);
            int nextStars = Mathf.Clamp(Mathf.Max(WantedStars, cappedTarget), 1, MAX_WANTED_STARS);

            WantedStars = nextStars;
            WantedDecayTimer = 0f;
            WantedDecayDuration = StarDecayDurations[WantedStars];
            IsCoolingDown = false;
            LastCrimeReason = string.IsNullOrEmpty(reason) ? "与钢铁秩序发生武装冲突" : reason;

            // Remove all Iron Order trade interactions immediately when wanted!
            if (WantedStars > 0)
            {
                ClearAllTradeInteracts();
            }

            bool triggeredFiveStarBoss = false;
            if (WantedStars >= 5 && !_fiveStarBossTriggeredThisWanted && hqSite != null && player != null && !player.deadFlag)
            {
                _fiveStarBossTriggeredThisWanted = true;
                triggeredFiveStarBoss = NemesisIronCitadel.TriggerFiveStarBossEncounter(hqSite, player, pPos);
            }

            // Alert nearby Iron Order units within 34m
            if (player != null && !player.deadFlag)
            {
                for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
                {
                    var hu = NemesisHumanUnit.LiveHumans[i];
                    if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                    if (hu.CampId != NemesisCatalog.CampIronOrder) continue;
                    if (Vector2.Distance(crimePos, (Vector2)hu.Host.transform.position) <= 36f ||
                        Vector2.Distance((Vector2)player.transform.position, (Vector2)hu.Host.transform.position) <= 36f)
                    {
                        if (hu.Squad != null) _hostileIronSquadIds.Add(hu.Squad.SquadId);
                        hu.TriggerRedCombatFromAlarm(player, crimePos);
                    }
                }
                for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
                {
                    var mut = NemesisUnitController.LiveUnits[i];
                    if (mut == null || mut.IsDeadOrDying() || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                    var mHost = mut.GetHost();
                    if (mHost == null) continue;
                    if (Vector2.Distance(crimePos, (Vector2)mHost.transform.position) <= 36f ||
                        Vector2.Distance((Vector2)player.transform.position, (Vector2)mHost.transform.position) <= 36f)
                    {
                        mut.TriggerRedCombatFromAlarm(player, crimePos);
                    }
                }
            }

            if (WantedStars > prevStars)
            {
                if (!triggeredFiveStarBoss)
                {
                    string capHint = (WantedStars >= starCap && starCap < MAX_WANTED_STARS) ? $"（已达{capTag}）" : string.Empty;
                    NemesisManager.ShowAlertToast(
                        $"【铁幕通缉 {WantedStars}★】{LastCrimeReason}！{capHint}脱离铁幕视线后可随时间消星。",
                        true);
                }
                TryClosestFactionUnitBubble(NemesisFaction.IronOrder, pPos, 24.5f, "锁定通缉犯，立刻开火！", 3.4f, 6f, urgent: true);
            }
        }

        internal static void DebugAddWantedStar()
        {
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            Vector2 pos = p != null
                ? ((p.isDriving && p.drivingVehicle != null) ? (Vector2)p.drivingVehicle.transform.position : (Vector2)p.transform.position)
                : Vector2.zero;
            int starCap = GetCurrentWantedStarCap(gc, pos, out _, out _);
            if (WantedStars >= starCap)
            {
                string tip = starCap <= 3
                    ? "【通缉已达一岛上限 3★】前往二岛最高可升至 4★，进入二岛超大型基地内部才可到达 5★ 并触发 BOSS 战！"
                    : (starCap == 4
                        ? "【通缉已达二岛野外上限 4★】进入二岛超大型基地（铁幕总司令部）内部才可突破 5★ 并触发 BOSS 战！"
                        : "【通缉已达最高 5★】铁幕总司令 BOSS 战条件已激活！");
                NemesisManager.ShowAlertToast(tip, false);
                return;
            }
            int next = Mathf.Clamp(WantedStars + 1, 1, starCap);
            ReportPlayerCrimeAgainstIronOrder(next, 48, "战术控制台模拟铁幕通缉升级", pos, bypassDebounce: true);
        }

        internal static void ClearWantedStars(bool silent = false)
        {
            WantedStars = 0;
            WantedHeat = 0f;
            WantedDecayTimer = 0f;
            WantedDecayDuration = 0f;
            IsCoolingDown = false;
            LastCrimeReason = string.Empty;
            CitadelStealthExposure = 0f;
            CitadelStealthSpotterLabel = string.Empty;
            _ironKillCount = 0;
            _fiveStarBossTriggeredThisWanted = false;
            _hostileIronSquadIds.Clear();
            _lastPlayerDamagedIronAt.Clear();
            NemesisBossDirector.ResetAll();

            for (int i = 0; i < NemesisIronCitadel.CurrentSites.Count; i++)
            {
                var site = NemesisIronCitadel.CurrentSites[i];
                if (site == null) continue;
                site.AlarmActive = false;
                site.AlarmExpireTime = 0f;
            }
            NemesisTacticalProps.ResetWatchtowerSnipersAggroState();

            var player = GameController.instance?.playerCharacter;
            for (int i = 0; i < NemesisSquadDirector.ActiveSquads.Count; i++)
            {
                var sq = NemesisSquadDirector.ActiveSquads[i];
                if (sq == null || sq.Faction != NemesisFaction.IronOrder) continue;
                if (player != null && sq.SharedTarget != null && sq.SharedTarget.Pointer == player.Pointer)
                {
                    sq.SharedTarget = null;
                    sq.TargetMemoryLeft = 0f;
                }
            }

            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.CampId != NemesisCatalog.CampIronOrder) continue;
                hu.CalmDownIronOrderTowardPlayer(player);
            }
            for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
            {
                var mut = NemesisUnitController.LiveUnits[i];
                if (mut == null || mut.IsDeadOrDying() || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                mut.CalmDownTowardPlayer();
            }

            if (!silent)
            {
                NemesisManager.ShowAlertToast("【通缉解除】钢铁秩序已撤销对你的通缉令，野外巡逻队恢复中立可交易！", false);
                if (player != null && !player.deadFlag)
                {
                    Vector2 bPos = (player.isDriving && player.drivingVehicle != null)
                        ? (Vector2)player.drivingVehicle.transform.position
                        : (Vector2)player.transform.position;
                    TryClosestFactionUnitBubble(NemesisFaction.IronOrder, bPos, 24.5f, "通缉已撤，收枪归队。", 3.4f, 6f, urgent: true);
                }
            }
        }

        // =========================================================================
        // Per-Frame Tick: Trespass Check, Wanted Cooldown, Pursuit, Merc Standoff, Trade, Ecology
        // =========================================================================
        internal static void Tick(float dt, GameController gc, HumanCharacterController player, NemesisManager mgr)
        {
            if (player != null && player.deadFlag && _activeRaidActive)
            {
                OnPlayerDiedDuringActiveRaid();
            }
            if (gc == null || player == null || player.deadFlag || mgr == null) return;

            if (player.characterData != null) _localPlayerCampCache = player.characterData.camp;

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            bool activelySpottedInSite = TickCitadelStealthDetection(dt, player, pPos);
            TickWantedCooldownAndPursuit(dt, gc, player, pPos, activelySpottedInSite, mgr);
            TickMercStandoffs(dt, player, pPos);
            TickIronOrderTrading(dt, pPos);
            TickActiveRaiderRaidOutcome(dt, gc, player, pPos);
            TickLivingEcologyAndHomeRaids(dt, gc, player, pPos, mgr);
        }

        private static bool TickCitadelStealthDetection(float dt, HumanCharacterController player, Vector2 pPos)
        {
            if (!IsIronOrderEnabled || player == null || player.deadFlag)
            {
                CitadelStealthExposure = 0f;
                CitadelStealthSpotterLabel = string.Empty;
                return false;
            }
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
            {
                CitadelStealthExposure = 0f;
                CitadelStealthSpotterLabel = string.Empty;
                return false;
            }

            IronCitadelSite insideSite = null;
            for (int i = 0; i < NemesisIronCitadel.CurrentSites.Count; i++)
            {
                var s = NemesisIronCitadel.CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                if (s.IsWorldPosInsideCompoundYard(pPos))
                {
                    insideSite = s;
                    break;
                }
            }

            if (insideSite == null)
            {
                if (CitadelStealthExposure > 0f)
                {
                    CitadelStealthExposure = Mathf.MoveTowards(CitadelStealthExposure, 0f, dt * 1.4f);
                    if (CitadelStealthExposure <= 0.001f)
                    {
                        CitadelStealthExposure = 0f;
                        CitadelStealthSpotterLabel = string.Empty;
                    }
                }
                return false;
            }

            bool isNight = NemesisCitadelRuntime.IsNightOrDusk();
            bool inVeh = player.isDriving && player.drivingVehicle != null;

            float bestRate = 0f;
            string bestLabel = string.Empty;
            NemesisHumanUnit closestSpotterHuman = null;

            // 1. Live Iron Order soldiers inside or guarding this site
            float baseGuardRange = isNight ? 10.5f : 17.5f;
            if (inVeh) baseGuardRange = 24.0f;
            else if (player.stealthFlag) baseGuardRange *= 0.68f;

            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                if (hu.CampId != NemesisCatalog.CampIronOrder) continue;

                Vector2 hPos = hu.Host.transform.position;
                bool belongsToSite = hu.SiteId == insideSite.SiteId || insideSite.ContainsWorldPos(hPos, 8f);
                if (!belongsToSite) continue;
                if (Mathf.Abs(hu.Host.standVz - player.standVz) > 1) continue;

                Vector2 delta = pPos - hPos;
                float dist = delta.magnitude;
                if (dist > baseGuardRange) continue;

                bool angleOk = inVeh || dist <= 3.8f;
                if (!angleOk && dist > 0.1f)
                {
                    Vector2 look = hu.Host.lookDirection.sqrMagnitude > 1e-4f
                        ? hu.Host.lookDirection.normalized
                        : Vector2.right;
                    float halfCos = hu.AlertState == NemesisAlertState.White_Patrol
                        ? Mathf.Cos(62f * Mathf.Deg2Rad)
                        : Mathf.Cos(95f * Mathf.Deg2Rad);
                    angleOk = Vector2.Dot(look, delta / dist) >= halfCos;
                }
                if (!angleOk) continue;

                if (!NemesisCombatEffects.HasLineOfSight(hPos, pPos)) continue;
                if (NemesisCitadelBuildings.AreSeparatedByClosedBuilding(hPos, pPos)) continue;
                if (NemesisVoxelFortressBuilder.AreSeparatedByVoxelBuildingWall(hPos, pPos, hu.Host.standVz, player.standVz)) continue;

                float rate = (inVeh || dist <= 4.5f) ? 1.85f : (dist <= 11.5f ? 0.85f : 0.48f);
                if (rate > bestRate)
                {
                    bestRate = rate;
                    bestLabel = "钢铁秩序巡逻兵";
                    closestSpotterHuman = hu;
                }
            }

            // 2. Live K9 War Hounds belonging to this site
            float dogRange = inVeh ? 18.0f : (player.stealthFlag ? 8.5f : 13.0f);
            for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
            {
                var mut = NemesisUnitController.LiveUnits[i];
                if (mut == null || mut.IsDeadOrDying() || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                var mHost = mut.GetHost();
                if (mHost == null) continue;

                Vector2 dPos = mHost.transform.position;
                bool belongsToSite = mut.SiteId == insideSite.SiteId || insideSite.ContainsWorldPos(dPos, 8f);
                if (!belongsToSite) continue;
                if (Mathf.Abs(mHost.standVz - player.standVz) > 1) continue;

                float dist = Vector2.Distance(dPos, pPos);
                if (dist > dogRange) continue;
                if (!NemesisCombatEffects.HasLineOfSight(dPos, pPos)) continue;
                if (NemesisCitadelBuildings.AreSeparatedByClosedBuilding(dPos, pPos)) continue;
                if (NemesisVoxelFortressBuilder.AreSeparatedByVoxelBuildingWall(dPos, pPos, mHost.standVz, player.standVz)) continue;

                const float dogRate = 1.15f;
                if (dogRate > bestRate)
                {
                    bestRate = dogRate;
                    bestLabel = "钢铁战犬";
                    closestSpotterHuman = null;
                }
            }

            // 3. Elevated 9m Watchtower Cabin Snipers
            if (NemesisTacticalProps.TryCheckWatchtowerSniperSpotPlayer(insideSite, player, pPos, out float sniperRate, out _))
            {
                if (sniperRate > bestRate)
                {
                    bestRate = sniperRate;
                    bestLabel = "高塔狙击手";
                    closestSpotterHuman = null;
                }
            }

            if (bestRate <= 0f)
            {
                if (CitadelStealthExposure > 0f)
                {
                    CitadelStealthExposure = Mathf.MoveTowards(CitadelStealthExposure, 0f, dt * 0.85f);
                    if (CitadelStealthExposure <= 0.001f)
                    {
                        CitadelStealthExposure = 0f;
                        CitadelStealthSpotterLabel = string.Empty;
                    }
                }
                return false;
            }

            // Actively seen inside compound!
            if (WantedStars > 0)
            {
                CitadelStealthExposure = 0f;
                CitadelStealthSpotterLabel = string.Empty;
                insideSite.AlarmActive = true;
                insideSite.AlarmExpireTime = Mathf.Max(insideSite.AlarmExpireTime, Time.time + 28f);
                return true;
            }

            bool hasOutpostPass = insideSite.Kind == CitadelSiteKind.Outpost1x1 &&
                                  !insideSite.AlarmActive &&
                                  NemesisFactionTradeSystem.HasValidIronOutpostPass(GameController.instance);
            if (hasOutpostPass)
            {
                bestRate *= 0.25f;
            }
            else if (closestSpotterHuman != null)
            {
                closestSpotterHuman.LookSuspiciouslyAtCitadelIntruder(pPos);
            }

            CitadelStealthSpotterLabel = bestLabel;
            CitadelStealthExposure = Mathf.Min(1f, CitadelStealthExposure + dt * bestRate);

            float warnThreshold = hasOutpostPass ? 0.55f : 0.25f;
            if (CitadelStealthExposure >= warnThreshold && Time.unscaledTime - _stealthWarnToastCooldown >= 10f)
            {
                _stealthWarnToastCooldown = Time.unscaledTime;
                string passHint = hasOutpostPass ? "（一岛通行证生效中，仅核心区会逐步核查，切勿滞留金库！）" : "快躲进屋子或障碍物背后脱离视线！";
                NemesisManager.ShowAlertToast(
                    $"【潜行暴露警告】你正在被[{insideSite.DisplayName}]的{bestLabel}盯上！{passHint}",
                    true);
            }

            if (CitadelStealthExposure >= 1.0f)
            {
                CitadelStealthExposure = 0f;
                CitadelStealthSpotterLabel = string.Empty;
                ReportPlayerCrimeAgainstIronOrder(
                    2, 28, $"潜入 {insideSite.DisplayName} 被{bestLabel}发现", pPos, bypassDebounce: true);
                NemesisCitadelRuntime.TriggerSiteAlarm(insideSite, pPos, allowWhenPowerCut: true, reportCrime: false);
            }

            return true;
        }

        private static void TickWantedCooldownAndPursuit(
            float dt, GameController gc, HumanCharacterController player, Vector2 pPos, bool activelySpottedInSite, NemesisManager mgr)
        {
            if (WantedStars <= 0)
            {
                IsCoolingDown = false;
                return;
            }

            bool detectedByIron = activelySpottedInSite || NemesisCitadelRuntime.IsActivelySpottedBySearchlight || NemesisBossDirector.IsEncounterActive;
            if (!detectedByIron)
            {
                for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
                {
                    var hu = NemesisHumanUnit.LiveHumans[i];
                    if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                    if (hu.CampId != NemesisCatalog.CampIronOrder) continue;
                    if (Mathf.Abs(hu.Host.standVz - player.standVz) > 1) continue;

                    Vector2 hPos = hu.Host.transform.position;
                    float dist = Vector2.Distance(hPos, pPos);
                    if (dist <= 34f &&
                        NemesisCombatEffects.HasLineOfSight(hPos, pPos) &&
                        !NemesisCitadelBuildings.AreSeparatedByClosedBuilding(hPos, pPos) &&
                        !NemesisVoxelFortressBuilder.AreSeparatedByVoxelBuildingWall(hPos, pPos, hu.Host.standVz, player.standVz))
                    {
                        detectedByIron = true;
                        break;
                    }
                    if (hu.AlertState == NemesisAlertState.Red_Combat && dist <= 18f &&
                        !NemesisCitadelBuildings.AreSeparatedByClosedBuilding(hPos, pPos) &&
                        !NemesisVoxelFortressBuilder.AreSeparatedByVoxelBuildingWall(hPos, pPos, hu.Host.standVz, player.standVz))
                    {
                        detectedByIron = true;
                        break;
                    }
                }
            }

            if (detectedByIron)
            {
                IsCoolingDown = false;
                WantedDecayTimer = Mathf.Max(0f, WantedDecayTimer - dt * 0.5f);
            }
            else
            {
                IsCoolingDown = true;
                if (WantedDecayDuration <= 0.01f) WantedDecayDuration = StarDecayDurations[WantedStars];
                WantedDecayTimer += dt;
                if (WantedDecayTimer >= WantedDecayDuration)
                {
                    WantedDecayTimer = 0f;
                    int nextStars = WantedStars - 1;
                    if (nextStars <= 0)
                    {
                        ClearWantedStars(silent: false);
                        return;
                    }
                    WantedStars = nextStars;
                    if (WantedStars < 5) _fiveStarBossTriggeredThisWanted = false;
                    WantedHeat = Mathf.Min(WantedHeat, nextStars * 25f);
                    WantedDecayDuration = StarDecayDurations[WantedStars];
                    NemesisManager.ShowAlertToast($"【通缉消退】铁幕通缉星级已降至 {WantedStars}★，保持隐蔽即可继续消星！", false);
                }
            }

            if (WantedStars >= 5 && !_fiveStarBossTriggeredThisWanted)
            {
                var hq = NemesisIronCitadel.FindSecondIslandHqContaining(pPos);
                if (hq != null)
                {
                    _fiveStarBossTriggeredThisWanted = true;
                    NemesisIronCitadel.TriggerFiveStarBossEncounter(hq, player, pPos);
                }
            }

            // Wanted 3..5 star pursuit response squad
            if (_responseSquadCooldown > 0f) _responseSquadCooldown = Mathf.Max(0f, _responseSquadCooldown - dt);
            if (WantedStars >= 3 && _responseSquadCooldown <= 0f)
            {
                int liveTotal = NemesisUnitController.LiveUnits.Count + NemesisHumanUnit.LiveHumans.Count;
                if (liveTotal < 12 && NemesisZoneSpawner.ClassifyZoneDanger(gc, pPos, out _) >= 0)
                {
                    Vector2 sp = FindSafePerimeterOutsidePlayerBase(gc, pPos, 34f, 44f, out bool found);
                    if (found)
                    {
                        _responseSquadCooldown = WantedStars >= 5 ? 65f : 85f;
                        SpawnWantedResponseSquad(gc, player, sp, WantedStars, mgr);
                    }
                    else
                    {
                        _responseSquadCooldown = 25f;
                    }
                }
            }
        }

        private static void SpawnWantedResponseSquad(
            GameController gc, HumanCharacterController player, Vector2 spawnPos, int stars, NemesisManager mgr)
        {
            string[] roles;
            if (stars >= 5)
            {
                roles = new[]
                {
                    "iron_commando", "iron_juggernaut", "iron_shield_trooper",
                    "iron_grenadier", "iron_sniper", "iron_emp_eng"
                };
            }
            else if (stars == 4)
            {
                roles = new[] { "iron_commando", "iron_juggernaut", "iron_grenadier", "iron_emp_eng" };
            }
            else
            {
                roles = new[] { "iron_commando", "iron_shield_trooper", "iron_sniper" };
            }

            int spawned = mgr.SpawnCustomRoleSquadAtWorldPos(
                NemesisFaction.IronOrder, roles, spawnPos, out var squad, alertTarget: player);
            if (spawned > 0)
            {
                if (squad != null) _hostileIronSquadIds.Add(squad.SquadId);
                NemesisManager.ShowAlertToast(
                    $"【铁幕追缉队 {stars}★】{spawned} 人钢铁秩序特种处决小队已锁定你的方位展开围剿！",
                    true);
            }
        }

        internal static void CalmAllMercsAfterIceBreak(HumanCharacterController player)
        {
            _mercStandoffs.Clear();
            _hostileMercUnitPtrs.Clear();
            ClearAllTradeInteracts();
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive) continue;
                if (hu.CampId != NemesisCatalog.CampObsidianMercs) continue;
                hu.CalmDownMercAfterIceBreak(player);
            }
            if (player != null && !player.deadFlag)
            {
                Vector2 bPos = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                TryClosestFactionUnitBubble(
                    NemesisFaction.ObsidianMercs, bPos, 28f, "暗号对上了，自己人，过来挑货！", 3.5f, 4f, urgent: true);
            }
        }

        private static void TickMercStandoffs(float dt, HumanCharacterController player, Vector2 pPos)
        {
            if (NemesisFactionTradeSystem.IsMercIceBroken())
            {
                return;
            }

            // If player currently has TradeHall UI open talking to Mercs, pause standoff timer cleanly
            if (NemesisTradeHallUI.IsOpen)
            {
                return;
            }

            for (int s = 0; s < NemesisSquadDirector.ActiveSquads.Count; s++)
            {
                var sq = NemesisSquadDirector.ActiveSquads[s];
                if (sq == null || sq.Faction != NemesisFaction.ObsidianMercs || sq.AliveCount <= 0) continue;
                if (sq.IsPlayerEscort) continue;

                if (!_mercStandoffs.TryGetValue(sq.SquadId, out var st))
                {
                    st = new MercStandoffState();
                    _mercStandoffs[sq.SquadId] = st;
                }
                if (st.HostileToPlayer) continue;

                bool squadBusyFightingOthers = false;
                float closestDist = 999f;
                bool hasLos = false;
                for (int i = 0; i < sq.Members.Count; i++)
                {
                    var m = sq.Members[i];
                    if (m == null || !m.IsAlive || m.Host == null) continue;
                    if (m.AlertState == NemesisAlertState.Red_Combat)
                    {
                        squadBusyFightingOthers = true;
                    }
                    Vector2 mp = m.Host.transform.position;
                    float d = Vector2.Distance(mp, pPos);
                    if (d < closestDist) closestDist = d;
                    if (d <= 19.5f && NemesisCombatEffects.HasLineOfSight(mp, pPos))
                        hasLos = true;
                }

                // Do not punish the player when the mercs are actively chasing zombies/raiders near the player
                if (squadBusyFightingOthers)
                {
                    if (st.LingerTimer > 0f) st.LingerTimer = Mathf.Max(0f, st.LingerTimer - dt * 1.2f);
                    st.WarningElapsed = 0f;
                    st.PrevClosestDist = closestDist;
                    continue;
                }

                if (closestDist > 21.5f || !hasLos)
                {
                    if (st.LingerTimer > 0f) st.LingerTimer = Mathf.Max(0f, st.LingerTimer - dt * 1.6f);
                    st.WarningElapsed = 0f;
                    st.PrevClosestDist = closestDist;
                    if (closestDist > 24f)
                    {
                        if (st.WarnedInCurrentPass && closestDist <= 24.5f)
                        {
                            NemesisSquadDirector.TrySquadBubble(sq, pPos, "算你识相，离远点。", 2.8f, 15f, urgent: false);
                        }
                        st.WarnedInCurrentPass = false;
                    }
                    continue;
                }

                // Player is within 19.5m AND visible to non-combat Mercs!
                if (!st.WarnedInCurrentPass || st.PrevClosestDist > 100f)
                {
                    st.WarningStartPlayerPos = pPos;
                    st.PrevClosestDist = closestDist;
                    st.LastSeenPlayerPos = pPos;
                }

                if (!st.WarnedInCurrentPass && Time.unscaledTime - st.LastWarnToastTime >= 10f)
                {
                    st.WarnedInCurrentPass = true;
                    st.LastWarnToastTime = Time.unscaledTime;
                    NemesisSquadDirector.BroadcastRadioAlert(
                        sq,
                        "【黑曜雇佣兵警告】闲杂人等站住！想搭线做生意请徒步收枪在 5 米外按[F]或[F7]破冰，切勿强闯！",
                        true);
                    NemesisSquadDirector.TrySquadBubble(sq, pPos, "站住！别乱闯，谈生意按F！", 3.6f, 8f, urgent: true);
                }

                // Hold ground & aim suspiciously at player (NEVER walk toward player during standoff!)
                for (int i = 0; i < sq.Members.Count; i++)
                {
                    var m = sq.Members[i];
                    if (m != null && m.IsAlive) m.ShowYellowSuspiciousStandoff(pPos);
                }

                bool distIncreasing = (closestDist - st.PrevClosestDist) > 0.10f;
                st.PrevClosestDist = Mathf.Lerp(st.PrevClosestDist, closestDist, Mathf.Clamp01(dt * 3.5f));
                st.WarningElapsed += dt;

                if (distIncreasing)
                {
                    // Player is cooperating and backing away -> pause linger buildup and let them retreat cleanly
                    if (st.LingerTimer > 0f) st.LingerTimer = Mathf.Max(0f, st.LingerTimer - dt * 0.5f);
                }
                else
                {
                    st.LingerTimer += dt;
                }

                bool peacefulApproach = !player.isDriving && (player.holsterWeapon || player.stealthFlag);
                float graceBonus = peacefulApproach ? 2.4f : 0f;
                bool activelyClosing = closestDist <= (peacefulApproach ? 7.5f : 10.5f) && !distIncreasing && st.WarningElapsed >= (1.8f + graceBonus) &&
                    Vector2.Distance(pPos, st.WarningStartPlayerPos) >= 1.2f &&
                    (Vector2.Distance(pPos, st.LastSeenPlayerPos) > 0.01f || closestDist <= 5.5f);
                bool pointBlankTooLong = closestDist <= (peacefulApproach ? 4.2f : 6.5f) && !distIncreasing && st.WarningElapsed >= (1.2f + graceBonus);
                bool lingeredTooLong = st.LingerTimer >= (6.0f + graceBonus) && !distIncreasing;

                st.LastSeenPlayerPos = pPos;

                if (activelyClosing || pointBlankTooLong || lingeredTooLong)
                {
                    st.HostileToPlayer = true;
                    NemesisSquadDirector.BroadcastRadioAlert(sq, "【黑曜雇佣兵】警告无效，立即清除靠近目标！", true);
                    NemesisSquadDirector.TrySquadBubble(sq, pPos, "敬酒不吃，给我打！", 3.4f, 6f, urgent: true);
                    NemesisSquadDirector.NotifySquadUnderFire(sq, player);
                    NotifyIronOrderToDefendPlayerFromMercs(sq, null, pPos);
                }
            }
        }

        // =========================================================================
        // Iron Order Officer & Obsidian Merc Multi-Faction Trading
        // =========================================================================
        private static void TickIronOrderTrading(float dt, Vector2 pPos)
        {
            _tradeScanTimer -= dt;
            if (_tradeScanTimer > 0f) return;
            _tradeScanTimer = 0.55f;

            var im = InteractManager.instance;
            if (im == null) return;

            bool mercBroken = NemesisFactionTradeSystem.IsMercIceBroken();
            var wantOfficers = new HashSet<IntPtr>();
            for (int s = 0; s < NemesisSquadDirector.ActiveSquads.Count; s++)
            {
                var sq = NemesisSquadDirector.ActiveSquads[s];
                if (sq == null || sq.IsPlayerEscort) continue;
                bool isIron = sq.Faction == NemesisFaction.IronOrder;
                bool isMerc = sq.Faction == NemesisFaction.ObsidianMercs;
                if (!isIron && !isMerc) continue;

                if (isIron)
                {
                    if (WantedStars > 0 || _hostileIronSquadIds.Contains(sq.SquadId)) continue;
                }
                else
                {
                    if (IsMercSquadHostileToPlayer(sq)) continue;
                }

                NemesisHumanUnit officer = null;
                for (int i = 0; i < sq.Members.Count; i++)
                {
                    var m = sq.Members[i];
                    if (m == null || !m.IsAlive || m.Host == null || m.Def == null) continue;
                    // Never allow peaceful trade inside an alarmed citadel yard
                    if (isIron && !string.IsNullOrEmpty(m.SiteId))
                    {
                        var site = NemesisIronCitadel.GetSiteById(m.SiteId);
                        if (site != null && (site.AlarmActive || site.IsWorldPosInsideCompoundYard(pPos)))
                        {
                            officer = null;
                            break;
                        }
                        continue; // Base garrison inside compound shouldn't clutter with trade prompts unless outside
                    }
                    if (m.AlertState == NemesisAlertState.Red_Combat) continue;
                    bool preferredRole = isIron
                        ? (m.Def.Kind == NemesisKind.IronCommando)
                        : (m.Def.Kind == NemesisKind.MercAssaulter);
                    if (officer == null || preferredRole)
                    {
                        officer = m;
                        if (preferredRole) break;
                    }
                }

                if (officer != null && officer.Host != null)
                {
                    float dist = Vector2.Distance((Vector2)officer.Host.transform.position, pPos);
                    if (dist <= 18f)
                    {
                        wantOfficers.Add(officer.Host.Pointer);
                        if (!_registeredOfficers.ContainsKey(officer.Host.Pointer))
                        {
                            RegisterTradeInteract(im, officer);
                        }
                        if (dist <= 7.8f && !officer.HasSaidTradeGreet)
                        {
                            officer.HasSaidTradeGreet = true;
                            string line = isIron
                                ? "平民，需要军需补给或接悬赏按F。"
                                : (mercBroken ? "自己人，挑军火按F。" : "谈生意？收枪按F递暗号！");
                            officer.TryShowStatusBubble(line, 3.4f, 60f, 15f, false);
                        }
                    }
                }
            }

            if (_registeredOfficers.Count > 0)
            {
                var toRemove = new List<IntPtr>();
                foreach (var kv in _registeredOfficers)
                {
                    if (!wantOfficers.Contains(kv.Key) || kv.Value == null || kv.Value.deadFlag)
                    {
                        toRemove.Add(kv.Key);
                    }
                }
                for (int i = 0; i < toRemove.Count; i++)
                {
                    IntPtr ptr = toRemove[i];
                    if (_registeredOfficers.TryGetValue(ptr, out var ch) && ch != null)
                    {
                        try { if (ch.gameObject != null) im.RemoveInteract(ch.gameObject); } catch { }
                    }
                    _registeredOfficers.Remove(ptr);
                }
            }
        }

        internal static void UnregisterTradeInteract(HumanCharacterController ch)
        {
            if (ch == null) return;
            IntPtr ptr = ch.Pointer;
            _registeredOfficers.Remove(ptr);
            _tradeActionCache.Remove(ptr);
            _officerStockCache.Remove(ptr);
            try { if (ch.gameObject != null) InteractManager.instance?.RemoveInteract(ch.gameObject); } catch { }
        }

        private static void ClearAllTradeInteracts()
        {
            var im = InteractManager.instance;
            if (im != null)
            {
                foreach (var kv in _registeredOfficers)
                {
                    if (kv.Value != null && kv.Value.gameObject != null)
                    {
                        try { im.RemoveInteract(kv.Value.gameObject); } catch { }
                    }
                }
            }
            _registeredOfficers.Clear();
        }

        internal static string GetInteractButtonName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey)) return GameConfigs.terrainObjectInteractKey; } catch { }
            try { if (!string.IsNullOrEmpty(GameConfigs.itemInteractKey)) return GameConfigs.itemInteractKey; } catch { }
            return "Interact";
        }

        private static void RegisterTradeInteract(InteractManager im, NemesisHumanUnit unit)
        {
            if (im == null || unit == null || unit.Host == null || unit.Def == null) return;
            var ch = unit.Host;
            var go = ch.gameObject;
            if (go == null) return;

            bool isMerc = unit.Def.Faction == NemesisFaction.ObsidianMercs;
            if (!isMerc) EnsureOfficerTradeInventory(unit);

            IntPtr ptr = ch.Pointer;
            if (!_tradeActionCache.TryGetValue(ptr, out var del) || del == null)
            {
                del = (Action<Il2CppSystem.Object>)(_ => OpenFactionHallTrade(unit));
                _tradeActionCache[ptr] = del;
            }

            try
            {
                if (im.HasInteractData(go)) im.RemoveInteract(go);

                var iod = new InteractObjectData();
                iod.interactObject = go;
                iod.interactType = InteractType.Character;
                bool wideApproach = isMerc && !NemesisFactionTradeSystem.IsMercIceBroken();
                iod.interactRange = wideApproach ? 5.8f : 4.0f;
                iod.maxPlayerInteractRange = wideApproach ? 6.5f : 4.8f;
                iod.mouseInteractRange = wideApproach ? 6.5f : 4.8f;
                iod.inSightInteractFlag = false;
                iod.outOfRangeHint = false;
                iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

                var entry = new InteractData();
                if (isMerc)
                {
                    entry.interactStr = NemesisFactionTradeSystem.IsMercIceBroken()
                        ? "打开黑曜暗影军火交易大厅"
                        : "与黑曜雇佣兵暗中接头 (暗号破冰)";
                }
                else
                {
                    entry.interactStr = "打开钢铁秩序军需交易大厅";
                }
                entry.interactButtonName = GetInteractButtonName();
                entry.holdingTime = 0f;
                entry.interactObjectTemp = go;
                entry.interactAction = del;
                iod.interactDataList.Add(entry);

                im.AddInteractObjectData(iod);
                _registeredOfficers[ptr] = ch;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] RegisterTradeInteract failed: " + ex.Message);
            }
        }

        private static List<ItemData> EnsureOfficerTradeInventory(NemesisHumanUnit unit)
        {
            if (unit == null || unit.Host == null) return null;
            var ch = unit.Host;
            IntPtr ptr = ch.Pointer;
            var im = ItemManager.instance;
            if (im == null) return null;

            if (_officerStockCache.TryGetValue(ptr, out var cachedList) && cachedList != null && cachedList.Count > 0)
            {
                return cachedList;
            }

            var items = new List<ItemData>();
            var specs = new[]
            {
                new LootEntrySpec(102, 1.00f, 30, 45, "xiyue.arsenal.ammo.762x51"),
                new LootEntrySpec(102, 1.00f, 30, 45),
                new LootEntrySpec(101, 0.90f, 25, 40, "xiyue.arsenal.ammo.57x28"),
                new LootEntrySpec(104, 0.90f, 20, 35, "xiyue.arsenal.ammo.545x39"),
                new LootEntrySpec(106, 0.75f, 8, 14),
                new LootEntrySpec(221, 1.00f, 2, 4),
                new LootEntrySpec(220, 1.00f, 3, 6),
                new LootEntrySpec(600, 0.85f, 2, 4),
                new LootEntrySpec(59, 0.90f, 3, 6),
                new LootEntrySpec(35, 0.85f, 2, 5),
                new LootEntrySpec(813, 0.65f, 1, 1, "xiyue.arsenal.part.holo_g33"),
                new LootEntrySpec(807, 0.65f, 1, 1, "xiyue.arsenal.part.supp_socom_rc2"),
                new LootEntrySpec(770, 0.55f, 1, 1, "xiyue.arsenal.mag.m82_10"),
            };

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                if (UnityEngine.Random.value > sp.Probability) continue;
                int id = NemesisCatalog.ResolveLootItemId(sp, im);
                if (id <= 0) continue;
                int cnt = UnityEngine.Random.Range(sp.MinCount, sp.MaxCount + 1);
                var item = NemesisFactionAndGear.CreateFullItem(im, id, cnt);
                if (item != null) items.Add(item);
            }

            try
            {
                if (ch.characterData != null)
                {
                    ch.characterData.currency = Mathf.Max(ch.characterData.currency, 4800f);
                }

                InventoryData shopInv = null;
                if (unit.Agent != null && unit.Agent.npcData != null)
                {
                    var nd = unit.Agent.npcData;
                    if (nd.tradingInventoryData == null)
                    {
                        nd.tradingInventoryData = new InventoryData();
                        nd.tradingInventoryData.inventorySizeX = 8;
                        nd.tradingInventoryData.inventorySizeY = 6;
                    }
                    shopInv = nd.tradingInventoryData;
                }
                else if (ch.characterData != null)
                {
                    if (ch.characterData.inventoryData == null)
                    {
                        ch.characterData.inventoryData = new InventoryData();
                        ch.characterData.inventoryData.inventorySizeX = 8;
                        ch.characterData.inventoryData.inventorySizeY = 6;
                    }
                    shopInv = ch.characterData.inventoryData;
                }

                if (shopInv != null)
                {
                    if (shopInv.inventorySizeX < 8) shopInv.inventorySizeX = 8;
                    if (shopInv.inventorySizeY < 6) shopInv.inventorySizeY = 6;
                    for (int i = 0; i < items.Count; i++)
                    {
                        shopInv.TryAddItem(items[i], false, true);
                    }
                    shopInv.SetOccupyDataDirty();
                }
            }
            catch { }

            _officerStockCache[ptr] = items;
            return items;
        }

        private static void OpenFactionHallTrade(NemesisHumanUnit unit)
        {
            if (unit == null || !unit.IsAlive || unit.Host == null || unit.Def == null) return;
            var fac = unit.Def.Faction;

            if (fac == NemesisFaction.IronOrder)
            {
                if (!IsPlayerFriendlyToIronOrder(unit))
                {
                    NemesisManager.ShowAlertToast("【钢铁秩序】当前处于通缉或警戒状态，军官拒绝直接交易！（你仍可在大厅【战术服务】缴交 1★~3★ 和解金）", true);
                    UnregisterTradeInteract(unit.Host);
                }
                NemesisTradeHallUI.OpenForFaction(NemesisFaction.IronOrder, unit);
                return;
            }

            if (fac == NemesisFaction.ObsidianMercs)
            {
                if (IsMercSquadHostileToPlayer(unit.Squad))
                {
                    NemesisManager.ShowAlertToast("【黑曜雇佣兵】该小队已对你宣布开火交战，拒绝沟通！", true);
                    UnregisterTradeInteract(unit.Host);
                    return;
                }
                NemesisTradeHallUI.OpenForFaction(NemesisFaction.ObsidianMercs, unit);
            }
        }

        internal static void OpenVanillaIronOrderTrade(NemesisHumanUnit unit)
        {
            if (unit == null || !unit.IsAlive || unit.Host == null) return;
            if (!IsPlayerFriendlyToIronOrder(unit))
            {
                NemesisManager.ShowAlertToast("【钢铁秩序】当前处于通缉或警戒状态，军官拒绝进行任何军需交易！", true);
                UnregisterTradeInteract(unit.Host);
                return;
            }

            try
            {
                unit.PausePatrolForTrade(4.0f);
                var stock = EnsureOfficerTradeInventory(unit);
                if (unit.Host.characterData != null)
                {
                    unit.Host.characterData.currency = Mathf.Max(unit.Host.characterData.currency, 4800f);
                }

                // Explicit user interaction callback (NOT background Update polling): initialize PlayerPanel stack if unopened
                if (PlayerPanel._instance == null)
                {
                    try
                    {
                        var pp = PlayerPanel.instance;
                        if (pp != null)
                        {
                            pp.Init();
                        }
                    }
                    catch { }
                }

                _pendingTradeOfficerPtr = unit.Host.Pointer;
                var tp = TradePanel.instance;
                if (tp != null)
                {
                    tp.OpenPanel(unit.Host);
                    PopulateTradePanelIfEmpty(tp, unit.Host, stock);
                    unit.TryShowStatusBubble("看中什么直接拿，价钱公道。", 2.8f, 16f, 10f, false);
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] OpenVanillaIronOrderTrade failed: " + ex.Message);
            }
            finally
            {
                _pendingTradeOfficerPtr = IntPtr.Zero;
            }
        }

        internal static void OnAfterTradePanelOpen(TradePanel tp)
        {
            if (tp == null || tp.npcCharacter == null) return;
            IntPtr npcPtr = tp.npcCharacter.Pointer;
            if (npcPtr == IntPtr.Zero || (npcPtr != _pendingTradeOfficerPtr && !_officerStockCache.ContainsKey(npcPtr)))
                return;

            if (_officerStockCache.TryGetValue(npcPtr, out var stock))
            {
                PopulateTradePanelIfEmpty(tp, tp.npcCharacter, stock);
            }
        }

        private static void PopulateTradePanelIfEmpty(TradePanel tp, HumanCharacterController npc, List<ItemData> stock)
        {
            if (tp == null || stock == null || stock.Count == 0) return;
            try
            {
                var forsale = tp.npcForsaleInventoryData;
                if (forsale != null && (forsale.itemList == null || forsale.itemList.Count == 0))
                {
                    if (forsale.inventorySizeX < 8) forsale.inventorySizeX = 8;
                    if (forsale.inventorySizeY < 6) forsale.inventorySizeY = 6;
                    for (int i = 0; i < stock.Count; i++)
                    {
                        forsale.TryAddItem(stock[i], false, true);
                    }
                    forsale.SetOccupyDataDirty();
                    tp.npcForsaleInventoryPanel?.Refresh();
                    tp.RefreshTransferInfo();
                }
            }
            catch { }
        }

        // =========================================================================
        // Living World Ecology & Progressive Mad Dog Raider Director
        // =========================================================================
        private static float GetRaidStartChance()
        {
            return ZedNemesisPlugin.CfgRaiderRaidStartChance != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgRaiderRaidStartChance.Value, 0.05f, 0.80f)
                : 0.12f;
        }

        private static float GetRaidChanceStep()
        {
            return ZedNemesisPlugin.CfgRaiderRaidChanceStep != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgRaiderRaidChanceStep.Value, 0.02f, 0.35f)
                : 0.10f;
        }

        private static int GetRaidBaseSuppressDays()
        {
            return ZedNemesisPlugin.CfgRaiderBaseSuppressDays != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgRaiderBaseSuppressDays.Value, 1, 30)
                : 5;
        }

        internal static string GetRaidTierDisplayName(int level)
        {
            switch (Mathf.Clamp(level, 1, 5))
            {
                case 1: return "踩点侦察组";
                case 2: return "掠夺突击组";
                case 3: return "破墙悍匪队";
                case 4: return "狂暴抄家连";
                default: return "血战精英团";
            }
        }

        private static string[] GetRaidRolesForLevel(int level)
        {
            switch (Mathf.Clamp(level, 1, 5))
            {
                case 1:
                    return new[] { "raider_marksman", "raider_breacher" };
                case 2:
                    return new[] { "raider_marksman", "raider_breacher", "raider_breacher" };
                case 3:
                    return new[] { "raider_welder", "raider_breacher", "raider_marksman" };
                case 4:
                    return new[] { "raider_welder", "raider_breacher", "raider_breacher", "raider_marksman" };
                default:
                    return new[] { "raider_welder", "raider_welder", "raider_breacher", "raider_breacher", "raider_marksman" };
            }
        }

        private static string SanitizeMapId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') || ch == '_' || ch == '-')
                {
                    sb.Append(ch);
                }
                else
                {
                    sb.Append('_');
                }
            }
            return sb.ToString();
        }

        private static string GetDirectorFilePath(string safeMapId)
        {
            string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory)
                ? ZedNemesisPlugin.ModDirectory
                : ".";
            return Path.Combine(modDir, "world_plans", safeMapId + "_raider_director.json");
        }

        private static void EnsureRaidDirectorStateLoaded(GameController gc)
        {
            string rawMapId = gc?.gameData?.mapData?.mapId;
            if (string.IsNullOrEmpty(rawMapId)) return;
            string safeId = SanitizeMapId(rawMapId);
            if (string.IsNullOrEmpty(safeId) || safeId == _loadedDirectorMapId) return;

            _loadedDirectorMapId = safeId;
            RaidThreatLevel = 1;
            RaidCurrentChance = GetRaidStartChance();
            _raidLastDay = 0;
            _raidConsecutiveMisses = 0;
            RaidBaseSuppressed = false;
            RaidBaseSuppressedUntilDay = 0;
            _suppressedBaseId = string.Empty;

            try
            {
                string path = GetDirectorFilePath(safeId);
                if (!File.Exists(path)) return;

                string json = File.ReadAllText(path, Encoding.UTF8);
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    if (root.TryGetProperty("RaidThreatLevel", out var pLv) && pLv.ValueKind == JsonValueKind.Number)
                        RaidThreatLevel = Mathf.Clamp(pLv.GetInt32(), 1, 5);
                    if (root.TryGetProperty("RaidCurrentChance", out var pCh) && pCh.ValueKind == JsonValueKind.Number)
                        RaidCurrentChance = Mathf.Clamp((float)pCh.GetDouble(), GetRaidStartChance(), 0.95f);
                    if (root.TryGetProperty("RaidLastDay", out var pLd) && pLd.ValueKind == JsonValueKind.Number)
                        _raidLastDay = Mathf.Max(0, pLd.GetInt32());
                    if (root.TryGetProperty("ConsecutiveMisses", out var pCm) && pCm.ValueKind == JsonValueKind.Number)
                        _raidConsecutiveMisses = Mathf.Max(0, pCm.GetInt32());
                    if (root.TryGetProperty("BaseSuppressed", out var pBs) && (pBs.ValueKind == JsonValueKind.True || pBs.ValueKind == JsonValueKind.False))
                        RaidBaseSuppressed = pBs.GetBoolean();
                    if (root.TryGetProperty("BaseSuppressedUntilDay", out var pBu) && pBu.ValueKind == JsonValueKind.Number)
                        RaidBaseSuppressedUntilDay = Mathf.Max(0, pBu.GetInt32());
                    if (root.TryGetProperty("SuppressedBaseId", out var pBi) && pBi.ValueKind == JsonValueKind.String)
                        _suppressedBaseId = pBi.GetString() ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] LoadRaidDirectorState warning: " + ex.Message);
            }
        }

        private static void SaveRaidDirectorState()
        {
            if (string.IsNullOrEmpty(_loadedDirectorMapId)) return;
            try
            {
                string path = GetDirectorFilePath(_loadedDirectorMapId);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true }))
                {
                    w.WriteStartObject();
                    w.WriteNumber("RaidThreatLevel", Mathf.Clamp(RaidThreatLevel, 1, 5));
                    w.WriteNumber("RaidCurrentChance", Math.Round(RaidCurrentChance, 3));
                    w.WriteNumber("RaidLastDay", _raidLastDay);
                    w.WriteNumber("ConsecutiveMisses", _raidConsecutiveMisses);
                    w.WriteBoolean("BaseSuppressed", RaidBaseSuppressed);
                    w.WriteNumber("BaseSuppressedUntilDay", RaidBaseSuppressedUntilDay);
                    w.WriteString("SuppressedBaseId", _suppressedBaseId ?? string.Empty);
                    w.WriteEndObject();
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] SaveRaidDirectorState warning: " + ex.Message);
            }
        }

        internal static bool IsMadDogSuppressedByClearedBase(int currentDay)
        {
            if (!RaidBaseSuppressed) return false;
            if (RaidBaseSuppressedUntilDay > 0 && currentDay >= RaidBaseSuppressedUntilDay)
            {
                NotifyMadDogBaseRespawned(_suppressedBaseId);
                return false;
            }
            return true;
        }

        internal static void NotifyMadDogBaseCleared(string baseId, int currentDay, int suppressDays = -1)
        {
            int days = suppressDays > 0 ? suppressDays : GetRaidBaseSuppressDays();
            RaidBaseSuppressed = true;
            RaidBaseSuppressedUntilDay = Mathf.Max(1, currentDay) + days;
            _suppressedBaseId = baseId ?? string.Empty;
            RaidCurrentChance = GetRaidStartChance();
            _raidConsecutiveMisses = 0;
            SaveRaidDirectorState();
            NemesisManager.ShowAlertToast(
                $"【清剿压制】疯狗据点已肃清！未来 {days} 天内疯狗元气大伤暂停抄家，直到据点重新复活！",
                false);
        }

        internal static void NotifyMadDogBaseRespawned(string baseId)
        {
            if (!RaidBaseSuppressed) return;
            RaidBaseSuppressed = false;
            RaidBaseSuppressedUntilDay = 0;
            _suppressedBaseId = string.Empty;
            RaidCurrentChance = GetRaidStartChance();
            _raidConsecutiveMisses = 0;
            _raiderHomeRaidTimer = 480f;
            SaveRaidDirectorState();
            NemesisManager.ShowAlertToast(
                "【匪帮卷土重来】疯狗掠夺者据点已重新集结复活！基地外围抄家警戒恢复。",
                true);
        }

        internal static void OnPlayerDiedDuringActiveRaid()
        {
            if (!_activeRaidActive || _activeRaidPlayerDied) return;
            _activeRaidPlayerDied = true;
            _activeRaidActive = false;
            _activeRaidMemberPtrs.Clear();
            _activeRaidSquadId = string.Empty;
            RaidCurrentChance = GetRaidStartChance();
            _raidConsecutiveMisses = 0;
            _raiderHomeRaidTimer = 720f;
            SaveRaidDirectorState();

            NemesisManager.ShowAlertToast(
                $"【抄家结算】本次疯狗袭击中你不幸阵亡，疯狗下次袭扰强度将维持在 Lv.{RaidThreatLevel}（{GetRaidTierDisplayName(RaidThreatLevel)}），不会升级。",
                false);
        }

        internal static void AbortActiveRaidForDebugClear()
        {
            _activeRaidActive = false;
            _activeRaidSquadId = string.Empty;
            _activeRaidMemberPtrs.Clear();
            _activeRaidPlayerDied = false;
        }

        private static void TickActiveRaiderRaidOutcome(
            float dt, GameController gc, HumanCharacterController player, Vector2 pPos)
        {
            if (!_activeRaidActive) return;

            int alive = 0;
            float minDist = float.MaxValue;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                bool belongs = _activeRaidMemberPtrs.Contains(hu.Host.Pointer) ||
                               (!string.IsNullOrEmpty(_activeRaidSquadId) && hu.Squad != null && hu.Squad.SquadId == _activeRaidSquadId);
                if (!belongs) continue;

                alive++;
                float d = Vector2.Distance((Vector2)hu.Host.transform.position, pPos);
                if (d < minDist) minDist = d;
            }

            if (alive == 0)
            {
                _activeRaidActive = false;
                _activeRaidMemberPtrs.Clear();
                _activeRaidSquadId = string.Empty;
                _raiderHomeRaidTimer = 720f;

                if (!_activeRaidPlayerDied)
                {
                    int oldLv = RaidThreatLevel;
                    if (RaidThreatLevel < 5)
                    {
                        RaidThreatLevel++;
                        SaveRaidDirectorState();
                        NemesisManager.ShowAlertToast(
                            $"【守家大捷】已全歼疯狗抄家波次！下次来袭威胁将升至 Lv.{RaidThreatLevel}（{GetRaidTierDisplayName(RaidThreatLevel)}）！",
                            false);
                    }
                    else
                    {
                        SaveRaidDirectorState();
                        NemesisManager.ShowAlertToast(
                            $"【铁壁守军】已成功击退疯狗最高阶 Lv.{oldLv}（{GetRaidTierDisplayName(oldLv)}）血战抄家团！",
                            false);
                    }
                }
                return;
            }

            if (Time.time - _activeRaidStartTime >= 480f && minDist > 75f)
            {
                _activeRaidActive = false;
                _activeRaidMemberPtrs.Clear();
                _activeRaidSquadId = string.Empty;
                _raiderHomeRaidTimer = 540f;
                NemesisManager.ShowAlertToast(
                    $"【抄家撤退】疯狗袭击队已脱离交战区，下次威胁维持 Lv.{RaidThreatLevel}。",
                    false);
            }
        }

        internal static string GetRaiderDirectorHudLine(GameController gc)
        {
            if (gc != null) EnsureRaidDirectorStateLoaded(gc);
            int day = NemesisZoneSpawner.GetCurrentSurvivalDay(gc);
            int lv = Mathf.Clamp(RaidThreatLevel, 1, 5);
            string tierName = GetRaidTierDisplayName(lv);

            if (IsMadDogSuppressedByClearedBase(day))
            {
                int leftDays = Mathf.Max(1, RaidBaseSuppressedUntilDay - day);
                return $"疯狗抄家 Lv.{lv}({tierName}) | 据点已被清剿，剩余压制 {leftDays} 天";
            }

            if (_activeRaidActive)
            {
                int alive = 0;
                for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
                {
                    var hu = NemesisHumanUnit.LiveHumans[i];
                    if (hu != null && hu.IsAlive && hu.Host != null &&
                        (_activeRaidMemberPtrs.Contains(hu.Host.Pointer) ||
                         (!string.IsNullOrEmpty(_activeRaidSquadId) && hu.Squad != null && hu.Squad.SquadId == _activeRaidSquadId)))
                    {
                        alive++;
                    }
                }
                return $"疯狗抄家 Lv.{_activeRaidLevel}({GetRaidTierDisplayName(_activeRaidLevel)}) | 交战中 剩余 {alive} 人（守住升阶/阵亡不升）";
            }

            int pct = Mathf.RoundToInt(Mathf.Clamp(RaidCurrentChance, GetRaidStartChance(), 0.95f) * 100f);
            bool raidEnabled = ZedNemesisPlugin.CfgEnableRaiderBaseRaids == null || ZedNemesisPlugin.CfgEnableRaiderBaseRaids.Value;
            if (!raidEnabled)
                return $"疯狗抄家 Lv.{lv}({tierName}) | 已在配置关闭";

            return $"疯狗抄家 Lv.{lv}({tierName}) | 下次概率:{pct}% (已轮空{_raidConsecutiveMisses}次) | 清剿据点压制:{GetRaidBaseSuppressDays()}天";
        }

        private static void TickLivingEcologyAndHomeRaids(
            float dt, GameController gc, HumanCharacterController player, Vector2 pPos, NemesisManager mgr)
        {
            EnsureRaidDirectorStateLoaded(gc);
            int day = NemesisZoneSpawner.GetCurrentSurvivalDay(gc);
            int danger = NemesisZoneSpawner.ClassifyZoneDanger(gc, pPos, out ChunkType ct);

            // 1. Peaceful Urban / Industrial Iron Order Zombie-Sweeper Patrols & Neutral Merc Patrols
            bool ecoEnabled = ZedNemesisPlugin.CfgEnableLivingFactionEcology == null || ZedNemesisPlugin.CfgEnableLivingFactionEcology.Value;
            if (ecoEnabled && danger >= 0)
            {
                _cityEcologyTimer -= dt;
                if (_cityEcologyTimer <= 0f)
                {
                    _cityEcologyTimer = 215f;
                    int liveTotal = NemesisUnitController.LiveUnits.Count + NemesisHumanUnit.LiveHumans.Count;
                    if (liveTotal < 12)
                    {
                        bool isUrbanOrIndustrial = (danger >= 1) || IsUrbanOrRoadChunk(ct);
                        int nearbyPeacefulIron = CountLiveFactionNear(NemesisFaction.IronOrder, pPos, 75f);
                        if (isUrbanOrIndustrial && nearbyPeacefulIron == 0 && WantedStars == 0)
                        {
                            TriggerCityIronOrderPatrol(gc, player, mgr, silentWhenMissing: true);
                        }
                        else if (day >= 3 && UnityEngine.Random.value < 0.45f && CountLiveFactionNear(NemesisFaction.ObsidianMercs, pPos, 85f) == 0)
                        {
                            Vector2 sp = FindSafePerimeterOutsidePlayerBase(gc, pPos, 30f, 40f, out bool found);
                            if (found)
                            {
                                int n = mgr.SpawnFactionSquadAtWorldPos(NemesisFaction.ObsidianMercs, 1, sp);
                                if (n > 0)
                                {
                                    NemesisManager.ShowAlertToast("【荒野动态】前方出现一支黑曜雇佣兵巡逻组，保持安全距离勿靠近！", false);
                                }
                            }
                        }
                    }
                }
            }

            // 2. Mad Dog Raider Progressive Player-Home Perimeter Assault
            bool raidEnabled = ZedNemesisPlugin.CfgEnableRaiderBaseRaids == null || ZedNemesisPlugin.CfgEnableRaiderBaseRaids.Value;
            int minRaidDay = ZedNemesisPlugin.CfgMinRaiderRaidDay != null ? Mathf.Clamp(ZedNemesisPlugin.CfgMinRaiderRaidDay.Value, 1, 60) : 6;
            if (!raidEnabled || day < minRaidDay || _activeRaidActive) return;
            if (IsMadDogSuppressedByClearedBase(day)) return;

            _raiderHomeRaidTimer -= dt;
            if (_raiderHomeRaidTimer > 0f) return;

            // Never raid more than once on the same survival day
            if (day <= _raidLastDay)
            {
                _raiderHomeRaidTimer = 240f;
                return;
            }

            // Only roll the progressive dice while the player is actually near their base
            if (!TryResolvePlayerHomeCenter(gc, pPos, out Vector2 homeCenter) || Vector2.Distance(pPos, homeCenter) > 52f)
            {
                _raiderHomeRaidTimer = 180f;
                return;
            }

            int liveTotalRaid = NemesisUnitController.LiveUnits.Count + NemesisHumanUnit.LiveHumans.Count;
            if (liveTotalRaid >= 12)
            {
                _raiderHomeRaidTimer = 180f;
                return;
            }

            float chance = Mathf.Clamp(RaidCurrentChance, GetRaidStartChance(), 0.95f);
            if (UnityEngine.Random.value < chance)
            {
                bool spawned = TriggerMadDogHomeRaid(gc, player, mgr, forceForTest: false);
                if (!spawned)
                {
                    _raiderHomeRaidTimer = 180f;
                }
            }
            else
            {
                _raidConsecutiveMisses++;
                RaidCurrentChance = Mathf.Min(0.95f, chance + GetRaidChanceStep());
                _raiderHomeRaidTimer = 480f;
                SaveRaidDirectorState();
            }
        }

        private static bool IsUrbanOrRoadChunk(ChunkType ct)
        {
            switch (ct)
            {
                case ChunkType.Town:
                case ChunkType.Hospital:
                case ChunkType.SuperMarket:
                case ChunkType.GunShop:
                case ChunkType.GasStation:
                case ChunkType.TrainStation:
                case ChunkType.Mall:
                case ChunkType.Stadium:
                case ChunkType.CargoTransferStation:
                case ChunkType.Dock:
                case ChunkType.Port:
                    return true;
                default:
                    return false;
            }
        }

        private static int CountLiveFactionNear(NemesisFaction faction, Vector2 pos, float radius)
        {
            int count = 0;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null || hu.Def == null) continue;
                if (hu.Def.Faction == faction && Vector2.Distance((Vector2)hu.Host.transform.position, pos) <= radius)
                    count++;
            }
            return count;
        }

        internal static void TriggerCityIronOrderPatrol(
            GameController gc, HumanCharacterController player, NemesisManager mgr, bool silentWhenMissing = false)
        {
            if (gc == null || player == null || mgr == null) return;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            Vector2 sp = FindSafePerimeterOutsidePlayerBase(gc, pPos, 24f, 34f, out bool found);
            if (!found)
            {
                if (!silentWhenMissing)
                    NemesisManager.ShowAlertToast("【钢铁秩序】当前附近无安全落点刷新巡逻队。", false);
                return;
            }

            string[] roles = WantedStars > 0
                ? new[] { "iron_commando", "iron_shield_trooper", "iron_sniper" }
                : new[] { "iron_commando", "iron_shield_trooper", "iron_emp_eng" };
            int n = mgr.SpawnCustomRoleSquadAtWorldPos(
                NemesisFaction.IronOrder, roles, sp, out var squad, alertTarget: WantedStars > 0 ? player : null);
            if (n > 0)
            {
                if (WantedStars == 0)
                {
                    if (squad != null) _hostileIronSquadIds.Remove(squad.SquadId);
                    for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
                    {
                        var hu = NemesisHumanUnit.LiveHumans[i];
                        if (hu != null && hu.Squad == squad) hu.CalmDownIronOrderTowardPlayer(player);
                    }
                    NemesisManager.ShowAlertToast(
                        "【城市清扫队】钢铁秩序巡逻小队抵达街区正在清剿丧尸（中立，靠近军官按交互键可交易军需）！",
                        false);
                }
                else
                {
                    if (squad != null) _hostileIronSquadIds.Add(squad.SquadId);
                    NemesisManager.ShowAlertToast($"【铁幕搜捕队 {WantedStars}★】钢铁秩序武装小队发现通缉犯并展开追击！", true);
                }
            }
        }

        internal static bool TriggerMadDogHomeRaid(
            GameController gc, HumanCharacterController player, NemesisManager mgr, bool forceForTest)
        {
            if (gc == null || player == null || mgr == null) return false;
            EnsureRaidDirectorStateLoaded(gc);

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            Vector2 homeCenter = pPos;
            bool hasHome = TryResolvePlayerHomeCenter(gc, pPos, out Vector2 resolvedHome);
            if (hasHome) homeCenter = resolvedHome;

            Vector2 sp = FindSafePerimeterOutsidePlayerBase(gc, homeCenter, forceForTest ? 24f : 31f, forceForTest ? 33f : 43f, out bool found);
            if (!found)
            {
                if (forceForTest)
                    NemesisManager.ShowAlertToast("【疯狗袭击】未能找到基地围墙外的安全落脚点（可能全被建筑或安全区占满）。", false);
                return false;
            }

            int lv = Mathf.Clamp(RaidThreatLevel, 1, 5);
            string[] raidRoles = GetRaidRolesForLevel(lv);
            int n = mgr.SpawnCustomRoleSquadAtWorldPos(
                NemesisFaction.MadDogRaiders, raidRoles, sp, out var squad, alertTarget: player);
            if (n > 0)
            {
                _activeRaidActive = true;
                _activeRaidSquadId = squad != null ? squad.SquadId : string.Empty;
                _activeRaidMemberPtrs.Clear();
                if (squad != null)
                {
                    for (int i = 0; i < squad.Members.Count; i++)
                    {
                        var m = squad.Members[i];
                        if (m != null && m.Host != null) _activeRaidMemberPtrs.Add(m.Host.Pointer);
                    }
                }
                _activeRaidLevel = lv;
                _activeRaidPlayerDied = false;
                _activeRaidStartTime = Time.time;

                RaidCurrentChance = GetRaidStartChance();
                _raidConsecutiveMisses = 0;
                if (!forceForTest)
                {
                    _raidLastDay = NemesisZoneSpawner.GetCurrentSurvivalDay(gc);
                }
                _raiderHomeRaidTimer = 720f;
                SaveRaidDirectorState();

                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pPos, 0.55f);
                NemesisManager.ShowAlertToast(
                    $"【疯狗抄家预警 Lv.{lv}·{GetRaidTierDisplayName(lv)}】{n} 名疯狗掠夺者已集结进攻你家外围！守住将升阶，阵亡不升阶！",
                    true);
                NemesisSquadDirector.TrySquadBubble(squad, pPos, "抢光这儿！一个不留！", 3.6f, 10f, urgent: true);
                return true;
            }
            return false;
        }

        private static bool TryResolvePlayerHomeCenter(GameController gc, Vector2 pPos, out Vector2 center)
        {
            center = Vector2.zero;
            try
            {
                var gd = gc != null ? gc.gameData : null;
                if (gd != null && gd.worldRespawnValid)
                {
                    int curIsland = NemesisZoneSpawner.IsSecondIsland(gc) ? 1 : 0;
                    if (gd.worldRespawnIsland == curIsland)
                    {
                        center = new Vector2(gd.worldRespawnX, gd.worldRespawnY);
                        return true;
                    }
                }
            }
            catch { }

            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                if (all != null)
                {
                    Vector2 sum = Vector2.zero;
                    int cnt = 0;
                    for (int i = 0; i < all.Length; i++)
                    {
                        var to = all[i];
                        if (to == null || to.objectData == null || !to.objectData.isPlayerBuilt) continue;
                        Vector2 pos = to.transform.position;
                        if (Vector2.Distance(pos, pPos) <= 55f)
                        {
                            sum += pos;
                            cnt++;
                        }
                    }
                    if (cnt >= 3)
                    {
                        center = sum / cnt;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static Vector2 FindSafeSpawnPosNearPlayerPublic(
            GameController gc, Vector2 center, float minR, float maxR, out bool found)
        {
            return FindSafePerimeterOutsidePlayerBase(gc, center, minR, maxR, out found);
        }

        private static Vector2 FindSafePerimeterOutsidePlayerBase(
            GameController gc, Vector2 center, float minR, float maxR, out bool found)
        {
            found = false;
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TerrainObject> allTo = null;
            try { allTo = UnityEngine.Object.FindObjectsOfType<TerrainObject>(); } catch { }

            for (int attempt = 0; attempt < 18; attempt++)
            {
                float ang = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float r = UnityEngine.Random.Range(minR, maxR);
                Vector2 cand = center + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r);

                // Check chunk validity (allow Field/Town/Suburb/Road, reject Ocean/CargoShip/TradingCamp)
                var mc = MapController.instance;
                if (mc != null)
                {
                    try
                    {
                        var coord = mc.GetChunkCoordinateByPosition(cand);
                        var chunk = mc.GetChunkByCoordinate(coord);
                        if (chunk == null || chunk.chunkData == null) continue;
                        ChunkType ct = chunk.chunkData.chunkType;
                        if (ct == ChunkType.Ocean || ct == ChunkType.TradingCamp ||
                            ct == ChunkType.CargoShip_Front || ct == ChunkType.CargoShip_Middle || ct == ChunkType.CargoShip_Back)
                        {
                            continue;
                        }
                    }
                    catch { continue; }
                }

                // Strictly reject spots inside/near any player-built structures or walls (7.5m buffer!)
                bool nearPlayerBuild = false;
                if (allTo != null)
                {
                    for (int i = 0; i < allTo.Length; i++)
                    {
                        var to = allTo[i];
                        if (to == null || to.objectData == null || !to.objectData.isPlayerBuilt) continue;
                        if (Vector2.Distance((Vector2)to.transform.position, cand) <= 7.8f)
                        {
                            nearPlayerBuild = true;
                            break;
                        }
                    }
                }
                if (nearPlayerBuild) continue;

                found = true;
                return cand;
            }

            return Vector2.zero;
        }

        // =========================================================================
        // GTA-Style Top-Center Iron Order Wanted HUD (Zero GUI.DrawTexture / new RectOffset / Emoji)
        // =========================================================================
        private static void EnsureHudStyles(Font font)
        {
            if (_hudStylesReady) return;
            _texHudBg = MakeTex(new Color(0.08f, 0.085f, 0.105f, 0.94f));
            _texHudAccent = MakeTex(new Color(0.86f, 0.24f, 0.20f, 1f));
            _texStarActive = MakeTex(new Color(0.92f, 0.22f, 0.18f, 1f));
            _texStarCoolFlash = MakeTex(new Color(0.24f, 0.56f, 0.96f, 1f));
            _texStarDim = MakeTex(new Color(0.18f, 0.19f, 0.22f, 1f));
            _texStarLocked = MakeTex(new Color(0.11f, 0.12f, 0.14f, 0.88f));
            _texBarTrack = MakeTex(new Color(0.15f, 0.16f, 0.19f, 1f));
            _texBarFill = MakeTex(new Color(0.95f, 0.68f, 0.22f, 1f));

            _styleBoxBg = MakeBoxStyle(_texHudBg);
            _styleAccent = MakeBoxStyle(_texHudAccent);
            _styleBarTrack = MakeBoxStyle(_texBarTrack);
            _styleBarFill = MakeBoxStyle(_texBarFill);

            _styleStarOn = MakeStarStyle(_texStarActive, new Color(1.0f, 0.92f, 0.55f, 1f), font);
            _styleStarCool = MakeStarStyle(_texStarCoolFlash, Color.white, font);
            _styleStarOff = MakeStarStyle(_texStarDim, new Color(0.42f, 0.44f, 0.48f, 1f), font);
            _styleStarLocked = MakeStarStyle(_texStarLocked, new Color(0.28f, 0.30f, 0.34f, 0.85f), font);

            _styleHudTitle = new GUIStyle(GUI.skin.label);
            if (font != null) _styleHudTitle.font = font;
            _styleHudTitle.fontSize = 11;
            _styleHudTitle.alignment = TextAnchor.MiddleLeft;
            _styleHudTitle.normal.textColor = new Color(0.98f, 0.84f, 0.42f, 1f);

            _styleHudSub = new GUIStyle(GUI.skin.label);
            if (font != null) _styleHudSub.font = font;
            _styleHudSub.fontSize = 10;
            _styleHudSub.alignment = TextAnchor.MiddleRight;
            _styleHudSub.normal.textColor = new Color(0.82f, 0.88f, 0.94f, 1f);

            _hudStylesReady = true;
        }

        private static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            var cols = new Color[64];
            for (int i = 0; i < 64; i++) cols[i] = c;
            t.SetPixels((Il2CppStructArray<Color>)cols);
            t.Apply(false, false);
            return t;
        }

        private static GUIStyle MakeBoxStyle(Texture2D bg)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = bg;
            return s;
        }

        private static GUIStyle MakeStarStyle(Texture2D bg, Color fg, Font font)
        {
            var s = new GUIStyle(GUI.skin.box);
            if (font != null) s.font = font;
            s.fontSize = 13;
            s.alignment = TextAnchor.MiddleCenter;
            s.normal.background = bg;
            s.normal.textColor = fg;
            return s;
        }

        private static void ResolveWantedHudRect(out float x, out float y, out float w, out float h)
        {
            w = 264f;
            h = 46f;
            x = Screen.width - w - 18f;
            y = 18f;

            try
            {
                var mp = MinimapPanel.instance;
                if (mp != null && MinimapPanel.HudVisible && mp.visualVisible && mp.expanded &&
                    mp.windowRoot != null && mp.windowRoot.activeInHierarchy)
                {
                    RectTransform rt = mp.windowRoot.GetComponent<RectTransform>() ?? mp.visualRoot;
                    if (rt != null)
                    {
                        rt.GetWorldCorners(_minimapCorners);
                        Canvas rootCanvas = rt.GetComponentInParent<Canvas>();
                        Camera cam = null;
                        if (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                        {
                            cam = rootCanvas.worldCamera;
                        }

                        float minX = float.MaxValue, maxX = float.MinValue;
                        float minY = float.MaxValue, maxY = float.MinValue;
                        for (int i = 0; i < 4; i++)
                        {
                            Vector2 sp = cam != null
                                ? RectTransformUtility.WorldToScreenPoint(cam, _minimapCorners[i])
                                : (Vector2)_minimapCorners[i];
                            if (sp.x < minX) minX = sp.x;
                            if (sp.x > maxX) maxX = sp.x;
                            if (sp.y < minY) minY = sp.y;
                            if (sp.y > maxY) maxY = sp.y;
                        }

                        if (maxX - minX >= 80f && maxY - minY >= 80f)
                        {
                            w = Mathf.Clamp(maxX - minX, 240f, 300f);
                            x = Mathf.Clamp(maxX - w, 12f, Screen.width - w - 12f);
                            float minimapBottomGuiY = Screen.height - minY;
                            y = Mathf.Clamp(minimapBottomGuiY + 8f, 16f, Screen.height - h - 16f);
                        }
                    }
                }
            }
            catch { }
        }

        internal static void DrawWantedHud(Font font)
        {
            if (WantedStars <= 0 || !IsIronOrderEnabled) return;
            EnsureHudStyles(font);

            ResolveWantedHudRect(out float x, out float y, out float w, out float h);

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            Vector2 pPos = (player != null && !player.deadFlag)
                ? ((player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position)
                : Vector2.zero;
            int capStars = GetCurrentWantedStarCap(gc, pPos, out _, out string capTag);
            int effectiveCap = Mathf.Max(capStars, WantedStars);

            GUI.Box(new Rect(x, y, w, h), "", _styleBoxBg);
            GUI.Box(new Rect(x, y, 4f, h), "", _styleAccent);

            string statusTxt;
            if (IsCoolingDown)
            {
                statusTxt = $"消星 {Mathf.Max(0f, WantedDecayDuration - WantedDecayTimer):F0}s";
            }
            else if (WantedStars >= 5)
            {
                statusTxt = "总司令BOSS战!";
            }
            else if (WantedStars >= capStars && capStars < MAX_WANTED_STARS)
            {
                statusTxt = capTag;
            }
            else
            {
                statusTxt = "铁幕追缉中!";
            }

            GUI.Box(new Rect(x + 10f, y + 3f, 134f, 16f), $"钢铁秩序通缉 {WantedStars}星", _styleHudTitle);
            GUI.Box(new Rect(x + 140f, y + 3f, w - 150f, 16f), statusTxt, _styleHudSub);

            // Flash active stars blue/red alternately while cooling down; render stars beyond regional cap as locked
            bool flashPhase = IsCoolingDown && (((int)(Time.unscaledTime * 4.5f) & 1) == 1);
            float starW = 24f;
            float starGap = 5f;
            float sxStart = x + 10f;
            for (int s = 1; s <= MAX_WANTED_STARS; s++)
            {
                bool active = s <= WantedStars;
                bool locked = s > effectiveCap;
                GUIStyle st = active
                    ? (flashPhase ? _styleStarCool : _styleStarOn)
                    : (locked ? _styleStarLocked : _styleStarOff);
                string sym = active ? "★" : (locked ? "·" : "☆");
                GUI.Box(new Rect(sxStart + (s - 1) * (starW + starGap), y + 21f, starW, 18f), sym, st);
            }

            // Thin decay / wanted heat bar on right of stars
            float barX = sxStart + MAX_WANTED_STARS * (starW + starGap) + 6f;
            float barW = w - (barX - x) - 10f;
            GUI.Box(new Rect(barX, y + 27f, barW, 5f), "", _styleBarTrack);
            float fillRatio = IsCoolingDown ? GetWantedDecayProgress01() : 1.0f;
            if (fillRatio > 0.01f)
            {
                GUI.Box(new Rect(barX, y + 27f, barW * fillRatio, 5f), "", IsCoolingDown ? _styleBarFill : _styleAccent);
            }
        }
    }
}
