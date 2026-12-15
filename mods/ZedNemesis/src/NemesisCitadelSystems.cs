using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedNemesis
{
    public sealed class NemesisCitadelRuntime : MonoBehaviour
    {
        public NemesisCitadelRuntime(IntPtr ptr) : base(ptr) { }

        private sealed class SearchlightVisual
        {
            public SearchlightAnchor Anchor;
            public IronCitadelSite Site;
            public GameObject Root;
            public SpriteRenderer MastSr;
            public MeshRenderer ConeMr;
            public Mesh ConeMesh;
            public MeshRenderer InnerConeMr;
            public Mesh InnerConeMesh;
            public LineRenderer RimLr;
            public GameObject SpotLightGo;
            public Light2D SpotLight;
            public float SweepPhase;
            public float CurrentAngleDeg;
            public float CurrentPitchDeg;
        }

        private sealed class PowerGenVisual
        {
            public IronCitadelSite Site;
            public GameObject Root;
            public SpriteRenderer IconSr;
        }

        internal static NemesisCitadelRuntime Instance { get; private set; }
        internal static bool IsActivelySpottedBySearchlight { get; private set; }
        private static bool _loggedSearchlightLitOnce;

        private readonly Dictionary<string, SearchlightVisual> _slVisuals = new Dictionary<string, SearchlightVisual>();
        private readonly Dictionary<string, PowerGenVisual> _pgVisuals = new Dictionary<string, PowerGenVisual>();

        private float _scanTimer;
        private float _syncDestroyTimer;
        private float _exposureProgress;
        private IronCitadelSite _nearbyPowerSite;

        // Lightweight GUI styles (no GUI.DrawTexture, no new RectOffset)
        private bool _hudReady;
        private Texture2D _hudDarkTex;
        private Texture2D _hudAmberTex;
        private Texture2D _hudRedTex;
        private GUIStyle _hudBoxStyle;
        private GUIStyle _hudTrackStyle;
        private GUIStyle _hudAmberFillStyle;
        private GUIStyle _hudRedFillStyle;
        private GUIStyle _hudLabelStyle;

        public void Awake()
        {
            Instance = this;
        }

        public void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _loggedSearchlightLitOnce = false;
            CleanupAllVisuals();
        }

        public void Update()
        {
            if (Time.timeScale <= 0.001f) return;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.deadFlag)
            {
                _exposureProgress = 0f;
                _nearbyPowerSite = null;
                return;
            }

            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
            {
                HideAllVisuals();
                return;
            }

            float dt = Time.deltaTime;
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            bool isNight = IsNightOrDusk();

            _syncDestroyTimer -= dt;
            if (_syncDestroyTimer <= 0f)
            {
                _syncDestroyTimer = 1.20f;
                SyncVanillaDestructibles(pPos);
            }

            UpdateSearchlights(dt, player, pPos, isNight);
            UpdatePowerGenerators(pPos);
            NemesisTacticalProps.Tick(dt, pPos);
            NemesisCitadelBuildings.Tick(dt, pPos);
            NemesisVoxelFortressBuilder.Tick(dt, pPos);

            if (_nearbyPowerSite != null && !_nearbyPowerSite.PowerCut && Input.GetKeyDown(KeyCode.F))
            {
                TriggerSiteBlackout(_nearbyPowerSite, _nearbyPowerSite.PowerGenWorldPos);
                _nearbyPowerSite = null;
            }
        }

        [HideFromIl2Cpp]
        internal static float GetAmbientGlobalIntensity()
        {
            try
            {
                var tc = TimeController.instance;
                if (tc != null)
                {
                    if (tc.globalLight != null)
                    {
                        Color c = tc.globalLight.color;
                        float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                        return Mathf.Clamp01(tc.globalLight.intensity * Mathf.Clamp01(lum));
                    }
                    return Mathf.Clamp01(tc.globalLight2DIntensity);
                }
            }
            catch { }

            try
            {
                var lm = LightingManager.instance;
                if (lm != null) return Mathf.Clamp01(lm.globalIntensity);
            }
            catch { }

            try
            {
                var gd = GameController.instance?.gameData;
                if (gd != null)
                {
                    float t = gd.inGameTime;
                    float frac = t - Mathf.Floor(t);
                    if (frac < 0f) frac += 1f;
                    if (frac < 0.23f || frac >= 0.77f) return 0.18f;
                    if (frac < 0.30f) return Mathf.Lerp(0.18f, 0.92f, (frac - 0.23f) / 0.07f);
                    if (frac > 0.70f) return Mathf.Lerp(0.92f, 0.18f, (frac - 0.70f) / 0.07f);
                    return 0.95f;
                }
            }
            catch { }
            return 1.0f;
        }

        [HideFromIl2Cpp]
        internal static bool IsNightOrDusk()
        {
            try
            {
                var tc = TimeController.instance;
                if (tc != null && tc.allLightOpenFlag) return true;
            }
            catch { }

            if (GetAmbientGlobalIntensity() < 0.62f) return true;

            try
            {
                var gd = GameController.instance?.gameData;
                if (gd != null)
                {
                    float t = gd.inGameTime;
                    float frac = t - Mathf.Floor(t);
                    if (frac < 0f) frac += 1f;
                    if (frac < 0.25f || frac >= 0.74f) return true;
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private void UpdateSearchlights(float dt, HumanCharacterController player, Vector2 pPos, bool isNight)
        {
            _scanTimer -= dt;
            bool doDetect = _scanTimer <= 0f;
            if (doDetect) _scanTimer = 0.08f;

            float ambientInt = GetAmbientGlobalIntensity();
            bool exposedThisTick = false;
            IronCitadelSite exposedSite = null;

            for (int sIdx = 0; sIdx < NemesisIronCitadel.CurrentSites.Count; sIdx++)
            {
                var site = NemesisIronCitadel.CurrentSites[sIdx];
                if (site == null || site.AbortedByPlayerBase) continue;

                float maxVisDist = 78f;
                float distToSite = Vector2.Distance(pPos, site.GetWorldCenter());
                bool siteInView = distToSite <= (site.Kind == CitadelSiteKind.CitadelHq2x2 ? 125f : maxVisDist);

                for (int i = 0; i < site.Searchlights.Count; i++)
                {
                    var sl = site.Searchlights[i];
                    if (sl == null) continue;

                    if (!siteInView || sl.Destroyed)
                    {
                        if (siteInView && sl.Destroyed)
                        {
                            if (NemesisTacticalProps.TryGetWatchtowerRuntime(site, sl.Id, out var deadRig, out bool deadFlash))
                            {
                                deadRig.UpdateAndRender(
                                    0f, 0f, WatchtowerLampMode.Off, WatchtowerBeaconMode.Off,
                                    true, deadFlash, ambientInt, Time.time);
                            }
                        }

                        if (_slVisuals.TryGetValue(sl.Id, out var hiddenVis) && hiddenVis.Root != null)
                        {
                            if (sl.Destroyed)
                            {
                                DestroySearchlightVisual(sl.Id);
                            }
                            else if (hiddenVis.Root.activeSelf)
                            {
                                if (hiddenVis.SpotLightGo != null) hiddenVis.SpotLightGo.SetActive(false);
                                hiddenVis.Root.SetActive(false);
                            }
                        }
                        continue;
                    }

                    var vis = GetOrCreateSearchlightVisual(site, sl);
                    if (vis == null || vis.Root == null) continue;
                    if (!vis.Root.activeSelf) vis.Root.SetActive(true);

                    bool suppressed = site.IsSecuritySuppressed();
                    if (!site.PowerCut && !suppressed)
                    {
                        float speedScale = isNight ? (site.AlarmActive ? 1.35f : 1.0f) : 0.42f;
                        vis.SweepPhase += dt * sl.SweepSpeed * speedScale;
                        vis.CurrentAngleDeg = sl.BaseAngleDeg + Mathf.Sin(vis.SweepPhase) * sl.SweepHalfDeg;
                        vis.CurrentPitchDeg = isNight
                            ? (site.AlarmActive ? 24.5f + Mathf.Sin(vis.SweepPhase * 1.6f) * 3.0f : 22.0f + Mathf.Sin(vis.SweepPhase * 1.15f) * 3.5f)
                            : (18.5f + Mathf.Sin(vis.SweepPhase * 0.7f) * 2.5f);
                    }

                    bool coneOn = isNight && !site.PowerCut && !suppressed && !sl.Destroyed;
                    WatchtowerLampMode lampMode = !coneOn
                        ? WatchtowerLampMode.Off
                        : (site.AlarmActive ? WatchtowerLampMode.Alarm : WatchtowerLampMode.On);

                    WatchtowerBeaconMode beaconMode = suppressed
                        ? (Mathf.Sin(Time.time * 2.2f + sl.Phase) > 0.25f ? WatchtowerBeaconMode.Amber : WatchtowerBeaconMode.Off)
                        : (!coneOn
                            ? WatchtowerBeaconMode.Off
                            : (site.AlarmActive
                                ? ((((int)(Time.time * 6f)) & 1) == 0 ? WatchtowerBeaconMode.Red : WatchtowerBeaconMode.Off)
                                : (Mathf.Sin(Time.time * 3.8f + sl.Phase) > -0.25f ? WatchtowerBeaconMode.Amber : WatchtowerBeaconMode.Off)));

                    Vector2 lampMouth = new Vector2(0f, 8.18f);
                    if (NemesisTacticalProps.TryGetWatchtowerRuntime(site, sl.Id, out var rig3d, out bool hitFlashing))
                    {
                        rig3d.UpdateAndRender(
                            vis.CurrentAngleDeg,
                            vis.CurrentPitchDeg,
                            lampMode,
                            beaconMode,
                            false,
                            hitFlashing,
                            ambientInt,
                            Time.time);
                        lampMouth = rig3d.ComputeLampMouthOffset2D(vis.CurrentAngleDeg, vis.CurrentPitchDeg);
                    }

                    if (vis.MastSr != null)
                    {
                        vis.MastSr.enabled = !sl.Destroyed && !site.PowerCut && !suppressed;
                        if (vis.MastSr.enabled)
                        {
                            vis.MastSr.transform.localPosition = new Vector3(lampMouth.x, lampMouth.y, 0f);
                            float warnPulse = site.AlarmActive
                                ? (0.5f + 0.5f * Mathf.Sin(Time.time * 14f))
                                : (isNight ? (0.45f + 0.35f * Mathf.Sin(Time.time * 3.5f + sl.Phase)) : 0.18f);
                            vis.MastSr.color = site.AlarmActive
                                ? new Color(1.0f, 0.20f, 0.16f, warnPulse)
                                : new Color(1.0f, 0.85f, 0.42f, warnPulse * 0.68f);
                        }
                    }

                    if (vis.ConeMr != null) vis.ConeMr.enabled = coneOn;
                    if (vis.InnerConeMr != null) vis.InnerConeMr.enabled = coneOn;
                    if (vis.RimLr != null) vis.RimLr.enabled = coneOn;

                    bool useRealLight2d = coneOn &&
                        (ZedNemesisPlugin.CfgEnableSearchlightRealLight2D == null || ZedNemesisPlugin.CfgEnableSearchlightRealLight2D.Value);
                    if (useRealLight2d && (vis.SpotLightGo == null || vis.SpotLight == null) && vis.Root != null)
                    {
                        (vis.SpotLightGo, vis.SpotLight) = CreateSearchlightSpotLight(vis.Root.transform, sl.Id);
                    }
                    if (vis.SpotLightGo != null)
                    {
                        bool wasOff = !vis.SpotLightGo.activeSelf;
                        if (vis.SpotLightGo.activeSelf != useRealLight2d)
                            vis.SpotLightGo.SetActive(useRealLight2d);
                        if (useRealLight2d && vis.SpotLight != null)
                        {
                            if (!vis.SpotLight.enabled) vis.SpotLight.enabled = true;
                            Vector2 lightGroundPos = Vector2.Lerp(Vector2.zero, lampMouth, 0.18f);
                            vis.SpotLightGo.transform.localPosition = new Vector3(lightGroundPos.x, lightGroundPos.y, 0f);
                            vis.SpotLightGo.transform.rotation = Quaternion.Euler(0f, 0f, vis.CurrentAngleDeg - 90f);
                            float nightScale = Mathf.Clamp((0.72f - ambientInt) / 0.42f, 0.65f, 1.0f);
                            if (site.AlarmActive)
                            {
                                float p = 0.72f + 0.28f * Mathf.Sin(Time.time * 12f);
                                vis.SpotLight.color = new Color(1.0f, 0.22f, 0.16f, 1f);
                                vis.SpotLight.intensity = 1.38f * p * nightScale;
                            }
                            else
                            {
                                vis.SpotLight.color = new Color(1.0f, 0.92f, 0.72f, 1f);
                                vis.SpotLight.intensity = 1.25f * nightScale;
                            }
                            vis.SpotLight.volumeIntensity = 0f;
                            if (wasOff) RebuildLight2DGeometry(vis.SpotLight);
                            if (!_loggedSearchlightLitOnce)
                            {
                                _loggedSearchlightLitOnce = true;
                                int layerCnt = vis.SpotLight.m_ApplyToSortingLayers != null ? vis.SpotLight.m_ApplyToSortingLayers.Length : 0;
                                bool allLightOpen = false;
                                try { allLightOpen = TimeController.instance != null && TimeController.instance.allLightOpenFlag; } catch { }
                                ZedNemesisPlugin.LogSource?.LogInfo(
                                    $"[ZedNemesis] 钢铁秩序探照灯夜间已点亮: site={site.SiteId}, sl={sl.Id}, ambient={ambientInt:F2}, allLightOpen={allLightOpen}, intensity={vis.SpotLight.intensity:F2}, layers={layerCnt}");
                            }
                        }
                    }

                    if (coneOn)
                    {
                        UpdateSearchlightConeGeometry(vis, lampMouth, site.AlarmActive);
                        if (doDetect && IsPlayerInsideBeam(sl, vis.CurrentAngleDeg, pPos, 19.5f, 17f, player))
                        {
                            exposedThisTick = true;
                            exposedSite = site;
                        }
                    }
                }
            }

            if (doDetect)
            {
                IsActivelySpottedBySearchlight = exposedThisTick && exposedSite != null;
                if (exposedThisTick && exposedSite != null)
                {
                    if (NemesisFactionDiplomacy.WantedStars > 0)
                    {
                        exposedSite.AlarmActive = true;
                        exposedSite.AlarmExpireTime = Mathf.Max(exposedSite.AlarmExpireTime, Time.time + 28f);
                        _exposureProgress = 0f;
                    }
                    else
                    {
                        _exposureProgress = Mathf.Min(1f, _exposureProgress + 0.16f);
                        if (_exposureProgress >= 1f)
                        {
                            _exposureProgress = 0f;
                            TriggerSiteAlarm(exposedSite, pPos);
                        }
                    }
                }
                else
                {
                    _exposureProgress = Mathf.Max(0f, _exposureProgress - 0.09f);
                }
            }
        }

        [HideFromIl2Cpp]
        private static bool IsPlayerInsideBeam(
            SearchlightAnchor sl, float angleDeg, Vector2 pPos, float range, float halfAngleDeg, HumanCharacterController player)
        {
            if (player != null && NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(pPos, player.standVz))
                return false;

            Vector2 delta = pPos - sl.WorldPos;
            float dist = delta.magnitude;
            if (dist > range || dist < 0.8f) return false;

            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 aimDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            float dot = Vector2.Dot(aimDir, delta / dist);
            if (dot < Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad)) return false;

            return NemesisCombatEffects.HasLineOfSight(sl.WorldPos, pPos);
        }

        [HideFromIl2Cpp]
        private void UpdatePowerGenerators(Vector2 pPos)
        {
            _nearbyPowerSite = null;
            for (int i = 0; i < NemesisIronCitadel.CurrentSites.Count; i++)
            {
                var site = NemesisIronCitadel.CurrentSites[i];
                if (site == null || site.AbortedByPlayerBase) continue;

                float d = Vector2.Distance(pPos, site.PowerGenWorldPos);
                if (!site.PowerCut && d <= 3.4f)
                {
                    _nearbyPowerSite = site;
                }

                bool show = d <= 75f;
                if (show)
                {
                    var pv = GetOrCreatePowerGenVisual(site);
                    if (pv != null && pv.Root != null)
                    {
                        if (!pv.Root.activeSelf) pv.Root.SetActive(true);
                        if (pv.IconSr != null)
                        {
                            if (site.PowerCut)
                            {
                                pv.IconSr.color = new Color(0.45f, 0.45f, 0.48f, 0.65f);
                            }
                            else
                            {
                                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 4.5f);
                                pv.IconSr.color = new Color(1.0f, 0.85f * pulse, 0.25f, 0.92f);
                            }
                        }
                    }
                }
                else if (_pgVisuals.TryGetValue(site.SiteId, out var hidden) && hidden.Root != null && hidden.Root.activeSelf)
                {
                    hidden.Root.SetActive(false);
                }
            }
        }

        [HideFromIl2Cpp]
        private void SyncVanillaDestructibles(Vector2 pPos)
        {
            try
            {
                bool anyNearbyTarget = false;
                for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
                {
                    var site = NemesisIronCitadel.CurrentSites[s];
                    if (site == null || site.AbortedByPlayerBase) continue;
                    if (Vector2.Distance(pPos, site.GetWorldCenter()) > 135f) continue;
                    if (!site.PowerCut)
                    {
                        anyNearbyTarget = true;
                        break;
                    }
                    for (int k = 0; k < site.Searchlights.Count; k++)
                    {
                        if (site.Searchlights[k] != null && !site.Searchlights[k].Destroyed)
                        {
                            anyNearbyTarget = true;
                            break;
                        }
                    }
                    if (anyNearbyTarget) break;
                }
                if (!anyNearbyTarget) return;

                var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                if (all == null) return;

                // Track seen live objects matching our guids
                for (int i = 0; i < all.Length; i++)
                {
                    var to = all[i];
                    if (to == null || to.objectData == null) continue;
                    string guid = to.objectData.terrainObejctGUID;
                    if (string.IsNullOrEmpty(guid)) continue;

                    bool broken = to.isDestroyed || to.objectData.hp <= 0f;
                    if (!broken) continue;

                    if (guid.StartsWith("nemesis_pwr_", StringComparison.Ordinal))
                    {
                        for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
                        {
                            var site = NemesisIronCitadel.CurrentSites[s];
                            if (site != null && !site.PowerCut && site.PowerGenGuid == guid)
                            {
                                TriggerSiteBlackout(site, site.PowerGenWorldPos);
                            }
                        }
                    }
                    else
                    {
                        for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
                        {
                            var site = NemesisIronCitadel.CurrentSites[s];
                            if (site == null) continue;
                            for (int k = 0; k < site.Searchlights.Count; k++)
                            {
                                var sl = site.Searchlights[k];
                                if (sl != null && !sl.Destroyed && sl.Id == guid)
                                {
                                    DestroySingleSearchlight(site, sl);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        internal static void TryDamageStructuresFromExplosion(Vector2 center, float radius, float dmg)
        {
            if (dmg < 35f) return;
            for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
            {
                var site = NemesisIronCitadel.CurrentSites[s];
                if (site == null || site.AbortedByPlayerBase) continue;

                // Searchlights break easily under explosive blasts
                for (int i = 0; i < site.Searchlights.Count; i++)
                {
                    var sl = site.Searchlights[i];
                    if (sl == null || sl.Destroyed) continue;
                    if (Vector2.Distance(center, sl.WorldPos) <= radius + 1.4f)
                    {
                        if (Instance != null) Instance.DestroySingleSearchlight(site, sl);
                        else sl.Destroyed = true;
                    }
                }

                // Main Power Substation can be blown up by heavy explosions
                if (!site.PowerCut && Vector2.Distance(center, site.PowerGenWorldPos) <= radius + 1.6f && dmg >= 75f)
                {
                    if (Instance != null) Instance.TriggerSiteBlackout(site, site.PowerGenWorldPos);
                    else
                    {
                        site.PowerCut = true;
                        NemesisIronCitadel.UnlockSiteVaults(site);
                        NemesisIronCitadel.SaveWorldPlan();
                    }
                }
            }
        }

        internal static bool TryDamageSearchlightAtPoint(Vector2 hitPos, float dmg)
        {
            for (int s = 0; s < NemesisIronCitadel.CurrentSites.Count; s++)
            {
                var site = NemesisIronCitadel.CurrentSites[s];
                if (site == null || site.AbortedByPlayerBase) continue;
                for (int i = 0; i < site.Searchlights.Count; i++)
                {
                    var sl = site.Searchlights[i];
                    if (sl == null || sl.Destroyed) continue;
                    if (Vector2.Distance(hitPos, sl.WorldPos) <= 1.6f && dmg >= 28f)
                    {
                        if (Instance != null) Instance.DestroySingleSearchlight(site, sl);
                        else sl.Destroyed = true;
                        return true;
                    }
                }
            }
            return false;
        }

        internal static void OnWatchtowerPropDestroyed(IronCitadelSite site, SearchlightAnchor sl, Vector2 pos)
        {
            if (sl != null)
            {
                sl.Destroyed = true;
                if (Instance != null) Instance.DestroySearchlightVisual(sl.Id);
            }
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
            NemesisCombatEffects.SpawnVoltArc(pos, pos + new Vector2(0f, 1.4f), 0.40f, layer, sortId);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pos, 0.70f);
            NemesisManager.Instance?.ShowBannerToast("钢铁高架探照灯哨塔已摧毁，防空盲区开启！", 3.6f);
        }

        [HideFromIl2Cpp]
        private void DestroySingleSearchlight(IronCitadelSite site, SearchlightAnchor sl)
        {
            if (sl == null || sl.Destroyed) return;
            sl.Destroyed = true;
            NemesisIronCitadel.SaveWorldPlan();
            DestroySearchlightVisual(sl.Id);

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
            NemesisCombatEffects.SpawnVoltArc(sl.WorldPos, sl.WorldPos + new Vector2(0f, 0.9f), 0.35f, layer, sortId);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, sl.WorldPos, 0.65f);
            NemesisManager.Instance?.ShowBannerToast("钢铁探照灯被击毁，该区域防空盲区已打开！", 3.5f);
        }

        internal static void TriggerSiteAlarm(
            IronCitadelSite site,
            Vector2 intrudePos,
            bool allowWhenPowerCut = false,
            bool reportCrime = true)
        {
            if (site == null) return;
            if (site.PowerCut && !allowWhenPowerCut) return;

            bool wasActive = site.AlarmActive;
            site.AlarmActive = true;
            site.AlarmExpireTime = Time.time + 28f;

            if (!site.PowerCut)
            {
                try
                {
                    var ac = AlarmController.instance;
                    if (ac != null)
                    {
                        Vector2 wc = site.GetWorldCenter();
                        ac.StartNetMirroredAlarm(ac.transform, new Vector3(wc.x, wc.y, 0f), 16f, null, true);
                    }
                }
                catch { }
            }

            var player = GameController.instance?.playerCharacter;
            if (reportCrime && player != null && !player.deadFlag)
            {
                Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                    ? (Vector2)player.drivingVehicle.transform.position
                    : (Vector2)player.transform.position;
                if (Vector2.Distance(pPos, intrudePos) <= 7.5f || site.IsWorldPosInsideCompoundYard(pPos))
                {
                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                        2, 28,
                        site.PowerCut ? $"闯入 {site.DisplayName} 被残存守军发现" : $"触发 {site.DisplayName} 探照灯防空警报",
                        intrudePos, bypassDebounce: true);
                }
            }
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu == null || !hu.IsAlive) continue;
                if (hu.SiteId == site.SiteId || (hu.Host != null && site.ContainsWorldPos(hu.Host.transform.position, 14f)))
                {
                    hu.TriggerRedCombatFromAlarm(player, intrudePos);
                }
            }
            for (int i = 0; i < NemesisUnitController.LiveUnits.Count; i++)
            {
                var mut = NemesisUnitController.LiveUnits[i];
                if (mut == null || mut.IsDeadOrDying() || mut.GetDef()?.Kind != NemesisKind.IronWarHound) continue;
                var mHost = mut.GetHost();
                if (mut.SiteId == site.SiteId || (mHost != null && site.ContainsWorldPos(mHost.transform.position, 14f)))
                {
                    mut.TriggerRedCombatFromAlarm(player, intrudePos);
                }
            }
            NemesisTacticalProps.TriggerSiteWatchtowerSnipersAlarm(site);

            if (!wasActive)
            {
                if (!site.PowerCut)
                {
                    int drones = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 4 : 2;
                    Vector2 wc = site.GetWorldCenter();
                    int pVz = player != null ? player.standVz : 0;
                    float dScale = ZedNemesisPlugin.CfgGlobalDamageScale != null ? ZedNemesisPlugin.CfgGlobalDamageScale.Value : 1.0f;
                    for (int d = 0; d < drones; d++)
                    {
                        float ang = (d * 360f / drones) * Mathf.Deg2Rad;
                        Vector2 sp = intrudePos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 14f;
                        sp = Vector2.Lerp(wc, sp, 0.6f);
                        NemesisKamikazeDrone.Spawn(sp, pVz, dScale, NemesisCatalog.CampIronOrder, null, player);
                    }

                    NemesisManager.Instance?.ShowBannerToast(
                        $"【防空红警】触发 {site.DisplayName} 探照灯警戒！全区守军进入战备并释放自爆无人机群！", 5.5f);
                }
                else
                {
                    NemesisManager.Instance?.ShowBannerToast(
                        $"【基地遇袭警报】虽然配电已断，但 {site.DisplayName} 活着的铁幕守军发现了你的行踪并展开围剿！", 5.0f);
                }
            }
        }

        [HideFromIl2Cpp]
        internal void TriggerSiteBlackout(IronCitadelSite site, Vector2 pos, bool silentSwitch = false)
        {
            if (site == null || site.PowerCut) return;
            site.PowerCut = true;
            site.AlarmActive = false;
            NemesisIronCitadel.UnlockSiteVaults(site);
            NemesisIronCitadel.SaveWorldPlan();

            // Notify any live Iron Commander Boss in this site
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var hu = NemesisHumanUnit.LiveHumans[i];
                if (hu != null && hu.IsAlive && hu.SiteId == site.SiteId)
                {
                    hu.OnSitePowerBlackout();
                }
            }

            if (silentSwitch)
            {
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, pos, 0.42f);
                string extraSilent = site.Kind == CitadelSiteKind.CitadelHq2x2
                    ? "全区探照灯与防盗激光已瘫痪、金库解锁、司令外骨骼护盾骤降60%！"
                    : "全区探照灯与防盗激光已静默离线、军械密码箱已供电解锁！";
                NemesisManager.Instance?.ShowBannerToast($"【静默拉闸】已悄然切断 {site.DisplayName} 配电总闸！{extraSilent}", 5.8f);
                return;
            }

            var blackoutPlayer = GameController.instance?.playerCharacter;
            if (blackoutPlayer != null && !blackoutPlayer.deadFlag)
            {
                Vector2 bp = (blackoutPlayer.isDriving && blackoutPlayer.drivingVehicle != null)
                    ? (Vector2)blackoutPlayer.drivingVehicle.transform.position
                    : (Vector2)blackoutPlayer.transform.position;
                if (Vector2.Distance(bp, pos) <= 45f)
                {
                    NemesisFactionDiplomacy.ReportPlayerCrimeAgainstIronOrder(
                        4, 55, $"摧毁 {site.DisplayName} 主配电枢纽导致基地瘫痪", pos, bypassDebounce: true);
                }
            }

            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);
            NemesisCombatEffects.SpawnVoltArc(pos, pos + new Vector2(0f, 1.3f), 0.55f, layer, sortId);
            NemesisCombatEffects.SpawnVoltArc(pos - new Vector2(0.7f, 0f), pos + new Vector2(0.7f, 0.5f), 0.55f, layer, sortId);
            NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipEmpBlast, pos, 0.90f);

            string extra = site.Kind == CitadelSiteKind.CitadelHq2x2
                ? "全区探照灯瘫痪、金库解锁、铁幕总司令外骨骼护盾削减60%！"
                : "全区探照灯瘫痪、军械密码箱已供电解锁！";
            NemesisManager.Instance?.ShowBannerToast($"【高压断电】已摧毁 {site.DisplayName} 配电枢纽！{extra}", 6.0f);
        }

        [HideFromIl2Cpp]
        internal static Il2CppStructArray<int> BuildSafeLight2DSortingLayers(Il2CppStructArray<int> templateLayers)
        {
            var ids = new List<int>(16);
            if (templateLayers != null)
            {
                for (int i = 0; i < templateLayers.Length; i++)
                {
                    int id = templateLayers[i];
                    if (!ids.Contains(id)) ids.Add(id);
                }
            }
            if (!ids.Contains(0)) ids.Add(0);

            try
            {
                var allLayers = SortingLayer.layers;
                if (allLayers != null)
                {
                    for (int i = 0; i < allLayers.Length; i++)
                    {
                        var sl = allLayers[i];
                        string nm = sl.name ?? string.Empty;
                        if (string.Equals(nm, "Roof", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(nm, "Bake", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (!ids.Contains(sl.id)) ids.Add(sl.id);
                    }
                }
            }
            catch { }

            if (ids.Count > 0) return (Il2CppStructArray<int>)ids.ToArray();
            if (templateLayers != null && templateLayers.Length > 0) return templateLayers;
            return (Il2CppStructArray<int>)new int[] { 0 };
        }

        [HideFromIl2Cpp]
        internal static void RebuildLight2DGeometry(Light2D l2d)
        {
            if (l2d == null) return;
            try
            {
                l2d.MarkForUpdate();
                l2d.UpdateMesh(true);
                l2d.UpdateBoundingSphere();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static GameObject TryCloneLightTemplate(GameObject tplGo, Transform parent, string objName, out Light2D outComp)
        {
            outComp = null;
            if (tplGo == null) return null;
            try
            {
                if (tplGo.GetComponent<Light2D>() == null) return null;
                var go = UnityEngine.Object.Instantiate(tplGo);
                if (go == null) return null;
                go.SetActive(false);
                go.name = objName;
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                for (int i = go.transform.childCount - 1; i >= 0; i--)
                {
                    var ch = go.transform.GetChild(i);
                    if (ch != null) UnityEngine.Object.Destroy(ch.gameObject);
                }

                var comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    var c = comps[i];
                    if (c == null) continue;
                    if (c.TryCast<Transform>() == null && c.TryCast<Light2D>() == null)
                    {
                        UnityEngine.Object.Destroy(c);
                    }
                }

                outComp = go.GetComponent<Light2D>();
                if (outComp == null)
                {
                    UnityEngine.Object.Destroy(go);
                    return null;
                }
                return go;
            }
            catch
            {
                outComp = null;
                return null;
            }
        }

        [HideFromIl2Cpp]
        internal static (GameObject, Light2D) CreateSafeClonedPointLight2D(Transform parent, string objName)
        {
            GameObject lightGo = null;
            Light2D l2d = null;

            string[] resPaths = { "FX/URPLight2D", "FX/CharacterDefaultLight" };
            for (int r = 0; r < resPaths.Length && l2d == null; r++)
            {
                try
                {
                    var pf = Resources.Load<GameObject>(resPaths[r]);
                    if (pf != null) lightGo = TryCloneLightTemplate(pf, parent, objName, out l2d);
                }
                catch { }
            }

            if (l2d == null)
            {
                try
                {
                    var fl = GameController.instance?.playerCharacter?.handFlashLight;
                    if (fl != null) lightGo = TryCloneLightTemplate(fl.gameObject, parent, objName, out l2d);
                }
                catch { }
            }

            if (l2d == null)
            {
                try
                {
                    var sceneLights = UnityEngine.Object.FindObjectsOfType<Light2D>();
                    if (sceneLights != null)
                    {
                        for (int i = 0; i < sceneLights.Length; i++)
                        {
                            var sl = sceneLights[i];
                            if (sl == null || sl.lightType == Light2D.LightType.Global) continue;
                            var arr = sl.m_ApplyToSortingLayers;
                            if (arr == null || arr.Length == 0) continue;
                            lightGo = TryCloneLightTemplate(sl.gameObject, parent, objName, out l2d);
                            if (l2d != null) break;
                        }
                    }
                }
                catch { }
            }

            if (l2d == null)
            {
                try
                {
                    lightGo = new GameObject(objName);
                    lightGo.hideFlags = HideFlags.HideAndDontSave;
                    lightGo.SetActive(false);
                    lightGo.transform.SetParent(parent, false);
                    lightGo.transform.localPosition = Vector3.zero;
                    lightGo.transform.localScale = Vector3.one;
                    l2d = lightGo.AddComponent<Light2D>();
                }
                catch
                {
                    if (lightGo != null) { try { UnityEngine.Object.Destroy(lightGo); } catch { } }
                    return (null, null);
                }
            }

            try
            {
                l2d.m_ApplyToSortingLayers = BuildSafeLight2DSortingLayers(l2d.m_ApplyToSortingLayers);
                l2d.shadowsEnabled = false;
                l2d.shadowIntensity = 0f;
                l2d.volumetricEnabled = false;
                l2d.volumeIntensityEnabled = false;
                l2d.volumeIntensity = 0f;
                l2d.lightCookieSprite = null;
                l2d.lightType = Light2D.LightType.Point;
            }
            catch { }

            return (lightGo, l2d);
        }

        [HideFromIl2Cpp]
        private static (GameObject, Light2D) CreateSearchlightSpotLight(Transform parent, string slId)
        {
            try
            {
                var (lightGo, l2d) = CreateSafeClonedPointLight2D(parent, "SpotLight2D_" + slId);
                if (lightGo == null || l2d == null) return (null, null);

                lightGo.transform.localPosition = new Vector3(0f, 1.50f, 0f);
                lightGo.transform.localScale = Vector3.one;

                l2d.pointLightInnerRadius = 4.5f;
                l2d.pointLightOuterRadius = 22.5f;
                l2d.pointLightInnerAngle = 24f;
                l2d.pointLightOuterAngle = 42f;
                l2d.falloffIntensity = 0.56f;
                l2d.color = new Color(1.0f, 0.92f, 0.72f, 1f);
                l2d.intensity = 1.25f;
                l2d.enabled = true;
                RebuildLight2DGeometry(l2d);
                lightGo.SetActive(false);
                return (lightGo, l2d);
            }
            catch
            {
                return (null, null);
            }
        }

        [HideFromIl2Cpp]
        private SearchlightVisual GetOrCreateSearchlightVisual(IronCitadelSite site, SearchlightAnchor sl)
        {
            if (_slVisuals.TryGetValue(sl.Id, out var existing)) return existing;

            if (!NemesisAssets.IsLoaded) NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);

            var root = new GameObject("NemesisSearchlight_" + sl.Id);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = layer;
            root.transform.position = new Vector3(sl.WorldPos.x, sl.WorldPos.y, 0f);

            // Tower-top lamp glow halo sits precisely on live 3D lamp mouth (or fallback +8.18m)
            var mastGo = new GameObject("TopLampGlow");
            mastGo.hideFlags = HideFlags.HideAndDontSave;
            mastGo.layer = layer;
            mastGo.transform.SetParent(root.transform, false);
            mastGo.transform.localPosition = new Vector3(0f, 8.18f, 0f);
            mastGo.transform.localScale = new Vector3(0.85f, 0.85f, 1f);
            var mastSr = mastGo.AddComponent<SpriteRenderer>();
            mastSr.sprite = NemesisAssets.WhiteGlowDiscSprite;
            mastSr.sortingLayerID = sortId;
            mastSr.sortingOrder = 260;

            var coneGo = new GameObject("Cone");
            coneGo.hideFlags = HideFlags.HideAndDontSave;
            coneGo.layer = layer;
            coneGo.transform.SetParent(root.transform, false);
            var mf = coneGo.AddComponent<MeshFilter>();
            var mr = coneGo.AddComponent<MeshRenderer>();
            var mesh = new Mesh();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mf.sharedMesh = mesh;
            mr.sharedMaterial = NemesisAssets.GetOrCreateLineMaterial();
            mr.sortingLayerID = sortId;
            mr.sortingOrder = 180;

            var innerConeGo = new GameObject("InnerCone");
            innerConeGo.hideFlags = HideFlags.HideAndDontSave;
            innerConeGo.layer = layer;
            innerConeGo.transform.SetParent(root.transform, false);
            var imf = innerConeGo.AddComponent<MeshFilter>();
            var imr = innerConeGo.AddComponent<MeshRenderer>();
            var imesh = new Mesh();
            imesh.hideFlags = HideFlags.HideAndDontSave;
            imf.sharedMesh = imesh;
            imr.sharedMaterial = NemesisAssets.GetOrCreateLineMaterial();
            imr.sortingLayerID = sortId;
            imr.sortingOrder = 182;

            var rimLr = NemesisCombatEffects.CreateWorldLine(
                "Rim_" + sl.Id,
                new Color(1f, 0.85f, 0.35f, 0.25f),
                new Color(1f, 0.85f, 0.35f, 0.25f),
                0.06f,
                sortId,
                layer,
                185);
            rimLr.transform.SetParent(root.transform, false);
            rimLr.useWorldSpace = false;

            (GameObject spotGo, Light2D spotLight) = CreateSearchlightSpotLight(root.transform, sl.Id);

            float initPhase = Time.time * sl.SweepSpeed + sl.Phase;
            var vis = new SearchlightVisual
            {
                Anchor = sl,
                Site = site,
                Root = root,
                MastSr = mastSr,
                ConeMr = mr,
                ConeMesh = mesh,
                InnerConeMr = imr,
                InnerConeMesh = imesh,
                RimLr = rimLr,
                SpotLightGo = spotGo,
                SpotLight = spotLight,
                SweepPhase = initPhase,
                CurrentAngleDeg = sl.BaseAngleDeg + Mathf.Sin(initPhase) * sl.SweepHalfDeg,
                CurrentPitchDeg = 22f,
            };
            _slVisuals[sl.Id] = vis;
            return vis;
        }

        [HideFromIl2Cpp]
        private static void FillFanMesh(
            Mesh mesh,
            Vector3 apex,
            float centerAngleDeg,
            float range,
            float halfAngle,
            int segs,
            Color innerCol,
            Color outerCol,
            LineRenderer optionalRim)
        {
            if (mesh == null) return;
            var verts = new Vector3[segs + 2];
            var cols = new Color[segs + 2];
            var tris = new int[segs * 3];

            verts[0] = apex;
            cols[0] = innerCol;

            if (optionalRim != null)
            {
                optionalRim.positionCount = segs + 3;
                optionalRim.SetPosition(0, apex);
            }

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float a = (centerAngleDeg - halfAngle + halfAngle * 2f * t) * Mathf.Deg2Rad;
                Vector3 pt = new Vector3(Mathf.Cos(a) * range, Mathf.Sin(a) * range, 0f);
                verts[i + 1] = pt;
                cols[i + 1] = outerCol;
                if (optionalRim != null) optionalRim.SetPosition(i + 1, pt);
            }
            if (optionalRim != null) optionalRim.SetPosition(segs + 2, apex);

            for (int i = 0; i < segs; i++)
            {
                int ti = i * 3;
                tris[ti] = 0;
                tris[ti + 1] = i + 1;
                tris[ti + 2] = i + 2;
            }

            mesh.Clear();
            mesh.vertices = (Il2CppStructArray<Vector3>)verts;
            mesh.colors = (Il2CppStructArray<Color>)cols;
            mesh.triangles = (Il2CppStructArray<int>)tris;
            mesh.RecalculateBounds();
        }

        [HideFromIl2Cpp]
        private static void UpdateSearchlightConeGeometry(SearchlightVisual vis, Vector2 lampMouthOffset, bool alarmActive)
        {
            if (vis == null || vis.ConeMesh == null) return;
            Vector3 apex = new Vector3(lampMouthOffset.x, lampMouthOffset.y, 0f);

            float pulse = alarmActive ? (0.45f + 0.45f * Mathf.Sin(Time.time * 12f)) : 1f;
            Color outerInnerCol = alarmActive
                ? new Color(1.0f, 0.22f, 0.16f, 0.28f * pulse)
                : new Color(1.0f, 0.90f, 0.56f, 0.22f);
            Color outerTipCol = alarmActive
                ? new Color(1.0f, 0.25f, 0.20f, 0.03f)
                : new Color(1.0f, 0.92f, 0.60f, 0.02f);

            FillFanMesh(vis.ConeMesh, apex, vis.CurrentAngleDeg, 19.5f, 17f, 14, outerInnerCol, outerTipCol, vis.RimLr);

            if (vis.RimLr != null)
            {
                vis.RimLr.startColor = alarmActive ? new Color(1f, 0.22f, 0.18f, 0.65f) : new Color(1f, 0.88f, 0.42f, 0.24f);
                vis.RimLr.endColor = vis.RimLr.startColor;
            }

            if (vis.InnerConeMesh != null)
            {
                Color coreIn = alarmActive
                    ? new Color(1.0f, 0.34f, 0.26f, 0.42f * pulse)
                    : new Color(1.0f, 0.96f, 0.78f, 0.38f);
                Color coreOut = alarmActive
                    ? new Color(1.0f, 0.28f, 0.20f, 0.04f)
                    : new Color(1.0f, 0.94f, 0.72f, 0.03f);
                FillFanMesh(vis.InnerConeMesh, apex, vis.CurrentAngleDeg, 15.8f, 7.2f, 8, coreIn, coreOut, null);
            }
        }

        [HideFromIl2Cpp]
        private PowerGenVisual GetOrCreatePowerGenVisual(IronCitadelSite site)
        {
            if (_pgVisuals.TryGetValue(site.SiteId, out var existing)) return existing;
            if (!NemesisAssets.IsLoaded) NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);
            NemesisRenderHelper.ResolveFxLayerAndSorting(out int layer, out int sortId, out _);

            var root = new GameObject("NemesisPowerGen_" + site.SiteId);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.layer = layer;
            root.transform.position = new Vector3(site.PowerGenWorldPos.x, site.PowerGenWorldPos.y + 1.05f, 0f);
            root.transform.localScale = new Vector3(0.75f, 0.75f, 1f);

            var sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = NemesisAssets.PowerGenSprite;
            sr.sortingLayerID = sortId;
            sr.sortingOrder = 235;

            var pv = new PowerGenVisual { Site = site, Root = root, IconSr = sr };
            _pgVisuals[site.SiteId] = pv;
            return pv;
        }

        [HideFromIl2Cpp]
        private void DestroySearchlightVisual(string slId)
        {
            if (_slVisuals.TryGetValue(slId, out var vis))
            {
                if (vis.SpotLightGo != null) vis.SpotLightGo.SetActive(false);
                if (vis.Root != null)
                {
                    try { Destroy(vis.Root); } catch { }
                }
                if (vis.ConeMesh != null)
                {
                    try { Destroy(vis.ConeMesh); } catch { }
                }
                if (vis.InnerConeMesh != null)
                {
                    try { Destroy(vis.InnerConeMesh); } catch { }
                }
                _slVisuals.Remove(slId);
            }
        }

        [HideFromIl2Cpp]
        private void HideAllVisuals()
        {
            foreach (var kv in _slVisuals)
            {
                if (kv.Value?.SpotLightGo != null) kv.Value.SpotLightGo.SetActive(false);
                if (kv.Value?.Root != null && kv.Value.Root.activeSelf) kv.Value.Root.SetActive(false);
            }
            foreach (var kv in _pgVisuals)
            {
                if (kv.Value?.Root != null && kv.Value.Root.activeSelf) kv.Value.Root.SetActive(false);
            }
            NemesisCitadelBuildings.HideAll();
        }

        [HideFromIl2Cpp]
        private void CleanupAllVisuals()
        {
            _loggedSearchlightLitOnce = false;
            foreach (var kv in _slVisuals)
            {
                if (kv.Value?.SpotLightGo != null) kv.Value.SpotLightGo.SetActive(false);
                if (kv.Value?.Root != null) { try { Destroy(kv.Value.Root); } catch { } }
                if (kv.Value?.ConeMesh != null) { try { Destroy(kv.Value.ConeMesh); } catch { } }
                if (kv.Value?.InnerConeMesh != null) { try { Destroy(kv.Value.InnerConeMesh); } catch { } }
            }
            _slVisuals.Clear();
            foreach (var kv in _pgVisuals)
            {
                if (kv.Value?.Root != null) { try { Destroy(kv.Value.Root); } catch { } }
            }
            _pgVisuals.Clear();
            NemesisTacticalProps.ClearAll();
            NemesisCitadelBuildings.ClearAll();
        }

        [HideFromIl2Cpp]
        private void EnsureHudStyles()
        {
            if (_hudReady) return;
            _hudDarkTex = MakeTex(new Color(0.08f, 0.08f, 0.09f, 0.94f));
            _hudAmberTex = MakeTex(new Color(0.92f, 0.62f, 0.16f, 1f));
            _hudRedTex = MakeTex(new Color(0.92f, 0.24f, 0.18f, 1f));

            _hudBoxStyle = new GUIStyle(GUI.skin.box);
            _hudBoxStyle.normal.background = _hudDarkTex;
            _hudTrackStyle = new GUIStyle(GUI.skin.box);
            _hudTrackStyle.normal.background = MakeTex(new Color(0.16f, 0.16f, 0.18f, 1f));
            _hudAmberFillStyle = new GUIStyle(GUI.skin.box);
            _hudAmberFillStyle.normal.background = _hudAmberTex;
            _hudRedFillStyle = new GUIStyle(GUI.skin.box);
            _hudRedFillStyle.normal.background = _hudRedTex;

            _hudLabelStyle = new GUIStyle(GUI.skin.label);
            try
            {
                var f = ToolSelectPanel.GetFont();
                if (f != null) _hudLabelStyle.font = f;
            }
            catch { }
            _hudLabelStyle.fontSize = 12;
            _hudLabelStyle.alignment = TextAnchor.MiddleCenter;
            _hudLabelStyle.normal.textColor = new Color(0.98f, 0.84f, 0.42f, 1f);
            _hudReady = true;
        }

        [HideFromIl2Cpp]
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

        public void OnGUI()
        {
            bool showPowerPrompt = _nearbyPowerSite != null && !_nearbyPowerSite.PowerCut;
            float stealthExp = NemesisFactionDiplomacy.WantedStars == 0 ? NemesisFactionDiplomacy.CitadelStealthExposure : 0f;
            float displayExp = Mathf.Max(_exposureProgress, stealthExp);
            bool showExposure = displayExp > 0.04f;
            if (!showPowerPrompt && !showExposure) return;

            EnsureHudStyles();

            if (showExposure)
            {
                float w = 320f;
                float x = (Screen.width - w) * 0.5f;
                float y = Screen.height * 0.24f;
                string expLabel = stealthExp >= _exposureProgress && !string.IsNullOrEmpty(NemesisFactionDiplomacy.CitadelStealthSpotterLabel)
                    ? $"被【{NemesisFactionDiplomacy.CitadelStealthSpotterLabel}】目击！快躲进掩体脱离视线！"
                    : "探照灯扫描暴露中！快躲进阴影或屋内掩体！";
                GUI.Box(new Rect(x, y, w, 34f), "", _hudBoxStyle);
                GUI.Box(new Rect(x, y + 2f, w, 18f), expLabel, _hudLabelStyle);
                GUI.Box(new Rect(x + 12f, y + 22f, w - 24f, 6f), "", _hudTrackStyle);
                GUI.Box(new Rect(x + 12f, y + 22f, (w - 24f) * Mathf.Clamp01(displayExp), 6f), "",
                    displayExp > 0.65f ? _hudRedFillStyle : _hudAmberFillStyle);
            }

            if (showPowerPrompt)
            {
                float w = 520f;
                float x = (Screen.width - w) * 0.5f;
                float y = Screen.height * 0.72f;
                GUI.Box(new Rect(x, y, w, 34f), "", _hudBoxStyle);
                GUI.Box(new Rect(x + 2f, y + 2f, w - 4f, 2f), "", _hudAmberFillStyle);
                string desc = _nearbyPowerSite.Kind == CitadelSiteKind.CitadelHq2x2
                    ? "[F] 关停钢铁秩序主供电站（全区熄灯 + 解锁金库 + 削弱总司令60%护盾）"
                    : "[F] 关停钢铁秩序配电室主发电机（瘫痪全部探照灯 + 解锁军械箱）";
                GUI.Box(new Rect(x + 6f, y + 6f, w - 12f, 24f), desc, _hudLabelStyle);
            }
        }
    }
}
