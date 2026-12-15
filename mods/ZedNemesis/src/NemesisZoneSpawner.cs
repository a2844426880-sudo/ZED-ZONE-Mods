using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace ZedNemesis
{
    public sealed class NemesisZoneAnchor : MonoBehaviour
    {
        internal static readonly List<NemesisZoneAnchor> ActiveAnchors = new List<NemesisZoneAnchor>(16);

        public string StrongholdId = "";
        public string DisplayNameCn = "武装据点";
        public int FactionIndex = (int)NemesisFaction.IronOrder;
        public int MinSurvivalDay = 5;
        public int SquadTier = 2;
        public float TriggerRadius = 56f;
        public float RespawnSeconds = 420f;
        private float _cooldownLeft;

        public NemesisZoneAnchor(IntPtr ptr) : base(ptr) { }

        public void Awake()
        {
            if (!ActiveAnchors.Contains(this)) ActiveAnchors.Add(this);
        }

        [HideFromIl2Cpp]
        internal void Configure(string id, string nameCn, NemesisFaction faction, int minDay, int tier, float triggerRadius, float respawnSec)
        {
            StrongholdId = id ?? "";
            DisplayNameCn = string.IsNullOrEmpty(nameCn) ? "武装据点" : nameCn;
            FactionIndex = (int)faction;
            MinSurvivalDay = Mathf.Max(1, minDay);
            SquadTier = Mathf.Clamp(tier, 1, 3);
            TriggerRadius = Mathf.Clamp(triggerRadius, 18f, 110f);
            RespawnSeconds = Mathf.Max(60f, respawnSec);
            _cooldownLeft = 0f;
            if (!ActiveAnchors.Contains(this)) ActiveAnchors.Add(this);
        }

        [HideFromIl2Cpp]
        internal void TickAnchor(float dt, int currentDay, Vector2 playerPos, NemesisManager mgr)
        {
            if (_cooldownLeft > 0f)
            {
                _cooldownLeft = Mathf.Max(0f, _cooldownLeft - dt);
                return;
            }
            if (currentDay < MinSurvivalDay || mgr == null) return;

            Vector2 anchorPos = transform.position;
            if (Vector2.Distance(playerPos, anchorPos) > TriggerRadius) return;

            _cooldownLeft = RespawnSeconds;
            NemesisFaction fac = (NemesisFaction)Mathf.Clamp(FactionIndex, 0, 3);
            int spawned = mgr.SpawnFactionSquadAtWorldPos(fac, SquadTier, anchorPos);
            if (spawned > 0)
            {
                NemesisManager.ShowAlertToast(
                    "【据点警戒】靠近[" + DisplayNameCn + "]，遭遇" + NemesisCatalog.GetFactionDisplayName(fac) + "驻守部队！",
                    true);
            }
        }

        public void OnDestroy()
        {
            ActiveAnchors.Remove(this);
        }
    }

    internal sealed class StrongholdSpec
    {
        public string Id;
        public string NameCn;
        public NemesisFaction Faction;
        public Vector2 Position;
        public int MinSurvivalDay;
        public int SquadTier;
        public float TriggerRadius;
        public float RespawnSeconds;
        public float CooldownLeft;
    }

    internal static class NemesisZoneSpawner
    {
        private static readonly List<StrongholdSpec> _strongholds = new List<StrongholdSpec>(16);
        private static bool _loadedJson;
        private static float _wildEncounterTimer = 18.0f;

        internal static void ResetTimers()
        {
            _wildEncounterTimer = 18.0f;
        }

        internal static void EnsureStrongholdsLoaded(string modDir)
        {
            if (_loadedJson) return;
            _loadedJson = true;
            if (string.IsNullOrEmpty(modDir)) return;

            string jsonPath = Path.Combine(modDir, "strongholds.json");
            if (!File.Exists(jsonPath)) return;

            try
            {
                string raw = File.ReadAllText(jsonPath);
                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("strongholds", out var arr) || arr.ValueKind != JsonValueKind.Array)
                {
                    return;
                }

                foreach (var el in arr.EnumerateArray())
                {
                    string id = el.TryGetProperty("id", out var pId) ? pId.GetString() : Guid.NewGuid().ToString("N");
                    string name = el.TryGetProperty("name_cn", out var pNm) ? pNm.GetString() : "武装据点";
                    string facStr = el.TryGetProperty("faction", out var pFc) ? pFc.GetString() : "IronOrder";
                    float x = el.TryGetProperty("x", out var pX) ? (float)pX.GetDouble() : 0f;
                    float y = el.TryGetProperty("y", out var pY) ? (float)pY.GetDouble() : 0f;
                    int minDay = el.TryGetProperty("min_day", out var pDay) ? pDay.GetInt32() : 5;
                    int tier = el.TryGetProperty("tier", out var pTier) ? pTier.GetInt32() : 2;
                    float radius = el.TryGetProperty("radius", out var pRad) ? (float)pRad.GetDouble() : 56f;
                    float respawn = el.TryGetProperty("respawn_sec", out var pRsp) ? (float)pRsp.GetDouble() : 420f;

                    NemesisFaction fac = NemesisFaction.IronOrder;
                    Enum.TryParse(facStr, true, out fac);

                    RegisterStronghold(new StrongholdSpec
                    {
                        Id = id,
                        NameCn = name,
                        Faction = fac,
                        Position = new Vector2(x, y),
                        MinSurvivalDay = Mathf.Max(1, minDay),
                        SquadTier = Mathf.Clamp(tier, 1, 3),
                        TriggerRadius = Mathf.Clamp(radius, 18f, 110f),
                        RespawnSeconds = Mathf.Max(60f, respawn),
                        CooldownLeft = 0f,
                    });
                }
                ZedNemesisPlugin.LogSource?.LogInfo("[ZedNemesis] Loaded custom strongholds.json entries: " + _strongholds.Count);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] strongholds.json parse warning: " + ex.Message);
            }
        }

        internal static void RegisterStronghold(StrongholdSpec spec)
        {
            if (spec == null) return;
            for (int i = 0; i < _strongholds.Count; i++)
            {
                if (string.Equals(_strongholds[i].Id, spec.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _strongholds[i] = spec;
                    return;
                }
            }
            _strongholds.Add(spec);
        }

        internal static int GetCurrentSurvivalDay(GameController gc)
        {
            if (gc == null || gc.gameData == null) return 1;
            return Mathf.Max(1, Mathf.FloorToInt(gc.gameData.inGameTime) + 1);
        }

        internal static bool IsSecondIsland(GameController gc)
        {
            if (gc == null || gc.gameData == null) return false;
            return gc.gameData.isOnSecondIsland || gc.gameData.activeIslandIndex >= 1;
        }

        /// <summary>
        /// Returns -1 = Safe zone (no wild spawns), 0 = Low tier, 1 = Mid tier, 2 = High danger (Military/Lab).
        /// </summary>
        internal static int ClassifyZoneDanger(GameController gc, Vector2 pos, out ChunkType chunkType)
        {
            chunkType = ChunkType.Field;
            if (InGameController.instance != null)
            {
                try
                {
                    if (InGameController.IsInPlayerBornSafeZone(pos))
                    {
                        chunkType = ChunkType.Born;
                        return -1;
                    }
                }
                catch { }
            }

            if (NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(pos))
            {
                chunkType = ChunkType.Field;
                return -1;
            }

            var mc = MapController.instance;
            if (mc != null)
            {
                try
                {
                    Vector2Int coord = mc.GetChunkCoordinateByPosition(pos);
                    var chunk = mc.GetChunkByCoordinate(coord);
                    if (chunk != null && chunk.chunkData != null)
                    {
                        chunkType = chunk.chunkData.chunkType;
                    }
                }
                catch { }
            }

            int danger;
            switch (chunkType)
            {
                case ChunkType.Born:
                case ChunkType.SafetyZone:
                case ChunkType.TradingCamp:
                case ChunkType.CargoShip_Front:
                case ChunkType.CargoShip_Middle:
                case ChunkType.CargoShip_Back:
                case ChunkType.Ocean:
                    return -1;

                case ChunkType.MilitaryBase:
                case ChunkType.Laboratory:
                case ChunkType.MilitoryFactory:
                case ChunkType.BioLab:
                case ChunkType.Fortress:
                case ChunkType.Armory:
                case ChunkType.NuclearPlant:
                case ChunkType.RadarStation:
                case ChunkType.SuperFab:
                case ChunkType.HordeCamp:
                case ChunkType.WeaponTestingGround:
                    danger = 2;
                    break;

                case ChunkType.Hospital:
                case ChunkType.GunShop:
                case ChunkType.CargoAirport:
                case ChunkType.CargoAirport_Runway:
                case ChunkType.EngineFactory:
                case ChunkType.AutoFactory:
                case ChunkType.Mall:
                case ChunkType.Port:
                case ChunkType.TrainStation:
                case ChunkType.Stadium:
                case ChunkType.CargoTransferStation:
                case ChunkType.MiningField:
                    danger = 1;
                    break;

                default:
                    danger = 0;
                    break;
            }

            if (IsSecondIsland(gc) && danger >= 0)
            {
                danger = Mathf.Min(2, danger + 1);
            }
            return danger;
        }

        internal static string FormatZoneStatusLabel(int danger, ChunkType ct)
        {
            if (danger < 0) return "安全区[" + ct + "] (绝对禁刷)";
            if (danger == 0) return "荒野低危[" + ct + "] (Tier 0)";
            if (danger == 1) return "工业/商业中危[" + ct + "] (Tier 1)";
            return "军事/禁区高危[" + ct + "] (Tier 2)";
        }

        internal static void Tick(float dt, GameController gc, HumanCharacterController player, NemesisManager mgr)
        {
            if (gc == null || player == null || player.deadFlag || mgr == null) return;

            // Always tick Iron Order Citadel Base Garrisons independently from Wild Encounters toggle
            NemesisIronCitadel.TickGarrisons(dt, gc, player);

            if (ZedNemesisPlugin.CfgEnableWildEncounters == null || !ZedNemesisPlugin.CfgEnableWildEncounters.Value) return;
            EnsureStrongholdsLoaded(ZedNemesisPlugin.ModDirectory);

            int liveTotal = NemesisUnitController.LiveUnits.Count + NemesisHumanUnit.LiveHumans.Count;
            if (liveTotal >= 10) return;

            Vector2 playerPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            int day = GetCurrentSurvivalDay(gc);

            // 1. Check scene NemesisZoneAnchor POI points (future custom strongholds)
            for (int i = NemesisZoneAnchor.ActiveAnchors.Count - 1; i >= 0; i--)
            {
                var anchor = NemesisZoneAnchor.ActiveAnchors[i];
                if (anchor != null) anchor.TickAnchor(dt, day, playerPos, mgr);
            }

            // 2. Check strongholds.json registered coordinates
            for (int i = 0; i < _strongholds.Count; i++)
            {
                var sh = _strongholds[i];
                if (sh.CooldownLeft > 0f)
                {
                    sh.CooldownLeft = Mathf.Max(0f, sh.CooldownLeft - dt);
                    continue;
                }
                if (day < sh.MinSurvivalDay) continue;
                if (Vector2.Distance(playerPos, sh.Position) <= sh.TriggerRadius)
                {
                    sh.CooldownLeft = sh.RespawnSeconds;
                    int spawned = mgr.SpawnFactionSquadAtWorldPos(sh.Faction, sh.SquadTier, sh.Position);
                    if (spawned > 0)
                    {
                        NemesisManager.ShowAlertToast(
                            "【据点警报】进入[" + sh.NameCn + "]，遭遇" + NemesisCatalog.GetFactionDisplayName(sh.Faction) + "守备队！",
                            true);
                    }
                    return;
                }
            }

            // 3. Natural day-gated + zone-gated wild spawns
            int danger = ClassifyZoneDanger(gc, playerPos, out _);
            if (danger < 0) return; // NEVER wild-spawn in safe zones

            int minDay = ZedNemesisPlugin.CfgMinWildSpawnDay != null
                ? Mathf.Clamp(ZedNemesisPlugin.CfgMinWildSpawnDay.Value, 1, 60)
                : 5;

            _wildEncounterTimer -= dt;
            if (_wildEncounterTimer > 0f) return;

            // Early game protection: Day 1..(minDay-1) never spawns in Tier 0 or Tier 1!
            if (day < minDay)
            {
                if (danger < 2)
                {
                    _wildEncounterTimer = 35f;
                    return;
                }

                // In Tier 2 military/lab zones before minDay: only rare 2-man outer guard patrol
                _wildEncounterTimer = 95f;
                if (UnityEngine.Random.value <= 0.35f)
                {
                    SpawnWildSingleSquad(gc, playerPos, NemesisFaction.IronOrder, 1, mgr,
                        "【禁区哨戒】高危军事/实验区域外围出现 2 名铁幕巡逻兵！");
                }
                return;
            }

            bool secondIsland = IsSecondIsland(gc);
            bool lateGame = (day >= minDay + 5) || secondIsland;
            bool allowSkirmish = ZedNemesisPlugin.CfgEnableWildFactionSkirmish == null || ZedNemesisPlugin.CfgEnableWildFactionSkirmish.Value;

            // Ultra-rare wild encounter cadence when manually enabled
            if (lateGame)
            {
                _wildEncounterTimer = danger >= 2 ? 210f : (danger == 1 ? 260f : 320f);
            }
            else
            {
                _wildEncounterTimer = danger >= 2 ? 240f : (danger == 1 ? 300f : 360f);
            }

            float skirmishProb = 0f;
            if (allowSkirmish)
            {
                if (lateGame) skirmishProb = danger >= 2 ? 0.45f : 0.32f;
                else if (danger >= 1) skirmishProb = 0.25f;
            }

            if (UnityEngine.Random.value < skirmishProb)
            {
                SpawnWildSkirmish(gc, playerPos, lateGame ? 2 : 1, mgr, day);
                return;
            }

            // Pick region-appropriate faction and tier
            int tier = 1;
            if (lateGame)
            {
                tier = danger >= 2 ? 3 : (danger == 1 ? (UnityEngine.Random.value < 0.45f ? 3 : 2) : 2);
            }
            else
            {
                tier = danger >= 1 ? 2 : 1;
            }

            NemesisFaction chosenFaction = PickFactionForZone(danger, day);
            string toast = "【雷达警报】附近出现[" + NemesisCatalog.GetFactionDisplayName(chosenFaction) + "] " + (tier >= 3 ? "精英重装小队！" : "战术巡逻组！");
            SpawnWildSingleSquad(gc, playerPos, chosenFaction, tier, mgr, toast);
        }

        private static NemesisFaction PickFactionForZone(int danger, int day)
        {
            bool suppressed = NemesisFactionDiplomacy.IsMadDogSuppressedByClearedBase(day);
            float r = UnityEngine.Random.value;
            NemesisFaction picked;
            if (danger >= 2)
            {
                if (r < 0.42f) picked = NemesisFaction.IronOrder;
                else if (r < 0.72f) picked = NemesisFaction.BiotechMutants;
                else if (r < 0.90f) picked = NemesisFaction.ObsidianMercs;
                else picked = NemesisFaction.MadDogRaiders;

                if (suppressed && picked == NemesisFaction.MadDogRaiders)
                    picked = NemesisFaction.IronOrder;
                return picked;
            }
            if (danger == 1)
            {
                if (r < 0.34f) picked = NemesisFaction.ObsidianMercs;
                else if (r < 0.62f) picked = NemesisFaction.IronOrder;
                else if (r < 0.80f) picked = NemesisFaction.MadDogRaiders;
                else picked = NemesisFaction.BiotechMutants;

                if (suppressed && picked == NemesisFaction.MadDogRaiders)
                    picked = NemesisFaction.ObsidianMercs;
                return picked;
            }

            if (r < 0.25f) picked = NemesisFaction.MadDogRaiders;
            else if (r < 0.63f) picked = NemesisFaction.ObsidianMercs;
            else if (r < 0.85f) picked = NemesisFaction.BiotechMutants;
            else picked = NemesisFaction.IronOrder;

            if (suppressed && picked == NemesisFaction.MadDogRaiders)
                picked = NemesisFaction.ObsidianMercs;
            return picked;
        }

        private static void SpawnWildSingleSquad(
            GameController gc,
            Vector2 playerPos,
            NemesisFaction faction,
            int tier,
            NemesisManager mgr,
            string toastMsg)
        {
            Vector2 center = PickWildPerimeterPoint(gc, playerPos, 24f, 30f);
            if (ClassifyZoneDanger(gc, center, out _) < 0) return;

            int n = mgr.SpawnFactionSquadAtWorldPos(faction, tier, center);
            if (n > 0)
            {
                NemesisManager.ShowAlertToast(toastMsg, true);
            }
        }

        private static void SpawnWildSkirmish(GameController gc, Vector2 playerPos, int tier, NemesisManager mgr, int day)
        {
            Vector2 center = PickWildPerimeterPoint(gc, playerPos, 25f, 32f);
            if (ClassifyZoneDanger(gc, center, out _) < 0) return;

            bool suppressed = NemesisFactionDiplomacy.IsMadDogSuppressedByClearedBase(day);
            NemesisFaction fA = (NemesisFaction)UnityEngine.Random.Range(0, 3);
            if (suppressed && fA == NemesisFaction.MadDogRaiders) fA = NemesisFaction.IronOrder;

            NemesisFaction fB = (NemesisFaction)UnityEngine.Random.Range(0, 4);
            if (suppressed && fB == NemesisFaction.MadDogRaiders) fB = NemesisFaction.BiotechMutants;
            if (fB == fA) fB = (NemesisFaction)(((int)fA + 1) % 4);
            if (suppressed && fB == NemesisFaction.MadDogRaiders) fB = (NemesisFaction)(((int)fB + 1) % 4);

            int a = mgr.SpawnFactionSquadAtWorldPos(fA, tier, center + new Vector2(-5.5f, 0f));
            int b = mgr.SpawnFactionSquadAtWorldPos(fB, tier, center + new Vector2(5.5f, 0f));
            if (a > 0 || b > 0)
            {
                NemesisManager.ShowAlertToast(
                    "【多方交火】侦测到[" + NemesisCatalog.GetFactionDisplayName(fA) + "]与[" +
                    NemesisCatalog.GetFactionDisplayName(fB) + "]在前方发生武装冲突！",
                    false);
            }
        }

        private static Vector2 PickWildPerimeterPoint(GameController gc, Vector2 center, float minR, float maxR)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float ang = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(minR, maxR);
                Vector2 p = center + new Vector2(Mathf.Cos(ang) * dist, Mathf.Sin(ang) * dist);
                if (ClassifyZoneDanger(gc, p, out _) >= 0)
                {
                    return p;
                }
            }
            float fallbackAng = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
            return center + new Vector2(Mathf.Cos(fallbackAng) * minR, Mathf.Sin(fallbackAng) * minR);
        }
    }
}
