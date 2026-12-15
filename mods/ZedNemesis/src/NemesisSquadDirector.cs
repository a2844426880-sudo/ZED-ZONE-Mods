using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedNemesis
{
    internal sealed class NemesisSquadInstance
    {
        public readonly string SquadId;
        public readonly NemesisFaction Faction;
        public readonly int CampId;
        public readonly List<NemesisHumanUnit> Members = new List<NemesisHumanUnit>(6);
        public Vector2 AnchorPos;
        public SByte ZLevel;
        public BasicCharacterController SharedTarget;
        public Vector2 LastKnownTargetPos;
        public float TargetMemoryLeft;
        public float TacticalRefreshTimer;
        public float LastBubbleAt = -99f;
        public float NextBubbleAllowedTime;
        public bool IsPlayerEscort;
        public float EscortExpireTime;
        public string EscortLabel;

        public NemesisSquadInstance(NemesisFaction faction, Vector2 anchorPos, SByte zLevel)
        {
            SquadId = "SQ_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Faction = faction;
            CampId = NemesisCatalog.GetCampId(faction);
            AnchorPos = anchorPos;
            ZLevel = zLevel;
            TacticalRefreshTimer = 0.25f;
        }

        public int AliveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Members.Count; i++)
                {
                    var m = Members[i];
                    if (m != null && m.IsAlive) count++;
                }
                return count;
            }
        }
    }

    internal static class NemesisSquadDirector
    {
        internal static readonly List<NemesisSquadInstance> ActiveSquads = new List<NemesisSquadInstance>(16);
        private static readonly List<BasicCharacterController> _threatPruneScratch = new List<BasicCharacterController>(16);
        private static float _radioCooldown;

        internal static NemesisSquadInstance CreateSquad(NemesisFaction faction, Vector2 anchorPos, SByte zLevel)
        {
            var sq = new NemesisSquadInstance(faction, anchorPos, zLevel);
            ActiveSquads.Add(sq);
            return sq;
        }

        internal static void RegisterMember(NemesisSquadInstance squad, NemesisHumanUnit unit)
        {
            if (squad == null || unit == null) return;
            if (!squad.Members.Contains(unit))
            {
                squad.Members.Add(unit);
            }
        }

        internal static void ClearAll()
        {
            ActiveSquads.Clear();
            _radioCooldown = 0f;
        }

        internal static void BroadcastRadioAlert(NemesisSquadInstance squad, string line, bool danger = true)
        {
            if (squad == null || string.IsNullOrEmpty(line)) return;
            if (_radioCooldown > 0f) return;

            var player = GameController.instance?.playerCharacter;
            if (player == null || player.deadFlag) return;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            if (Vector2.Distance(pPos, squad.AnchorPos) > 52f) return;

            _radioCooldown = 8.5f;
            NemesisManager.ShowAlertToast(line, danger);
        }

        internal static bool TrySquadBubble(
            NemesisSquadInstance squad,
            Vector2 focusPos,
            string line,
            float duration = 3.2f,
            float squadCooldown = 8.0f,
            bool urgent = false)
        {
            if (squad == null || string.IsNullOrEmpty(line)) return false;

            NemesisHumanUnit speaker = null;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < squad.Members.Count; i++)
            {
                var m = squad.Members[i];
                if (m == null || !m.IsAlive || m.Host == null) continue;
                float d2 = ((Vector2)m.Host.transform.position - focusPos).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    speaker = m;
                }
            }
            if (speaker == null) return false;
            return speaker.TryShowStatusBubble(line, duration, unitCooldown: 12f, squadCooldown: squadCooldown, urgent: urgent);
        }

        internal static void NotifySquadUnderFire(NemesisSquadInstance squad, BasicCharacterController attacker)
        {
            if (squad == null || attacker == null || attacker.deadFlag) return;
            NemesisHumanUnit sample = null;
            for (int i = 0; i < squad.Members.Count; i++)
            {
                if (squad.Members[i] != null && squad.Members[i].IsAlive)
                {
                    sample = squad.Members[i];
                    break;
                }
            }
            if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(squad.CampId, attacker, sample)) return;

            squad.SharedTarget = attacker;
            squad.LastKnownTargetPos = attacker.transform.position;
            squad.TargetMemoryLeft = 18.0f;

            for (int i = 0; i < squad.Members.Count; i++)
            {
                var m = squad.Members[i];
                if (m == null || !m.IsAlive) continue;
                m.AlertTarget(attacker);
            }
        }

        internal static void PruneFriendlyThreats(GOAPAgent agent, int campId)
        {
            if (agent == null) return;
            try
            {
                NemesisHumanUnit unit = null;
                if (agent.humanCharacter != null) NemesisHumanUnit.TryGet(agent.humanCharacter, out unit);

                if (agent.mostThreateningCharacter != null &&
                    (agent.mostThreateningCharacter.deadFlag ||
                     !NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, agent.mostThreateningCharacter, unit)))
                {
                    agent.mostThreateningCharacter = null;
                }

                var dic = agent.threatDataDic;
                if (dic == null || dic.Count == 0) return;
                _threatPruneScratch.Clear();
                foreach (var kv in dic)
                {
                    var key = kv.Key;
                    if (key == null || key.deadFlag ||
                        !NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, key, unit))
                    {
                        _threatPruneScratch.Add(key);
                    }
                }
                for (int i = 0; i < _threatPruneScratch.Count; i++)
                {
                    var rm = _threatPruneScratch[i];
                    if (rm != null) dic.Remove(rm);
                }
                _threatPruneScratch.Clear();
            }
            catch { }
        }

        internal static BasicCharacterController FindClosestHostileForCamp(
            int campId,
            Vector2 origin,
            int standVz,
            float maxRange,
            BasicCharacterController self,
            bool preferHighValueTargets,
            NemesisHumanUnit callerUnit = null,
            bool requireLineOfSight = false)
        {
            var gc = GameController.instance;
            if (gc == null) return null;

            BasicCharacterController bestHigh = null;
            float bestHighD2 = maxRange * maxRange;
            BasicCharacterController bestAny = null;
            float bestAnyD2 = maxRange * maxRange;

            var player = gc.playerCharacter;
            if (player != null && !player.deadFlag && (self == null || player.Pointer != self.Pointer))
            {
                if (Mathf.Abs(player.standVz - standVz) <= 1 &&
                    NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, player, callerUnit))
                {
                    Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                        ? (Vector2)player.drivingVehicle.transform.position
                        : (Vector2)player.transform.position;
                    float d2 = (pPos - origin).sqrMagnitude;
                    if (d2 < bestHighD2 && (!requireLineOfSight || NemesisCombatEffects.HasLineOfSight(origin, pPos)))
                    {
                        bestHighD2 = d2;
                        bestHigh = player;
                    }
                }
            }

            // Rival human elite soldiers
            var humans = NemesisHumanUnit.LiveHumans;
            for (int i = 0; i < humans.Count; i++)
            {
                var hu = humans[i];
                if (hu == null || !hu.IsAlive || hu.Host == null) continue;
                if (self != null && hu.Host.Pointer == self.Pointer) continue;
                if (Mathf.Abs(hu.Host.standVz - standVz) > 1) continue;
                if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, hu.Host, callerUnit)) continue;

                Vector2 hPos = hu.Host.transform.position;
                float d2 = (hPos - origin).sqrMagnitude;
                if (d2 < bestHighD2 && (!requireLineOfSight || NemesisCombatEffects.HasLineOfSight(origin, hPos)))
                {
                    bestHighD2 = d2;
                    bestHigh = hu.Host;
                }
            }

            // Rival biotech mutants
            if (campId != NemesisCatalog.CampBiotech)
            {
                var mutants = NemesisUnitController.LiveUnits;
                for (int i = 0; i < mutants.Count; i++)
                {
                    var mu = mutants[i];
                    if (mu == null) continue;
                    var mHost = mu.GetHost();
                    if (mHost == null || mHost.deadFlag) continue;
                    if (self != null && mHost.Pointer == self.Pointer) continue;
                    if (Mathf.Abs(mHost.standVz - standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, mHost, callerUnit)) continue;

                    Vector2 mPos = mHost.transform.position;
                    float d2 = (mPos - origin).sqrMagnitude;
                    if (d2 < bestHighD2 && (!requireLineOfSight || NemesisCombatEffects.HasLineOfSight(origin, mPos)))
                    {
                        bestHighD2 = d2;
                        bestHigh = mHost;
                    }
                }
            }

            if (preferHighValueTargets && bestHigh != null)
            {
                return bestHigh;
            }

            // Fallback scan all world characters (vanilla zombies, vanilla survivors, bandits, etc.)
            var chars = gc.characterList;
            if (chars != null)
            {
                for (int i = 0; i < chars.Count; i++)
                {
                    var ch = chars[i];
                    if (ch == null || ch.deadFlag) continue;
                    if (self != null && ch.Pointer == self.Pointer) continue;
                    if (Mathf.Abs(ch.standVz - standVz) > 1) continue;
                    if (!NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(campId, ch, callerUnit)) continue;

                    Vector2 cPos = ch.transform.position;
                    float d2 = (cPos - origin).sqrMagnitude;
                    if (d2 < bestAnyD2 && (!requireLineOfSight || NemesisCombatEffects.HasLineOfSight(origin, cPos)))
                    {
                        bestAnyD2 = d2;
                        bestAny = ch;
                    }
                }
            }

            if (bestHigh != null && (bestAny == null || bestHighD2 <= bestAnyD2 * 1.45f))
            {
                return bestHigh;
            }
            return bestAny != null ? bestAny : bestHigh;
        }

        internal static Vector2 ComputeTacticalDesiredPosition(
            NemesisSquadInstance squad,
            NemesisHumanUnit unit,
            Vector2 myPos,
            Vector2 targetPos,
            float targetDist)
        {
            if (unit == null || unit.Def == null) return myPos;

            Vector2 toMe = myPos - targetPos;
            Vector2 dirOut = toMe.sqrMagnitude > 1e-4f ? toMe.normalized : Vector2.right;
            Vector2 tangent = new Vector2(-dirOut.y, dirOut.x);

            int slotIdx = 0;
            if (squad != null)
            {
                for (int i = 0; i < squad.Members.Count; i++)
                {
                    if (squad.Members[i] == unit) { slotIdx = i; break; }
                }
            }
            float lateralSign = (slotIdx % 2 == 0) ? 1f : -1f;
            float angleDeg = 0f;
            float desiredDist = Mathf.Clamp(targetDist, unit.Def.PreferredMinRange, unit.Def.PreferredMaxRange);

            switch (unit.Def.TacticalSlot)
            {
                case SquadTacticalSlot.OverwatchSniper:
                    desiredDist = targetDist < 12f ? 19.5f : Mathf.Clamp(targetDist, 15.5f, 23.0f);
                    angleDeg = lateralSign * 18f;
                    break;

                case SquadTacticalSlot.TechSupport:
                    desiredDist = Mathf.Clamp(unit.Def.PreferredMinRange + 2.5f, 10.5f, 16.0f);
                    angleDeg = lateralSign * 28f;
                    break;

                case SquadTacticalSlot.HeavySuppressor:
                    desiredDist = Mathf.Clamp(targetDist, 7.5f, 12.5f);
                    angleDeg = -lateralSign * 22f;
                    break;

                case SquadTacticalSlot.VanguardRusher:
                    desiredDist = unit.Def.PreferredMinRange;
                    angleDeg = lateralSign * 36f;
                    break;

                case SquadTacticalSlot.FieldMedic:
                    // Move toward injured squadmate first when needed
                    if (squad != null)
                    {
                        NemesisHumanUnit hurt = null;
                        float worstRatio = 0.68f;
                        for (int i = 0; i < squad.Members.Count; i++)
                        {
                            var m = squad.Members[i];
                            if (m == null || m == unit || !m.IsAlive || m.Host == null) continue;
                            float ratio = m.Host.maxHP > 1f ? (m.Host.hp / m.Host.maxHP) : 1f;
                            if (ratio < worstRatio && Vector2.Distance(myPos, (Vector2)m.Host.transform.position) <= 22f)
                            {
                                worstRatio = ratio;
                                hurt = m;
                            }
                        }
                        if (hurt != null)
                        {
                            Vector2 allyPos = hurt.Host.transform.position;
                            Vector2 awayFromTarget = (allyPos - targetPos).sqrMagnitude > 1e-4f
                                ? (allyPos - targetPos).normalized
                                : -dirOut;
                            return allyPos + awayFromTarget * 2.2f;
                        }
                    }
                    desiredDist = 13.5f;
                    angleDeg = lateralSign * 15f;
                    break;

                case SquadTacticalSlot.ShieldVanguard:
                    desiredDist = Mathf.Clamp(targetDist, 5.8f, 9.2f);
                    angleDeg = lateralSign * 10f;
                    break;

                case SquadTacticalSlot.BossCommander:
                {
                    desiredDist = targetDist < 10.5f ? 17.5f : Mathf.Clamp(targetDist, 13.5f, 22.0f);
                    int phaseSlot = ((int)(Time.time / 6.5f) + slotIdx) & 3;
                    float[] flankAngles = { 52f, -52f, 104f, -104f };
                    angleDeg = flankAngles[phaseSlot] * lateralSign;
                    break;
                }

                case SquadTacticalSlot.LeaderFlanker:
                default:
                    desiredDist = Mathf.Clamp(targetDist, unit.Def.PreferredMinRange, unit.Def.PreferredMaxRange);
                    angleDeg = lateralSign * 44f;
                    break;
            }

            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 rotated = new Vector2(
                dirOut.x * Mathf.Cos(rad) - dirOut.y * Mathf.Sin(rad),
                dirOut.x * Mathf.Sin(rad) + dirOut.y * Mathf.Cos(rad));
            Vector2 desired = targetPos + rotated * desiredDist + tangent * (lateralSign * 1.4f);

            // Seek real base sandbag/corner cover if unit is garrisoned in a citadel (BossCommander fights in wide mobile guerrilla loops)
            if (!string.IsNullOrEmpty(unit.SiteId) &&
                unit.Def.TacticalSlot != SquadTacticalSlot.ShieldVanguard &&
                unit.Def.TacticalSlot != SquadTacticalSlot.VanguardRusher &&
                unit.Def.TacticalSlot != SquadTacticalSlot.BossCommander &&
                NemesisIronCitadel.FindBestCoverNear(unit.SiteId, myPos, targetPos, 15f, out Vector2 coverPos))
            {
                desired = Vector2.Lerp(desired, coverPos, 0.78f);
            }

            // Prevent squadmates from clumping on identical tiles
            if (squad != null)
            {
                for (int i = 0; i < squad.Members.Count; i++)
                {
                    var mate = squad.Members[i];
                    if (mate == null || mate == unit || !mate.IsAlive || mate.Host == null) continue;
                    Vector2 mp = mate.Host.transform.position;
                    Vector2 diff = desired - mp;
                    float d = diff.magnitude;
                    if (d < 2.6f)
                    {
                        Vector2 push = d > 0.05f ? (diff / d) : tangent * lateralSign;
                        desired += push * (2.6f - d);
                    }
                }
            }

            return desired;
        }

        internal static Vector2 ComputeEscortFollowPos(NemesisSquadInstance sq, NemesisHumanUnit unit, Vector2 playerPos)
        {
            int idx = 0;
            int total = 1;
            if (sq != null && sq.Members != null)
            {
                total = Math.Max(1, sq.Members.Count);
                for (int i = 0; i < sq.Members.Count; i++)
                {
                    if (sq.Members[i] == unit)
                    {
                        idx = i;
                        break;
                    }
                }
            }
            float ang = (idx * (360f / total) + 35f) * Mathf.Deg2Rad;
            return playerPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 5.8f;
        }

        internal static void Tick(float dt, GameController gc, HumanCharacterController player)
        {
            if (_radioCooldown > 0f) _radioCooldown = Mathf.Max(0f, _radioCooldown - dt);

            for (int s = ActiveSquads.Count - 1; s >= 0; s--)
            {
                var sq = ActiveSquads[s];
                if (sq == null)
                {
                    ActiveSquads.RemoveAt(s);
                    continue;
                }

                if (sq.IsPlayerEscort && sq.EscortExpireTime > 0f && Time.time >= sq.EscortExpireTime)
                {
                    BroadcastRadioAlert(sq, $"【契约结束】[{(string.IsNullOrEmpty(sq.EscortLabel) ? "战术护航小队" : sq.EscortLabel)}] 护航时长已满，正在撤离战场。", false);
                    for (int i = sq.Members.Count - 1; i >= 0; i--)
                    {
                        var em = sq.Members[i];
                        if (em != null) em.DespawnSafelyWithoutCorpse();
                    }
                    sq.Members.Clear();
                    ActiveSquads.RemoveAt(s);
                    continue;
                }

                Vector2 centroid = Vector2.zero;
                int alive = 0;
                int refStandVz = 0;
                for (int i = sq.Members.Count - 1; i >= 0; i--)
                {
                    var m = sq.Members[i];
                    if (m == null || !m.IsAlive || m.Host == null)
                    {
                        sq.Members.RemoveAt(i);
                        continue;
                    }
                    centroid += (Vector2)m.Host.transform.position;
                    refStandVz = m.Host.standVz;
                    alive++;
                }

                if (alive == 0)
                {
                    ActiveSquads.RemoveAt(s);
                    continue;
                }

                sq.AnchorPos = centroid / alive;

                if (sq.IsPlayerEscort && player != null && !player.deadFlag)
                {
                    Vector2 pWorld = (player.isDriving && player.drivingVehicle != null)
                        ? (Vector2)player.drivingVehicle.transform.position
                        : (Vector2)player.transform.position;
                    if (Vector2.Distance(sq.AnchorPos, pWorld) > 36f)
                    {
                        for (int i = 0; i < sq.Members.Count; i++)
                        {
                            var em = sq.Members[i];
                            if (em == null || !em.IsAlive || em.Host == null) continue;
                            Vector2 tp = ComputeEscortFollowPos(sq, em, pWorld);
                            try
                            {
                                em.Host.transform.position = new Vector3(tp.x, tp.y, em.Host.transform.position.z);
                                em.Host.standVz = player.standVz;
                                em.Agent?.ResetStuckDetection();
                            }
                            catch { }
                        }
                        sq.AnchorPos = pWorld;
                    }
                }

                if (sq.TargetMemoryLeft > 0f)
                {
                    sq.TargetMemoryLeft -= dt;
                    if (sq.TargetMemoryLeft <= 0f)
                    {
                        sq.SharedTarget = null;
                    }
                }

                if (sq.SharedTarget != null && sq.SharedTarget.deadFlag)
                {
                    sq.SharedTarget = null;
                }

                sq.TacticalRefreshTimer -= dt;
                if (sq.TacticalRefreshTimer <= 0f)
                {
                    sq.TacticalRefreshTimer = 0.55f;

                    bool anyMemberInRedCombat = false;
                    bool isSitePatrol = false;
                    NemesisHumanUnit sampleMember = null;
                    for (int i = 0; i < sq.Members.Count; i++)
                    {
                        var m = sq.Members[i];
                        if (m == null || !m.IsAlive) continue;
                        if (sampleMember == null) sampleMember = m;
                        if (!string.IsNullOrEmpty(m.SiteId)) isSitePatrol = true;
                        if (m.AlertState == NemesisAlertState.Red_Combat)
                        {
                            anyMemberInRedCombat = true;
                        }
                    }

                    if (sq.SharedTarget != null &&
                        (sq.SharedTarget.deadFlag || !NemesisFactionDiplomacy.ShouldCampMemberAttackTarget(sq.CampId, sq.SharedTarget, sampleMember)))
                    {
                        sq.SharedTarget = null;
                    }

                    // Garrisoned citadel squads stay stealthy in White/Yellow patrol until a sentry genuinely detects or triggers combat!
                    if (!isSitePatrol || anyMemberInRedCombat)
                    {
                        var detected = FindClosestHostileForCamp(sq.CampId, sq.AnchorPos, refStandVz, 32f, null, false, sampleMember);
                        if (detected != null)
                        {
                            bool newEngagement = (sq.SharedTarget == null || sq.SharedTarget.Pointer != detected.Pointer);
                            sq.SharedTarget = detected;
                            sq.LastKnownTargetPos = detected.transform.position;
                            sq.TargetMemoryLeft = 14f;

                            if (newEngagement && player != null && detected.Pointer == player.Pointer)
                            {
                                string factionName = NemesisCatalog.GetFactionDisplayName(sq.Faction);
                                BroadcastRadioAlert(sq, "【战场电台】[" + factionName + "] " + alive + "人精英小队锁定目标，展开战术包围！", true);
                            }
                        }
                    }

                    for (int i = 0; i < sq.Members.Count; i++)
                    {
                        var m = sq.Members[i];
                        if (m == null || !m.IsAlive) continue;
                        if (m.Agent != null)
                        {
                            PruneFriendlyThreats(m.Agent, sq.CampId);
                            if (sq.SharedTarget != null && !sq.SharedTarget.deadFlag &&
                                (!isSitePatrol || m.AlertState == NemesisAlertState.Red_Combat) &&
                                NemesisFactionDiplomacy.ShouldUnitAttackTarget(m, sq.SharedTarget))
                            {
                                m.AlertTarget(sq.SharedTarget);
                            }
                        }
                    }
                }
            }
        }
    }
}
