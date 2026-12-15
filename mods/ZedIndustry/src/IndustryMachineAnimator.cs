using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;

namespace ZedIndustry
{
    internal enum MachineGlowState
    {
        Off = 0,
        RunningGreen = 1,
        BrownoutYellow = 2,
        DepletedRed = 3,
    }

    internal static class IndustryMachineAnimator
    {
        private sealed class ManifestEntry
        {
            public string type { get; set; }
            public string base_clean { get; set; }
            public string[] layers { get; set; }
        }

        private sealed class ActiveAnimRig
        {
            public GameObject RootGo;
            public TerrainObject HostObj;
            public IndustryMachineDef Def;
            public string ManifestKey;
            public string MotionType;
            public readonly Dictionary<string, SpriteRenderer> Layers = new Dictionary<string, SpriteRenderer>(StringComparer.OrdinalIgnoreCase);
            public float PhaseOffset;
            public bool IsRunning;
            public float SpeedScale = 1f;
            public MachineGlowState GlowState = MachineGlowState.Off;
            public bool IsBatteryMode;
            public float BatChargeFrac;
            public bool BatCharging;
            public bool BatDischarging;
            public bool BatSwitchOn;
        }

        private static readonly Dictionary<string, ManifestEntry> _manifest = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Sprite> _layerSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<IntPtr, ActiveAnimRig> _rigs = new Dictionary<IntPtr, ActiveAnimRig>();
        private static readonly Dictionary<IntPtr, float> _visualAlphaMul = new Dictionary<IntPtr, float>();
        private static readonly List<IntPtr> _staleRigKeys = new List<IntPtr>(8);
        private static bool _loaded;

        internal static float GetVisualAlphaMul(TerrainObject obj)
        {
            if (obj != null && _visualAlphaMul.TryGetValue(obj.Pointer, out float a))
                return Mathf.Clamp01(a);
            return 1f;
        }

        internal static void ClearAllVisualAlphaOverrides()
        {
            _visualAlphaMul.Clear();
        }

        internal static void SetVisualAlphaMul(TerrainObject obj, float alphaMul)
        {
            if (obj == null) return;
            float clamped = alphaMul >= 0.995f ? 1f : Mathf.Clamp(alphaMul, 0.18f, 1f);
            if (clamped >= 0.999f)
                _visualAlphaMul.Remove(obj.Pointer);
            else
                _visualAlphaMul[obj.Pointer] = clamped;

            if (!_rigs.TryGetValue(obj.Pointer, out var rig) || rig == null) return;
            var hostSr = obj.spriteRenderer;
            Color hostCol = hostSr != null ? hostSr.color : new Color(1f, 1f, 1f, clamped);

            foreach (var kv in rig.Layers)
            {
                var lsr = kv.Value;
                if (lsr == null) continue;
                string k = kv.Key;
                if (k.IndexOf("_screen_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    lsr.color = new Color(1f, 1f, 1f, clamped);
                }
                else if (k.IndexOf("glow", StringComparison.OrdinalIgnoreCase) < 0 &&
                         k.IndexOf("_bar", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    lsr.color = hostCol;
                }
            }

            if (rig.IsBatteryMode)
                RenderBatteryRig(rig, Time.unscaledTime + rig.PhaseOffset);
            else
                ApplyGlowOnlyTint(rig, rig.GlowState, Time.unscaledTime + rig.PhaseOffset);
        }

        internal static void EnsureLoaded(string modDir)
        {
            if (_loaded) return;
            _loaded = true;
            if (string.IsNullOrEmpty(modDir)) return;

            string dir = Path.Combine(modDir, "assets", "anim_layers");
            string manPath = Path.Combine(dir, "anim_manifest.json");
            if (!File.Exists(manPath))
            {
                ZedIndustryPlugin.LogWarn("anim_manifest.json not found at " + manPath);
                return;
            }

            try
            {
                IndustryCatalog.EnsureInitialized();
                var defsByManifest = new Dictionary<string, IndustryMachineDef>(StringComparer.Ordinal);
                for (int i = 0; i < IndustryCatalog.AllMachines.Count; i++)
                {
                    var m = IndustryCatalog.AllMachines[i];
                    if (m != null && !string.IsNullOrEmpty(m.ManifestKey))
                        defsByManifest[m.ManifestKey] = m;
                }

                var parsed = JsonSerializer.Deserialize<Dictionary<string, ManifestEntry>>(File.ReadAllText(manPath));
                if (parsed == null) return;
                foreach (var kv in parsed)
                {
                    _manifest[kv.Key] = kv.Value;
                    if (kv.Value?.layers == null) continue;
                    defsByManifest.TryGetValue(kv.Key, out var mdef);
                    float ppu = mdef != null ? mdef.WorldPpu : 18f;
                    Vector2 pivot = new Vector2(0.5f, mdef != null ? mdef.PivotY : 0.24f);
                    if (!string.IsNullOrEmpty(kv.Value.base_clean))
                    {
                        string cleanKey = MakeLayerCacheKey(kv.Value.base_clean, mdef);
                        if (!_layerSprites.ContainsKey(cleanKey))
                        {
                            Sprite cleanSp = IndustryCatalog.LoadSpriteFromDisk(Path.Combine(dir, kv.Value.base_clean), ppu, pivot);
                            if (cleanSp != null) _layerSprites[cleanKey] = cleanSp;
                        }
                    }
                    for (int i = 0; i < kv.Value.layers.Length; i++)
                    {
                        string fname = kv.Value.layers[i];
                        string cacheKey = MakeLayerCacheKey(fname, mdef);
                        if (string.IsNullOrEmpty(fname) || _layerSprites.ContainsKey(cacheKey)) continue;
                        Sprite sp = IndustryCatalog.LoadSpriteFromDisk(Path.Combine(dir, fname), ppu, pivot);
                        if (sp != null) _layerSprites[cacheKey] = sp;
                    }
                }
                ZedIndustryPlugin.LogInfo($"Loaded {_manifest.Count} machine animation profiles & {_layerSprites.Count} calibrated sandwich layer sprites.");
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("anim_manifest load error: " + ex.Message);
            }
        }

        private static string MakeLayerCacheKey(string fname, IndustryMachineDef def)
        {
            float ppu = def != null ? def.WorldPpu : 18f;
            float pivY = def != null ? def.PivotY : 0.24f;
            return $"{fname}@{ppu:F1}_{pivY:F2}";
        }

        internal static void ResetSession()
        {
            foreach (var kv in _rigs)
            {
                try
                {
                    if (kv.Value?.RootGo != null) UnityEngine.Object.Destroy(kv.Value.RootGo);
                }
                catch { }
            }
            _rigs.Clear();
            ClearAllVisualAlphaOverrides();
        }

        internal static void HideAndResetRig(TerrainObject obj)
        {
            if (obj == null) return;
            if (!_rigs.TryGetValue(obj.Pointer, out var rig) || rig == null || rig.RootGo == null) return;
            ResetToIdlePose(rig);
            rig.RootGo.SetActive(false);
        }

        internal static void DestroyRig(TerrainObject obj)
        {
            if (obj == null) return;
            if (_rigs.TryGetValue(obj.Pointer, out var rig))
            {
                _rigs.Remove(obj.Pointer);
                try
                {
                    if (rig?.RootGo != null) UnityEngine.Object.Destroy(rig.RootGo);
                }
                catch { }
            }
        }

        private static Sprite GetMachineBaseSpriteForRun(IndustryMachineDef def)
        {
            if (def == null) return null;
            if (!string.IsNullOrEmpty(def.ManifestKey) &&
                _manifest.TryGetValue(def.ManifestKey, out var entry) &&
                entry != null && !string.IsNullOrEmpty(entry.base_clean))
            {
                string ck = MakeLayerCacheKey(entry.base_clean, def);
                if (_layerSprites.TryGetValue(ck, out var cleanSp) && cleanSp != null)
                    return cleanSp;
            }
            return def.Sprite;
        }

        internal static void SyncMachineVisual(
            TerrainObject obj,
            IndustryMachineDef def,
            bool isRunning,
            float speedScale,
            MachineGlowState glowState,
            bool forceLiftedCheck)
        {
            if (obj == null || def == null || obj.gameObject == null) return;
            EnsureLoaded(ZedIndustryPlugin.ModDirectory);

            var sr = obj.spriteRenderer;
            bool alive = obj.gameObject.activeInHierarchy && obj.isInUse && !obj.isDestroyed && !obj.destroyedFlag;
            bool lifted = forceLiftedCheck && (obj.isLifted || obj.IsLifted);
            bool finished = !lifted && IndustryMachineRuntime.IsMachineBuiltAndReady(obj);

            if (sr != null && def.Sprite != null)
            {
                Sprite wantSp = (finished && !lifted) ? (GetMachineBaseSpriteForRun(def) ?? def.Sprite) : def.Sprite;
                if (wantSp != null && (sr.sprite == null || sr.sprite.Pointer != wantSp.Pointer))
                    sr.sprite = wantSp;
            }

            if (!alive || lifted || !finished)
            {
                HideAndResetRig(obj);
                return;
            }

            var rig = GetOrCreateRig(obj, def);
            if (rig == null || rig.RootGo == null) return;

            if (!rig.RootGo.activeSelf) rig.RootGo.SetActive(true);
            SyncSorting(rig, obj, sr);

            if (def.Kind == IndustryMachineKind.EnergyStorage)
                return; // Storage units render live 4-bar charge levels via SyncBatteryVisual!

            float effScale = Mathf.Clamp(speedScale, 0.25f, 2.5f);
            rig.HostObj = obj;
            rig.Def = def;
            rig.IsBatteryMode = false;
            rig.IsRunning = isRunning;
            rig.SpeedScale = effScale;
            rig.GlowState = glowState;

            if (!isRunning)
            {
                // Solid-Part Idle Invariant (Pitfall 6.7): keep all mechanical solid parts visible at dy=0, only hide glow/screens
                ResetToIdlePose(rig);
                ApplyGlowOnlyTint(rig, glowState, Time.unscaledTime + rig.PhaseOffset);
                return;
            }

            float t = (Time.unscaledTime * effScale) + rig.PhaseOffset;
            AnimateRig(rig, def.WorldPpu, t, glowState);
        }

        private static ActiveAnimRig GetOrCreateRig(TerrainObject obj, IndustryMachineDef def)
        {
            if (_rigs.TryGetValue(obj.Pointer, out var existing) && existing != null && existing.RootGo != null)
            {
                existing.HostObj = obj;
                existing.Def = def;
                return existing;
            }

            if (!_manifest.TryGetValue(def.ManifestKey, out var entry) || entry == null || entry.layers == null)
                return null;

            Transform anchor = obj.spriteRenderer != null ? obj.spriteRenderer.transform : obj.transform;
            var root = new GameObject("ZInd_AnimRoot_" + def.AttrId);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.transform.SetParent(anchor, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            var rig = new ActiveAnimRig
            {
                RootGo = root,
                HostObj = obj,
                Def = def,
                ManifestKey = def.ManifestKey,
                MotionType = entry.type ?? "",
                PhaseOffset = Mathf.Abs(obj.Pointer.ToInt64() % 97) * 0.13f,
            };

            for (int i = 0; i < entry.layers.Length; i++)
            {
                string fname = entry.layers[i];
                string cacheKey = MakeLayerCacheKey(fname, def);
                if (string.IsNullOrEmpty(fname) || !_layerSprites.TryGetValue(cacheKey, out var sp) || sp == null) continue;

                var child = new GameObject(fname);
                child.hideFlags = HideFlags.HideAndDontSave;
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = Vector3.zero;
                var layerSr = child.AddComponent<SpriteRenderer>();
                layerSr.sprite = sp;
                rig.Layers[fname] = layerSr;
            }

            _rigs[obj.Pointer] = rig;
            return rig;
        }

        private static void SyncSorting(ActiveAnimRig rig, TerrainObject host, SpriteRenderer hostSr)
        {
            Transform anchor = hostSr != null ? hostSr.transform : host.transform;
            if (rig.RootGo.transform.parent != anchor)
            {
                rig.RootGo.transform.SetParent(anchor, false);
                rig.RootGo.transform.localPosition = Vector3.zero;
                rig.RootGo.transform.localRotation = Quaternion.identity;
                rig.RootGo.transform.localScale = Vector3.one;
            }

            int targetLayer = anchor.gameObject.layer;
            int sortLayerId = hostSr != null ? hostSr.sortingLayerID : 0;
            int baseOrder = hostSr != null ? hostSr.sortingOrder : 0;
            Color hostTint = hostSr != null ? hostSr.color : Color.white;
            bool flipX = hostSr != null && hostSr.flipX;
            bool flipY = hostSr != null && hostSr.flipY;

            rig.RootGo.layer = targetLayer;
            foreach (var kv in rig.Layers)
            {
                var lsr = kv.Value;
                if (lsr == null) continue;
                lsr.gameObject.layer = targetLayer;
                lsr.sortingLayerID = sortLayerId;
                lsr.flipX = flipX;
                lsr.flipY = flipY;

                string k = kv.Key;
                int offset = 2;
                if (k.IndexOf("cavity_bg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("chamber_bg", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    offset = 1;
                }
                else if (k.IndexOf("front_frame", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    offset = 3;
                }
                else if (k.IndexOf("_screen_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         k.IndexOf("_bar", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    offset = 4;
                }
                else if (k.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    offset = 5;
                }
                lsr.sortingOrder = baseOrder + offset;
                if (offset < 4)
                {
                    lsr.color = hostTint;
                    if (hostSr != null && hostSr.sharedMaterial != null && lsr.sharedMaterial != hostSr.sharedMaterial)
                        lsr.sharedMaterial = hostSr.sharedMaterial;
                }
                else if (k.IndexOf("_screen_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float aMul = GetVisualAlphaMul(host);
                    lsr.color = new Color(1f, 1f, 1f, aMul);
                }
            }
        }

        private static void ResetToIdlePose(ActiveAnimRig rig)
        {
            foreach (var kv in rig.Layers)
            {
                var lsr = kv.Value;
                if (lsr == null) continue;
                lsr.transform.localPosition = Vector3.zero;
                string k = kv.Key;
                if (k.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("_bar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("_screen_", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    lsr.enabled = false;
                }
                else if (k.EndsWith("_b.png", StringComparison.OrdinalIgnoreCase))
                {
                    lsr.enabled = false; // Alternate phase B hidden while phase A stays visible!
                }
                else
                {
                    lsr.enabled = true;
                }
            }
        }

        private static void ApplyGlowOnlyTint(ActiveAnimRig rig, MachineGlowState state, float t)
        {
            float aMul = GetVisualAlphaMul(rig.HostObj);
            foreach (var kv in rig.Layers)
            {
                if (kv.Key.IndexOf("glow", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var gsr = kv.Value;
                if (gsr == null) continue;
                if (state == MachineGlowState.Off)
                {
                    gsr.enabled = false;
                    continue;
                }
                gsr.enabled = true;
                float pulse = 0.55f + 0.45f * Mathf.Sin(t * 5.0f);
                if (state == MachineGlowState.BrownoutYellow)
                    gsr.color = new Color(1.0f, 0.78f, 0.18f, pulse * aMul);
                else if (state == MachineGlowState.DepletedRed)
                    gsr.color = new Color(1.0f, 0.25f, 0.20f, pulse * aMul);
                else
                    gsr.color = new Color(1f, 1f, 1f, (0.65f + 0.35f * pulse) * aMul);
            }
        }

        private static void AnimateRig(ActiveAnimRig rig, float worldPpu, float t, MachineGlowState glowState)
        {
            float px = 1f / Mathf.Max(8f, worldPpu); // Calibrated 1:1 with each machine's WorldPpu!
            bool isSlowMonitor = string.Equals(rig.MotionType, "console_glow", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(rig.MotionType, "rv_shore_dock", StringComparison.OrdinalIgnoreCase);
            float flipHz = isSlowMonitor ? 3.0f : 8.0f;
            bool frameB = ((int)(t * flipHz) % 2) == 1;

            foreach (var kv in rig.Layers)
            {
                var lsr = kv.Value;
                if (lsr == null) continue;
                string k = kv.Key;

                if (k.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (k.IndexOf("cavity_bg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("chamber_bg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    k.IndexOf("front_frame", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    lsr.enabled = true;
                    lsr.transform.localPosition = Vector3.zero;
                    continue;
                }

                if (k.EndsWith("_a.png", StringComparison.OrdinalIgnoreCase))
                {
                    lsr.enabled = !frameB;
                    lsr.transform.localPosition = Vector3.zero;
                    continue;
                }
                if (k.EndsWith("_b.png", StringComparison.OrdinalIgnoreCase))
                {
                    lsr.enabled = frameB;
                    lsr.transform.localPosition = Vector3.zero;
                    continue;
                }

                lsr.enabled = true;
                Vector3 pos = Vector3.zero;

                if (k.IndexOf("_jaw", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = -Mathf.Abs(Mathf.Sin(t * 18f)) * (1.8f * px);
                }
                else if (k.IndexOf("_electrodes", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float drop = 0.5f + 0.5f * Mathf.Sin(t * 6.5f);
                    pos.y = -drop * (3.0f * px); // plunges down behind front frame!
                }
                else if (k.IndexOf("_ram", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float saw = (t * 2.2f) % 1f;
                    float slam = saw < 0.25f ? (saw / 0.25f) : (saw < 0.40f ? 1f : Mathf.Max(0f, 1f - (saw - 0.40f) / 0.60f));
                    pos.y = (1.0f - slam * 4.5f) * px;
                }
                else if (k.IndexOf("_liquid", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = Mathf.Sin(t * 7.5f) * (1.0f * px);
                }
                else if (k.IndexOf("_specimen", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = Mathf.Sin(t * 2.4f) * (1.5f * px);
                }
                else if (k.IndexOf("_foliage", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = Mathf.Sin(t * 2.4f) * (0.9f * px);
                }
                else if (k.IndexOf("_piston", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = (0.5f + 0.5f * Mathf.Sin(t * 14f)) * (1.8f * px);
                }
                else if (k.IndexOf("_rod", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.y = Mathf.Sin(t * 14f) * (2.5f * px);
                }
                else if (k.IndexOf("_spindle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pos.x = Mathf.Sin(t * 5.0f) * (3.8f * px);
                    pos.y = -Mathf.Abs(Mathf.Sin(t * 10f)) * (1.5f * px);
                }

                lsr.transform.localPosition = pos;
            }

            ApplyGlowOnlyTint(rig, glowState, t);
        }

        internal static void SyncBatteryVisual(TerrainObject obj, IndustryMachineDef def, float chargeFraction,
            bool isCharging, bool isDischarging, bool switchOn)
        {
            if (obj == null || def == null || obj.gameObject == null) return;
            EnsureLoaded(ZedIndustryPlugin.ModDirectory);
            if (!_manifest.TryGetValue(def.ManifestKey, out _)) return;

            var sr = obj.spriteRenderer != null ? obj.spriteRenderer : obj.GetComponentInChildren<SpriteRenderer>(true);
            bool alive = obj.gameObject.activeInHierarchy && obj.isInUse && !obj.isDestroyed && !obj.destroyedFlag;
            bool lifted = obj.isLifted || obj.IsLifted;
            bool finished = !lifted && IndustryMachineRuntime.IsMachineBuiltAndReady(obj);

            if (sr != null && def.Sprite != null && (sr.sprite == null || sr.sprite.Pointer != def.Sprite.Pointer))
                sr.sprite = def.Sprite;

            if (!alive || lifted || !finished)
            {
                HideAndResetRig(obj);
                return;
            }

            var rig = GetOrCreateRig(obj, def);
            if (rig == null || rig.RootGo == null) return;

            if (!rig.RootGo.activeSelf) rig.RootGo.SetActive(true);
            SyncSorting(rig, obj, sr);

            rig.HostObj = obj;
            rig.Def = def;
            rig.IsBatteryMode = true;
            rig.BatChargeFrac = Mathf.Clamp01(chargeFraction);
            rig.BatCharging = isCharging;
            rig.BatDischarging = isDischarging;
            rig.BatSwitchOn = switchOn;

            RenderBatteryRig(rig, Time.unscaledTime + rig.PhaseOffset);
        }

        private static void RenderBatteryRig(ActiveAnimRig rig, float t)
        {
            float aMul = GetVisualAlphaMul(rig.HostObj);
            float pct = Mathf.Clamp01(rig.BatChargeFrac);
            int litBars = pct <= 0.005f ? 0 : (pct < 0.28f ? 1 : (pct < 0.55f ? 2 : (pct < 0.82f ? 3 : 4)));
            bool isCharging = rig.BatCharging;
            bool isDischarging = rig.BatDischarging;
            bool switchOn = rig.BatSwitchOn;

            Color barCol;
            Color glowCol;
            if (pct < 0.25f)
            {
                barCol = new Color(1.0f, 0.34f, 0.16f, 1.0f);
                glowCol = new Color(1.0f, 0.40f, 0.18f, 0.65f);
            }
            else if (pct < 0.55f)
            {
                barCol = new Color(1.0f, 0.78f, 0.24f, 1.0f);
                glowCol = new Color(1.0f, 0.80f, 0.28f, 0.72f);
            }
            else
            {
                barCol = new Color(0.28f, 1.0f, 0.60f, 1.0f);
                glowCol = new Color(0.30f, 1.0f, 0.68f, 0.82f);
            }

            float breath = 0.55f + 0.45f * Mathf.Sin(t * 4.5f);
            int chargingTargetBar = (switchOn && isCharging && pct < 0.995f) ? Math.Min(4, litBars + 1) : 0;

            foreach (var kv in rig.Layers)
            {
                var lsr = kv.Value;
                if (lsr == null) continue;
                lsr.transform.localPosition = Vector3.zero;
                string k = kv.Key;

                if (k.IndexOf("glow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (!switchOn)
                    {
                        lsr.enabled = false;
                    }
                    else if (litBars <= 0 && !isCharging)
                    {
                        lsr.enabled = true;
                        lsr.color = new Color(0.95f, 0.62f, 0.20f, (0.22f + 0.14f * breath) * aMul);
                    }
                    else
                    {
                        lsr.enabled = true;
                        float a = isCharging ? (0.45f + 0.55f * breath) : (isDischarging ? (0.65f + 0.30f * breath) : 0.40f);
                        lsr.color = new Color(glowCol.r, glowCol.g, glowCol.b, glowCol.a * a * aMul);
                    }
                    continue;
                }

                int barIdx = 0;
                if (k.IndexOf("_bar1", StringComparison.OrdinalIgnoreCase) >= 0) barIdx = 1;
                else if (k.IndexOf("_bar2", StringComparison.OrdinalIgnoreCase) >= 0) barIdx = 2;
                else if (k.IndexOf("_bar3", StringComparison.OrdinalIgnoreCase) >= 0) barIdx = 3;
                else if (k.IndexOf("_bar4", StringComparison.OrdinalIgnoreCase) >= 0) barIdx = 4;

                if (barIdx > 0)
                {
                    if (barIdx <= litBars)
                    {
                        lsr.enabled = true;
                        if (switchOn && isCharging && barIdx == litBars && chargingTargetBar == litBars)
                        {
                            float pulse = 0.65f + 0.35f * breath;
                            lsr.color = new Color(barCol.r, barCol.g, barCol.b, pulse * aMul);
                        }
                        else if (switchOn && isDischarging)
                        {
                            float glowPulse = 0.82f + 0.18f * breath;
                            lsr.color = new Color(barCol.r, barCol.g, barCol.b, glowPulse * aMul);
                        }
                        else
                        {
                            lsr.color = switchOn
                                ? new Color(barCol.r, barCol.g, barCol.b, aMul)
                                : new Color(barCol.r * 0.55f, barCol.g * 0.55f, barCol.b * 0.55f, 0.72f * aMul);
                        }
                    }
                    else if (chargingTargetBar > 0 && barIdx == chargingTargetBar)
                    {
                        lsr.enabled = true;
                        float blink = 0.25f + 0.75f * (0.5f + 0.5f * Mathf.Sin(t * 6.5f));
                        lsr.color = new Color(barCol.r, barCol.g, barCol.b, blink * aMul);
                    }
                    else
                    {
                        lsr.enabled = false;
                    }
                }
                else
                {
                    lsr.enabled = false;
                }
            }
        }

        internal static void TickActiveRigsFrame()
        {
            if (_rigs.Count == 0) return;
            _staleRigKeys.Clear();
            float now = Time.unscaledTime;

            foreach (var kv in _rigs)
            {
                var rig = kv.Value;
                if (rig == null || rig.RootGo == null || rig.HostObj == null || rig.HostObj.gameObject == null ||
                    !rig.HostObj.gameObject.activeInHierarchy || !rig.HostObj.isInUse || rig.HostObj.isDestroyed || rig.HostObj.destroyedFlag)
                {
                    _staleRigKeys.Add(kv.Key);
                    continue;
                }
                if (!rig.RootGo.activeSelf) continue;

                float tBase = now + rig.PhaseOffset;
                if (rig.IsBatteryMode)
                {
                    RenderBatteryRig(rig, tBase);
                }
                else if (rig.IsRunning)
                {
                    float ppu = rig.Def != null ? rig.Def.WorldPpu : 18f;
                    AnimateRig(rig, ppu, (now * rig.SpeedScale) + rig.PhaseOffset, rig.GlowState);
                }
                else if (rig.GlowState != MachineGlowState.Off)
                {
                    ApplyGlowOnlyTint(rig, rig.GlowState, tBase);
                }
            }

            for (int i = 0; i < _staleRigKeys.Count; i++)
            {
                IntPtr ptr = _staleRigKeys[i];
                if (_rigs.TryGetValue(ptr, out var stale))
                {
                    _rigs.Remove(ptr);
                    try
                    {
                        if (stale?.RootGo != null) UnityEngine.Object.Destroy(stale.RootGo);
                    }
                    catch { }
                }
            }
            _staleRigKeys.Clear();
        }
    }
}
