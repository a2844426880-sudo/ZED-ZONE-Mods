using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ZedNemesis
{
    internal enum BossEncounterPhase
    {
        Idle = 0,
        Phase1_AirDropAndUgvs = 1,
        Phase2_MechAndGunship = 2,
        Phase2_GunshipCrashing = 3,
        Phase3_CommanderAndOrbital = 4,
        Cleared = 5,
    }

    internal static class NemesisBossDirector
    {
        private enum OrbitalLaserState
        {
            Scanning = 0,
            Locking = 1,
            LockedFiring = 2,
            Cooldown = 3,
        }

        private const float OrbitalSlowSpeedThreshold = 2.65f;
        private const float OrbitalLockRequiredSec = 1.50f;
        private const float OrbitalFireDelaySec = 0.52f;
        private const float OrbitalCooldownSec = 5.80f;

        internal static BossEncounterPhase CurrentPhase { get; private set; } = BossEncounterPhase.Idle;
        internal static bool IsEncounterActive =>
            CurrentPhase != BossEncounterPhase.Idle && CurrentPhase != BossEncounterPhase.Cleared;

        private static IronCitadelSite _hqSite;
        private static int _playerCount = 1;
        private static float _hpScale = 1f;
        private static float _dmgScale = 1f;

        private static readonly List<NemesisHumanUnit> _phase1Infantry = new List<NemesisHumanUnit>(16);
        private static readonly List<NemesisHumanUnit> _phase2Reinforcements = new List<NemesisHumanUnit>(12);
        private static readonly List<NemesisHumanUnit> _phase3Escorts = new List<NemesisHumanUnit>(10);
        private static NemesisHumanUnit _commanderBoss;
        private static bool _commanderWasKilled;
        private static bool _phase1Wave2Pending;
        private static float _phase1Wave2Timer;
        private static int _phase1Wave2InfCount;
        private static int _phase1Wave2UgvCount;
        private static int _phase1Wave1Total;
        private static int _lastAliveMechCount;
        private static float _phase3ReinforceTimer;

        // Orbital Infrared Cannon (Phase 3)
        private static OrbitalLaserState _orbitalState;
        private static float _orbitalLockTimer;
        private static float _orbitalStateTimer;
        private static float _orbitalBeepCooldown;
        private static Vector2 _orbitalAimPos;
        private static Vector2 _prevPlayerPos;
        private static bool _hasPrevPlayerPos;
        private static LineRenderer _orbitalRingLr;
        private static LineRenderer _orbitalScanBeamLr;
        private static LineRenderer _orbitalBeamCoreLr;
        private static LineRenderer _orbitalBeamOuterLr;
        private static GameObject _orbitalLightGo;
        private static Light2D _orbitalLight2D;
        private static float _orbitalBeamVisTimer;

        private static float _phase1PeakHpPool;
        private static int _phase1TotalUgvInit;
        private static int _phase1TotalInfInit;

        // Vanilla BossHealthBar Native UGUI Override State (v0.7.8)
        private static bool _vanillaBarOwned;
        private static string _lastVanillaBarKey;
        private static IntPtr _lastVanillaBarPtr;
        private static Color[] _savedSubFillColors;
        private static readonly float[] _commanderPhaseTicks = new float[] { 0.30f, 0.65f };
        private static readonly string[] _subLabels = new string[8];
        private static readonly float[] _subRatios = new float[8];
        private static readonly bool[] _subUseCustomColor = new bool[8];
        private static readonly Color[] _subColors = new Color[8];

        // Offscreen Gunship Pointer Cached Textures & Styles (Strictly GUI.Box only, NO GUI.DrawTexture / new RectOffset)
        private static bool _hudStylesBuilt;
        private static Texture2D _texPanel;
        private static Texture2D _texRed;
        private static GUIStyle _stPanel;
        private static GUIStyle _stRed;
        private static GUIStyle _stTitle;

        internal static int CountActivePlayersNear(Vector2 center, float radius = 95f)
        {
            int count = 0;
            try
            {
                var gc = GameController.instance;
                var localP = gc != null ? gc.playerCharacter : null;
                if (localP != null && !localP.deadFlag) count = 1;

                var nps = ZedZone.Net.NetPlayerSync.instance;
                if (nps != null)
                {
                    var allHumans = UnityEngine.Object.FindObjectsOfType<HumanCharacterController>(false);
                    if (allHumans != null)
                    {
                        for (int i = 0; i < allHumans.Length; i++)
                        {
                            var hc = allHumans[i];
                            if (hc == null || hc.deadFlag) continue;
                            if (localP != null && hc.Pointer == localP.Pointer) continue;
                            if (nps.TryGetPlayerIdOf(hc, out int pid) && pid >= 0)
                            {
                                if (Vector2.Distance(center, (Vector2)hc.transform.position) <= radius)
                                    count++;
                            }
                        }
                    }
                }
            }
            catch { }
            return Mathf.Max(1, count);
        }

        internal static bool StartEncounter(IronCitadelSite hqSite, HumanCharacterController player, Vector2 playerPos)
        {
            if (hqSite == null || player == null || player.deadFlag) return false;
            if (IsEncounterActive) return true;

            ResetAll();
            NemesisBossAudio.PreloadAllBossBgm();
            NemesisBoss3DLibrary.EnsureLoaded();

            _hqSite = hqSite;
            int nearPlayers = CountActivePlayersNear(hqSite.GetWorldCenter(), 140f);
            int sessionPlayers = NemesisManager.GetActiveSessionPlayerCount();
            _playerCount = Mathf.Max(sessionPlayers, nearPlayers);
            _hpScale = NemesisManager.ComputeEffectiveEnemyHpScale(_playerCount);
            _dmgScale = ZedNemesisPlugin.CfgGlobalDamageScale != null ? ZedNemesisPlugin.CfgGlobalDamageScale.Value : 1.0f;

            _hqSite.BossSpawnedThisVisit = true;
            _hqSite.AlarmActive = true;
            _hqSite.AlarmExpireTime = Mathf.Max(_hqSite.AlarmExpireTime, Time.time + 180f);

            if (!_hqSite.PowerCut)
            {
                try
                {
                    var ac = AlarmController.instance;
                    if (ac != null)
                    {
                        Vector2 wc = _hqSite.GetWorldCenter();
                        ac.StartNetMirroredAlarm(ac.transform, new Vector3(wc.x, wc.y, 0f), 24f, null, true);
                    }
                }
                catch { }
            }

            EnterPhase1(playerPos);
            EnsureVanillaBossBarIfNeeded(player);
            return true;
        }

        private static void EnterPhase1(Vector2 playerPos)
        {
            CurrentPhase = BossEncounterPhase.Phase1_AirDropAndUgvs;
            NemesisBossAudio.RequestBossBgm(BossBgmTrackId.BossP1);

            var gunship = new NemesisBossGunshipEntity(
                NemesisBossGunshipEntity.GunshipFlightMode.Phase1IntroFlyby, playerPos, _hpScale);
            Vector2 vel = Vector2.zero;
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p != null && p.m_rigidbody != null) vel = p.m_rigidbody.velocity;
            }
            catch { }
            gunship.ScheduleStrafeLine(playerPos, vel);
            NemesisBossEntities.ActiveGunship = gunship;

            try { CameraControl.instance?.SetCameraShake(0.32f); } catch { }
            NemesisManager.ShowAlertToast(
                $"【BOSS 一阶段】高空武装运输机低空扫射入场！正在空降无人作战小车与强袭先遣队（参战人数: {_playerCount}人 · 血量倍率 {Mathf.RoundToInt(_hpScale * 100f)}%）！", true);
        }

        private static void SpawnPhase1Wave(Vector2 centerPos)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null) return;

            int totalUgv = Mathf.Clamp(_playerCount + 1, 2, 5);
            int totalInf = Mathf.Clamp(4 + _playerCount * 2, 6, 12);
            _phase1TotalUgvInit = totalUgv;
            _phase1TotalInfInit = totalInf;
            _phase1PeakHpPool = 0f;
            int w1Ugv = Mathf.Clamp(Mathf.CeilToInt(totalUgv * 0.5f), 1, 3);
            int w1Inf = Mathf.Clamp(Mathf.CeilToInt(totalInf * 0.5f), 3, 6);

            _phase1Wave2UgvCount = Mathf.Max(0, totalUgv - w1Ugv);
            _phase1Wave2InfCount = Mathf.Max(0, totalInf - w1Inf);
            _phase1Wave2Pending = (_phase1Wave2UgvCount + _phase1Wave2InfCount) > 0;
            _phase1Wave2Timer = 16.5f;
            _phase1Wave1Total = w1Ugv + w1Inf;

            SpawnPhase1Batch(centerPos, player, w1Ugv, w1Inf, 13.5f, 25.0f, 5.5f);
        }

        private static void SpawnPhase1Wave2(Vector2 playerPos)
        {
            _phase1Wave2Pending = false;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null) return;
            if (_phase1Wave2UgvCount <= 0 && _phase1Wave2InfCount <= 0) return;

            SpawnPhase1Batch(playerPos, player, _phase1Wave2UgvCount, _phase1Wave2InfCount, 15.0f, 26.5f, 5.5f);
            _phase1Wave2UgvCount = 0;
            _phase1Wave2InfCount = 0;
            NemesisManager.ShowAlertToast("【一阶段增援】第二批外围空降梯队（战歌无人车与突击兵）已分散切入！", true);
        }

        private static void SpawnPhase1Batch(
            Vector2 centerPos,
            HumanCharacterController player,
            int ugvCount,
            int infCount,
            float minR,
            float maxR,
            float spacing)
        {
            if (_hqSite == null) return;
            SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            var squad = NemesisSquadDirector.CreateSquad(NemesisFaction.IronOrder, centerPos, zLevel);
            var usedSpots = new List<Vector2>(ugvCount + infCount);

            string[] roles =
            {
                "iron_commando", "iron_commando", "iron_shield_trooper",
                "iron_grenadier", "iron_juggernaut", "iron_commando",
            };

            for (int i = 0; i < infCount; i++)
            {
                string role = roles[i % roles.Length];
                if (!NemesisCatalog.ById.TryGetValue(role, out var def) || def == null) continue;
                Vector2 spot = PickSpacedDropNear(_hqSite, centerPos, minR, maxR, usedSpots, spacing);
                usedSpots.Add(spot);
                if (NemesisFactionAndGear.SpawnEliteHuman(
                    def, spot, zLevel, _hpScale, _dmgScale, squad, out _, out var unit) && unit != null)
                {
                    unit.ConfigureCitadelPost(_hqSite.SiteId, _hqSite.GetWorldCenter(), 34f, _hqSite.PowerCut);
                    unit.TriggerRedCombatFromAlarm(player, centerPos);
                    _phase1Infantry.Add(unit);
                }
            }

            for (int u = 0; u < ugvCount; u++)
            {
                Vector2 uSpot = PickSpacedDropNear(_hqSite, centerPos, minR, maxR, usedSpots, spacing);
                usedSpots.Add(uSpot);
                var ugv = new NemesisUgvEntity(uSpot, _hpScale, _dmgScale);
                NemesisBossEntities.ActiveUgvs.Add(ugv);
            }
        }

        private static void EnterPhase2(Vector2 playerPos)
        {
            CurrentPhase = BossEncounterPhase.Phase2_MechAndGunship;
            _lastAliveMechCount = 0;
            NemesisBossAudio.RequestBossBgm(BossBgmTrackId.BossP2);

            var gunship = new NemesisBossGunshipEntity(
                NemesisBossGunshipEntity.GunshipFlightMode.Phase2CombatOrbit, playerPos, _hpScale);
            NemesisBossEntities.ActiveGunship = gunship;

            try { CameraControl.instance?.SetCameraShake(0.38f); } catch { }
            NemesisManager.ShowAlertToast(
                "【BOSS 二阶段】大型武装炮艇机伴飞盘旋并空投重装机甲！攻击高空大飞机或地面红圈击落它！", true);
        }

        private static void OnPhase2DropMech(Vector2 dropPos)
        {
            bool powerCut = _hqSite != null && _hqSite.PowerCut;
            bool isReinforce = NemesisBossEntities.ActiveMechs.Count > 0;
            var mech = new NemesisIronMechEntity(dropPos, powerCut, _hpScale);
            NemesisBossEntities.ActiveMechs.Add(mech);
            if (isReinforce)
            {
                NemesisManager.ShowAlertToast("【机甲增援】武装炮艇机再度空投了一台钢铁秩序重装机甲！", true);
            }
            else if (powerCut)
            {
                NemesisManager.ShowAlertToast("【机甲降临】配电总闸已切断，空投钢铁机甲能量护盾被削弱 40%！", true);
            }
        }

        private static void OnPhase2DropInfantry(Vector2 dropPos)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || _hqSite == null) return;

            int aliveReinforce = 0;
            for (int i = _phase2Reinforcements.Count - 1; i >= 0; i--)
            {
                var u = _phase2Reinforcements[i];
                if (u == null || !u.IsAlive) _phase2Reinforcements.RemoveAt(i);
                else aliveReinforce++;
            }
            int maxReinforce = Mathf.Clamp(2 + _playerCount, 3, 6);
            if (aliveReinforce >= maxReinforce) return;

            Vector2 centerPt = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            int count = Mathf.Min(Mathf.Clamp(_playerCount + 1, 2, 3), maxReinforce - aliveReinforce);
            SByte zL = ZedZone.Net.NetZLayers.LocalZLevel();
            var squad = NemesisSquadDirector.CreateSquad(NemesisFaction.IronOrder, dropPos, zL);
            string[] roles = { "iron_commando", "iron_shield_trooper", "iron_grenadier" };
            var usedSpots = new List<Vector2>(count);
            for (int i = 0; i < count; i++)
            {
                if (!NemesisCatalog.ById.TryGetValue(roles[i % roles.Length], out var def) || def == null) continue;
                Vector2 spot = PickSpacedDropNear(_hqSite, centerPt, 13.0f, 23.0f, usedSpots, 5.0f);
                usedSpots.Add(spot);
                if (NemesisFactionAndGear.SpawnEliteHuman(
                    def, spot, zL, _hpScale, _dmgScale, squad, out _, out var unit) && unit != null)
                {
                    unit.ConfigureCitadelPost(_hqSite.SiteId, _hqSite.GetWorldCenter(), 34f, _hqSite.PowerCut);
                    unit.TriggerRedCombatFromAlarm(player, centerPt);
                    _phase2Reinforcements.Add(unit);
                }
            }
            NemesisManager.ShowAlertToast("【低空增援】武装炮艇机向战场外围索降了一支钢铁突击小队！", false);
        }

        private static void OnGunshipCrashed(Vector2 wreckPos)
        {
            if (CurrentPhase != BossEncounterPhase.Phase2_GunshipCrashing &&
                CurrentPhase != BossEncounterPhase.Phase2_MechAndGunship)
                return;

            // Overload self-destruct all remaining Iron Mechs cleanly before entering Phase 3
            bool detonatedAny = false;
            for (int i = NemesisBossEntities.ActiveMechs.Count - 1; i >= 0; i--)
            {
                var m = NemesisBossEntities.ActiveMechs[i];
                if (m != null && m.Alive)
                {
                    m.OverloadSelfDestructFromCrash(fromCrashShockwave: !detonatedAny);
                    detonatedAny = true;
                }
            }
            NemesisBossEntities.ActiveMechs.Clear();
            _lastAliveMechCount = 0;

            NemesisBossEntities.ActiveWreck = new NemesisGunshipWreckEntity(wreckPos);
            EnterPhase3(wreckPos);
        }

        private static void EnterPhase3(Vector2 wreckPos)
        {
            CurrentPhase = BossEncounterPhase.Phase3_CommanderAndOrbital;
            _commanderWasKilled = false;

            // Choose standard vs hard Phase 3 track
            bool useHard = _playerCount >= 2
                || (_hqSite != null && !_hqSite.PowerCut)
                || (ZedNemesisPlugin.CfgGlobalHpScale != null && ZedNemesisPlugin.CfgGlobalHpScale.Value >= 1.25f)
                || (ZedNemesisPlugin.CfgGlobalDamageScale != null && ZedNemesisPlugin.CfgGlobalDamageScale.Value >= 1.25f);
            NemesisBossAudio.RequestBossBgm(useHard ? BossBgmTrackId.BossP3Hard : BossBgmTrackId.BossP3);

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || _hqSite == null) return;

            if (NemesisCatalog.ById.TryGetValue(NemesisCatalog.ID_IRON_COMMANDER_BOSS, out var bossDef) && bossDef != null)
            {
                SByte zL = ZedZone.Net.NetZLayers.LocalZLevel();
                Vector2 pCenter = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                Vector2 exitSpot = wreckPos + new Vector2(0f, -6.2f);
                bool foundExit = false;
                float bestExitScore = float.MinValue;
                float[] exitRadii = { 6.4f, 8.2f, 10.2f };
                for (int r = 0; r < exitRadii.Length; r++)
                {
                    for (int a = 0; a < 16; a++)
                    {
                        float ang = (a * 22.5f) * Mathf.Deg2Rad;
                        Vector2 cand = wreckPos + new Vector2(Mathf.Cos(ang) * exitRadii[r], Mathf.Sin(ang) * exitRadii[r]);
                        if (!NemesisIronCitadel.IsWideOpenBossArea(_hqSite, cand, 2.6f, 7, wreckPos, 5.8f))
                            continue;
                        bool los = NemesisCombatEffects.HasLineOfSight(cand, pCenter);
                        float dp = Vector2.Distance(cand, pCenter);
                        float sc = (los ? 100f : 0f) + (dp >= 8.5f && dp <= 20f ? 25f : -Mathf.Abs(dp - 14f));
                        if (sc > bestExitScore)
                        {
                            bestExitScore = sc;
                            exitSpot = cand;
                            foundExit = true;
                        }
                    }
                }
                if (!foundExit && !NemesisIronCitadel.TryFindOpenBossRelocatePoint(
                    _hqSite, pCenter, wreckPos, 11.0f, 18.0f, 2.6f, true, out exitSpot))
                {
                    exitSpot = PickSafeDropNear(_hqSite, wreckPos, 6.2f, 10.5f);
                }

                var squad = NemesisSquadDirector.CreateSquad(NemesisFaction.IronOrder, exitSpot, zL);
                if (NemesisFactionAndGear.SpawnEliteHuman(
                    bossDef, exitSpot, zL, _hpScale, _dmgScale, squad, out _, out var unit) && unit != null)
                {
                    _commanderBoss = unit;
                    unit.ConfigureCitadelPost(_hqSite.SiteId, _hqSite.GetWorldCenter(), 34f, _hqSite.PowerCut);
                    unit.TriggerRedCombatFromAlarm(player, player.transform.position);
                    unit.TryShowStatusBubble("火神加特林与轨道激光已锁定！停止移动就给我化为灰烬！", 4.5f, 2f, 45f, true);
                }
            }

            _orbitalState = OrbitalLaserState.Cooldown;
            _orbitalLockTimer = 0f;
            _orbitalStateTimer = 3.8f;
            _hasPrevPlayerPos = false;
            _phase3Escorts.Clear();
            SpawnPhase3EscortWave(wreckPos, Mathf.Clamp(2 + _playerCount, 3, 5), 14.0f, 24.0f, showToast: false);
            _phase3ReinforceTimer = 30.0f;
            NemesisManager.ShowAlertToast(
                "【BOSS 终局 · 第三阶段】铁幕总司令携亲卫与火神加特林冲出残骸！卫星轨道炮已锁定——禁止停步或慢速开枪超过 1.5 秒！", true);
        }

        private static int CountAlivePhase3Escorts()
        {
            int c = 0;
            for (int i = _phase3Escorts.Count - 1; i >= 0; i--)
            {
                var u = _phase3Escorts[i];
                if (u == null || !u.IsAlive || u.Host == null || u.Host.deadFlag)
                    _phase3Escorts.RemoveAt(i);
                else
                    c++;
            }
            return c;
        }

        private static void SpawnPhase3EscortWave(Vector2 centerPos, int count, float minR, float maxR, bool showToast)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || _hqSite == null || count <= 0) return;

            SByte zL = ZedZone.Net.NetZLayers.LocalZLevel();
            var squad = NemesisSquadDirector.CreateSquad(NemesisFaction.IronOrder, centerPos, zL);
            string[] roles = { "iron_shield_trooper", "iron_commando", "iron_grenadier", "iron_emp_eng" };
            var usedSpots = new List<Vector2>(count);
            for (int i = 0; i < count; i++)
            {
                if (!NemesisCatalog.ById.TryGetValue(roles[i % roles.Length], out var def) || def == null) continue;
                Vector2 spot = PickSpacedDropNear(_hqSite, centerPos, minR, maxR, usedSpots, 5.0f);
                usedSpots.Add(spot);
                if (NemesisFactionAndGear.SpawnEliteHuman(
                    def, spot, zL, _hpScale, _dmgScale, squad, out _, out var unit) && unit != null)
                {
                    unit.ConfigureCitadelPost(_hqSite.SiteId, _hqSite.GetWorldCenter(), 34f, _hqSite.PowerCut);
                    unit.TriggerRedCombatFromAlarm(player, player.transform.position);
                    _phase3Escorts.Add(unit);
                }
            }
            if (showToast)
            {
                NemesisManager.ShowAlertToast("【铁幕亲卫】周边钢铁秩序增援小队已从外围合围！", false);
            }
        }

        internal static void OnCommanderBossKilled()
        {
            if (CurrentPhase == BossEncounterPhase.Phase3_CommanderAndOrbital)
            {
                _commanderWasKilled = true;
            }
        }

        internal static void OnCommanderEnteredOverdrivePhase3()
        {
            if (CurrentPhase == BossEncounterPhase.Phase3_CommanderAndOrbital)
            {
                NemesisBossAudio.RequestBossBgm(BossBgmTrackId.BossP3Hard);
            }
        }

        internal static void Tick(float dt, GameController gc, HumanCharacterController player)
        {
            if (gc != null && player != null && !player.deadFlag && GameController.initFinishFlag)
            {
                EnsureVanillaBossBarIfNeeded(player);
            }
            if (!IsEncounterActive) return;
            if (gc == null || player == null || player.deadFlag || !GameController.initFinishFlag)
            {
                ResetAll();
                return;
            }

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            // Abort encounter cleanly if player escapes completely far outside the HQ compound
            if (_hqSite != null && Vector2.Distance(pPos, _hqSite.GetWorldCenter()) > 145f)
            {
                NemesisManager.ShowAlertToast("已撤离二岛铁幕总司令部交火半径，Boss 战重置。", false);
                ResetAll();
                return;
            }

            // Tick UGVs & Gunship & Mech & Wreck
            Vector2 nearestUgvPos = pPos;
            float bestUgvDist = float.MaxValue;
            bool hasAliveUgv = false;

            for (int i = NemesisBossEntities.ActiveUgvs.Count - 1; i >= 0; i--)
            {
                var u = NemesisBossEntities.ActiveUgvs[i];
                if (u == null || !u.Alive)
                {
                    NemesisBossEntities.ActiveUgvs.RemoveAt(i);
                    continue;
                }
                hasAliveUgv = true;
                u.Tick(dt, _hqSite, pPos, player, _dmgScale);
                if (u.Alive)
                {
                    float d = Vector2.Distance(pPos, u.Pos);
                    if (d < bestUgvDist)
                    {
                        bestUgvDist = d;
                        nearestUgvPos = u.Pos;
                    }
                }
            }

            if (CurrentPhase == BossEncounterPhase.Phase1_AirDropAndUgvs)
            {
                NemesisBossAudio.UpdatePhase1SpeakerSpatial(pPos, nearestUgvPos, hasAliveUgv, dt);
            }

            int aliveMechs = 0;
            for (int i = NemesisBossEntities.ActiveMechs.Count - 1; i >= 0; i--)
            {
                var m = NemesisBossEntities.ActiveMechs[i];
                if (m == null || !m.Alive)
                {
                    NemesisBossEntities.ActiveMechs.RemoveAt(i);
                }
                else
                {
                    m.Tick(dt, _hqSite, pPos, player, _dmgScale);
                    if (m.Alive) aliveMechs++;
                }
            }
            if (aliveMechs == 0 && _lastAliveMechCount > 0)
            {
                NemesisBossEntities.ActiveGunship?.AccelerateNextMechDrop(16.5f);
            }
            _lastAliveMechCount = aliveMechs;

            if (NemesisBossEntities.ActiveGunship != null)
            {
                if (NemesisBossEntities.ActiveGunship.Alive)
                {
                    int maxAliveMechs = _playerCount <= 1 ? 2 : Mathf.Clamp(_playerCount + 1, 2, 3);
                    NemesisBossEntities.ActiveGunship.Tick(
                        dt, _hqSite, pPos, player, _dmgScale, aliveMechs, maxAliveMechs,
                        SpawnPhase1Wave, OnPhase2DropMech, OnPhase2DropInfantry, OnGunshipCrashed);
                }
                else
                {
                    NemesisBossEntities.ActiveGunship = null;
                }
            }

            NemesisBossEntities.ActiveWreck?.Tick(dt);

            // State machine progression
            if (CurrentPhase == BossEncounterPhase.Phase1_AirDropAndUgvs)
            {
                int aliveInf = CountAlivePhase1Infantry();
                int aliveUgv = NemesisBossEntities.ActiveUgvs.Count;
                bool flyoverDone = NemesisBossEntities.ActiveGunship == null || NemesisBossEntities.ActiveGunship.Phase1DropTriggered;
                if (flyoverDone && _phase1Wave2Pending)
                {
                    _phase1Wave2Timer -= dt;
                    if (_phase1Wave2Timer <= 0f || (aliveInf + aliveUgv) <= Mathf.Max(1, _phase1Wave1Total / 2))
                    {
                        SpawnPhase1Wave2(pPos);
                        aliveInf = CountAlivePhase1Infantry();
                        aliveUgv = NemesisBossEntities.ActiveUgvs.Count;
                    }
                }
                if (flyoverDone && !_phase1Wave2Pending && aliveUgv == 0 && aliveInf == 0)
                {
                    EnterPhase2(pPos);
                }
            }
            else if (CurrentPhase == BossEncounterPhase.Phase2_MechAndGunship)
            {
                if (NemesisBossEntities.ActiveGunship != null &&
                    NemesisBossEntities.ActiveGunship.Alive &&
                    NemesisBossEntities.ActiveGunship.Hp <= 0.01f)
                {
                    CurrentPhase = BossEncounterPhase.Phase2_GunshipCrashing;
                    NemesisBossEntities.ActiveGunship.TriggerCrashNearPlayer(_hqSite, pPos);
                    NemesisManager.ShowAlertToast("【击落炮艇】钢铁炮艇机引擎失控起火！正在向你附近空地坠落迫降！", true);
                }
            }
            else if (CurrentPhase == BossEncounterPhase.Phase3_CommanderAndOrbital)
            {
                TickOrbitalInfraredCannon(dt, pPos, player);

                bool bossAlive = _commanderBoss != null && _commanderBoss.IsAlive && _commanderBoss.Host != null && !_commanderBoss.Host.deadFlag;
                if (bossAlive)
                {
                    _phase3ReinforceTimer -= dt;
                    if (_phase3ReinforceTimer <= 0f)
                    {
                        _phase3ReinforceTimer = 30.0f;
                        int aliveEsc = CountAlivePhase3Escorts();
                        int capEsc = Mathf.Clamp(2 + _playerCount, 3, 5);
                        if (aliveEsc < capEsc)
                        {
                            int addN = Mathf.Min(Mathf.Clamp(1 + _playerCount, 2, 3), capEsc - aliveEsc);
                            SpawnPhase3EscortWave(pPos, addN, 17.5f, 28.0f, showToast: true);
                        }
                    }
                }
                if (_commanderWasKilled || !bossAlive)
                {
                    CurrentPhase = BossEncounterPhase.Cleared;
                    CleanupOrbitalVisuals();
                    NemesisBossAudio.StopBossBgm();
                    if (_hqSite != null)
                    {
                        _hqSite.BossDefeated = true;
                        NemesisIronCitadel.SaveWorldPlan();
                    }
                    NemesisManager.ShowAlertToast("【BOSS 击破】铁幕总司令战死沙场，天基轨道炮卫星信号失去制导！", true);
                }
            }
        }

        private static int CountAlivePhase1Infantry()
        {
            int c = 0;
            for (int i = _phase1Infantry.Count - 1; i >= 0; i--)
            {
                var u = _phase1Infantry[i];
                if (u == null || !u.IsAlive || u.Host == null || u.Host.deadFlag)
                    _phase1Infantry.RemoveAt(i);
                else
                    c++;
            }
            return c;
        }

        private static void TickOrbitalInfraredCannon(float dt, Vector2 pPos, HumanCharacterController player)
        {
            float speed = 0f;
            if (_hasPrevPlayerPos && dt > 1e-4f)
            {
                speed = Vector2.Distance(pPos, _prevPlayerPos) / dt;
            }
            _prevPlayerPos = pPos;
            _hasPrevPlayerPos = true;

            if (_orbitalBeamVisTimer > 0f)
            {
                _orbitalBeamVisTimer -= dt;
                float u = Mathf.Clamp01(_orbitalBeamVisTimer / 0.45f);
                if (_orbitalBeamCoreLr != null)
                {
                    _orbitalBeamCoreLr.startWidth = 0.72f * u;
                    _orbitalBeamCoreLr.endWidth = 0.72f * u;
                }
                if (_orbitalBeamOuterLr != null)
                {
                    _orbitalBeamOuterLr.startWidth = 2.05f * u;
                    _orbitalBeamOuterLr.endWidth = 2.05f * u;
                }
                if (_orbitalLight2D != null) _orbitalLight2D.intensity = 2.4f * u;
                if (_orbitalBeamVisTimer <= 0f)
                {
                    if (_orbitalBeamCoreLr != null) _orbitalBeamCoreLr.enabled = false;
                    if (_orbitalBeamOuterLr != null) _orbitalBeamOuterLr.enabled = false;
                    if (_orbitalLightGo != null) _orbitalLightGo.SetActive(false);
                }
            }

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out int baseOrder);

            if (_orbitalState == OrbitalLaserState.Cooldown)
            {
                _orbitalStateTimer -= dt;
                if (_orbitalRingLr != null) _orbitalRingLr.enabled = false;
                if (_orbitalScanBeamLr != null) _orbitalScanBeamLr.enabled = false;
                if (_orbitalStateTimer <= 0f)
                {
                    _orbitalState = OrbitalLaserState.Scanning;
                    _orbitalLockTimer = 0f;
                }
                return;
            }

            if (_orbitalState == OrbitalLaserState.LockedFiring)
            {
                _orbitalStateTimer -= dt;
                EnsureOrbitalVisuals(layer, sortId, baseOrder);
                float flash = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 32f));
                if (_orbitalRingLr != null)
                {
                    _orbitalRingLr.enabled = true;
                    NemesisBossEntities.UpdateCircleLine(_orbitalRingLr, _orbitalAimPos, 3.2f, new Color(1.0f, 0.90f, 0.25f, flash));
                }
                if (_orbitalScanBeamLr != null)
                {
                    _orbitalScanBeamLr.enabled = true;
                    _orbitalScanBeamLr.startWidth = 0.22f;
                    _orbitalScanBeamLr.endWidth = 0.34f;
                    _orbitalScanBeamLr.startColor = new Color(1.0f, 0.35f, 0.25f, 0.45f * flash);
                    _orbitalScanBeamLr.endColor = new Color(1.0f, 0.95f, 0.65f, 0.95f * flash);
                    _orbitalScanBeamLr.SetPosition(0, new Vector3(_orbitalAimPos.x, _orbitalAimPos.y + 28f, 0f));
                    _orbitalScanBeamLr.SetPosition(1, new Vector3(_orbitalAimPos.x, _orbitalAimPos.y, 0f));
                }
                if (_orbitalStateTimer <= 0f)
                {
                    FireOrbitalBeamAt(_orbitalAimPos, player, layer, sortId, baseOrder);
                    _orbitalState = OrbitalLaserState.Cooldown;
                    _orbitalStateTimer = OrbitalCooldownSec;
                    _orbitalLockTimer = 0f;
                }
                return;
            }

            // Scanning or Locking
            bool isSlowOrStill = speed < OrbitalSlowSpeedThreshold;
            if (isSlowOrStill)
            {
                _orbitalLockTimer = Mathf.Min(OrbitalLockRequiredSec, _orbitalLockTimer + dt);
                _orbitalState = OrbitalLaserState.Locking;
                _orbitalAimPos = pPos;

                _orbitalBeepCooldown -= dt;
                float beepPeriod = Mathf.Lerp(0.32f, 0.11f, _orbitalLockTimer / OrbitalLockRequiredSec);
                if (_orbitalBeepCooldown <= 0f)
                {
                    _orbitalBeepCooldown = beepPeriod;
                    NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipOrbitalBeep, pPos, 0.56f);
                }

                if (_orbitalLockTimer >= OrbitalLockRequiredSec)
                {
                    _orbitalState = OrbitalLaserState.LockedFiring;
                    _orbitalStateTimer = OrbitalFireDelaySec;
                    NemesisBossAudio.PlayAtGlobal(NemesisAudioSynth.ClipLaserLock, _orbitalAimPos, 0.80f);
                    return;
                }
            }
            else
            {
                _orbitalLockTimer = Mathf.Max(0f, _orbitalLockTimer - dt * 2.2f);
                _orbitalState = _orbitalLockTimer > 0.05f ? OrbitalLaserState.Locking : OrbitalLaserState.Scanning;
                _orbitalAimPos = pPos;
            }

            EnsureOrbitalVisuals(layer, sortId, baseOrder);
            float ratio = Mathf.Clamp01(_orbitalLockTimer / OrbitalLockRequiredSec);
            if (_orbitalScanBeamLr != null)
            {
                _orbitalScanBeamLr.enabled = true;
                float pulse = _orbitalLockTimer > 0.08f ? (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 18f))) : 0.45f;
                float bw = Mathf.Lerp(0.05f, 0.18f, ratio);
                _orbitalScanBeamLr.startWidth = bw * 0.7f;
                _orbitalScanBeamLr.endWidth = bw;
                float alpha = Mathf.Lerp(0.28f, 0.92f, ratio) * pulse;
                _orbitalScanBeamLr.startColor = new Color(1.0f, 0.14f, 0.12f, alpha * 0.4f);
                _orbitalScanBeamLr.endColor = new Color(1.0f, 0.18f, 0.14f, alpha);
                _orbitalScanBeamLr.SetPosition(0, new Vector3(_orbitalAimPos.x, _orbitalAimPos.y + 28f, 0f));
                _orbitalScanBeamLr.SetPosition(1, new Vector3(_orbitalAimPos.x, _orbitalAimPos.y, 0f));
            }
            if (_orbitalLockTimer > 0.08f)
            {
                if (_orbitalRingLr != null)
                {
                    _orbitalRingLr.enabled = true;
                    float rad = Mathf.Lerp(4.4f, 3.2f, ratio);
                    NemesisBossEntities.UpdateCircleLine(_orbitalRingLr, _orbitalAimPos, rad, new Color(1.0f, 0.16f, 0.12f, 0.35f + 0.60f * ratio));
                }
            }
            else if (_orbitalRingLr != null)
            {
                _orbitalRingLr.enabled = false;
            }
        }

        private static void FireOrbitalBeamAt(Vector2 pos, HumanCharacterController player, int layer, int sortId, int baseOrder)
        {
            EnsureOrbitalVisuals(layer, sortId, baseOrder);
            if (_orbitalRingLr != null) _orbitalRingLr.enabled = false;
            if (_orbitalScanBeamLr != null) _orbitalScanBeamLr.enabled = false;

            Vector3 topPt = new Vector3(pos.x, pos.y + 30f, 0f);
            Vector3 botPt = new Vector3(pos.x, pos.y, 0f);

            if (_orbitalBeamOuterLr != null)
            {
                _orbitalBeamOuterLr.enabled = true;
                _orbitalBeamOuterLr.SetPosition(0, topPt);
                _orbitalBeamOuterLr.SetPosition(1, botPt);
            }
            if (_orbitalBeamCoreLr != null)
            {
                _orbitalBeamCoreLr.enabled = true;
                _orbitalBeamCoreLr.SetPosition(0, topPt);
                _orbitalBeamCoreLr.SetPosition(1, botPt);
            }
            _orbitalBeamVisTimer = 0.45f;

            if (_orbitalLightGo != null && _orbitalLight2D != null)
            {
                _orbitalLightGo.transform.position = new Vector3(pos.x, pos.y, 0f);
                _orbitalLightGo.SetActive(true);
                _orbitalLight2D.intensity = 2.4f;
                NemesisCitadelRuntime.RebuildLight2DGeometry(_orbitalLight2D);
            }

            try
            {
                var exp = NemesisAssets.GetCachedExplosionPrefab();
                if (exp != null)
                {
                    FactoryMechEffects.Explosion(exp, pos, null, 0.95f, ZedZone.Net.NetZLayers.LocalZLevel(), true, false, 0f, 0.22f, false);
                }
                CameraControl.instance?.SetCameraShake(0.45f);
            }
            catch { }
            NemesisBossAudio.PlayAtGlobal(NemesisBossAudio.ClipOrbitalBeam, pos, 0.92f);

            // Damage player (and vehicle) inside 3.2m orbital blast zone (penetrates rooftops!)
            if (player != null && !player.deadFlag)
            {
                Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                if (Vector2.Distance(pos, pPos) <= 3.35f)
                {
                    NemesisCombatEffects.ApplyDamageToPlayerOrVehicle(
                        480f * _dmgScale, 36f * _dmgScale, pos, Vector2.zero, null, 5);
                }
            }

            // Bonus tactic: baiting the orbital laser onto the Iron Commander Boss damages his shield!
            if (_commanderBoss != null && _commanderBoss.IsAlive && _commanderBoss.Host != null)
            {
                Vector2 bPos = _commanderBoss.Host.transform.position;
                if (Vector2.Distance(pos, bPos) <= 3.5f)
                {
                    NemesisCombatEffects.ApplyDamageToAnyCharacter(_commanderBoss.Host, 0f, 220f, pos, Vector2.zero, player, 5);
                }
            }
        }

        private static void EnsureOrbitalVisuals(int layer, int sortId, int baseOrder)
        {
            if (_orbitalRingLr == null)
            {
                _orbitalRingLr = NemesisBossEntities.CreateCircleLine(
                    "OrbitalInfraredRing", _orbitalAimPos, 3.2f, new Color(1.0f, 0.18f, 0.14f, 0.85f), sortId, layer, baseOrder + 62, 32, 0.095f);
            }
            if (_orbitalScanBeamLr == null)
            {
                _orbitalScanBeamLr = NemesisCombatEffects.CreateWorldLine(
                    "OrbitalInfraredScanBeam", new Color(1.0f, 0.14f, 0.12f, 0.18f), new Color(1.0f, 0.18f, 0.14f, 0.72f), 0.08f, sortId, layer, baseOrder + 62);
                _orbitalScanBeamLr.enabled = false;
            }
            if (_orbitalBeamOuterLr == null)
            {
                _orbitalBeamOuterLr = NemesisCombatEffects.CreateWorldLine(
                    "OrbitalLaserOuter", new Color(1.0f, 0.20f, 0.14f, 0.88f), new Color(1.0f, 0.25f, 0.16f, 0.92f), 2.0f, sortId, layer, baseOrder + 60);
                _orbitalBeamOuterLr.enabled = false;
            }
            if (_orbitalBeamCoreLr == null)
            {
                _orbitalBeamCoreLr = NemesisCombatEffects.CreateWorldLine(
                    "OrbitalLaserCore", new Color(1.0f, 0.98f, 0.94f, 0.99f), new Color(1.0f, 0.82f, 0.68f, 0.99f), 0.72f, sortId, layer, baseOrder + 64);
                _orbitalBeamCoreLr.enabled = false;
            }
            if (_orbitalLightGo == null)
            {
                var (go, l2d) = NemesisCitadelRuntime.CreateSafeClonedPointLight2D(null, "OrbitalBeamFlash");
                _orbitalLightGo = go;
                _orbitalLight2D = l2d;
                if (_orbitalLightGo != null)
                {
                    UnityEngine.Object.DontDestroyOnLoad(_orbitalLightGo);
                    _orbitalLightGo.SetActive(false);
                }
                if (_orbitalLight2D != null)
                {
                    _orbitalLight2D.lightType = Light2D.LightType.Point;
                    _orbitalLight2D.color = new Color(1.0f, 0.35f, 0.22f, 1f);
                    _orbitalLight2D.pointLightOuterRadius = 11f;
                    _orbitalLight2D.pointLightInnerRadius = 2.5f;
                }
            }
        }

        private static void CleanupOrbitalVisuals()
        {
            if (_orbitalRingLr != null && _orbitalRingLr.gameObject != null) UnityEngine.Object.Destroy(_orbitalRingLr.gameObject);
            if (_orbitalScanBeamLr != null && _orbitalScanBeamLr.gameObject != null) UnityEngine.Object.Destroy(_orbitalScanBeamLr.gameObject);
            if (_orbitalBeamOuterLr != null && _orbitalBeamOuterLr.gameObject != null) UnityEngine.Object.Destroy(_orbitalBeamOuterLr.gameObject);
            if (_orbitalBeamCoreLr != null && _orbitalBeamCoreLr.gameObject != null) UnityEngine.Object.Destroy(_orbitalBeamCoreLr.gameObject);
            if (_orbitalLightGo != null) UnityEngine.Object.Destroy(_orbitalLightGo);
            _orbitalRingLr = null;
            _orbitalScanBeamLr = null;
            _orbitalBeamOuterLr = null;
            _orbitalBeamCoreLr = null;
            _orbitalLightGo = null;
            _orbitalLight2D = null;
        }

        private static Vector2 PickSafeDropNear(IronCitadelSite site, Vector2 center, float minR, float maxR)
        {
            for (int i = 0; i < 20; i++)
            {
                float r = UnityEngine.Random.Range(minR, maxR);
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 c = center + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                if (NemesisIronCitadel.IsSafeBossSpawnPoint(site, c)) return c;
            }
            return site != null ? site.GetWorldCenter() : center;
        }

        private static Vector2 PickSpacedDropNear(
            IronCitadelSite site, Vector2 center, float minR, float maxR, List<Vector2> usedSpots, float minSpacing)
        {
            float reqSq = minSpacing * minSpacing;
            for (int i = 0; i < 28; i++)
            {
                float r = UnityEngine.Random.Range(minR, maxR);
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 c = center + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                if (!NemesisIronCitadel.IsSafeBossSpawnPoint(site, c)) continue;
                bool tooClose = false;
                if (usedSpots != null)
                {
                    for (int j = 0; j < usedSpots.Count; j++)
                    {
                        if ((usedSpots[j] - c).sqrMagnitude < reqSq) { tooClose = true; break; }
                    }
                }
                if (!tooClose) return c;
            }

            float halfSq = (minSpacing * 0.45f) * (minSpacing * 0.45f);
            for (int i = 0; i < 12; i++)
            {
                float r = UnityEngine.Random.Range(minR, maxR);
                float a = UnityEngine.Random.Range(0f, 6.283f);
                Vector2 c = center + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                if (!NemesisIronCitadel.IsSafeBossSpawnPoint(site, c)) continue;
                bool tooClose = false;
                if (usedSpots != null)
                {
                    for (int j = 0; j < usedSpots.Count; j++)
                    {
                        if ((usedSpots[j] - c).sqrMagnitude < halfSq) { tooClose = true; break; }
                    }
                }
                if (!tooClose) return c;
            }
            return PickSafeDropNear(site, center, minR, maxR);
        }

        private static string FormatCompass8(Vector2 delta)
        {
            if (delta.sqrMagnitude < 0.25f) return "头顶正上方";
            float deg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            if (deg < 0f) deg += 360f;
            if (deg < 22.5f || deg >= 337.5f) return "正东";
            if (deg < 67.5f) return "东北";
            if (deg < 112.5f) return "正北";
            if (deg < 157.5f) return "西北";
            if (deg < 202.5f) return "正西";
            if (deg < 247.5f) return "西南";
            if (deg < 292.5f) return "正南";
            return "东南";
        }

        private static Texture2D MakeTex(Color col)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.SetPixels((Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color>)new[] { col, col, col, col });
            t.Apply();
            return t;
        }

        private static void EnsureHudStyles(Font font)
        {
            if (_hudStylesBuilt) return;
            _hudStylesBuilt = true;
            _texPanel = MakeTex(new Color(0.075f, 0.075f, 0.082f, 0.92f));
            _texRed = MakeTex(new Color(0.88f, 0.22f, 0.18f, 0.98f));

            _stPanel = new GUIStyle(GUI.skin.box);
            _stPanel.normal.background = _texPanel;

            _stRed = new GUIStyle(GUI.skin.box);
            _stRed.normal.background = _texRed;

            _stTitle = new GUIStyle(GUI.skin.label);
            _stTitle.font = font;
            _stTitle.fontSize = 14;
            _stTitle.normal.textColor = new Color(0.98f, 0.94f, 0.85f, 1f);
        }

        private static bool HasNearbyStandaloneCommander(HumanCharacterController player)
        {
            if (player == null || player.deadFlag) return false;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            return NemesisHumanUnit.TryGetBossHudInfo(
                pPos, out _, out _, out _, out _, out _, out _, out _);
        }

        internal static void EnsureVanillaBossBarIfNeeded(HumanCharacterController player)
        {
            if (player == null || player.deadFlag) return;
            if (!IsEncounterActive && !HasNearbyStandaloneCommander(player)) return;
            try
            {
                if (BossHealthBar._instance == null)
                {
                    BossHealthBar.EnsureInstance();
                }
            }
            catch { }
        }

        private static bool HasActiveVanillaBossInRange(BossHealthBar bar, Vector2 playerPos)
        {
            try
            {
                var bosses = BossHealthBar.s_bosses;
                if (bosses == null || bosses.Count == 0) return false;
                float sqrRange = BossHealthBar.ShowSqrRange > 1f ? BossHealthBar.ShowSqrRange : 1600f;
                for (int i = 0; i < bosses.Count; i++)
                {
                    var b = bosses[i];
                    if (b == null || b.deadFlag) continue;
                    if (NemesisHumanUnit.TryGet(b, out _) || NemesisUnitController.TryGet(b, out _)) continue;
                    Vector2 bPos = b.transform.position;
                    if ((bPos - playerPos).sqrMagnitude <= sqrRange)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void ReleaseVanillaBossBar(BossHealthBar bar)
        {
            _vanillaBarOwned = false;
            _lastVanillaBarKey = null;
            if (bar == null) return;
            try
            {
                bar.shown = null;
                bar.targetAlpha = 0f;
                if (bar.phaseTicks != null)
                {
                    for (int i = 0; i < bar.phaseTicks.Count; i++)
                    {
                        var tk = bar.phaseTicks[i];
                        if (tk != null) tk.enabled = false;
                    }
                }
                if (bar.subBg != null && bar.subFill != null && bar.subLabel != null)
                {
                    int n = Mathf.Min(bar.subBg.Length, Mathf.Min(bar.subFill.Length, bar.subLabel.Length));
                    for (int i = 0; i < n; i++)
                    {
                        if (bar.subBg[i] != null) bar.subBg[i].enabled = false;
                        if (bar.subFill[i] != null)
                        {
                            bar.subFill[i].enabled = false;
                            if (_savedSubFillColors != null && i < _savedSubFillColors.Length)
                                bar.subFill[i].color = _savedSubFillColors[i];
                        }
                        if (bar.subLabel[i] != null) bar.subLabel[i].enabled = false;
                    }
                }
            }
            catch { }
        }

        private static float EstimatePhase1WaveHp(int ugvCount, int infCount)
        {
            float ugvHp = Mathf.Round(9500f * Mathf.Clamp(_hpScale, 0.20f, 4.0f));
            float infHp = Mathf.Round(4800f * Mathf.Clamp(_hpScale, 0.15f, 5.0f));
            return Mathf.Max(0, ugvCount) * ugvHp + Mathf.Max(0, infCount) * infHp;
        }

        internal static bool TryOverrideVanillaBossBar(BossHealthBar bar)
        {
            if (bar == null || bar.canvasGroup == null || bar.fill == null || bar.fillRt == null || bar.nameText == null)
                return false;

            if (bar.Pointer != _lastVanillaBarPtr)
            {
                _lastVanillaBarPtr = bar.Pointer;
                _vanillaBarOwned = false;
                _lastVanillaBarKey = null;
                _savedSubFillColors = null;
            }

            var gc = GameController.instance;
            var player = (gc != null && GameController.initFinishFlag) ? gc.playerCharacter : null;
            if (player == null || player.deadFlag)
            {
                if (_vanillaBarOwned) ReleaseVanillaBossBar(bar);
                return false;
            }

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            if (HasActiveVanillaBossInRange(bar, pPos))
            {
                if (_vanillaBarOwned) ReleaseVanillaBossBar(bar);
                return false;
            }

            string key = null;
            string title = string.Empty;
            float curHp = 0f;
            float maxHp = 1f;
            float[] ticks = null;
            int subCount = 0;

            if (IsEncounterActive && CurrentPhase == BossEncounterPhase.Phase1_AirDropAndUgvs)
            {
                key = "nemesis_p1";
                title = "铁幕先遣打击群";

                int ugvAlive = 0;
                float aliveHp = 0f;
                for (int i = 0; i < NemesisBossEntities.ActiveUgvs.Count; i++)
                {
                    var u = NemesisBossEntities.ActiveUgvs[i];
                    if (u != null && u.Alive)
                    {
                        ugvAlive++;
                        aliveHp += Mathf.Max(0f, u.Hp);
                    }
                }

                int infAlive = 0;
                for (int i = 0; i < _phase1Infantry.Count; i++)
                {
                    var hu = _phase1Infantry[i];
                    if (hu != null && hu.IsAlive && hu.Host != null && !hu.Host.deadFlag)
                    {
                        infAlive++;
                        aliveHp += Mathf.Max(0f, hu.Host.hp);
                    }
                }

                int ugvPending = _phase1Wave2Pending ? _phase1Wave2UgvCount : 0;
                int infPending = _phase1Wave2Pending ? _phase1Wave2InfCount : 0;
                int ugvTotal = ugvAlive + ugvPending;
                int infTotal = infAlive + infPending;

                if (ugvTotal == 0 && infTotal == 0 && _phase1PeakHpPool <= 1f)
                {
                    ugvTotal = Mathf.Clamp(_playerCount + 1, 2, 5);
                    infTotal = Mathf.Clamp(4 + _playerCount * 2, 6, 12);
                    curHp = EstimatePhase1WaveHp(ugvTotal, infTotal);
                }
                else
                {
                    curHp = aliveHp + EstimatePhase1WaveHp(ugvPending, infPending);
                }

                _phase1PeakHpPool = Mathf.Max(_phase1PeakHpPool, curHp);
                maxHp = Mathf.Max(1f, _phase1PeakHpPool);

                int ugvInit = _phase1TotalUgvInit > 0 ? _phase1TotalUgvInit : Mathf.Clamp(_playerCount + 1, 2, 5);
                int infInit = _phase1TotalInfInit > 0 ? _phase1TotalInfInit : Mathf.Clamp(4 + _playerCount * 2, 6, 12);

                _subLabels[0] = $"战车{ugvTotal}";
                _subRatios[0] = Mathf.Clamp01(ugvTotal / Mathf.Max(1f, ugvInit));
                _subUseCustomColor[0] = false;

                _subLabels[1] = $"步兵{infTotal}";
                _subRatios[1] = Mathf.Clamp01(infTotal / Mathf.Max(1f, infInit));
                _subUseCustomColor[1] = false;
                subCount = 2;
            }
            else if (IsEncounterActive &&
                (CurrentPhase == BossEncounterPhase.Phase2_MechAndGunship ||
                 CurrentPhase == BossEncounterPhase.Phase2_GunshipCrashing))
            {
                key = "nemesis_p2";
                var gs = NemesisBossEntities.ActiveGunship;
                bool crashing = CurrentPhase == BossEncounterPhase.Phase2_GunshipCrashing;
                title = crashing ? "黑隼武装炮艇机 [坠毁]" : "黑隼武装炮艇机";
                curHp = (gs != null && gs.Alive && !crashing) ? Mathf.Max(0f, gs.Hp) : 0f;
                maxHp = (gs != null) ? Mathf.Max(1f, gs.MaxHp) : 1f;

                int mechAlive = 0;
                float sumCur = 0f, sumMax = 0f;
                for (int i = 0; i < NemesisBossEntities.ActiveMechs.Count; i++)
                {
                    var m = NemesisBossEntities.ActiveMechs[i];
                    if (m == null || !m.Alive) continue;
                    mechAlive++;
                    sumCur += Mathf.Max(0f, m.Hp) + Mathf.Max(0f, m.ShieldHp);
                    sumMax += Mathf.Max(1f, m.MaxHp) + Mathf.Max(0f, m.ShieldMaxHp);
                }

                if (mechAlive > 0 && sumMax > 1f)
                {
                    _subLabels[0] = mechAlive > 1 ? $"机甲×{mechAlive}" : "钢铁机甲";
                    _subRatios[0] = Mathf.Clamp01(sumCur / sumMax);
                    _subUseCustomColor[0] = false;
                    subCount = 1;
                }
            }
            else
            {
                bool hasCmd = NemesisHumanUnit.TryGetBossHudInfo(
                    pPos, out _, out float bHp, out float bMaxHp, out float bSh, out float bShMax, out _, out bool pwrCut);
                bool inPhase3 = IsEncounterActive && CurrentPhase == BossEncounterPhase.Phase3_CommanderAndOrbital;

                if (hasCmd || (inPhase3 && _commanderBoss != null && _commanderBoss.Host != null))
                {
                    if (!hasCmd)
                    {
                        bHp = Mathf.Max(0f, _commanderBoss.Host.hp);
                        bMaxHp = Mathf.Max(1f, _commanderBoss.Host.maxHP);
                        bSh = 0f;
                        bShMax = 0f;
                        pwrCut = _hqSite != null && _hqSite.PowerCut;
                    }

                    key = "nemesis_p3";
                    title = pwrCut ? "铁幕总司令 [断电]" : "铁幕总司令";
                    curHp = bHp;
                    maxHp = Mathf.Max(1f, bMaxHp);
                    ticks = _commanderPhaseTicks;

                    if (bShMax > 1f)
                    {
                        _subLabels[subCount] = "护盾";
                        _subRatios[subCount] = Mathf.Clamp01(bSh / bShMax);
                        _subUseCustomColor[subCount] = true;
                        _subColors[subCount] = HUDTheme.info;
                        subCount++;
                    }

                    if (inPhase3)
                    {
                        if (_orbitalState == OrbitalLaserState.LockedFiring)
                        {
                            _subLabels[subCount] = "轨道炮!";
                            _subRatios[subCount] = 1f;
                            _subUseCustomColor[subCount] = true;
                            _subColors[subCount] = HUDTheme.danger;
                        }
                        else if (_orbitalState == OrbitalLaserState.Cooldown)
                        {
                            _subLabels[subCount] = "轨炮冷";
                            _subRatios[subCount] = Mathf.Clamp01(_orbitalStateTimer / OrbitalCooldownSec);
                            _subUseCustomColor[subCount] = true;
                            _subColors[subCount] = HUDTheme.info;
                        }
                        else if (_orbitalLockTimer > 0.05f)
                        {
                            _subLabels[subCount] = "锁定中";
                            _subRatios[subCount] = Mathf.Clamp01(_orbitalLockTimer / OrbitalLockRequiredSec);
                            _subUseCustomColor[subCount] = true;
                            _subColors[subCount] = HUDTheme.warn;
                        }
                        else
                        {
                            _subLabels[subCount] = "轨道炮";
                            _subRatios[subCount] = 0f;
                            _subUseCustomColor[subCount] = false;
                        }
                        subCount++;

                        int escAlive = CountAlivePhase3Escorts();
                        if (escAlive > 0)
                        {
                            int maxEsc = Mathf.Max(1, Mathf.Clamp(2 + _playerCount, 3, 5));
                            _subLabels[subCount] = $"亲卫{escAlive}";
                            _subRatios[subCount] = Mathf.Clamp01(escAlive / (float)maxEsc);
                            _subUseCustomColor[subCount] = false;
                            subCount++;
                        }
                    }
                }
            }

            if (key == null)
            {
                if (_vanillaBarOwned) ReleaseVanillaBossBar(bar);
                return false;
            }

            if (_savedSubFillColors == null && bar.subFill != null && bar.subFill.Length > 0)
            {
                _savedSubFillColors = new Color[bar.subFill.Length];
                for (int i = 0; i < bar.subFill.Length; i++)
                {
                    _savedSubFillColors[i] = bar.subFill[i] != null ? bar.subFill[i].color : HUDTheme.accent;
                }
            }

            bool switched = !_vanillaBarOwned || _lastVanillaBarKey != key;
            _vanillaBarOwned = true;
            _lastVanillaBarKey = key;

            bar.shown = null;
            bar.nameText.text = title;

            if (bar.phaseTicks != null)
            {
                for (int i = 0; i < bar.phaseTicks.Count; i++)
                {
                    var tk = bar.phaseTicks[i];
                    if (tk == null) continue;
                    bool on = ticks != null && i < ticks.Length;
                    tk.enabled = on;
                    if (on)
                    {
                        tk.rectTransform.anchoredPosition = new Vector2(ticks[i] * bar.fillWidth + 2f, 1f);
                    }
                }
            }

            float dt = Time.unscaledDeltaTime;
            bar.targetAlpha = 1f;
            bar.canvasGroup.alpha = Mathf.MoveTowards(bar.canvasGroup.alpha, 1f, dt / 0.3f);

            float ratio = Mathf.Clamp01(curHp / Mathf.Max(1f, maxHp));
            bar.fillRt.sizeDelta = new Vector2(ratio * bar.fillWidth, 8f);
            bar.fill.color = ratio <= 0.3f
                ? HUDTheme.danger
                : (ratio <= 0.6f ? HUDTheme.warn : HUDTheme.ok);

            bar.UpdateDamageRound(switched, curHp, maxHp, ratio, dt);

            if (bar.subBg != null && bar.subFill != null && bar.subLabel != null)
            {
                float subW = BossHealthBar.SubBarWidth > 1f ? BossHealthBar.SubBarWidth : 45f;
                int slots = Mathf.Min(bar.subBg.Length, Mathf.Min(bar.subFill.Length, bar.subLabel.Length));
                for (int i = 0; i < slots; i++)
                {
                    bool active = i < subCount;
                    if (bar.subBg[i] != null) bar.subBg[i].enabled = active;
                    if (bar.subFill[i] != null) bar.subFill[i].enabled = active;
                    if (bar.subLabel[i] != null) bar.subLabel[i].enabled = active;
                    if (active)
                    {
                        if (bar.subLabel[i] != null) bar.subLabel[i].text = _subLabels[i];
                        if (bar.subFill[i] != null)
                        {
                            bar.subFill[i].rectTransform.sizeDelta = new Vector2(Mathf.Clamp01(_subRatios[i]) * subW, 4f);
                            bar.subFill[i].color = _subUseCustomColor[i]
                                ? _subColors[i]
                                : (_savedSubFillColors != null && i < _savedSubFillColors.Length ? _savedSubFillColors[i] : HUDTheme.accent);
                        }
                    }
                }
            }

            return true;
        }

        internal static void DrawOffscreenGunshipIndicatorIfNeeded(Font font)
        {
            if (!IsEncounterActive) return;
            if (CurrentPhase != BossEncounterPhase.Phase2_MechAndGunship &&
                CurrentPhase != BossEncounterPhase.Phase2_GunshipCrashing)
                return;
            var gs = NemesisBossEntities.ActiveGunship;
            if (gs == null || !gs.Alive) return;
            EnsureHudStyles(font);
            DrawOffscreenGunshipIndicator(gs);
        }

        private static void DrawOffscreenGunshipIndicator(NemesisBossGunshipEntity gs)
        {
            if (gs == null || !gs.Alive || gs.Mode != NemesisBossGunshipEntity.GunshipFlightMode.Phase2CombatOrbit) return;
            try
            {
                Camera cam = null;
                try { cam = CameraControl.mainCam; } catch { }
                if (cam == null) cam = Camera.main;
                if (cam == null) return;

                Vector3 worldAir = new Vector3(gs.GroundPos.x, gs.GroundPos.y + gs.AltitudeY, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldAir);
                if (sp.z < 0f)
                {
                    sp.x = Screen.width - sp.x;
                    sp.y = Screen.height - sp.y;
                }
                float gx = sp.x;
                float gy = Screen.height - sp.y;
                if (gx >= 24f && gx <= Screen.width - 24f && gy >= 24f && gy <= Screen.height - 24f) return;

                Vector2 sc = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                Vector2 dir = new Vector2(gx - sc.x, gy - sc.y);
                if (dir.sqrMagnitude < 1f) dir = Vector2.up;
                dir.Normalize();

                float halfW = Screen.width * 0.5f - 84f;
                float halfH = Screen.height * 0.5f - 48f;
                float tx = Mathf.Abs(dir.x) > 1e-4f ? halfW / Mathf.Abs(dir.x) : 9999f;
                float ty = Mathf.Abs(dir.y) > 1e-4f ? halfH / Mathf.Abs(dir.y) : 9999f;
                float t = Mathf.Min(tx, ty);
                Vector2 edge = sc + dir * t;

                float distM = Vector2.Distance(new Vector2(cam.transform.position.x, cam.transform.position.y), gs.GroundPos);
                string arrow = Mathf.Abs(dir.x) >= Mathf.Abs(dir.y) ? (dir.x > 0f ? "▶" : "◀") : (dir.y < 0f ? "▲" : "▼");
                string lbl = $"{arrow} 炮艇机 {distM:F0}m";

                Rect box = new Rect(edge.x - 56f, edge.y - 14f, 112f, 28f);
                GUI.Box(box, "", _stPanel);
                GUI.Box(new Rect(box.x + 1f, box.y + 1f, 4f, box.height - 2f), "", _stRed);
                GUI.Box(new Rect(box.x + 8f, box.y + 3f, box.width - 10f, 22f), lbl, _stTitle);
            }
            catch { }
        }

        internal static void ResetAll()
        {
            CurrentPhase = BossEncounterPhase.Idle;
            _hqSite = null;
            _phase1Infantry.Clear();
            _phase2Reinforcements.Clear();
            _phase3Escorts.Clear();
            _commanderBoss = null;
            _commanderWasKilled = false;
            _phase1Wave2Pending = false;
            _phase1Wave2Timer = 0f;
            _phase1Wave2InfCount = 0;
            _phase1Wave2UgvCount = 0;
            _phase1Wave1Total = 0;
            _phase1PeakHpPool = 0f;
            _phase1TotalUgvInit = 0;
            _phase1TotalInfInit = 0;
            _lastAliveMechCount = 0;
            _phase3ReinforceTimer = 0f;
            _orbitalState = OrbitalLaserState.Scanning;
            _orbitalLockTimer = 0f;
            _orbitalStateTimer = 0f;
            _hasPrevPlayerPos = false;
            _orbitalBeamVisTimer = 0f;
            CleanupOrbitalVisuals();
            NemesisMechVfx.ClearAll();
            NemesisBossEntities.ClearAll();
            NemesisBossAudio.StopBossBgm();
            if (_vanillaBarOwned)
            {
                try { ReleaseVanillaBossBar(BossHealthBar._instance); } catch { _vanillaBarOwned = false; _lastVanillaBarKey = null; }
            }
        }
    }
}
