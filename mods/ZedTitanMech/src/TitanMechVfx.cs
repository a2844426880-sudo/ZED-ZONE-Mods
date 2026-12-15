using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedTitanMech
{
    /// <summary>
    /// 《重装泰坦》原版融图风战斗特效引擎：
    /// 严格遵循 ZEDZONE_VFX_PIPELINE_SPEC.md「核心亮核 ＋ 定制像素条带/序列帧 ＋ 原版烟火 ＋ 1~2px像素火星 ＋ URP Light2D ＋ 地面留痕」6层积木与无接缝淡出规范。
    /// 全部贴图、Sprite 与材质钉入静态集合防 Boehm GC 回收；严格限量同屏 Light2D 并剔除机甲自身图层防止 URP 崩溃或过曝。
    /// </summary>
    internal static class TitanMechVfx
    {
        private sealed class TimedBeamFx
        {
            public IntPtr OwnerPtr;
            public GameObject Go;
            public LineRenderer Lr;
            public Material Mat;
            public Color BaseStartCol;
            public Color BaseEndCol;
            public Vector2 ScrollVel;
            public Vector2 UvOffset;
            public float Elapsed;
            public float Duration;
        }

        private sealed class TimedDecalFx
        {
            public IntPtr OwnerPtr;
            public GameObject Go;
            public SpriteRenderer Sr;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
            public float FadeSec;
            public float BaseScale;
            public bool PulseAcid;
        }

        private sealed class TimedSheetFx
        {
            public IntPtr OwnerPtr;
            public GameObject Go;
            public SpriteRenderer Sr;
            public Sprite[] Frames;
            public float Elapsed;
            public float Duration;
            public Color BaseColor;
        }

        private sealed class TimedLightFx
        {
            public IntPtr OwnerPtr;
            public GameObject Go;
            public Light2D Light;
            public float PeakIntensity;
            public float Elapsed;
            public float Duration;
        }

        private sealed class TimedVanillaFireFx
        {
            public IntPtr OwnerPtr;
            public GameObject Go;
            public float Elapsed;
            public float Duration;
        }

        private sealed class EmpShieldRig
        {
            public IntPtr OwnerPtr;
            public GameObject OuterGo;
            public LineRenderer OuterLr;
            public Material OuterMat;
            public GameObject InnerGo;
            public LineRenderer InnerLr;
            public Material InnerMat;
            public float UvScrollA;
            public float UvScrollB;
            public float NextSparkAt;
        }

        private const int MaxActivePulseLights = 4;
        private const int MaxActiveGroundDecals = 24;
        private const int MaxActiveVanillaFiresPerOwner = 5;

        private static bool _assetsLoaded;
        private static readonly List<UnityEngine.Object> _pinned = new List<UnityEngine.Object>(48);

        private static Texture2D _texPlasmaStrip;
        private static Texture2D _texEmpArcStrip;
        private static Texture2D _texSoftGlow;
        private static Texture2D _texSparkPixel;
        private static Sprite[] _acidSplashFrames;
        private static Sprite _acidPoolDecalSprite;
        private static Sprite _empCraterDecalSprite;

        private static Shader _sprDefaultShader;

        // Shared persistent ParticleSystem pool emitters (zero GC, auto world-space simulation)
        private static GameObject _psRootGo;
        private static ParticleSystem _psSmoke;
        private static ParticleSystemRenderer _psrSmoke;
        private static ParticleSystem _psGroundDust;
        private static ParticleSystemRenderer _psrGroundDust;
        private static ParticleSystem _psFire;
        private static ParticleSystemRenderer _psrFire;
        private static ParticleSystem _psSpark;
        private static ParticleSystemRenderer _psrSpark;

        private static GameObject _cachedVanillaFirePrefab;
        private static bool _searchedVanillaFirePrefab;

        private static readonly List<TimedBeamFx> _beams = new List<TimedBeamFx>(24);
        private static readonly List<TimedDecalFx> _decals = new List<TimedDecalFx>(32);
        private static readonly List<TimedSheetFx> _sheets = new List<TimedSheetFx>(16);
        private static readonly List<TimedLightFx> _lights = new List<TimedLightFx>(8);
        private static readonly List<TimedVanillaFireFx> _fires = new List<TimedVanillaFireFx>(16);
        private static readonly Dictionary<IntPtr, EmpShieldRig> _shields = new Dictionary<IntPtr, EmpShieldRig>();
        private static readonly Dictionary<IntPtr, float> _lastGroundFireSpawn = new Dictionary<IntPtr, float>();
        private static readonly List<IntPtr> _tempPtrs = new List<IntPtr>(8);

        internal static void EnsureAssetsLoaded()
        {
            if (_assetsLoaded) return;
            _assetsLoaded = true;

            _sprDefaultShader = Shader.Find("Sprites/Default");

            string vfxDir = ResolveVfxDirectory();
            _texPlasmaStrip = LoadTexturePng(Path.Combine(vfxDir, "fx_strip_plasma_beam_128x32.png"), TextureWrapMode.Repeat);
            _texEmpArcStrip = LoadTexturePng(Path.Combine(vfxDir, "fx_strip_emp_arc_128x16.png"), TextureWrapMode.Repeat);

            var acidSheetTex = LoadTexturePng(Path.Combine(vfxDir, "fx_sheet_acid_splash_256x256.png"), TextureWrapMode.Clamp);
            if (acidSheetTex != null && acidSheetTex.width >= 256 && acidSheetTex.height >= 256)
            {
                _acidSplashFrames = new Sprite[16];
                int idx = 0;
                // Unity texture coords originate at bottom-left, while top row holds frames 0..3
                for (int row = 3; row >= 0; row--)
                {
                    for (int col = 0; col < 4; col++)
                    {
                        var sp = Sprite.Create(acidSheetTex, new Rect(col * 64f, row * 64f, 64f, 64f), new Vector2(0.5f, 0.5f), 32f);
                        sp.hideFlags = HideFlags.HideAndDontSave;
                        _pinned.Add(sp);
                        _acidSplashFrames[idx++] = sp;
                    }
                }
            }

            _acidPoolDecalSprite = LoadSpritePng(Path.Combine(vfxDir, "fx_decal_acid_pool_96x96.png"), 32f);
            _empCraterDecalSprite = LoadSpritePng(Path.Combine(vfxDir, "fx_decal_emp_crater_96x96.png"), 32f);

            _texSoftGlow = BuildRadialSoftTexture(24, true);
            _texSparkPixel = BuildSolidSparkTexture(4);
        }

        private static string ResolveVfxDirectory()
        {
            string baseDir = !string.IsNullOrEmpty(ZedTitanMechPlugin.ModDirectory)
                ? ZedTitanMechPlugin.ModDirectory
                : Path.Combine(Paths.GameRootPath, "Mods", "ZedTitanMech");
            string modVfx = Path.Combine(baseDir, "assets", "vfx");
            if (Directory.Exists(modVfx)) return modVfx;

            string staging = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "ZedModKit", "assets_staging", "mech_vfx"));
            if (Directory.Exists(staging)) return staging;

            return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "ZedModKit", "assets_staging", "vfx_pilot"));
        }

        private static Texture2D LoadTexturePng(string fullPath, TextureWrapMode wrapMode)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            try
            {
                byte[] raw = File.ReadAllBytes(fullPath);
                var buf = new Il2CppStructArray<byte>(raw.Length);
                for (int i = 0; i < raw.Length; i++) buf[i] = raw[i];
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, buf, false)) return null;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = wrapMode;
                _pinned.Add(tex);
                return tex;
            }
            catch { return null; }
        }

        private static Sprite LoadSpritePng(string fullPath, float ppu)
        {
            var tex = LoadTexturePng(fullPath, TextureWrapMode.Clamp);
            if (tex == null) return null;
            try
            {
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinned.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        private static Texture2D BuildRadialSoftTexture(int sz, bool hotCore)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = hotCore ? Mathf.Pow(a, 1.55f) : (a * a);
                    cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            return tex;
        }

        private static Texture2D BuildSolidSparkTexture(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            return tex;
        }

        private static Material CreateScrollSpriteMaterial(Texture2D tex, Color tint)
        {
            Shader sh = _sprDefaultShader ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.hideFlags = HideFlags.HideAndDontSave;
            if (tex != null) mat.mainTexture = tex;
            mat.color = tint;
            return mat;
        }

        private static void EnsureSharedParticleEmitters()
        {
            EnsureAssetsLoaded();
            if (_psRootGo != null && _psSmoke != null && _psGroundDust != null && _psFire != null && _psSpark != null) return;

            if (_psRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_psRootGo); } catch { }
            }
            _psRootGo = new GameObject("ZedTitanSharedVfxParticles");
            _psRootGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_psRootGo);

            (_psSmoke, _psrSmoke) = CreateEmitter("TitanSmokePs", _texSoftGlow, true, 0.72f, 1.65f, 384);
            (_psGroundDust, _psrGroundDust) = CreateEmitter("TitanGroundDustPs", _texSoftGlow, true, 0.78f, 1.70f, 256);
            (_psFire, _psrFire) = CreateEmitter("TitanFirePs", _texSoftGlow, false, 0.90f, 1.48f, 384);
            (_psSpark, _psrSpark) = CreateEmitter("TitanSparkPs", _texSparkPixel, false, 1.0f, 0.25f, 512);
        }

        private static (ParticleSystem, ParticleSystemRenderer) CreateEmitter(
            string name, Texture2D tex, bool expandFade, float startSizeEndRatio, float endSizeScale, int maxP)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(_psRootGo.transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = maxP;

            var em = ps.emission;
            em.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                expandFade
                    ? new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.60f, 0.45f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1.0f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSizeEndRatio, 1f, endSizeScale));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.enabled = true;
                var mat = new Material(_sprDefaultShader ?? Shader.Find("Sprites/Default"));
                mat.hideFlags = HideFlags.HideAndDontSave;
                mat.mainTexture = tex;
                psr.sharedMaterial = mat;
                _pinned.Add(mat);
            }
            return (ps, psr);
        }

        private static void ApplySorting(Renderer r, int layer, int sortingLayerId, int order)
        {
            if (r == null) return;
            r.gameObject.layer = layer;
            r.sortingLayerID = sortingLayerId;
            r.sortingOrder = order;
        }

        private static void EmitSpark(Vector2 pos, float wz, Vector2 vel, Color32 col, float size, float life, int layer, int sortLayerId, int order)
        {
            EnsureSharedParticleEmitters();
            if (_psSpark == null) return;
            ApplySorting(_psrSpark, layer, sortLayerId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psSpark.Emit(ep, 1);
        }

        private static void EmitSmoke(Vector2 pos, float wz, Vector2 vel, Color32 col, float size, float life, int layer, int sortLayerId, int order)
        {
            EnsureSharedParticleEmitters();
            if (_psSmoke == null) return;
            ApplySorting(_psrSmoke, layer, sortLayerId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psSmoke.Emit(ep, 1);
        }

        private static void EmitGroundDust(Vector2 pos, float wz, Vector2 vel, Color32 col, float size, float life, int layer, int sortLayerId, int belowOrder)
        {
            EnsureSharedParticleEmitters();
            if (_psGroundDust == null) return;
            ApplySorting(_psrGroundDust, layer, sortLayerId, belowOrder);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psGroundDust.Emit(ep, 1);
        }

        private static void EmitFireCloud(Vector2 pos, float wz, Vector2 vel, Color32 col, float size, float life, int layer, int sortLayerId, int order)
        {
            EnsureSharedParticleEmitters();
            if (_psFire == null) return;
            ApplySorting(_psrFire, layer, sortLayerId, order);
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psFire.Emit(ep, 1);
        }

        internal static bool HasValidSortingLayers(Light2D l2d)
        {
            if (l2d == null) return false;
            try
            {
                var arr = l2d.m_ApplyToSortingLayers;
                return arr != null && arr.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        internal static Il2CppStructArray<int> BuildSafeSortingLayers(Il2CppStructArray<int> templateLayers, int excludeLayerId = int.MinValue)
        {
            var ids = new List<int>(16);
            if (templateLayers != null)
            {
                for (int i = 0; i < templateLayers.Length; i++)
                {
                    int id = templateLayers[i];
                    if (id == excludeLayerId) continue;
                    if (!ids.Contains(id)) ids.Add(id);
                }
            }

            if (excludeLayerId != 0 && !ids.Contains(0))
            {
                ids.Add(0);
            }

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
                        if (sl.id == excludeLayerId) continue;
                        if (!ids.Contains(sl.id)) ids.Add(sl.id);
                    }
                }
            }
            catch { }

            if (ids.Count > 0)
            {
                return (Il2CppStructArray<int>)ids.ToArray();
            }

            if (templateLayers != null && templateLayers.Length > 0)
            {
                return templateLayers;
            }
            return (Il2CppStructArray<int>)new int[] { 0 };
        }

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

        private static GameObject TryCloneSafeLightTemplate(GameObject tplGo, string objName, out Light2D outComp)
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
                go.transform.SetParent(null, false);
                go.transform.rotation = Quaternion.identity;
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

        internal static Light2D InstantiateSafePointLight2D(
            BasicVehicle vehicle,
            string objName,
            out GameObject lightGo,
            out bool clonedFromVehicleHeadlight,
            bool preferVehicleHeadlight = false)
        {
            lightGo = null;
            clonedFromVehicleHeadlight = false;

            if (preferVehicleHeadlight && vehicle != null)
            {
                try
                {
                    var hl = vehicle.headlight_Left;
                    if (HasValidSortingLayers(hl))
                    {
                        lightGo = TryCloneSafeLightTemplate(hl.gameObject, objName, out var lc);
                        if (lightGo != null && lc != null)
                        {
                            clonedFromVehicleHeadlight = true;
                            return lc;
                        }
                    }
                }
                catch { }
                try
                {
                    var hr = vehicle.headlight_Right;
                    if (HasValidSortingLayers(hr))
                    {
                        lightGo = TryCloneSafeLightTemplate(hr.gameObject, objName, out var lc);
                        if (lightGo != null && lc != null)
                        {
                            clonedFromVehicleHeadlight = true;
                            return lc;
                        }
                    }
                }
                catch { }
            }

            string[] resPaths = { "FX/URPLight2D", "FX/CharacterDefaultLight" };
            for (int r = 0; r < resPaths.Length; r++)
            {
                try
                {
                    var pf = Resources.Load<GameObject>(resPaths[r]);
                    if (pf != null)
                    {
                        lightGo = TryCloneSafeLightTemplate(pf, objName, out var lc);
                        if (lightGo != null && lc != null) return lc;
                    }
                }
                catch { }
            }

            try
            {
                var fl = GameController.instance?.playerCharacter?.handFlashLight;
                if (HasValidSortingLayers(fl))
                {
                    lightGo = TryCloneSafeLightTemplate(fl.gameObject, objName, out var lc);
                    if (lightGo != null && lc != null) return lc;
                }
            }
            catch { }

            if (!preferVehicleHeadlight && vehicle != null)
            {
                try
                {
                    var hl = vehicle.headlight_Left;
                    if (HasValidSortingLayers(hl))
                    {
                        lightGo = TryCloneSafeLightTemplate(hl.gameObject, objName, out var lc);
                        if (lightGo != null && lc != null)
                        {
                            clonedFromVehicleHeadlight = true;
                            return lc;
                        }
                    }
                }
                catch { }
                try
                {
                    var hr = vehicle.headlight_Right;
                    if (HasValidSortingLayers(hr))
                    {
                        lightGo = TryCloneSafeLightTemplate(hr.gameObject, objName, out var lc);
                        if (lightGo != null && lc != null)
                        {
                            clonedFromVehicleHeadlight = true;
                            return lc;
                        }
                    }
                }
                catch { }
            }

            try
            {
                var sceneLights = UnityEngine.Object.FindObjectsOfType<Light2D>();
                if (sceneLights != null)
                {
                    for (int i = 0; i < sceneLights.Length; i++)
                    {
                        var sl = sceneLights[i];
                        if (sl == null || sl.lightType == Light2D.LightType.Global) continue;
                        if (!HasValidSortingLayers(sl)) continue;
                        lightGo = TryCloneSafeLightTemplate(sl.gameObject, objName, out var lc);
                        if (lightGo != null && lc != null) return lc;
                    }
                }
            }
            catch { }

            lightGo = null;
            return null;
        }

        private static void SpawnPulseLight(IntPtr ownerPtr, Vector2 pos, float wz, Color col, float outerRadius, float intensity, float duration, int excludeQuadLayerId)
        {
            try
            {
                if (_lights.Count >= MaxActivePulseLights)
                {
                    int oldestIdx = 0;
                    float bestRem = float.MaxValue;
                    for (int i = 0; i < _lights.Count; i++)
                    {
                        float rem = _lights[i].Duration - _lights[i].Elapsed;
                        if (rem < bestRem) { bestRem = rem; oldestIdx = i; }
                    }
                    if (_lights[oldestIdx].Go != null) UnityEngine.Object.Destroy(_lights[oldestIdx].Go);
                    _lights.RemoveAt(oldestIdx);
                }

                float dayScale = 1f;
                try { dayScale = Mathf.Clamp(BasicVehicle.GetHeadLightDayScale(), 0.25f, 1.15f); } catch { }

                var l2d = InstantiateSafePointLight2D(null, "TitanVfxPulseLight", out var go, out _, false);
                if (go == null || l2d == null) return;
                go.transform.position = new Vector3(pos.x, pos.y, wz);

                l2d.m_ApplyToSortingLayers = BuildSafeSortingLayers(l2d.m_ApplyToSortingLayers, excludeQuadLayerId);
                if (!HasValidSortingLayers(l2d))
                {
                    UnityEngine.Object.Destroy(go);
                    return;
                }

                l2d.lightCookieSprite = null;
                l2d.shadowsEnabled = false;
                l2d.shadowIntensity = 0f;
                l2d.volumetricEnabled = false;
                l2d.volumeIntensityEnabled = false;
                l2d.volumeIntensity = 0f;
                l2d.lightType = Light2D.LightType.Point;
                l2d.pointLightInnerRadius = Mathf.Max(0.25f, outerRadius * 0.18f);
                l2d.pointLightOuterRadius = Mathf.Max(1.0f, outerRadius);
                l2d.pointLightInnerAngle = 360f;
                l2d.pointLightOuterAngle = 360f;
                l2d.falloffIntensity = 0.72f;
                l2d.color = col;
                float peak = intensity * dayScale;
                l2d.intensity = peak;

                RebuildLight2DGeometry(l2d);
                l2d.enabled = true;
                go.SetActive(true);

                _lights.Add(new TimedLightFx
                {
                    OwnerPtr = ownerPtr,
                    Go = go,
                    Light = l2d,
                    PeakIntensity = peak,
                    Elapsed = 0f,
                    Duration = Mathf.Max(0.05f, duration),
                });
            }
            catch { }
        }

        private static void SpawnGroundDecal(IntPtr ownerPtr, Sprite sp, Vector2 pos, float wz, float diameter, Color tint, float duration, float fadeSec, int layer, int sortLayerId, int belowOrder, bool pulseAcid)
        {
            if (sp == null) return;
            if (_decals.Count >= MaxActiveGroundDecals)
            {
                if (_decals[0].Go != null) UnityEngine.Object.Destroy(_decals[0].Go);
                _decals.RemoveAt(0);
            }

            var go = new GameObject("TitanGroundDecal");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(pos.x, pos.y, wz);
            go.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));

            // 96px at PPU=32 => native world diameter = 3.0m
            float scale = Mathf.Max(0.25f, diameter / 3.0f);
            go.transform.localScale = new Vector3(scale, scale * 0.86f, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = tint;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = belowOrder;

            _decals.Add(new TimedDecalFx
            {
                OwnerPtr = ownerPtr,
                Go = go,
                Sr = sr,
                BaseColor = tint,
                Elapsed = 0f,
                Duration = duration,
                FadeSec = fadeSec,
                BaseScale = scale,
                PulseAcid = pulseAcid,
            });
        }

        private static GameObject TryGetVanillaFirePrefab()
        {
            if (_searchedVanillaFirePrefab) return _cachedVanillaFirePrefab;
            _searchedVanillaFirePrefab = true;
            try { _cachedVanillaFirePrefab = Resources.Load<GameObject>("FX/FireEffect"); } catch { }
            return _cachedVanillaFirePrefab;
        }

        private static void TrySpawnGroundFirePatch(IntPtr ownerPtr, Vector2 pos, float wz, int layer, int sortLayerId, int order)
        {
            float now = Time.unscaledTime;
            if (_lastGroundFireSpawn.TryGetValue(ownerPtr, out float nextAt) && now < nextAt) return;
            _lastGroundFireSpawn[ownerPtr] = now + 0.36f;

            // Cap active vanilla fire patches per mech
            int countForOwner = 0;
            int firstIdx = -1;
            for (int i = 0; i < _fires.Count; i++)
            {
                if (_fires[i].OwnerPtr == ownerPtr)
                {
                    if (firstIdx < 0) firstIdx = i;
                    countForOwner++;
                }
            }
            if (countForOwner >= MaxActiveVanillaFiresPerOwner && firstIdx >= 0)
            {
                if (_fires[firstIdx].Go != null) UnityEngine.Object.Destroy(_fires[firstIdx].Go);
                _fires.RemoveAt(firstIdx);
            }

            var pref = TryGetVanillaFirePrefab();
            if (pref != null)
            {
                try
                {
                    var go = UnityEngine.Object.Instantiate(pref);
                    go.name = "TitanFlamerGroundFire";
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.layer = layer;
                    go.transform.position = new Vector3(pos.x, pos.y, wz);
                    go.transform.localScale = Vector3.one * 0.72f;

                    var comps = go.GetComponentsInChildren<Component>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        var c = comps[i];
                        if (c == null) continue;
                        if (c.TryCast<Transform>() != null ||
                            c.TryCast<ParticleSystem>() != null ||
                            c.TryCast<ParticleSystemRenderer>() != null ||
                            c.TryCast<SpriteRenderer>() != null)
                        {
                            var r = c.TryCast<Renderer>();
                            if (r != null)
                            {
                                r.sortingLayerID = sortLayerId;
                                r.sortingOrder = order;
                            }
                            continue;
                        }
                        UnityEngine.Object.Destroy(c);
                    }

                    go.SetActive(true);
                    _fires.Add(new TimedVanillaFireFx
                    {
                        OwnerPtr = ownerPtr,
                        Go = go,
                        Elapsed = 0f,
                        Duration = 2.4f,
                    });
                    return;
                }
                catch { }
            }

            // Clean fallback when FX/FireEffect isn't loaded: ember smoke puffs
            for (int i = 0; i < 3; i++)
            {
                EmitFireCloud(pos + UnityEngine.Random.insideUnitCircle * 0.35f, wz,
                    new Vector2(UnityEngine.Random.Range(-0.25f, 0.25f), UnityEngine.Random.Range(0.35f, 0.95f)),
                    new Color32(255, 130, 38, 175), 0.32f, 0.55f, layer, sortLayerId, order);
            }
        }

        // ---------------------------------------------------------------------
        // 1. 105mm Railgun (6-layer: continuous single-LR beam + continuous multi-vertex arc + sparks + smoke + Light2D + crater decal)
        // ---------------------------------------------------------------------

        internal static void SpawnRailgunBeamFx(
            IntPtr ownerPtr,
            Vector2 start,
            Vector2 end,
            float wz,
            int layer,
            int sortLayerId,
            int baseOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();
            Vector2 delta = end - start;
            float len = Mathf.Max(0.5f, delta.magnitude);
            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            // Layer 2: Continuous non-segmented main plasma beam (zero splice hotspots!)
            var beamGo = new GameObject("TitanRailBeamMain");
            beamGo.hideFlags = HideFlags.HideAndDontSave;
            beamGo.layer = layer;
            var lr = beamGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.62f;
            lr.endWidth = 0.52f;
            lr.numCapVertices = 2;
            lr.textureMode = LineTextureMode.Tile;
            lr.sortingLayerID = sortLayerId;
            lr.sortingOrder = baseOrder + 6;
            var matMain = CreateScrollSpriteMaterial(_texPlasmaStrip, Color.white);
            matMain.mainTextureScale = new Vector2(Mathf.Max(1f, len * 0.42f), 1f);
            lr.sharedMaterial = matMain;
            Color cBeam = new Color(0.76f, 0.96f, 1.0f, 1.0f);
            lr.startColor = cBeam;
            lr.endColor = new Color(0.52f, 0.88f, 1.0f, 0.95f);
            lr.SetPosition(0, new Vector3(start.x, start.y, wz));
            lr.SetPosition(1, new Vector3(end.x, end.y, wz));

            _beams.Add(new TimedBeamFx
            {
                OwnerPtr = ownerPtr,
                Go = beamGo,
                Lr = lr,
                Mat = matMain,
                BaseStartCol = cBeam,
                BaseEndCol = new Color(0.52f, 0.88f, 1.0f, 0.95f),
                ScrollVel = new Vector2(-7.5f, 0f),
                Elapsed = 0f,
                Duration = 0.36f,
            });

            // Layer 2b: Single continuous multi-vertex helix lightning arc (alpha faded as one object -> zero corner knots)
            int arcPts = Mathf.Clamp(Mathf.RoundToInt(len * 0.85f), 8, 22);
            var arcGo = new GameObject("TitanRailArcRibbon");
            arcGo.hideFlags = HideFlags.HideAndDontSave;
            arcGo.layer = layer;
            var arcLr = arcGo.AddComponent<LineRenderer>();
            arcLr.useWorldSpace = true;
            arcLr.positionCount = arcPts;
            arcLr.startWidth = 0.34f;
            arcLr.endWidth = 0.28f;
            arcLr.numCornerVertices = 2;
            arcLr.textureMode = LineTextureMode.Tile;
            arcLr.sortingLayerID = sortLayerId;
            arcLr.sortingOrder = baseOrder + 8;
            var matArc = CreateScrollSpriteMaterial(_texEmpArcStrip, Color.white);
            matArc.mainTextureScale = new Vector2(Mathf.Max(1f, len * 0.50f), 1f);
            arcLr.sharedMaterial = matArc;
            Color cArc = new Color(0.84f, 0.98f, 1.0f, 0.92f);
            arcLr.startColor = cArc;
            arcLr.endColor = cArc;
            for (int i = 0; i < arcPts; i++)
            {
                float u = i / (float)(arcPts - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                float off = (Mathf.Sin(u * 19f) * 0.24f + UnityEngine.Random.Range(-0.14f, 0.14f)) * env;
                Vector2 pt = start + dir * (len * u) + perp * off;
                arcLr.SetPosition(i, new Vector3(pt.x, pt.y, wz));
            }

            _beams.Add(new TimedBeamFx
            {
                OwnerPtr = ownerPtr,
                Go = arcGo,
                Lr = arcLr,
                Mat = matArc,
                BaseStartCol = cArc,
                BaseEndCol = cArc,
                ScrollVel = new Vector2(-9.2f, 0f),
                Elapsed = 0f,
                Duration = 0.28f,
            });

            // Layer 3 & 4: Muzzle smoke + crisp pixel sparks along beam & impact point
            for (int i = 0; i < 4; i++)
            {
                Vector2 spPos = Vector2.Lerp(start, end, UnityEngine.Random.Range(0.05f, 0.98f));
                EmitSmoke(spPos, wz, dir * UnityEngine.Random.Range(0.5f, 1.4f) + perp * UnityEngine.Random.Range(-0.4f, 0.4f),
                    new Color32(195, 215, 225, 85), UnityEngine.Random.Range(0.38f, 0.65f), 0.42f, layer, sortLayerId, baseOrder + 2);
            }
            for (int i = 0; i < 16; i++)
            {
                Vector2 p = Vector2.Lerp(start, end, UnityEngine.Random.Range(0.02f, 1.0f));
                Vector2 vel = (UnityEngine.Random.insideUnitCircle * 3.8f) + dir * UnityEngine.Random.Range(1.2f, 4.5f);
                Color32 col = (i % 3 == 0) ? new Color32(255, 215, 130, 255) : new Color32(145, 240, 255, 255);
                EmitSpark(p, wz, vel, col, UnityEngine.Random.Range(0.07f, 0.13f), UnityEngine.Random.Range(0.16f, 0.30f), layer, sortLayerId, baseOrder + 9);
            }

            // Layer 5: Dual muzzle + mid-range Light2D flashes
            SpawnPulseLight(ownerPtr, start + dir * 0.8f, wz, new Color(0.56f, 0.92f, 1.0f, 1f), 5.4f, 1.35f, 0.18f, excludeQuadLayerId);
            SpawnPulseLight(ownerPtr, Vector2.Lerp(start, end, 0.55f), wz, new Color(0.46f, 0.86f, 1.0f, 1f), 4.6f, 0.95f, 0.14f, excludeQuadLayerId);

            // Layer 6: Ground scorch crater at beam terminus
            SpawnGroundDecal(ownerPtr, _empCraterDecalSprite, end, wz, 2.2f, new Color(0.85f, 0.92f, 0.95f, 0.72f), 8.0f, 1.8f, layer, sortLayerId, baseOrder - 2, false);
        }

        // ---------------------------------------------------------------------
        // 2. Dual Thermite Flamer (6-layer volumetric billowing fire + black smoke + sparks + ground fire)
        // ---------------------------------------------------------------------

        internal static void SpawnFlamerStreamFx(
            IntPtr ownerPtr,
            Vector2 muzzle,
            Vector2 dir,
            float range,
            float wz,
            int layer,
            int sortLayerId,
            int baseOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();
            Vector2 perp = new Vector2(-dir.y, dir.x);

            // Layer 1 & 3: Bright thermite inner flame puff -> rich orange rolling fireballs -> charcoal smoke plume
            for (int i = 0; i < 4; i++)
            {
                float spread = UnityEngine.Random.Range(-14f, 14f);
                Vector2 jDir = Rotate2D(dir, spread);
                float spd = UnityEngine.Random.Range(8.2f, 12.8f);
                Color32 fc = i == 0
                    ? new Color32(255, 244, 178, 235)
                    : (i == 1 ? new Color32(255, 162, 54, 215) : new Color32(228, 78, 22, 190));
                EmitFireCloud(muzzle + jDir * 0.28f, wz, jDir * spd, fc, UnityEngine.Random.Range(0.46f, 0.74f), UnityEngine.Random.Range(0.32f, 0.46f), layer, sortLayerId, baseOrder + 5);
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 sDir = Rotate2D(dir, UnityEngine.Random.Range(-18f, 18f));
                EmitSmoke(muzzle + sDir * UnityEngine.Random.Range(1.4f, 3.2f), wz,
                    sDir * UnityEngine.Random.Range(4.8f, 7.6f) + new Vector2(0f, 0.55f),
                    new Color32(48, 42, 38, 125), UnityEngine.Random.Range(0.65f, 1.05f), 0.58f, layer, sortLayerId, baseOrder + 3);
            }

            // Layer 4: 1~2px glowing thermite embers
            for (int i = 0; i < 6; i++)
            {
                Vector2 eDir = Rotate2D(dir, UnityEngine.Random.Range(-22f, 22f));
                EmitSpark(muzzle + eDir * 0.45f, wz, eDir * UnityEngine.Random.Range(9f, 15f),
                    new Color32(255, 192, 82, 255), UnityEngine.Random.Range(0.06f, 0.11f), UnityEngine.Random.Range(0.24f, 0.42f), layer, sortLayerId, baseOrder + 7);
            }

            // Layer 5: Warm thermite Light2D at nozzle/stream mid
            SpawnPulseLight(ownerPtr, muzzle + dir * 2.2f, wz, new Color(1.0f, 0.60f, 0.20f, 1f), 5.6f, 1.20f, 0.16f, excludeQuadLayerId);

            // Layer 6: Periodic persistent ground thermite fire patch (reuses vanilla FX/FireEffect safely)
            Vector2 fireSpot = muzzle + dir * UnityEngine.Random.Range(2.8f, Mathf.Max(3.5f, range * 0.75f)) + perp * UnityEngine.Random.Range(-0.9f, 0.9f);
            TrySpawnGroundFirePatch(ownerPtr, fireSpot, wz, layer, sortLayerId, baseOrder - 1);
        }

        // ---------------------------------------------------------------------
        // 3. High-Freq Thermal Chainsaw Blade (cutting sparks + plasma teeth ribbon + overheat steam)
        // ---------------------------------------------------------------------

        internal static void EmitChainsawCutVfx(
            IntPtr ownerPtr,
            Vector2 bladeBase,
            Vector2 bladeTip,
            Vector2 aimDir,
            float wz,
            bool hitEnemy,
            bool hitWood,
            int layer,
            int sortLayerId,
            int baseOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();
            Vector2 mid = Vector2.Lerp(bladeBase, bladeTip, 0.65f);
            Vector2 perp = new Vector2(-aimDir.y, aimDir.x);

            // Short high-speed thermal blade slash arc along active saw bar
            var slashGo = new GameObject("TitanChainsawEdgeArc");
            slashGo.hideFlags = HideFlags.HideAndDontSave;
            slashGo.layer = layer;
            var lr = slashGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.26f;
            lr.endWidth = 0.22f;
            lr.textureMode = LineTextureMode.Tile;
            lr.sortingLayerID = sortLayerId;
            lr.sortingOrder = baseOrder + 5;
            var mat = CreateScrollSpriteMaterial(_texPlasmaStrip, new Color(1.0f, 0.68f, 0.26f, 1f));
            mat.mainTextureScale = new Vector2(1.4f, 1f);
            lr.sharedMaterial = mat;
            Color cArc = new Color(1.0f, 0.84f, 0.42f, 0.88f);
            lr.startColor = cArc;
            lr.endColor = new Color(1.0f, 0.52f, 0.14f, 0.82f);
            Vector2 jOff = perp * UnityEngine.Random.Range(-0.10f, 0.10f);
            lr.SetPosition(0, new Vector3(bladeBase.x + jOff.x, bladeBase.y + jOff.y, wz));
            lr.SetPosition(1, new Vector3(bladeTip.x + jOff.x, bladeTip.y + jOff.y, wz));

            _beams.Add(new TimedBeamFx
            {
                OwnerPtr = ownerPtr,
                Go = slashGo,
                Lr = lr,
                Mat = mat,
                BaseStartCol = cArc,
                BaseEndCol = new Color(1.0f, 0.52f, 0.14f, 0.82f),
                ScrollVel = new Vector2(-11.0f, 0f),
                Elapsed = 0f,
                Duration = 0.11f,
            });

            int sparkCount = (hitEnemy || hitWood) ? 10 : 4;
            for (int i = 0; i < sparkCount; i++)
            {
                Vector2 backSpray = Rotate2D(-aimDir, UnityEngine.Random.Range(-65f, 65f));
                Color32 sCol = hitEnemy && (i % 3 == 0)
                    ? new Color32(210, 48, 42, 255)
                    : (hitWood && (i % 3 == 0) ? new Color32(198, 152, 86, 255) : new Color32(255, 204, 88, 255));
                EmitSpark(mid, wz, backSpray * UnityEngine.Random.Range(4.5f, 10.5f),
                    sCol, UnityEngine.Random.Range(0.06f, 0.12f), UnityEngine.Random.Range(0.14f, 0.26f), layer, sortLayerId, baseOrder + 8);
            }

            if (hitEnemy || hitWood)
            {
                EmitSmoke(mid, wz, new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f), 0.9f),
                    new Color32(215, 210, 198, 72), 0.36f, 0.34f, layer, sortLayerId, baseOrder + 2);
                SpawnPulseLight(ownerPtr, mid, wz, new Color(1.0f, 0.68f, 0.25f, 1f), 3.4f, 0.95f, 0.11f, excludeQuadLayerId);
            }
        }

        internal static void EmitChainsawOverheatSteam(Vector2 pos, float wz, int layer, int sortLayerId, int baseOrder)
        {
            EmitSmoke(pos + UnityEngine.Random.insideUnitCircle * 0.18f, wz,
                new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(1.2f, 2.0f)),
                new Color32(232, 236, 240, 115), UnityEngine.Random.Range(0.38f, 0.62f), 0.55f, layer, sortLayerId, baseOrder + 6);
        }

        // ---------------------------------------------------------------------
        // 4. Acid Mortar (16-frame splash sheet + droplets + fog + Light2D + 96x96 decal)
        // ---------------------------------------------------------------------

        internal static void SpawnAcidSplashAndPool(
            IntPtr ownerPtr,
            Vector2 center,
            float radius,
            float wz,
            int layer,
            int sortLayerId,
            int belowOrder,
            int aboveOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();

            // Layer 2: 16-frame radial splash sprite sheet
            if (_acidSplashFrames != null && _acidSplashFrames.Length == 16)
            {
                var shGo = new GameObject("TitanAcidSplashSheet");
                shGo.hideFlags = HideFlags.HideAndDontSave;
                shGo.layer = layer;
                shGo.transform.position = new Vector3(center.x, center.y, wz);
                float shScale = Mathf.Max(2.2f, radius * 0.95f);
                shGo.transform.localScale = new Vector3(shScale, shScale, 1f);
                var sr = shGo.AddComponent<SpriteRenderer>();
                sr.sprite = _acidSplashFrames[0];
                sr.color = new Color(0.92f, 1.0f, 0.80f, 0.95f);
                sr.sortingLayerID = sortLayerId;
                sr.sortingOrder = aboveOrder;
                _sheets.Add(new TimedSheetFx
                {
                    OwnerPtr = ownerPtr,
                    Go = shGo,
                    Sr = sr,
                    Frames = _acidSplashFrames,
                    Elapsed = 0f,
                    Duration = 0.52f,
                    BaseColor = sr.color,
                });
            }

            // Layer 3 & 4: Low-alpha toxic mist + crisp olive-lime droplets
            for (int i = 0; i < 3; i++)
            {
                Vector2 off = UnityEngine.Random.insideUnitCircle * 0.65f;
                EmitSmoke(center + off, wz, off * 1.4f + new Vector2(0f, 0.5f),
                    new Color32(132, 165, 62, 68), UnityEngine.Random.Range(0.65f, 1.10f), 0.62f, layer, sortLayerId, aboveOrder - 1);
            }
            for (int i = 0; i < 12; i++)
            {
                Vector2 v = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(2.4f, 6.2f);
                EmitSpark(center, wz, v, new Color32(184, 217, 70, 255),
                    UnityEngine.Random.Range(0.08f, 0.14f), UnityEngine.Random.Range(0.22f, 0.38f), layer, sortLayerId, aboveOrder + 1);
            }

            // Layer 5: Localized toxic chartreuse Light2D
            SpawnPulseLight(ownerPtr, center, wz, new Color(0.58f, 0.78f, 0.24f, 1f), 4.0f, 0.88f, 0.28f, excludeQuadLayerId);

            // Layer 6: Top-down ground corrosive pool decal (replaces ugly green polygon circle!)
            SpawnGroundDecal(ownerPtr, _acidPoolDecalSprite, center, wz, radius * 1.92f,
                new Color(0.95f, 1.0f, 0.88f, 0.88f), 6.5f, 1.5f, layer, sortLayerId, belowOrder, true);
        }

        // ---------------------------------------------------------------------
        // 5. EMP Volt Shield & Chain Lightning Burst
        // ---------------------------------------------------------------------

        internal static void SpawnEmpBurstFx(
            IntPtr ownerPtr,
            Vector2 center,
            List<Vector2> targetPoints,
            float radius,
            float wz,
            int layer,
            int sortLayerId,
            int belowOrder,
            int aboveOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();

            // Layer 6: scorched radial crater beneath Titan feet
            SpawnGroundDecal(ownerPtr, _empCraterDecalSprite, center, wz, radius * 0.85f,
                new Color(0.86f, 0.94f, 1.0f, 0.82f), 9.0f, 2.0f, layer, sortLayerId, belowOrder, false);

            // Layer 5: bright cold-cyan EMP Light2D flash
            SpawnPulseLight(ownerPtr, center, wz, new Color(0.36f, 0.84f, 0.96f, 1f), 7.2f, 1.65f, 0.26f, excludeQuadLayerId);

            // Layer 2: Continuous multi-vertex chain arcs to real hit targets (or radial discharge spokes)
            int arcCount = targetPoints != null && targetPoints.Count > 0 ? Mathf.Min(6, targetPoints.Count) : 5;
            for (int a = 0; a < arcCount; a++)
            {
                Vector2 endPt;
                if (targetPoints != null && targetPoints.Count > 0)
                {
                    endPt = targetPoints[a];
                }
                else
                {
                    float ang = (a / (float)arcCount) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                    endPt = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.8f) * UnityEngine.Random.Range(radius * 0.55f, radius * 0.90f);
                }

                Vector2 d = endPt - center;
                float dist = Mathf.Max(0.4f, d.magnitude);
                Vector2 dir = d / dist;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                int verts = Mathf.Clamp(Mathf.RoundToInt(dist * 1.4f), 6, 14);

                var go = new GameObject("TitanEmpChainArc_" + a);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = layer;
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = verts;
                lr.startWidth = 0.42f;
                lr.endWidth = 0.28f;
                lr.numCornerVertices = 2;
                lr.textureMode = LineTextureMode.Tile;
                lr.sortingLayerID = sortLayerId;
                lr.sortingOrder = aboveOrder + 2;
                var mat = CreateScrollSpriteMaterial(_texEmpArcStrip, Color.white);
                mat.mainTextureScale = new Vector2(Mathf.Max(1f, dist * 0.55f), 1f);
                lr.sharedMaterial = mat;
                Color col = new Color(0.84f, 0.98f, 1.0f, 1.0f);
                lr.startColor = col;
                lr.endColor = col;

                for (int v = 0; v < verts; v++)
                {
                    float u = v / (float)(verts - 1);
                    float env = Mathf.Sin(u * Mathf.PI);
                    Vector2 pt = center + dir * (dist * u) + perp * (UnityEngine.Random.Range(-0.42f, 0.42f) * env);
                    lr.SetPosition(v, new Vector3(pt.x, pt.y, wz));
                }

                _beams.Add(new TimedBeamFx
                {
                    OwnerPtr = ownerPtr,
                    Go = go,
                    Lr = lr,
                    Mat = mat,
                    BaseStartCol = col,
                    BaseEndCol = col,
                    ScrollVel = new Vector2(-10.5f, 0f),
                    Elapsed = 0f,
                    Duration = 0.34f,
                });

                EmitSpark(endPt, wz, UnityEngine.Random.insideUnitCircle * 3.2f,
                    new Color32(150, 240, 255, 255), 0.11f, 0.25f, layer, sortLayerId, aboveOrder + 3);
            }

            // Layer 4: crisp orange & ice-cyan short-circuit overload sparks
            for (int i = 0; i < 14; i++)
            {
                Color32 sc = (i % 3 == 0) ? new Color32(255, 168, 64, 255) : new Color32(115, 232, 255, 255);
                EmitSpark(center, wz, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(3.2f, 7.5f),
                    sc, UnityEngine.Random.Range(0.07f, 0.12f), UnityEngine.Random.Range(0.18f, 0.34f), layer, sortLayerId, aboveOrder + 3);
            }
        }

        internal static void UpdateEmpShieldVisuals(
            IntPtr ownerPtr,
            bool active,
            Vector2 center,
            float wz,
            int layer,
            int sortLayerId,
            int aboveOrder)
        {
            if (!active)
            {
                if (_shields.TryGetValue(ownerPtr, out var rig))
                {
                    if (rig.OuterGo != null && rig.OuterGo.activeSelf) rig.OuterGo.SetActive(false);
                    if (rig.InnerGo != null && rig.InnerGo.activeSelf) rig.InnerGo.SetActive(false);
                }
                return;
            }

            EnsureAssetsLoaded();
            if (!_shields.TryGetValue(ownerPtr, out var r) || r == null || r.OuterGo == null || r.InnerGo == null)
            {
                if (r != null) DestroyShieldRig(r);
                r = CreateShieldRig(ownerPtr, layer, sortLayerId, aboveOrder);
                _shields[ownerPtr] = r;
            }

            if (!r.OuterGo.activeSelf) r.OuterGo.SetActive(true);
            if (!r.InnerGo.activeSelf) r.InnerGo.SetActive(true);

            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            r.UvScrollA = Mathf.Repeat(r.UvScrollA + dt * 2.8f, 100f);
            r.UvScrollB = Mathf.Repeat(r.UvScrollB - dt * 1.9f, 100f);
            if (r.OuterMat != null) r.OuterMat.mainTextureOffset = new Vector2(r.UvScrollA, 0f);
            if (r.InnerMat != null) r.InnerMat.mainTextureOffset = new Vector2(r.UvScrollB, 0f);

            float pulse = 0.72f + 0.24f * Mathf.Sin(Time.unscaledTime * 8.5f);
            Color outerCol = new Color(0.55f, 0.94f, 1.0f, pulse);
            Color innerCol = new Color(0.92f, 0.99f, 1.0f, pulse * 0.78f);
            r.OuterLr.startColor = outerCol;
            r.OuterLr.endColor = outerCol;
            r.InnerLr.startColor = innerCol;
            r.InnerLr.endColor = innerCol;

            const int segs = 28;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float rx = Mathf.Cos(a);
                float ry = Mathf.Sin(a);
                r.OuterLr.SetPosition(i, new Vector3(center.x + rx * 2.02f, center.y + ry * 1.58f, wz));
                r.InnerLr.SetPosition(i, new Vector3(center.x + rx * 1.76f, center.y + ry * 1.36f, wz));
            }

            if (Time.unscaledTime >= r.NextSparkAt)
            {
                r.NextSparkAt = Time.unscaledTime + 0.10f;
                float a = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector2 rimPt = new Vector2(center.x + Mathf.Cos(a) * 1.90f, center.y + Mathf.Sin(a) * 1.48f);
                EmitSpark(rimPt, wz, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 2.2f,
                    new Color32(150, 240, 255, 255), 0.08f, 0.18f, layer, sortLayerId, aboveOrder + 2);
            }
        }

        private static EmpShieldRig CreateShieldRig(IntPtr ownerPtr, int layer, int sortLayerId, int aboveOrder)
        {
            const int segs = 28;

            var outerGo = new GameObject("TitanEmpShieldOuter");
            outerGo.hideFlags = HideFlags.HideAndDontSave;
            outerGo.layer = layer;
            var outerLr = outerGo.AddComponent<LineRenderer>();
            outerLr.useWorldSpace = true;
            outerLr.loop = true;
            outerLr.positionCount = segs;
            outerLr.startWidth = 0.48f;
            outerLr.endWidth = 0.48f;
            outerLr.textureMode = LineTextureMode.Tile;
            outerLr.sortingLayerID = sortLayerId;
            outerLr.sortingOrder = aboveOrder;
            var outerMat = CreateScrollSpriteMaterial(_texEmpArcStrip, Color.white);
            outerMat.mainTextureScale = new Vector2(5.0f, 1f);
            outerLr.sharedMaterial = outerMat;

            var innerGo = new GameObject("TitanEmpShieldInner");
            innerGo.hideFlags = HideFlags.HideAndDontSave;
            innerGo.layer = layer;
            var innerLr = innerGo.AddComponent<LineRenderer>();
            innerLr.useWorldSpace = true;
            innerLr.loop = true;
            innerLr.positionCount = segs;
            innerLr.startWidth = 0.24f;
            innerLr.endWidth = 0.24f;
            innerLr.textureMode = LineTextureMode.Tile;
            innerLr.sortingLayerID = sortLayerId;
            innerLr.sortingOrder = aboveOrder + 1;
            var innerMat = CreateScrollSpriteMaterial(_texEmpArcStrip, Color.white);
            innerMat.mainTextureScale = new Vector2(4.0f, 1f);
            innerLr.sharedMaterial = innerMat;

            return new EmpShieldRig
            {
                OwnerPtr = ownerPtr,
                OuterGo = outerGo,
                OuterLr = outerLr,
                OuterMat = outerMat,
                InnerGo = innerGo,
                InnerLr = innerLr,
                InnerMat = innerMat,
            };
        }

        private static void DestroyShieldRig(EmpShieldRig r)
        {
            if (r == null) return;
            if (r.OuterGo != null) UnityEngine.Object.Destroy(r.OuterGo);
            if (r.OuterMat != null) UnityEngine.Object.Destroy(r.OuterMat);
            if (r.InnerGo != null) UnityEngine.Object.Destroy(r.InnerGo);
            if (r.InnerMat != null) UnityEngine.Object.Destroy(r.InnerMat);
        }

        // ---------------------------------------------------------------------
        // 6. Missiles, Hydraulic Stomp, Jet Leap & Tracked Crawler Dust (zero fake line puffs!)
        // ---------------------------------------------------------------------

        internal static void EmitMissileExhaust(Vector2 pos, float wz, Vector2 vel, int layer, int sortLayerId, int aboveOrder)
        {
            Vector2 backDir = vel.sqrMagnitude > 0.01f ? -vel.normalized : Vector2.left;
            EmitSmoke(pos, wz, backDir * UnityEngine.Random.Range(0.6f, 1.4f),
                new Color32(198, 198, 195, 108), UnityEngine.Random.Range(0.26f, 0.42f), 0.34f, layer, sortLayerId, aboveOrder - 1);
            EmitSpark(pos, wz, backDir * UnityEngine.Random.Range(2.4f, 4.2f) + UnityEngine.Random.insideUnitCircle * 0.6f,
                new Color32(255, 178, 72, 255), 0.07f, 0.14f, layer, sortLayerId, aboveOrder);
        }

        internal static void SpawnSwarmExplosionFx(
            IntPtr ownerPtr,
            Vector2 pos,
            float wz,
            SByte zLevel,
            GameObject vanillaExpPrefab,
            HumanCharacterController player,
            int layer,
            int sortLayerId,
            int belowOrder,
            int aboveOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();
            if (vanillaExpPrefab != null)
            {
                try { FactoryMechEffects.Explosion(vanillaExpPrefab, pos, player, 0.48f, zLevel, true, true, 0f, 0.1f, false); } catch { }
            }
            else
            {
                EmitFireCloud(pos, wz, Vector2.up * 0.6f, new Color32(255, 152, 48, 225), 0.65f, 0.34f, layer, sortLayerId, aboveOrder);
                EmitSmoke(pos, wz, Vector2.up * 0.9f, new Color32(82, 78, 74, 155), 0.92f, 0.56f, layer, sortLayerId, aboveOrder - 1);
            }
            for (int i = 0; i < 8; i++)
            {
                EmitSpark(pos, wz, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(3.2f, 7.2f),
                    new Color32(255, 192, 82, 255), 0.09f, 0.24f, layer, sortLayerId, aboveOrder + 1);
            }
            SpawnGroundDecal(ownerPtr, _empCraterDecalSprite, pos, wz, 1.55f, new Color(0.85f, 0.85f, 0.85f, 0.65f), 7.0f, 1.5f, layer, sortLayerId, belowOrder, false);
            SpawnPulseLight(ownerPtr, pos, wz, new Color(1.0f, 0.68f, 0.30f, 1f), 3.6f, 0.92f, 0.18f, excludeQuadLayerId);
        }

        internal static void EmitTitanfallDropTrail(Vector2 pos, float wz, int layer, int sortLayerId, int order)
        {
            EnsureAssetsLoaded();
            for (int i = 0; i < 2; i++)
            {
                Vector2 j = pos + new Vector2(UnityEngine.Random.Range(-0.45f, 0.45f), UnityEngine.Random.Range(0.2f, 0.9f));
                EmitSmoke(j, wz, new Vector2(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(1.2f, 2.8f)),
                    new Color32(198, 206, 212, 108), UnityEngine.Random.Range(0.55f, 0.95f), 0.45f, layer, sortLayerId, order);
            }
        }

        internal static void SpawnTitanfallImpactPlume(
            IntPtr ownerPtr,
            Vector2 center,
            float wz,
            int layer,
            int sortLayerId,
            int belowOrder,
            int aboveOrder,
            int excludeQuadLayerId)
        {
            EnsureAssetsLoaded();
            SpawnGroundDecal(ownerPtr, _empCraterDecalSprite, center, wz, 4.6f, new Color(0.84f, 0.80f, 0.74f, 0.88f), 12.0f, 3.5f, layer, sortLayerId, belowOrder, false);

            // 1) Concentric shock dust ring surging outward
            for (int i = 0; i < 24; i++)
            {
                float a = (i / 24f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.14f, 0.14f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.70f);
                float spd = UnityEngine.Random.Range(2.4f, 6.8f);
                EmitGroundDust(center + dir * UnityEngine.Random.Range(0.4f, 1.3f), wz, dir * spd,
                    new Color32(182, 174, 158, 128), UnityEngine.Random.Range(0.75f, 1.35f), UnityEngine.Random.Range(0.75f, 1.15f),
                    layer, sortLayerId, belowOrder + 1);
            }

            // 2) Billowing warm/gray center smoke column rising and spreading
            for (int i = 0; i < 14; i++)
            {
                Vector2 off = new Vector2(UnityEngine.Random.Range(-1.4f, 1.4f), UnityEngine.Random.Range(-0.6f, 0.8f));
                Vector2 vel = new Vector2(off.x * 0.95f + UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(0.9f, 2.6f));
                EmitSmoke(center + off, wz, vel,
                    new Color32(192, 186, 174, 138), UnityEngine.Random.Range(0.95f, 1.65f), UnityEngine.Random.Range(1.05f, 1.65f),
                    layer, sortLayerId, aboveOrder + 1);
            }

            // 3) Hot orange-gold impact sparks + flash pulse
            for (int i = 0; i < 18; i++)
            {
                Vector2 v = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(4.8f, 10.5f);
                EmitSpark(center + Vector2.up * 0.15f, wz, v, new Color32(255, 198, 92, 255),
                    UnityEngine.Random.Range(0.08f, 0.14f), UnityEngine.Random.Range(0.24f, 0.42f), layer, sortLayerId, aboveOrder + 2);
            }

            SpawnPulseLight(ownerPtr, center, wz, new Color(1.0f, 0.74f, 0.36f, 1f), 6.5f, 3.2f, 0.42f, excludeQuadLayerId);
        }

        internal static void SpawnStompCraterAndDust(
            IntPtr ownerPtr,
            Vector2 stompPos,
            float wz,
            int layer,
            int sortLayerId,
            int belowOrder,
            int aboveOrder)
        {
            EnsureAssetsLoaded();
            SpawnGroundDecal(ownerPtr, _empCraterDecalSprite, stompPos, wz, 3.6f, new Color(0.86f, 0.84f, 0.80f, 0.78f), 10.0f, 2.0f, layer, sortLayerId, belowOrder, false);

            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.2f, 0.2f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.68f);
                EmitGroundDust(stompPos + dir * 0.55f, wz, dir * UnityEngine.Random.Range(1.8f, 3.6f),
                    new Color32(175, 168, 152, 92), UnityEngine.Random.Range(0.55f, 0.92f), 0.58f, layer, sortLayerId, belowOrder + 1);
            }
            for (int i = 0; i < 12; i++)
            {
                EmitSpark(stompPos, wz, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(3.5f, 7.2f),
                    new Color32(235, 195, 118, 255), 0.09f, 0.28f, layer, sortLayerId, aboveOrder);
            }
        }

        internal static void EmitJetLeapPlume(IntPtr ownerPtr, Vector2 rearPos, float wz, Vector2 leapDir, int layer, int sortLayerId, int aboveOrder, int excludeQuadLayerId)
        {
            Vector2 back = -leapDir;
            EmitFireCloud(rearPos, wz, back * UnityEngine.Random.Range(3.2f, 5.5f),
                new Color32(138, 232, 255, 220), UnityEngine.Random.Range(0.45f, 0.70f), 0.28f, layer, sortLayerId, aboveOrder);
            EmitSmoke(rearPos + back * 0.2f, wz, back * UnityEngine.Random.Range(1.6f, 3.2f),
                new Color32(185, 210, 220, 88), 0.65f, 0.48f, layer, sortLayerId, aboveOrder - 1);
            for (int i = 0; i < 4; i++)
            {
                Vector2 v = Rotate2D(back, UnityEngine.Random.Range(-28f, 28f)) * UnityEngine.Random.Range(5f, 9f);
                EmitSpark(rearPos, wz, v, new Color32(165, 244, 255, 255), 0.08f, 0.22f, layer, sortLayerId, aboveOrder + 1);
            }
            SpawnPulseLight(ownerPtr, rearPos, wz, new Color(0.48f, 0.88f, 1.0f, 1f), 4.0f, 0.95f, 0.12f, excludeQuadLayerId);
        }

        internal static void EmitTrackedDust(Vector2 treadPos, float wz, Vector2 moveDir, int layer, int sortLayerId, int belowOrder)
        {
            Vector2 kick = (-moveDir * 1.4f) + UnityEngine.Random.insideUnitCircle * 0.55f + new Vector2(0f, 0.35f);
            EmitGroundDust(treadPos, wz, kick, new Color32(156, 146, 128, 78), UnityEngine.Random.Range(0.42f, 0.68f), 0.52f, layer, sortLayerId, belowOrder + 1);
        }

        internal static void EmitGunImpactSparks(Vector2 pos, float wz, Vector2 normalOrBack, int layer, int sortLayerId, int aboveOrder)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector2 v = Rotate2D(normalOrBack, UnityEngine.Random.Range(-55f, 55f)) * UnityEngine.Random.Range(4.2f, 8.8f);
                EmitSpark(pos, wz, v, new Color32(255, 206, 98, 255), UnityEngine.Random.Range(0.07f, 0.12f), 0.18f, layer, sortLayerId, aboveOrder);
            }
            EmitSmoke(pos, wz, normalOrBack * 1.1f, new Color32(168, 165, 160, 72), 0.38f, 0.34f, layer, sortLayerId, aboveOrder - 1);
        }

        // ---------------------------------------------------------------------
        // Per-frame Tick + Complete Cleanup
        // ---------------------------------------------------------------------

        internal static void TickAll(float dt)
        {
            if (dt <= 0.00001f) dt = 0.001f;

            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                var b = _beams[i];
                b.Elapsed += dt;
                if (b.Elapsed >= b.Duration || b.Go == null)
                {
                    if (b.Go != null) UnityEngine.Object.Destroy(b.Go);
                    if (b.Mat != null) UnityEngine.Object.Destroy(b.Mat);
                    _beams.RemoveAt(i);
                    continue;
                }
                float t = Mathf.Clamp01(b.Elapsed / Mathf.Max(0.01f, b.Duration));
                float alpha = 1f - t * t;
                b.UvOffset += b.ScrollVel * dt;
                if (b.Mat != null) b.Mat.mainTextureOffset = b.UvOffset;
                if (b.Lr != null)
                {
                    var c0 = b.BaseStartCol; c0.a *= alpha;
                    var c1 = b.BaseEndCol; c1.a *= alpha;
                    b.Lr.startColor = c0;
                    b.Lr.endColor = c1;
                }
            }

            for (int i = _sheets.Count - 1; i >= 0; i--)
            {
                var s = _sheets[i];
                s.Elapsed += dt;
                if (s.Elapsed >= s.Duration || s.Go == null || s.Sr == null || s.Frames == null || s.Frames.Length == 0)
                {
                    if (s.Go != null) UnityEngine.Object.Destroy(s.Go);
                    _sheets.RemoveAt(i);
                    continue;
                }
                float u = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.01f, s.Duration));
                int fi = Mathf.Clamp(Mathf.FloorToInt(u * s.Frames.Length), 0, s.Frames.Length - 1);
                s.Sr.sprite = s.Frames[fi];
                if (u > 0.78f)
                {
                    var c = s.BaseColor;
                    c.a *= Mathf.Clamp01((1f - u) / 0.22f);
                    s.Sr.color = c;
                }
            }

            for (int i = _decals.Count - 1; i >= 0; i--)
            {
                var d = _decals[i];
                d.Elapsed += dt;
                if (d.Elapsed >= d.Duration || d.Go == null || d.Sr == null)
                {
                    if (d.Go != null) UnityEngine.Object.Destroy(d.Go);
                    _decals.RemoveAt(i);
                    continue;
                }
                if (d.PulseAcid)
                {
                    float pulse = 1f + 0.03f * Mathf.Sin(d.Elapsed * 4.2f);
                    d.Go.transform.localScale = new Vector3(d.BaseScale * pulse, d.BaseScale * 0.86f * pulse, 1f);
                }
                float rem = d.Duration - d.Elapsed;
                if (rem < d.FadeSec)
                {
                    var c = d.BaseColor;
                    c.a *= Mathf.Clamp01(rem / Mathf.Max(0.05f, d.FadeSec));
                    d.Sr.color = c;
                }
            }

            for (int i = _lights.Count - 1; i >= 0; i--)
            {
                var l = _lights[i];
                l.Elapsed += dt;
                if (l.Elapsed >= l.Duration || l.Go == null || l.Light == null)
                {
                    if (l.Go != null) UnityEngine.Object.Destroy(l.Go);
                    _lights.RemoveAt(i);
                    continue;
                }
                float u = Mathf.Clamp01(l.Elapsed / Mathf.Max(0.01f, l.Duration));
                l.Light.intensity = l.PeakIntensity * (1f - u) * (1f - u);
            }

            for (int i = _fires.Count - 1; i >= 0; i--)
            {
                var f = _fires[i];
                f.Elapsed += dt;
                if (f.Elapsed >= f.Duration || f.Go == null)
                {
                    if (f.Go != null) UnityEngine.Object.Destroy(f.Go);
                    _fires.RemoveAt(i);
                }
                else
                {
                    float rem = f.Duration - f.Elapsed;
                    if (rem < 0.55f)
                    {
                        float sc = Mathf.Clamp(rem / 0.55f, 0.1f, 1f) * 0.72f;
                        f.Go.transform.localScale = Vector3.one * sc;
                    }
                }
            }
        }

        internal static void DisposeOwner(IntPtr ownerPtr)
        {
            if (ownerPtr == IntPtr.Zero) return;
            for (int i = _beams.Count - 1; i >= 0; i--)
            {
                if (_beams[i].OwnerPtr != ownerPtr) continue;
                if (_beams[i].Go != null) UnityEngine.Object.Destroy(_beams[i].Go);
                if (_beams[i].Mat != null) UnityEngine.Object.Destroy(_beams[i].Mat);
                _beams.RemoveAt(i);
            }
            for (int i = _sheets.Count - 1; i >= 0; i--)
            {
                if (_sheets[i].OwnerPtr != ownerPtr) continue;
                if (_sheets[i].Go != null) UnityEngine.Object.Destroy(_sheets[i].Go);
                _sheets.RemoveAt(i);
            }
            for (int i = _decals.Count - 1; i >= 0; i--)
            {
                if (_decals[i].OwnerPtr != ownerPtr) continue;
                if (_decals[i].Go != null) UnityEngine.Object.Destroy(_decals[i].Go);
                _decals.RemoveAt(i);
            }
            for (int i = _lights.Count - 1; i >= 0; i--)
            {
                if (_lights[i].OwnerPtr != ownerPtr) continue;
                if (_lights[i].Go != null) UnityEngine.Object.Destroy(_lights[i].Go);
                _lights.RemoveAt(i);
            }
            for (int i = _fires.Count - 1; i >= 0; i--)
            {
                if (_fires[i].OwnerPtr != ownerPtr) continue;
                if (_fires[i].Go != null) UnityEngine.Object.Destroy(_fires[i].Go);
                _fires.RemoveAt(i);
            }
            if (_shields.TryGetValue(ownerPtr, out var rig))
            {
                DestroyShieldRig(rig);
                _shields.Remove(ownerPtr);
            }
            _lastGroundFireSpawn.Remove(ownerPtr);
        }

        internal static void ClearAll()
        {
            for (int i = 0; i < _beams.Count; i++)
            {
                if (_beams[i].Go != null) UnityEngine.Object.Destroy(_beams[i].Go);
                if (_beams[i].Mat != null) UnityEngine.Object.Destroy(_beams[i].Mat);
            }
            _beams.Clear();
            for (int i = 0; i < _sheets.Count; i++)
            {
                if (_sheets[i].Go != null) UnityEngine.Object.Destroy(_sheets[i].Go);
            }
            _sheets.Clear();
            for (int i = 0; i < _decals.Count; i++)
            {
                if (_decals[i].Go != null) UnityEngine.Object.Destroy(_decals[i].Go);
            }
            _decals.Clear();
            for (int i = 0; i < _lights.Count; i++)
            {
                if (_lights[i].Go != null) UnityEngine.Object.Destroy(_lights[i].Go);
            }
            _lights.Clear();
            for (int i = 0; i < _fires.Count; i++)
            {
                if (_fires[i].Go != null) UnityEngine.Object.Destroy(_fires[i].Go);
            }
            _fires.Clear();
            _tempPtrs.Clear();
            foreach (var kv in _shields) _tempPtrs.Add(kv.Key);
            for (int i = 0; i < _tempPtrs.Count; i++) DestroyShieldRig(_shields[_tempPtrs[i]]);
            _shields.Clear();
            _lastGroundFireSpawn.Clear();
        }

        private static Vector2 Rotate2D(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            return new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
        }
    }
}
