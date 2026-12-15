using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace ZedArsenal
{
    /// <summary>
    /// 栓动与泵动武器（莫辛-纳甘 / AWM 及全部 ActionType.BoltAction 武器）拉栓音画协调与二代换弹守卫控制器：
    /// 1) 原版 BasicRangedWeapon.UpdateFiring 仍在 fireFrameFlag + 5（高帧率下仅 ~30ms）播放 boltActionClip，
    ///    导致被开火爆音掩盖；本控制器接管 boltActionClip 并按真实射击间隔与官方 gunReloadAnimV2 动作曲线
    ///    （栓动抬栓起手 t=0.20 / 泵动撸护木起手 t=0.16）精准锚定起播时机（切枪/换弹自动取消残留）；
    /// 2) 通过 PostRackCapable 后缀拦截修复官方二代系统漏检 ammoPlusOne 的漏洞，防止开膛与联动重武换弹后非法强塞 +1。
    /// </summary>
    internal static class BoltActionAudioController
    {
        private struct PendingBolt
        {
            public BasicRangedWeapon Weapon;
            public AudioClip Clip;
            public float DueTime;
        }

        private static readonly Dictionary<IntPtr, AudioClip> _boltClipByWeaponPtr = new Dictionary<IntPtr, AudioClip>(16);
        private static readonly Dictionary<IntPtr, int> _preFireFrameByPtr = new Dictionary<IntPtr, int>(16);
        private static readonly Dictionary<IntPtr, PendingBolt> _pendingBolts = new Dictionary<IntPtr, PendingBolt>(16);
        private static readonly List<IntPtr> _tempRemovePtrs = new List<IntPtr>(8);

        internal static void OnAfterWeaponInit(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            var attr = weapon.weaponAttr;
            if (attr == null || attr.gunActionType != ItemAttr_RangedWeapon.ActionType.BoltAction)
            {
                _boltClipByWeaponPtr.Remove(weapon.Pointer);
                return;
            }

            AudioClip clip = weapon.boltActionClip;
            if (clip == null)
            {
                try { clip = ModAudioRegistry.TryGet(attr.itemId, "boltActionClip"); } catch { clip = null; }
            }
            if (clip == null && !string.IsNullOrEmpty(attr.boltActionClip))
            {
                try
                {
                    if (!attr.boltActionClip.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    {
                        clip = Resources.Load<AudioClip>("Audio/" + attr.boltActionClip);
                    }
                }
                catch { clip = null; }
            }

            if (clip != null)
            {
                _boltClipByWeaponPtr[weapon.Pointer] = clip;
                // 置空原版字段，避免 30ms 内与枪口爆音重叠掩盖
                weapon.boltActionClip = null;
            }
        }

        internal static void OnBeforeWeaponFire(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            _preFireFrameByPtr[weapon.Pointer] = weapon.fireFrameFlag;
        }

        internal static void OnAfterWeaponFire(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            IntPtr ptr = weapon.Pointer;
            if (!_preFireFrameByPtr.TryGetValue(ptr, out int prevFrame)) return;
            _preFireFrameByPtr.Remove(ptr);

            if (weapon.fireFrameFlag == prevFrame) return; // 空仓点击或未真正击发
            if (!_boltClipByWeaponPtr.TryGetValue(ptr, out var clip) || clip == null) return;

            var attr = weapon.weaponAttr;
            float baseInterval = (attr != null && attr.fireInterval > 0.05f) ? attr.fireInterval : 0.75f;
            float mult = weapon.fireIntervalFloat > 0.05f ? weapon.fireIntervalFloat : 1.0f;
            float effInterval = Mathf.Max(0.25f, baseInterval * mult);

            bool isPumpShotgun = attr != null && attr.weaponType == RangedWeaponType.ShotGun;
            float delay = isPumpShotgun
                ? Mathf.Clamp(effInterval * 0.16f, 0.08f, 0.20f)
                : Mathf.Clamp(effInterval * 0.20f, 0.10f, 0.24f);

            _pendingBolts[ptr] = new PendingBolt
            {
                Weapon = weapon,
                Clip = clip,
                DueTime = Time.time + delay
            };
        }

        internal static void CancelPendingBolt(BasicRangedWeapon weapon)
        {
            if (weapon == null) return;
            _pendingBolts.Remove(weapon.Pointer);
            _preFireFrameByPtr.Remove(weapon.Pointer);
        }

        internal static void Tick()
        {
            if (_pendingBolts.Count == 0) return;
            float now = Time.time;
            _tempRemovePtrs.Clear();

            foreach (var kv in _pendingBolts)
            {
                var pb = kv.Value;
                if (pb.Weapon == null || pb.Clip == null)
                {
                    _tempRemovePtrs.Add(kv.Key);
                    continue;
                }
                if (now >= pb.DueTime)
                {
                    _tempRemovePtrs.Add(kv.Key);
                    try
                    {
                        if (pb.Weapon.gameObject != null && pb.Weapon.gameObject.activeInHierarchy && pb.Weapon.audioSource != null)
                        {
                            float baseVol = GameController.instance != null ? GameController.instance.soundVolume : 0.8f;
                            float vol = Mathf.Clamp(baseVol * 1.15f, 0.30f, 1.0f);
                            pb.Weapon.audioSource.PlayOneShot(pb.Clip, vol);
                        }
                    }
                    catch { }
                }
            }

            for (int i = 0; i < _tempRemovePtrs.Count; i++)
            {
                _pendingBolts.Remove(_tempRemovePtrs[i]);
            }
        }

        internal static void ResetSession()
        {
            _pendingBolts.Clear();
            _preFireFrameByPtr.Clear();
            _boltClipByWeaponPtr.Clear();
        }

        /// <summary>
        /// 修复官方 gunReloadAnimV2 中 BasicRangedWeapon.PostRackCapable 漏检 weaponAttr.ammoPlusOne 的漏洞：
        /// 阻断所有开膛待击武器（PKM/M240B/AA-12 及原版 M249/汤普森/乌兹等）与 4 把《废土重工》能源/生化/转管联动武器
        /// 在换完弹匣后被强行拉枪机并从弹匣抽扣 1 发塞入膛内变成 +1。
        /// </summary>
        internal static void OnAfterPostRackCapable(BasicRangedWeapon weapon, ref bool __result)
        {
            if (!__result || weapon == null) return;
            var attr = weapon.weaponAttr;
            if (attr == null) return;
            if (!attr.ammoPlusOne)
            {
                __result = false;
                return;
            }
            int id = attr.itemId;
            if (id == Phase2PilotContent.IdGunIndGaussRail
                || id == Phase2PilotContent.IdGunIndMinigunVulcan
                || id == Phase2PilotContent.IdGunIndPulseLaser
                || id == Phase2PilotContent.IdGunIndAcidThrower
                || id == Phase2PilotContent.IdGunIndPlasmaPlx9
                || id == Phase2PilotContent.IdGunIndArcCannon
                || id == Phase2PilotContent.IdGunIndThermiteFlamer
                || id == Phase2PilotContent.IdGunRpg7)
            {
                __result = false;
            }
        }
    }

    /// <summary>
    /// 联动重武、特种武器与 Stage 2B 全动态特效引擎：
    /// 1) M-99 高斯狙 / PLX-9 等离子炮（含绝地潜兵式 UNSAFE 超载紫红双环与扩展链弧）；
    /// 2) M134 火神曳光火星 / AER-12 青白激光 / 强酸 16 帧泼溅+酸池 DoT；
    /// 3) RPG-7 背喷推进焰+高爆破甲冲击、NTW-20 反器材侧喷与破片溅射；
    /// 4) ARC-7 3~4 敌跳跃感电链弧（3_ElectrifyBuff）、炎狱高温铝热喷流与暴雨不灭熔岩火池（1_BurningBuff）；
    /// 5) TriggerOverloadBlowupEffect / TriggerCritSparkBurst 蓄力临界预警火花与超时炸膛轰爆特效。
    /// 严格遵循 ZEDZONE_VFX_PIPELINE_SPEC：Shader.Find("Sprites/Default")、静态钉死防 Boehm GC、限量 Light2D 防 URP 崩溃。
    /// </summary>
    internal static class ArsenalCrossoverVfx
    {
        private enum CrossoverWeaponKind
        {
            None = 0,
            Gauss = 1,
            Vulcan = 2,
            PulseLaser = 3,
            AcidThrower = 4,
            Rpg7 = 5,
            Ntw20 = 6,
            Plx9 = 7,
            Arc7 = 8,
            Flamer = 9
        }

        private sealed class TrackedBulletInfo
        {
            public CrossoverWeaponKind Kind;
            public Vector2 StartPos;
            public float Wz;
            public BasicCharacterController Shooter;
            public sbyte ShooterZLevel;
            public int StandVz;
            public float BaseDamage;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public bool IsTracer;
            public bool IsOvercharged;
            public float OverchargeRatio;
            public bool HandledImpact;
            public bool VisualOnly;
        }

        private sealed class TimedBeamFx
        {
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

        private sealed class TimedSheetFx
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Sprite[] Frames;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
        }

        private sealed class TimedDecalFx
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Color BaseColor;
            public float Elapsed;
            public float Duration;
            public float FadeSec;
            public float BaseScale;
            public bool PulseAcid;
        }

        private sealed class TimedLightFx
        {
            public GameObject Go;
            public Light2D Light;
            public float PeakIntensity;
            public float Elapsed;
            public float Duration;
        }

        private sealed class TimedRingFx
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Color BaseColor;
            public float StartScale;
            public float EndScale;
            public float Elapsed;
            public float Duration;
        }

        private sealed class AcidDotState
        {
            public BasicCharacterController Target;
            public int Stacks;
            public float RemainingTime;
            public float NextTickIn;
        }

        private sealed class ThermitePoolHazard
        {
            public Vector2 Pos;
            public float Wz;
            public BasicCharacterController Shooter;
            public int StandVz;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public float RemainingTime;
            public float NextBurnTickIn;
            public float NextSparkTickIn;
            public GameObject DecalGo;
            public SpriteRenderer DecalSr;
            public float BaseScale;
            public bool VisualOnly;
        }

        private sealed class ActiveRpgRocket
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Vector2 Pos;
            public Vector2 Dir;
            public float Speed;
            public float MaxSpeed;
            public float Accel;
            public float Travelled;
            public float MaxDist;
            public float Elapsed;
            public float MaxLife;
            public float BaseDamage;
            public float Wz;
            public BasicCharacterController Shooter;
            public sbyte ShooterZLevel;
            public int StandVz;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public float TrailEmitAcc;
            public float SmokeEmitAcc;
            public float LightTickAcc;
            public bool VisualOnly;
        }

        private sealed class ActivePlasmaOrb
        {
            public GameObject Go;
            public SpriteRenderer OuterSr;
            public SpriteRenderer CoreSr;
            public TrailRenderer Trail;
            public Vector2 Pos;
            public Vector2 Dir;
            public float Speed;
            public float MaxSpeed;
            public float Accel;
            public float Travelled;
            public float MaxDist;
            public float Elapsed;
            public float MaxLife;
            public float BaseScale;
            public float BaseDamage;
            public float ChargeRatio;
            public bool IsPurple;
            public float Wz;
            public BasicCharacterController Shooter;
            public sbyte ShooterZLevel;
            public int StandVz;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public float TrailEmitAcc;
            public float LightTickAcc;
            public bool VisualOnly;
        }

        private sealed class ActiveSprayJet
        {
            public IntPtr WeaponPtr;
            public BasicRangedWeapon Weapon;
            public BasicCharacterController Shooter;
            public CrossoverWeaponKind Kind;
            public Vector2 Pos;
            public Vector2 Dir;
            public float ExpireAt;
            public float BaseDamage;
            public sbyte ShooterZLevel;
            public int StandVz;
            public int Layer;
            public int SortLayerId;
            public int Order;
            public float Wz;
            public float EmitAcc;
            public float SparkAcc;
            public float LightAcc;
            public float DamageAcc;
            public float HazardAcc;
            public bool VisualOnly;
        }

        private const int MaxActiveLights = 4;
        private const int MaxActiveGroundDecals = 20;
        private const int MaxActiveRings = 24;
        private const int MaxActiveThermitePools = 12;

        private static bool _assetsLoaded;
        private static bool _inSpecialDamage;
        private static int _vulcanShotCounter;
        private static float _lastVulcanMuzzleVfxAt = -10f;

        private static readonly List<UnityEngine.Object> _pinned = new List<UnityEngine.Object>(64);
        private static Shader _sprDefaultShader;
        private static Texture2D _texPlasmaStrip;
        private static Texture2D _texEmpArcStrip;
        private static Texture2D _texSoftGlow;
        private static Texture2D _texSparkPixel;
        private static Texture2D _texFlameCloud;
        private static Texture2D _texAcidCloud;
        private static Sprite _rpgRocketSprite;
        private static Sprite _plasmaOrbOuterSprite;
        private static Sprite _plasmaOrbCoreSprite;
        private static Material _plasmaSharedMat;
        private static Sprite[] _acidSplashFrames;
        private static Sprite _acidPoolDecalSprite;
        private static Sprite _empCraterDecalSprite;
        private static Sprite _thermitePoolDecalSprite;
        private static Sprite _ringPulseSprite;
        private static GameObject _cachedExplodePrefab;

        private static GameObject _psRootGo;
        private static ParticleSystem _psSmoke;
        private static ParticleSystemRenderer _psrSmoke;
        private static ParticleSystem _psSpark;
        private static ParticleSystemRenderer _psrSpark;
        private static ParticleSystem _psFlameJet;
        private static ParticleSystemRenderer _psrFlameJet;
        private static ParticleSystem _psAcidJet;
        private static ParticleSystemRenderer _psrAcidJet;

        private static readonly Dictionary<IntPtr, TrackedBulletInfo> _trackedBullets = new Dictionary<IntPtr, TrackedBulletInfo>(128);
        private static readonly List<TimedBeamFx> _beams = new List<TimedBeamFx>(32);
        private static readonly List<TimedSheetFx> _sheets = new List<TimedSheetFx>(16);
        private static readonly List<TimedDecalFx> _decals = new List<TimedDecalFx>(24);
        private static readonly List<TimedLightFx> _lights = new List<TimedLightFx>(8);
        private static readonly List<TimedRingFx> _rings = new List<TimedRingFx>(24);
        private static readonly Dictionary<IntPtr, AcidDotState> _acidDots = new Dictionary<IntPtr, AcidDotState>(32);
        private static readonly List<IntPtr> _tempDotKeys = new List<IntPtr>(16);
        private static readonly List<ThermitePoolHazard> _thermitePools = new List<ThermitePoolHazard>(16);
        private static readonly List<ActiveRpgRocket> _rpgRockets = new List<ActiveRpgRocket>(8);
        private static readonly List<ActivePlasmaOrb> _plasmaOrbs = new List<ActivePlasmaOrb>(16);
        private static readonly Dictionary<IntPtr, ActiveSprayJet> _activeSprays = new Dictionary<IntPtr, ActiveSprayJet>(4);
        private static readonly List<IntPtr> _tempSprayKeys = new List<IntPtr>(4);
        private static readonly Stack<AudioClip> _sprayOrigClipStack = new Stack<AudioClip>(4);
        private static readonly Dictionary<IntPtr, float> _lastSprayAudioAt = new Dictionary<IntPtr, float>(8);

        private static void EnsureAssetsLoaded()
        {
            if (_assetsLoaded) return;
            _assetsLoaded = true;

            _sprDefaultShader = Shader.Find("Sprites/Default");
            string vfxDir = ResolveVfxDirectory();
            string assetsDir = Phase2PilotContent.ResolveAssetsDirPath();
            _texPlasmaStrip = LoadTexturePng(Path.Combine(vfxDir, "fx_strip_plasma_beam_128x32.png"), TextureWrapMode.Repeat);
            _texEmpArcStrip = LoadTexturePng(Path.Combine(vfxDir, "fx_strip_emp_arc_128x16.png"), TextureWrapMode.Repeat);

            var acidSheetTex = LoadTexturePng(Path.Combine(vfxDir, "fx_sheet_acid_splash_256x256.png"), TextureWrapMode.Clamp);
            if (acidSheetTex != null && acidSheetTex.width >= 256 && acidSheetTex.height >= 256)
            {
                _acidSplashFrames = new Sprite[16];
                int idx = 0;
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
            _thermitePoolDecalSprite = BuildThermitePoolSprite(64);
            _texSoftGlow = BuildRadialSoftTexture(24);
            _texSparkPixel = BuildSolidSparkTexture(4);
            _texFlameCloud = BuildMultiLobeCloudTexture(64, false);
            _texAcidCloud = BuildMultiLobeCloudTexture(64, true);
            _rpgRocketSprite = LoadSpritePng(Path.Combine(assetsDir, "fx_rpg7_rocket_40x16.png"), 64f)
                ?? BuildFallbackRocketSprite();
            _plasmaOrbOuterSprite = BuildPlasmaOrbSprite(64, isCore: false);
            _plasmaOrbCoreSprite = BuildPlasmaOrbSprite(64, isCore: true);
            EnsurePlasmaSharedMaterial();
            EnsureRingPulseSprite();
        }

        private static Material EnsurePlasmaSharedMaterial()
        {
            if (_plasmaSharedMat != null) return _plasmaSharedMat;
            try
            {
                Shader sh = _sprDefaultShader ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _plasmaSharedMat = new Material(sh);
                    _plasmaSharedMat.hideFlags = HideFlags.HideAndDontSave;
                    _plasmaSharedMat.color = Color.white;
                    _pinned.Add(_plasmaSharedMat);
                }
            }
            catch { }
            return _plasmaSharedMat;
        }

        private static Sprite BuildPlasmaOrbSprite(int sz, bool isCore)
        {
            try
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
                        float a;
                        if (isCore)
                        {
                            a = d <= 0.24f
                                ? 1f
                                : Mathf.Pow(Mathf.Clamp01(1f - (d - 0.24f) / 0.44f), 2.1f);
                        }
                        else
                        {
                            float baseGlow = Mathf.Pow(Mathf.Clamp01(1f - d), 1.45f);
                            float energyRim = Mathf.Exp(-Mathf.Pow((d - 0.44f) / 0.14f, 2f)) * 0.32f;
                            a = Mathf.Clamp01(baseGlow * 0.92f + energyRim * Mathf.Clamp01(1f - d));
                        }
                        cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                _pinned.Add(tex);

                var sp = Sprite.Create(tex, new Rect(0f, 0f, sz, sz), new Vector2(0.5f, 0.5f), 64f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinned.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        private static Sprite EnsureRingPulseSprite()
        {
            if (_ringPulseSprite != null) return _ringPulseSprite;
            try
            {
                const int sz = 64;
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
                        float a = (d >= 0.68f && d <= 0.98f)
                            ? Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(d - 0.83f) / 0.15f), 1.35f)
                            : 0f;
                        cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                _pinned.Add(tex);

                var sp = Sprite.Create(tex, new Rect(0f, 0f, sz, sz), new Vector2(0.5f, 0.5f), 32f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinned.Add(sp);
                _ringPulseSprite = sp;
            }
            catch { _ringPulseSprite = null; }
            return _ringPulseSprite;
        }

        private static string ResolveVfxDirectory()
        {
            string modVfx = Path.Combine(Paths.GameRootPath, "Mods", "ZedArsenal", "assets", "vfx");
            if (Directory.Exists(modVfx)) return modVfx;
            return Path.Combine(Paths.GameRootPath, "ZedModKit", "assets_staging", "vfx_pilot");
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

        private static Texture2D BuildRadialSoftTexture(int sz)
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
                    cols[y * sz + x] = new Color(1f, 1f, 1f, Mathf.Pow(a, 1.55f));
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

        private static Texture2D BuildMultiLobeCloudTexture(int sz, bool acidBubbles)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color[sz * sz];
            float inv = 2f / Mathf.Max(1, sz - 1);
            // 6~7 个柔和偏移絮状核叠加，形成蓬松不规则焰团/酸雾，杜绝规则几何圆饼感
            Vector3[] lobes = acidBubbles
                ? new[]
                {
                    new Vector3(0.00f, 0.00f, 0.56f),
                    new Vector3(-0.24f, 0.14f, 0.42f),
                    new Vector3(0.25f, -0.10f, 0.44f),
                    new Vector3(-0.14f, -0.26f, 0.36f),
                    new Vector3(0.18f, 0.24f, 0.38f),
                    new Vector3(0.02f, -0.32f, 0.30f),
                    new Vector3(-0.34f, -0.05f, 0.30f)
                }
                : new[]
                {
                    new Vector3(0.00f, 0.00f, 0.60f),
                    new Vector3(-0.22f, 0.16f, 0.44f),
                    new Vector3(0.22f, 0.12f, 0.45f),
                    new Vector3(-0.18f, -0.22f, 0.42f),
                    new Vector3(0.20f, -0.20f, 0.40f),
                    new Vector3(0.00f, 0.28f, 0.34f)
                };

            for (int y = 0; y < sz; y++)
            {
                float ny = y * inv - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = x * inv - 1f;
                    float radial = Mathf.Sqrt(nx * nx + ny * ny);
                    if (radial >= 1f)
                    {
                        cols[y * sz + x] = Color.clear;
                        continue;
                    }
                    float acc = 0f;
                    for (int i = 0; i < lobes.Length; i++)
                    {
                        float dx = nx - lobes[i].x;
                        float dy = ny - lobes[i].y;
                        float r = Mathf.Sqrt(dx * dx + dy * dy) / lobes[i].z;
                        if (r < 1f)
                        {
                            float w = 1f - r * r;
                            acc = Mathf.Max(acc, w * w);
                        }
                    }
                    float edgeFade = Mathf.Clamp01(1f - radial * radial);
                    float a = Mathf.Clamp01(acc * edgeFade * (acidBubbles ? 1.10f : 1.18f));
                    cols[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            return tex;
        }

        private static Sprite BuildFallbackRocketSprite()
        {
            const int w = 36, h = 14;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var cols = new Color[w * h];
            Color olive = new Color(0.36f, 0.42f, 0.22f, 1f);
            Color dark = new Color(0.22f, 0.24f, 0.26f, 1f);
            Color tip = new Color(0.74f, 0.78f, 0.80f, 1f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool tube = (x <= 18 && y >= 5 && y <= 8) || (x <= 4 && y >= 3 && y <= 10);
                    bool head = x >= 19 && x <= 32 && Mathf.Abs(y - 6.5f) <= (x <= 26 ? 3.5f : 3.5f * (1f - (x - 26) / 7f));
                    bool fuse = x >= 33 && x <= 35 && y >= 6 && y <= 7;
                    if (fuse) cols[y * w + x] = tip;
                    else if (head) cols[y * w + x] = olive;
                    else if (tube) cols[y * w + x] = dark;
                    else cols[y * w + x] = Color.clear;
                }
            }
            tex.SetPixels((Il2CppStructArray<Color>)cols);
            tex.Apply(false, false);
            _pinned.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 64f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinned.Add(sp);
            return sp;
        }

        private static Material CreateScrollMaterial(Texture2D tex, Color tint)
        {
            Shader sh = _sprDefaultShader ?? Shader.Find("Sprites/Default");
            var mat = new Material(sh);
            mat.hideFlags = HideFlags.HideAndDontSave;
            if (tex != null) mat.mainTexture = tex;
            mat.color = tint;
            return mat;
        }

        private static void EnsureSharedParticles()
        {
            EnsureAssetsLoaded();
            if (_psRootGo != null && _psSmoke != null && _psSpark != null && _psFlameJet != null && _psAcidJet != null) return;
            if (_psRootGo != null)
            {
                try { UnityEngine.Object.Destroy(_psRootGo); } catch { }
            }
            _psRootGo = new GameObject("ZedArsenalSharedVfxParticles");
            _psRootGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_psRootGo);

            (_psSmoke, _psrSmoke) = CreateEmitter("ArsenalVfxSmokePs", _texSoftGlow, true, 0.72f, 1.60f, 256);
            (_psSpark, _psrSpark) = CreateEmitter("ArsenalVfxSparkPs", _texSparkPixel, false, 1.0f, 0.25f, 384);

            var flameGrad = new Gradient();
            flameGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.98f, 0.85f), 0f),
                    new GradientColorKey(new Color(1.0f, 0.56f, 0.14f), 0.30f),
                    new GradientColorKey(new Color(0.86f, 0.20f, 0.05f), 0.70f),
                    new GradientColorKey(new Color(0.28f, 0.08f, 0.04f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.88f, 0.32f),
                    new GradientAlphaKey(0.52f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            (_psFlameJet, _psrFlameJet) = CreateCustomJetEmitter("ArsenalVfxFlameJetPs", _texFlameCloud, flameGrad, 0.48f, 1.85f, 768);

            var acidGrad = new Gradient();
            acidGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.86f, 1.0f, 0.55f), 0f),
                    new GradientColorKey(new Color(0.48f, 0.84f, 0.16f), 0.35f),
                    new GradientColorKey(new Color(0.22f, 0.52f, 0.10f), 0.75f),
                    new GradientColorKey(new Color(0.12f, 0.25f, 0.06f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.92f, 0f),
                    new GradientAlphaKey(0.86f, 0.35f),
                    new GradientAlphaKey(0.48f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            (_psAcidJet, _psrAcidJet) = CreateCustomJetEmitter("ArsenalVfxAcidJetPs", _texAcidCloud, acidGrad, 0.42f, 1.55f, 768);
        }

        private static (ParticleSystem, ParticleSystemRenderer) CreateCustomJetEmitter(
            string name, Texture2D tex, Gradient grad, float startSizeRatio, float endSizeScale, int maxP)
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
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSizeRatio, 1f, endSizeScale));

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

        private static (ParticleSystem, ParticleSystemRenderer) CreateEmitter(
            string name, Texture2D tex, bool expandFade, float startSizeRatio, float endSizeScale, int maxP)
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
                    ? new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1.0f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSizeRatio, 1f, endSizeScale));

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

        private static void EmitSpark(Vector2 pos, float wz, Vector2 vel, Color32 col, float size, float life, int layer, int sortLayerId, int order)
        {
            EnsureSharedParticles();
            if (_psSpark == null) return;
            if (_psrSpark != null)
            {
                _psrSpark.gameObject.layer = layer;
                _psrSpark.sortingLayerID = sortLayerId;
                _psrSpark.sortingOrder = order;
            }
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
            EnsureSharedParticles();
            if (_psSmoke == null) return;
            if (_psrSmoke != null)
            {
                _psrSmoke.gameObject.layer = layer;
                _psrSmoke.sortingLayerID = sortLayerId;
                _psrSmoke.sortingOrder = order;
            }
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.startColor = col;
            _psSmoke.Emit(ep, 1);
        }

        private static void SpawnPulseLight(Vector2 pos, float wz, Color col, float outerRadius, float intensity, float duration)
        {
            try
            {
                if (_lights.Count >= MaxActiveLights)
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
                try { dayScale = Mathf.Clamp(BasicVehicle.GetHeadLightDayScale(), 0.28f, 1.15f); } catch { }

                var go = new GameObject("ArsenalCrossoverPulseLight");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.position = new Vector3(pos.x, pos.y, wz);
                var l2d = go.AddComponent<Light2D>();
                l2d.lightType = Light2D.LightType.Point;
                l2d.pointLightInnerRadius = Mathf.Max(0.25f, outerRadius * 0.20f);
                l2d.pointLightOuterRadius = Mathf.Max(0.9f, outerRadius);
                l2d.pointLightInnerAngle = 360f;
                l2d.pointLightOuterAngle = 360f;
                l2d.falloffIntensity = 0.72f;
                l2d.color = col;
                float peak = intensity * dayScale;
                l2d.intensity = peak;

                Light2D template = null;
                try { template = GameController.instance?.playerCharacter?.handFlashLight; } catch { }
                if (template != null && template.m_ApplyToSortingLayers != null && template.m_ApplyToSortingLayers.Length > 0)
                {
                    l2d.m_ApplyToSortingLayers = template.m_ApplyToSortingLayers;
                }
                else
                {
                    l2d.m_ApplyToSortingLayers = (Il2CppStructArray<int>)new int[] { 0 };
                }

                _lights.Add(new TimedLightFx
                {
                    Go = go,
                    Light = l2d,
                    PeakIntensity = peak,
                    Elapsed = 0f,
                    Duration = Mathf.Max(0.04f, duration)
                });
            }
            catch { }
        }

        private static void SpawnGroundDecal(Sprite sp, Vector2 pos, float wz, float diameter, Color tint, float duration, float fadeSec, int layer, int sortLayerId, int order, bool pulseAcid)
        {
            if (sp == null) return;
            if (_decals.Count >= MaxActiveGroundDecals)
            {
                if (_decals[0].Go != null) UnityEngine.Object.Destroy(_decals[0].Go);
                _decals.RemoveAt(0);
            }

            var go = new GameObject("ArsenalCrossoverGroundDecal");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(pos.x, pos.y, wz);
            go.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            float scale = Mathf.Max(0.22f, diameter / 3.0f);
            go.transform.localScale = new Vector3(scale, scale * 0.86f, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.color = tint;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = order;

            _decals.Add(new TimedDecalFx
            {
                Go = go,
                Sr = sr,
                BaseColor = tint,
                Elapsed = 0f,
                Duration = duration,
                FadeSec = fadeSec,
                BaseScale = scale,
                PulseAcid = pulseAcid
            });
        }

        private static void SetTrailGradient(TrailRenderer tr, Color cStart, Color cMid, Color cEnd, float widthMul, float timeScale = 1f)
        {
            if (tr == null) return;
            try
            {
                tr.widthMultiplier = Mathf.Max(0.02f, tr.widthMultiplier * widthMul);
                if (timeScale > 0.1f) tr.time = Mathf.Clamp(tr.time * timeScale, 0.04f, 0.45f);
                var grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(cStart, 0.0f),
                        new GradientColorKey(cMid, 0.45f),
                        new GradientColorKey(cEnd, 1.0f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(cStart.a, 0.0f),
                        new GradientAlphaKey(cMid.a, 0.45f),
                        new GradientAlphaKey(0f, 1.0f)
                    });
                tr.colorGradient = grad;
            }
            catch { }
        }

        private static void ResolveRenderContext(BasicBullet bullet, out int layer, out int sortLayerId, out int order, out float wz)
        {
            layer = 0;
            sortLayerId = 0;
            order = 10;
            wz = 0f;
            if (bullet == null) return;
            try
            {
                wz = bullet.transform.position.z;
                layer = bullet.gameObject.layer;
                var tr = bullet.trailRenderer;
                if (tr != null)
                {
                    sortLayerId = tr.sortingLayerID;
                    order = tr.sortingOrder;
                }
                else
                {
                    var sr = bullet.GetComponentInChildren<SpriteRenderer>();
                    if (sr != null)
                    {
                        sortLayerId = sr.sortingLayerID;
                        order = sr.sortingOrder;
                    }
                }
            }
            catch { }
        }

        private static CrossoverWeaponKind ClassifyWeapon(int weaponId)
        {
            if (weaponId == Phase2PilotContent.IdGunIndGaussRail && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Gauss;
            if (weaponId == Phase2PilotContent.IdGunIndMinigunVulcan && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Vulcan;
            if (weaponId == Phase2PilotContent.IdGunIndPulseLaser && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.PulseLaser;
            if (weaponId == Phase2PilotContent.IdGunIndAcidThrower && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.AcidThrower;
            if (weaponId == Phase2PilotContent.IdGunRpg7 && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Rpg7;
            if (weaponId == Phase2PilotContent.IdGunNtw20 && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Ntw20;
            if (weaponId == Phase2PilotContent.IdGunIndPlasmaPlx9 && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Plx9;
            if (weaponId == Phase2PilotContent.IdGunIndArcCannon && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Arc7;
            if (weaponId == Phase2PilotContent.IdGunIndThermiteFlamer && Phase2PilotContent.IsValidModRuntimeId(weaponId))
                return CrossoverWeaponKind.Flamer;
            return CrossoverWeaponKind.None;
        }

        internal static void OnBulletInit(BasicBullet bullet)
        {
            if (bullet == null || bullet.fireWeapon == null || bullet.fireWeapon.weaponAttr == null) return;
            var kind = ClassifyWeapon(bullet.fireWeapon.weaponAttr.itemId);
            if (kind == CrossoverWeaponKind.None) return;

            bool isRemoteVanilla = false;
            try
            {
                isRemoteVanilla = ZedZone.Net.NetProjectileSync.s_spawningRemote ||
                                  (bullet.fireCharacter != null && !bullet.fireCharacter.isPlayer);
            }
            catch { }

            if (isRemoteVanilla &&
                (kind == CrossoverWeaponKind.Rpg7 ||
                 kind == CrossoverWeaponKind.Plx9 ||
                 kind == CrossoverWeaponKind.Flamer ||
                 kind == CrossoverWeaponKind.AcidThrower))
            {
                // 远端玩家发射的重型火箭/离子炮团/喷火强酸改由 4 号独立二进制专线精准显形，拦截原版假子弹以防双发
                SuppressVanillaBullet(bullet);
                return;
            }

            EnsureAssetsLoaded();
            Vector2 startPos = (Vector2)bullet.transform.position;
            Vector2 dir = ((Vector2)bullet.transform.right).sqrMagnitude > 0.001f
                ? ((Vector2)bullet.transform.right).normalized
                : Vector2.right;
            ResolveRenderContext(bullet, out int layer, out int sortLayerId, out int order, out float wz);

            sbyte zLvl = 0;
            int standVz = 0;
            try
            {
                if (bullet.fireCharacter != null)
                {
                    standVz = bullet.fireCharacter.standVz;
                    if (bullet.fireCharacter.characterData != null) zLvl = bullet.fireCharacter.characterData.zLevel;
                    else if (bullet.fireCharacter.isPlayer) zLvl = ZedZone.Net.NetZLayers.LocalZLevel();
                }
            }
            catch { }

            if (kind == CrossoverWeaponKind.Rpg7)
            {
                EmitRpg7MuzzleBlast(startPos, dir, wz, layer, sortLayerId, order);

                float rocketDmg = bullet.bulletDamage;
                var shooter = bullet.fireCharacter;
                SuppressVanillaBullet(bullet);
                SpawnRpg7Rocket(startPos, dir, wz, shooter, zLvl, standVz, rocketDmg, layer, sortLayerId, order, visualOnly: false);
                ArsenalNetSync.BroadcastRpg7Rocket(startPos, dir, zLvl);
                return;
            }

            if (kind == CrossoverWeaponKind.Flamer || kind == CrossoverWeaponKind.AcidThrower)
            {
                var rw = bullet.fireWeapon;
                float sprayDmg = bullet.bulletDamage;
                var shooter = bullet.fireCharacter;
                SuppressVanillaBullet(bullet);
                RefreshOrStartSprayJet(kind, rw, shooter, startPos, dir, wz, zLvl, standVz, sprayDmg, layer, sortLayerId, order, visualOnly: false);
                ArsenalNetSync.BroadcastSprayBurst(
                    kind == CrossoverWeaponKind.Flamer ? ArsenalNetSync.SPRAY_KIND_FLAMER : ArsenalNetSync.SPRAY_KIND_ACID,
                    startPos, dir, zLvl);
                return;
            }

            if (kind == CrossoverWeaponKind.Plx9)
            {
                ArsenalDynamicWeaponsV2Controller.ConsumeChargedShot(bullet.fireWeapon, out float plxRatio, out bool isPurple);
                EmitPlx9MuzzleFlash(startPos, dir, wz, isPurple, layer, sortLayerId, order);

                float orbDmg = bullet.bulletDamage;
                var shooter = bullet.fireCharacter;
                SuppressVanillaBullet(bullet);
                SpawnPlx9PlasmaOrb(startPos, dir, wz, shooter, zLvl, standVz, orbDmg, plxRatio, isPurple, layer, sortLayerId, order, visualOnly: false);
                ArsenalNetSync.BroadcastPlx9Orb(startPos, dir, plxRatio, isPurple, zLvl);
                return;
            }

            bool isTracer = false;
            bool isOvercharged = false;
            float overchargeRatio = 0f;
            float now = Time.unscaledTime;

            if (kind == CrossoverWeaponKind.Gauss)
            {
                if (isRemoteVanilla)
                {
                    ArsenalNetSync.TryGetRemoteChargeHint(bullet.fireCharacter, out isOvercharged, out overchargeRatio);
                }
                else
                {
                    ArsenalDynamicWeaponsV2Controller.ConsumeChargedShot(bullet.fireWeapon, out overchargeRatio, out isOvercharged);
                }
                bullet.trailStyle = BulletTrailStyle.Railgun;
                if (isOvercharged)
                {
                    SetTrailGradient(bullet.trailRenderer,
                        new Color(1.0f, 0.96f, 1.0f, 1f),
                        new Color(0.84f, 0.36f, 1.0f, 0.96f),
                        new Color(0.18f, 0.78f, 1.0f, 0f),
                        1.85f, 1.40f);
                    for (int i = 0; i < 10; i++)
                    {
                        Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-38f, 38f)) * UnityEngine.Random.Range(4.2f, 9.0f);
                        Color32 c = (i % 2 == 0) ? new Color32(255, 132, 240, 255) : new Color32(145, 242, 255, 255);
                        EmitSpark(startPos, wz, vel, c, UnityEngine.Random.Range(0.08f, 0.13f), 0.22f, layer, sortLayerId, order + 2);
                    }
                    SpawnRingPulse(startPos + dir * 0.22f, wz, new Color(0.92f, 0.45f, 1.0f, 0.85f), 0.18f, 1.15f, 0.14f, layer, sortLayerId, order + 3);
                    SpawnPulseLight(startPos + dir * 0.4f, wz, new Color(0.90f, 0.48f, 1.0f, 1f), 5.6f, 1.55f, 0.16f);
                    try { GameController.instance?.SonarWaveEffect(startPos, 3.0f, -24f, 4.5f, 0.015f, 0.24f, false); } catch { }
                }
                else
                {
                    SetTrailGradient(bullet.trailRenderer,
                        new Color(0.92f, 1.0f, 1.0f, 1f),
                        new Color(0.32f, 0.85f, 1.0f, 0.92f),
                        new Color(0.10f, 0.48f, 0.85f, 0f),
                        1.35f, 1.25f);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-28f, 28f)) * UnityEngine.Random.Range(3.5f, 7.5f);
                        EmitSpark(startPos, wz, vel, new Color32(150, 240, 255, 255), UnityEngine.Random.Range(0.06f, 0.11f), 0.18f, layer, sortLayerId, order + 2);
                    }
                    SpawnPulseLight(startPos + dir * 0.4f, wz, new Color(0.55f, 0.92f, 1.0f, 1f), 4.6f, 1.25f, 0.12f);
                    try { GameController.instance?.SonarWaveEffect(startPos, 2.4f, -20f, 4f, 0.012f, 0.20f, false); } catch { }
                }
            }
            else if (kind == CrossoverWeaponKind.Ntw20)
            {
                bullet.trailStyle = BulletTrailStyle.Heavy;
                SetTrailGradient(bullet.trailRenderer,
                    new Color(1.0f, 0.98f, 0.82f, 1f),
                    new Color(1.0f, 0.64f, 0.20f, 0.92f),
                    new Color(0.65f, 0.22f, 0.08f, 0f),
                    1.55f, 1.30f);
                // 反器材双室制退器向两侧 ±72° 狂暴泄气火星
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 sideDir = Rotate2D(dir, side * 72f);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 vel = Rotate2D(sideDir, UnityEngine.Random.Range(-18f, 18f)) * UnityEngine.Random.Range(4.8f, 9.5f);
                        EmitSpark(startPos, wz, vel, new Color32(255, 212, 118, 255), UnityEngine.Random.Range(0.07f, 0.12f), 0.16f, layer, sortLayerId, order + 2);
                    }
                    EmitSmoke(startPos + sideDir * 0.18f, wz, sideDir * 2.8f, new Color32(165, 160, 154, 110), 0.42f, 0.36f, layer, sortLayerId, order + 1);
                }
                SpawnPulseLight(startPos + dir * 0.45f, wz, new Color(1.0f, 0.78f, 0.34f, 1f), 4.8f, 1.35f, 0.12f);
                try { GameController.instance?.SonarWaveEffect(startPos, 2.6f, -18f, 4f, 0.014f, 0.22f, false); } catch { }
            }
            else if (kind == CrossoverWeaponKind.Arc7)
            {
                bullet.trailStyle = BulletTrailStyle.Railgun;
                SetTrailGradient(bullet.trailRenderer,
                    new Color(0.94f, 1.0f, 1.0f, 1f),
                    new Color(0.28f, 0.88f, 1.0f, 0.95f),
                    new Color(0.08f, 0.42f, 0.96f, 0f),
                    1.30f, 1.15f);
                for (int i = 0; i < 5; i++)
                {
                    Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-36f, 36f)) * UnityEngine.Random.Range(3.6f, 7.6f);
                    EmitSpark(startPos, wz, vel, new Color32(138, 238, 255, 255), UnityEngine.Random.Range(0.06f, 0.11f), 0.18f, layer, sortLayerId, order + 2);
                }
                SpawnPulseLight(startPos + dir * 0.3f, wz, new Color(0.38f, 0.88f, 1.0f, 1f), 3.8f, 1.05f, 0.10f);
            }
            else if (kind == CrossoverWeaponKind.Vulcan)
            {
                _vulcanShotCounter++;
                isTracer = (_vulcanShotCounter % 3) == 1;
                bullet.trailStyle = BulletTrailStyle.Heavy;
                if (isTracer)
                {
                    SetTrailGradient(bullet.trailRenderer,
                        new Color(1.0f, 0.95f, 0.72f, 1f),
                        new Color(1.0f, 0.50f, 0.16f, 0.92f),
                        new Color(0.55f, 0.14f, 0.06f, 0f),
                        1.20f, 1.15f);
                }
                if (now - _lastVulcanMuzzleVfxAt >= 0.07f)
                {
                    _lastVulcanMuzzleVfxAt = now;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-24f, 24f)) * UnityEngine.Random.Range(4.0f, 8.0f);
                        EmitSpark(startPos, wz, vel, new Color32(255, 200, 95, 255), 0.07f, 0.14f, layer, sortLayerId, order + 2);
                    }
                    SpawnPulseLight(startPos + dir * 0.35f, wz, new Color(1.0f, 0.72f, 0.32f, 1f), 3.6f, 1.0f, 0.07f);
                }
            }
            else if (kind == CrossoverWeaponKind.PulseLaser)
            {
                bullet.trailStyle = BulletTrailStyle.Railgun;
                SetTrailGradient(bullet.trailRenderer,
                    new Color(0.95f, 1.0f, 1.0f, 1f),
                    new Color(0.36f, 0.92f, 1.0f, 0.95f),
                    new Color(0.08f, 0.56f, 0.92f, 0f),
                    1.15f, 1.10f);
                for (int i = 0; i < 3; i++)
                {
                    Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-32f, 32f)) * UnityEngine.Random.Range(3.0f, 6.2f);
                    EmitSpark(startPos, wz, vel, new Color32(140, 238, 255, 255), 0.06f, 0.14f, layer, sortLayerId, order + 2);
                }
                SpawnPulseLight(startPos + dir * 0.3f, wz, new Color(0.45f, 0.92f, 1.0f, 1f), 3.2f, 0.95f, 0.08f);
            }

            if (_trackedBullets.Count > 512) _trackedBullets.Clear();
            _trackedBullets[bullet.Pointer] = new TrackedBulletInfo
            {
                Kind = kind,
                StartPos = startPos,
                Wz = wz,
                Shooter = bullet.fireCharacter,
                ShooterZLevel = zLvl,
                StandVz = standVz,
                BaseDamage = bullet.bulletDamage,
                Layer = layer,
                SortLayerId = sortLayerId,
                Order = order,
                IsTracer = isTracer,
                IsOvercharged = isOvercharged,
                OverchargeRatio = overchargeRatio,
                HandledImpact = false,
                VisualOnly = isRemoteVanilla
            };
        }

        private static BasicCharacterController FindNearestHostileVictim(Vector2 hitPos, BasicCharacterController shooter, float radius)
        {
            try
            {
                var cols = Physics2D.OverlapCircleAll(hitPos, radius);
                if (cols == null || cols.Length == 0) return null;

                BasicCharacterController best = null;
                float bestSq = float.MaxValue;
                for (int i = 0; i < cols.Length; i++)
                {
                    var col = cols[i];
                    if (col == null) continue;
                    BasicCharacterController ch = null;
                    try { ch = col.GetComponentInParent<BasicCharacterController>(); } catch { ch = null; }
                    if (ch == null || !IsValidHostileVictim(shooter, ch)) continue;

                    float dSq = ((Vector2)ch.transform.position - hitPos).sqrMagnitude;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        best = ch;
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        internal static void OnBulletHit(BasicBullet bullet, bool hitConsumed)
        {
            if (bullet == null) return;
            if (!_trackedBullets.TryGetValue(bullet.Pointer, out var info) || info == null) return;
            if (info.HandledImpact) return;

            Vector2 impactPos = (Vector2)bullet.transform.position;
            BasicCharacterController victim = FindNearestHostileVictim(impactPos, info.Shooter, 1.05f);
            if (!hitConsumed && victim == null) return;

            info.HandledImpact = true;
            Vector2 normal = (info.StartPos - impactPos).sqrMagnitude > 0.001f
                ? (info.StartPos - impactPos).normalized
                : (Vector2)(-bullet.transform.right);

            TriggerImpactForBullet(info, impactPos, normal, victim);
        }

        internal static void OnBulletDestroy(BasicBullet bullet)
        {
            if (bullet == null) return;
            if (!_trackedBullets.TryGetValue(bullet.Pointer, out var info)) return;
            _trackedBullets.Remove(bullet.Pointer);
            if (info == null || info.HandledImpact) return;

            info.HandledImpact = true;
            Vector2 endPos = (Vector2)bullet.transform.position;
            if (info.Kind == CrossoverWeaponKind.Gauss ||
                info.Kind == CrossoverWeaponKind.PulseLaser ||
                info.Kind == CrossoverWeaponKind.Rpg7 ||
                info.Kind == CrossoverWeaponKind.Plx9 ||
                info.Kind == CrossoverWeaponKind.Arc7 ||
                info.Kind == CrossoverWeaponKind.Flamer)
            {
                Vector2 normal = (info.StartPos - endPos).sqrMagnitude > 0.001f ? (info.StartPos - endPos).normalized : Vector2.up;
                BasicCharacterController nearVictim = (info.Kind == CrossoverWeaponKind.Arc7 || info.Kind == CrossoverWeaponKind.Gauss)
                    ? FindNearestHostileVictim(endPos, info.Shooter, 1.6f)
                    : null;
                TriggerImpactForBullet(info, endPos, normal, nearVictim);
            }
        }

        private static void TriggerImpactForBullet(TrackedBulletInfo info, Vector2 endPos, Vector2 normal, BasicCharacterController victim)
        {
            EnsureAssetsLoaded();
            if (info.Kind == CrossoverWeaponKind.Gauss)
            {
                SpawnContinuousArc(info.StartPos, endPos, info.Wz, info.Layer, info.SortLayerId, info.Order + 4, info.IsOvercharged ? 0.44f : 0.32f, info.IsOvercharged ? 0.34f : 0.26f);
                int spCount = info.IsOvercharged ? 14 : 10;
                for (int i = 0; i < spCount; i++)
                {
                    Vector2 vel = Rotate2D(normal, UnityEngine.Random.Range(-75f, 75f)) * UnityEngine.Random.Range(2.4f, 7.2f);
                    Color32 col = info.IsOvercharged
                        ? ((i % 2 == 0) ? new Color32(255, 130, 244, 255) : new Color32(150, 244, 255, 255))
                        : ((i % 3 == 0) ? new Color32(255, 215, 130, 255) : new Color32(145, 240, 255, 255));
                    EmitSpark(endPos, info.Wz, vel, col, UnityEngine.Random.Range(0.07f, 0.13f), 0.24f, info.Layer, info.SortLayerId, info.Order + 5);
                }
                EmitSmoke(endPos, info.Wz, normal * 0.9f, new Color32(195, 215, 225, 80), 0.46f, 0.38f, info.Layer, info.SortLayerId, info.Order + 2);
                SpawnPulseLight(endPos, info.Wz, info.IsOvercharged ? new Color(0.92f, 0.48f, 1.0f, 1f) : new Color(0.56f, 0.92f, 1.0f, 1f),
                    info.IsOvercharged ? 6.0f : 4.8f, info.IsOvercharged ? 1.55f : 1.25f, 0.18f);
                if (info.IsOvercharged)
                {
                    SpawnRingPulse(endPos, info.Wz, new Color(0.92f, 0.44f, 1.0f, 0.90f), 0.30f, 3.0f, 0.24f, info.Layer, info.SortLayerId, info.Order + 6);
                    SpawnRingPulse(endPos, info.Wz, new Color(0.45f, 0.92f, 1.0f, 0.85f), 0.22f, 2.2f, 0.18f, info.Layer, info.SortLayerId, info.Order + 6);
                }
                SpawnGroundDecal(_empCraterDecalSprite, endPos, info.Wz, info.IsOvercharged ? 2.5f : 2.0f, new Color(0.85f, 0.94f, 1.0f, 0.72f), 6.5f, 1.5f, info.Layer, info.SortLayerId, Math.Max(0, info.Order - 6), false);

                if (victim != null)
                {
                    TryTriggerGaussChainLightning(info, victim, endPos);
                }
                if (!info.VisualOnly)
                {
                    ArsenalNetSync.BroadcastGaussImpact(info.IsOvercharged, info.StartPos, endPos, info.ShooterZLevel);
                }
            }
            else if (info.Kind == CrossoverWeaponKind.Plx9)
            {
                TriggerPlx9PlasmaOrbExplosion(endPos, info.Wz, info.Shooter, info.ShooterZLevel, info.StandVz, info.BaseDamage, info.IsOvercharged, info.Layer, info.SortLayerId, info.Order, info.VisualOnly);
            }
            else if (info.Kind == CrossoverWeaponKind.Rpg7)
            {
                TriggerRpg7Explosion(info, endPos);
            }
            else if (info.Kind == CrossoverWeaponKind.Ntw20)
            {
                TriggerNtw20ImpactBurst(info, endPos, normal, victim);
            }
            else if (info.Kind == CrossoverWeaponKind.Arc7)
            {
                TriggerArc7ChainLightning(info, endPos, victim);
            }
            else if (info.Kind == CrossoverWeaponKind.Flamer)
            {
                if (!info.VisualOnly && victim != null && IsValidHostileVictim(info.Shooter, victim))
                {
                    try { victim.AddBuff_Overlay(1, 0.015f); } catch { }
                }
                SpawnThermitePool(info, endPos, info.VisualOnly);
            }
            else if (info.Kind == CrossoverWeaponKind.PulseLaser)
            {
                SpawnLaserBeam(info.StartPos, endPos, info.Wz, info.Layer, info.SortLayerId, info.Order + 4);
                for (int i = 0; i < 6; i++)
                {
                    Vector2 vel = Rotate2D(normal, UnityEngine.Random.Range(-65f, 65f)) * UnityEngine.Random.Range(2.2f, 5.2f);
                    EmitSpark(endPos, info.Wz, vel, new Color32(150, 242, 255, 255), UnityEngine.Random.Range(0.06f, 0.10f), 0.18f, info.Layer, info.SortLayerId, info.Order + 5);
                }
                SpawnPulseLight(endPos, info.Wz, new Color(0.42f, 0.92f, 1.0f, 1f), 3.4f, 0.95f, 0.11f);
            }
            else if (info.Kind == CrossoverWeaponKind.AcidThrower)
            {
                SpawnAcidSplashAndPool(endPos, info.Wz, info.Layer, info.SortLayerId, info.Order);
                if (!info.VisualOnly && victim != null && IsValidHostileVictim(info.Shooter, victim))
                {
                    ApplyAcidMeltStack(victim);
                }
            }
            else if (info.Kind == CrossoverWeaponKind.Vulcan && info.IsTracer)
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector2 vel = Rotate2D(normal, UnityEngine.Random.Range(-60f, 60f)) * UnityEngine.Random.Range(3.2f, 7.2f);
                    EmitSpark(endPos, info.Wz, vel, new Color32(255, 204, 96, 255), UnityEngine.Random.Range(0.06f, 0.11f), 0.18f, info.Layer, info.SortLayerId, info.Order + 4);
                }
                EmitSmoke(endPos, info.Wz, normal * 0.8f, new Color32(168, 162, 152, 68), 0.36f, 0.30f, info.Layer, info.SortLayerId, info.Order + 2);
            }
        }

        private static void SpawnLaserBeam(Vector2 start, Vector2 end, float wz, int layer, int sortLayerId, int order)
        {
            Vector2 d = end - start;
            float len = Mathf.Max(0.25f, d.magnitude);
            var go = new GameObject("ArsenalPulseLaserBeam");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.24f;
            lr.endWidth = 0.18f;
            lr.numCapVertices = 2;
            lr.textureMode = LineTextureMode.Tile;
            lr.sortingLayerID = sortLayerId;
            lr.sortingOrder = order;

            var mat = CreateScrollMaterial(_texPlasmaStrip, Color.white);
            mat.mainTextureScale = new Vector2(Mathf.Max(1f, len * 0.45f), 1f);
            lr.sharedMaterial = mat;
            Color c0 = new Color(0.86f, 0.99f, 1.0f, 0.96f);
            Color c1 = new Color(0.32f, 0.86f, 1.0f, 0.88f);
            lr.startColor = c0;
            lr.endColor = c1;
            lr.SetPosition(0, new Vector3(start.x, start.y, wz));
            lr.SetPosition(1, new Vector3(end.x, end.y, wz));

            _beams.Add(new TimedBeamFx
            {
                Go = go,
                Lr = lr,
                Mat = mat,
                BaseStartCol = c0,
                BaseEndCol = c1,
                ScrollVel = new Vector2(-8.5f, 0f),
                Elapsed = 0f,
                Duration = 0.14f
            });
        }

        private static void SpawnContinuousArc(Vector2 start, Vector2 end, float wz, int layer, int sortLayerId, int order, float width, float duration, Color? arcColor = null)
        {
            Vector2 delta = end - start;
            float len = Mathf.Max(0.35f, delta.magnitude);
            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            int pts = Mathf.Clamp(Mathf.RoundToInt(len * 1.1f), 6, 18);

            var go = new GameObject("ArsenalGaussArc");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = pts;
            lr.startWidth = width;
            lr.endWidth = width * 0.8f;
            lr.numCornerVertices = 2;
            lr.textureMode = LineTextureMode.Tile;
            lr.sortingLayerID = sortLayerId;
            lr.sortingOrder = order;

            var mat = CreateScrollMaterial(_texEmpArcStrip, Color.white);
            mat.mainTextureScale = new Vector2(Mathf.Max(1f, len * 0.55f), 1f);
            lr.sharedMaterial = mat;
            Color cArc = arcColor ?? new Color(0.84f, 0.98f, 1.0f, 0.94f);
            lr.startColor = cArc;
            lr.endColor = cArc;
            for (int i = 0; i < pts; i++)
            {
                float u = i / (float)(pts - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                float off = (Mathf.Sin(u * 19f) * 0.18f + UnityEngine.Random.Range(-0.12f, 0.12f)) * env;
                Vector2 pt = start + dir * (len * u) + perp * off;
                lr.SetPosition(i, new Vector3(pt.x, pt.y, wz));
            }

            _beams.Add(new TimedBeamFx
            {
                Go = go,
                Lr = lr,
                Mat = mat,
                BaseStartCol = cArc,
                BaseEndCol = cArc,
                ScrollVel = new Vector2(-9.5f, 0f),
                Elapsed = 0f,
                Duration = duration
            });
        }

        private static void SpawnAcidSplashAndPool(Vector2 center, float wz, int layer, int sortLayerId, int order)
        {
            if (_acidSplashFrames != null && _acidSplashFrames.Length == 16)
            {
                var shGo = new GameObject("ArsenalAcidSplashSheet");
                shGo.hideFlags = HideFlags.HideAndDontSave;
                shGo.layer = layer;
                shGo.transform.position = new Vector3(center.x, center.y, wz);
                shGo.transform.localScale = new Vector3(1.85f, 1.85f, 1f);
                var sr = shGo.AddComponent<SpriteRenderer>();
                sr.sprite = _acidSplashFrames[0];
                sr.color = new Color(0.92f, 1.0f, 0.80f, 0.92f);
                sr.sortingLayerID = sortLayerId;
                sr.sortingOrder = order + 2;
                _sheets.Add(new TimedSheetFx
                {
                    Go = shGo,
                    Sr = sr,
                    Frames = _acidSplashFrames,
                    BaseColor = sr.color,
                    Elapsed = 0f,
                    Duration = 0.42f
                });
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 v = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(1.8f, 4.8f);
                EmitSpark(center, wz, v, new Color32(184, 217, 70, 255), UnityEngine.Random.Range(0.07f, 0.12f), 0.28f, layer, sortLayerId, order + 3);
            }
            for (int i = 0; i < 2; i++)
            {
                Vector2 off = UnityEngine.Random.insideUnitCircle * 0.4f;
                EmitSmoke(center + off, wz, off * 1.2f + new Vector2(0f, 0.35f), new Color32(132, 165, 62, 65), 0.65f, 0.50f, layer, sortLayerId, order + 1);
            }
            SpawnPulseLight(center, wz, new Color(0.58f, 0.78f, 0.24f, 1f), 3.0f, 0.78f, 0.22f);
            SpawnGroundDecal(_acidPoolDecalSprite, center, wz, 2.2f, new Color(0.95f, 1.0f, 0.88f, 0.84f), 5.5f, 1.4f, layer, sortLayerId, Math.Max(0, order - 6), true);
        }

        private static bool IsValidHostileVictim(BasicCharacterController shooter, BasicCharacterController target)
        {
            if (target == null || target.deadFlag) return false;
            if (shooter != null && target.Pointer == shooter.Pointer) return false;
            if (target.isPlayer) return false;
            try
            {
                if (shooter != null && BasicCharacterController.IsSameSideForDamage(shooter, target)) return false;
            }
            catch { }
            if (shooter == null)
            {
                try
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && BasicCharacterController.IsSameSideForDamage(p, target)) return false;
                }
                catch { }
            }
            try
            {
                if (target.characterData != null && BasicCharacterController.IsHostileCamp(target.characterData)) return true;
            }
            catch { }
            return target.TryCast<ZombieController>() != null || target.TryCast<HordeZombieController>() != null;
        }

        private static void TryTriggerGaussChainLightning(TrackedBulletInfo info, BasicCharacterController primaryVictim, Vector2 hitPos)
        {
            if (_inSpecialDamage || info == null || primaryVictim == null) return;
            try
            {
                float chainRadius = info.IsOvercharged ? 3.6f : 2.5f;
                int maxChains = info.IsOvercharged ? 3 : 2;
                float dmgRatio = info.IsOvercharged ? 0.42f : 0.28f;

                var cols = Physics2D.OverlapCircleAll(hitPos, chainRadius);
                if (cols == null || cols.Length == 0) return;

                var picked = new List<BasicCharacterController>(maxChains);
                var seen = new HashSet<IntPtr>();
                seen.Add(primaryVictim.Pointer);
                if (info.Shooter != null) seen.Add(info.Shooter.Pointer);

                for (int i = 0; i < cols.Length && picked.Count < maxChains; i++)
                {
                    var col = cols[i];
                    if (col == null) continue;
                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch == null || !seen.Add(ch.Pointer)) continue;
                    if (!IsValidHostileVictim(info.Shooter, ch)) continue;
                    if (Mathf.Abs(ch.standVz - primaryVictim.standVz) > 1) continue;
                    picked.Add(ch);
                }

                if (picked.Count == 0) return;
                float chainDmg = Mathf.Clamp(info.BaseDamage * dmgRatio, 120f, info.IsOvercharged ? 980f : 650f);
                _inSpecialDamage = true;
                for (int i = 0; i < picked.Count; i++)
                {
                    var target = picked[i];
                    Vector2 tPos = (Vector2)target.transform.position;
                    SpawnContinuousArc(hitPos, tPos, info.Wz, info.Layer, info.SortLayerId, info.Order + 5, info.IsOvercharged ? 0.34f : 0.24f, 0.24f);
                    Color32 sc = info.IsOvercharged ? new Color32(255, 138, 245, 255) : new Color32(150, 240, 255, 255);
                    EmitSpark(tPos, info.Wz, UnityEngine.Random.insideUnitCircle * 3.4f, sc, 0.11f, 0.22f, info.Layer, info.SortLayerId, info.Order + 6);
                    if (!info.VisualOnly)
                    {
                        var bodyPart = target.characterBodyParts != null && target.characterBodyParts.Length > 0 ? target.characterBodyParts[0] : null;
                        Vector2 force = (tPos - hitPos).sqrMagnitude > 0.001f ? (tPos - hitPos).normalized * 160f : Vector2.right * 110f;
                        target.OnDirectedHit(chainDmg, tPos, force, bodyPart, 1.0f, true, false, true, true, info.IsOvercharged ? 4 : 3);
                    }
                }
            }
            catch { }
            finally
            {
                _inSpecialDamage = false;
            }
        }

        private static void TriggerPlx9PlasmaOrbExplosion(
            Vector2 endPos, float wz, BasicCharacterController shooter, sbyte shooterZLevel, int standVz,
            float baseDamage, bool isPurple, int layer, int sortLayerId, int order, bool visualOnly = false)
        {
            if (isPurple)
            {
                SpawnRingPulse(endPos, wz, new Color(0.84f, 0.22f, 1.0f, 0.96f), 0.32f, 5.6f, 0.30f, layer, sortLayerId, order + 6);
                SpawnRingPulse(endPos, wz, new Color(1.0f, 0.56f, 0.96f, 0.90f), 0.20f, 3.6f, 0.22f, layer, sortLayerId, order + 7);
                for (int i = 0; i < 28; i++)
                {
                    Vector2 vel = Rotate2D(Vector2.right, UnityEngine.Random.Range(-180f, 180f)) * UnityEngine.Random.Range(3.2f, 10.6f);
                    Color32 c = (i % 3 == 0) ? new Color32(255, 230, 255, 255) : new Color32(214, 72, 255, 255);
                    EmitSpark(endPos, wz, vel, c, UnityEngine.Random.Range(0.08f, 0.15f), 0.28f, layer, sortLayerId, order + 7);
                }
                for (int i = 0; i < 6; i++)
                {
                    Vector2 smVel = UnityEngine.Random.insideUnitCircle * 1.4f + Vector2.up * 0.6f;
                    EmitSmoke(endPos, wz, smVel, new Color32(118, 64, 152, 118), UnityEngine.Random.Range(0.46f, 0.72f), 0.48f, layer, sortLayerId, order + 4);
                }
                SpawnPulseLight(endPos, wz, new Color(0.86f, 0.26f, 1.0f, 1f), 6.6f, 1.85f, 0.28f);
                SpawnGroundDecal(_empCraterDecalSprite, endPos, wz, 3.0f, new Color(0.92f, 0.56f, 1.0f, 0.84f), 7.5f, 1.8f, layer, sortLayerId, Math.Max(0, order - 6), false);
                try { GameController.instance?.SonarWaveEffect(endPos, 3.6f, -24f, 4.6f, 0.016f, 0.24f, false); } catch { }
            }
            else
            {
                SpawnRingPulse(endPos, wz, new Color(0.22f, 0.84f, 1.0f, 0.94f), 0.25f, 4.0f, 0.24f, layer, sortLayerId, order + 6);
                SpawnRingPulse(endPos, wz, new Color(0.88f, 0.98f, 1.0f, 0.88f), 0.16f, 2.6f, 0.16f, layer, sortLayerId, order + 7);
                for (int i = 0; i < 18; i++)
                {
                    Vector2 vel = Rotate2D(Vector2.right, UnityEngine.Random.Range(-180f, 180f)) * UnityEngine.Random.Range(2.6f, 8.2f);
                    Color32 c = (i % 3 == 0) ? new Color32(236, 252, 255, 255) : new Color32(62, 206, 255, 255);
                    EmitSpark(endPos, wz, vel, c, UnityEngine.Random.Range(0.07f, 0.13f), 0.24f, layer, sortLayerId, order + 7);
                }
                for (int i = 0; i < 4; i++)
                {
                    Vector2 smVel = UnityEngine.Random.insideUnitCircle * 1.1f + Vector2.up * 0.5f;
                    EmitSmoke(endPos, wz, smVel, new Color32(82, 146, 178, 108), UnityEngine.Random.Range(0.38f, 0.58f), 0.42f, layer, sortLayerId, order + 4);
                }
                SpawnPulseLight(endPos, wz, new Color(0.26f, 0.86f, 1.0f, 1f), 5.2f, 1.45f, 0.22f);
                SpawnGroundDecal(_empCraterDecalSprite, endPos, wz, 2.2f, new Color(0.60f, 0.92f, 1.0f, 0.80f), 6.5f, 1.5f, layer, sortLayerId, Math.Max(0, order - 6), false);
            }

            if (!visualOnly && !_inSpecialDamage)
            {
                try
                {
                    float radius = isPurple ? 4.6f : 3.2f;
                    var cols = Physics2D.OverlapCircleAll(endPos, radius);
                    if (cols != null && cols.Length > 0)
                    {
                        var hitChars = new HashSet<IntPtr>();
                        var hitTerrains = new HashSet<IntPtr>();
                        if (shooter != null) hitChars.Add(shooter.Pointer);

                        float peakDmg = isPurple
                            ? Mathf.Max(780f, baseDamage * 1.25f)
                            : Mathf.Max(420f, baseDamage * 1.10f);
                        _inSpecialDamage = true;
                        int arcHops = 0;

                        for (int i = 0; i < cols.Length; i++)
                        {
                            var col = cols[i];
                            if (col == null) continue;

                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null && hitChars.Add(ch.Pointer))
                            {
                                if (!IsValidHostileVictim(shooter, ch)) continue;
                                if (Mathf.Abs(ch.standVz - standVz) > 1) continue;

                                Vector2 tPos = (Vector2)ch.transform.position;
                                float d = Vector2.Distance(endPos, tPos);
                                if (d > radius + 0.30f) continue;

                                float t = Mathf.Clamp01(1f - d / radius);
                                float dmg = peakDmg * Mathf.Lerp(isPurple ? 0.50f : 0.45f, 1.0f, t);
                                Vector2 dir = (tPos - endPos).sqrMagnitude > 0.001f ? (tPos - endPos).normalized : Vector2.right;
                                float pushForce = Mathf.Lerp(isPurple ? 200f : 140f, isPurple ? 340f : 230f, t);
                                var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                                ch.OnDirectedHit(dmg, tPos, dir * pushForce, bp, isPurple ? 1.30f : 1.15f, true, false, true, true, 5);

                                if (isPurple)
                                {
                                    try { ch.AddBuff_Overlay(1, 0.012f); } catch { }
                                    if (arcHops < 3 && (tPos - endPos).sqrMagnitude > 0.04f)
                                    {
                                        arcHops++;
                                        SpawnContinuousArc(endPos, tPos, wz, layer, sortLayerId, order + 6, 0.34f, 0.24f, new Color(0.92f, 0.48f, 1.0f, 0.96f));
                                    }
                                }
                                continue;
                            }

                            var to = col.GetComponentInParent<TerrainObject>();
                            if (to != null && hitTerrains.Add(to.Pointer) && to.objectData != null && to.isInUse)
                            {
                                float d = Vector2.Distance(endPos, (Vector2)to.transform.position);
                                if (d <= radius)
                                {
                                    float t = Mathf.Clamp01(1f - d / radius);
                                    Vector2 dir = (Vector2)to.transform.position - endPos;
                                    Vector2 nDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
                                    try { to.OnHit(Mathf.Lerp(90f, isPurple ? 320f : 180f, t), nDir * 10f, new Vector3(endPos.x, endPos.y, 0f), 1.2f, 2); } catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    _inSpecialDamage = false;
                }
            }
            else if (visualOnly && isPurple)
            {
                // 远端过载紫雷仅渲染近处敌方视觉弧线，绝不伤血
                try
                {
                    var cols = Physics2D.OverlapCircleAll(endPos, 4.6f);
                    if (cols != null && cols.Length > 0)
                    {
                        var hitChars = new HashSet<IntPtr>();
                        int arcHops = 0;
                        for (int i = 0; i < cols.Length && arcHops < 3; i++)
                        {
                            var col = cols[i];
                            if (col == null) continue;
                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch == null || !hitChars.Add(ch.Pointer)) continue;
                            if (!IsValidHostileVictim(shooter, ch) || Mathf.Abs(ch.standVz - standVz) > 1) continue;
                            Vector2 tPos = (Vector2)ch.transform.position;
                            if ((tPos - endPos).sqrMagnitude > 0.04f)
                            {
                                arcHops++;
                                SpawnContinuousArc(endPos, tPos, wz, layer, sortLayerId, order + 6, 0.34f, 0.24f, new Color(0.92f, 0.48f, 1.0f, 0.96f));
                            }
                        }
                    }
                }
                catch { }
            }

            if (!visualOnly)
            {
                try
                {
                    GameController.instance?.PlayerNoise(new Vector3(endPos.x, endPos.y, 0f), isPurple ? 36f : 26f, false, true, shooterZLevel, shooter);
                }
                catch { }
            }
            else
            {
                PlayRemoteExplosionAudioFallback(endPos, isPurple ? 0.92f : 0.78f);
            }
        }

        private static void TriggerRpg7Explosion(TrackedBulletInfo info, Vector2 endPos)
        {
            if (!info.VisualOnly)
            {
                var expPref = ResolveExplodePrefab();
                if (expPref != null)
                {
                    try
                    {
                        FactoryMechEffects.Explosion(expPref, endPos, info.Shooter, 1.15f, info.ShooterZLevel, true, true, 0f, 0.1f, false);
                    }
                    catch { }
                }
            }

            SpawnRingPulse(endPos, info.Wz, new Color(1.0f, 0.72f, 0.24f, 0.94f), 0.35f, 5.4f, 0.32f, info.Layer, info.SortLayerId, info.Order + 6);
            SpawnRingPulse(endPos, info.Wz, new Color(1.0f, 0.94f, 0.76f, 0.85f), 0.20f, 3.2f, 0.20f, info.Layer, info.SortLayerId, info.Order + 7);
            EmitSharedSparkBurst(endPos, info.Wz, Vector2.right, 22, 180f, 4.5f, 13.0f, new Color32(255, 202, 92, 255), 0.08f, 0.16f, 0.30f, info.Layer, info.SortLayerId, info.Order + 7);
            EmitSharedSmokeBurst(endPos, info.Wz, Vector2.up, 10, 180f, 0.9f, 3.4f, new Color32(78, 76, 72, 152), 0.42f, 0.75f, 0.78f, info.Layer, info.SortLayerId, info.Order + 5);
            SpawnPulseLight(endPos, info.Wz, new Color(1.0f, 0.64f, 0.20f, 1f), 6.5f, 1.85f, 0.28f);
            SpawnGroundDecal(_empCraterDecalSprite, endPos, info.Wz, 2.8f, new Color(0.42f, 0.38f, 0.34f, 0.84f), 8.0f, 2.0f, info.Layer, info.SortLayerId, Math.Max(0, info.Order - 6), false);

            if (!info.VisualOnly && !_inSpecialDamage)
            {
                try
                {
                    const float radius = 5.0f;
                    var cols = Physics2D.OverlapCircleAll(endPos, radius);
                    if (cols != null && cols.Length > 0)
                    {
                        var hitChars = new HashSet<IntPtr>();
                        var hitTerrains = new HashSet<IntPtr>();
                        if (info.Shooter != null) hitChars.Add(info.Shooter.Pointer);

                        _inSpecialDamage = true;
                        for (int i = 0; i < cols.Length; i++)
                        {
                            var col = cols[i];
                            if (col == null) continue;

                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null && hitChars.Add(ch.Pointer))
                            {
                                if (!IsValidHostileVictim(info.Shooter, ch)) continue;
                                if (Mathf.Abs(ch.standVz - info.StandVz) > 1) continue;
                                Vector2 tPos = (Vector2)ch.transform.position;
                                float d = Vector2.Distance(endPos, tPos);
                                if (d > radius + 0.35f) continue;
                                float t = Mathf.Clamp01(1f - d / radius);
                                float peakDmg = Mathf.Max(680f, info.BaseDamage * 1.45f);
                                float dmg = Mathf.Lerp(280f, peakDmg, t);
                                Vector2 dir = (tPos - endPos).sqrMagnitude > 0.001f ? (tPos - endPos).normalized : Vector2.right;
                                var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                                ch.OnDirectedHit(dmg, tPos, dir * Mathf.Lerp(240f, 520f, t), bp, 1.4f, true, false, true, true, 5);
                                continue;
                            }

                            var to = col.GetComponentInParent<TerrainObject>();
                            if (to != null && hitTerrains.Add(to.Pointer) && to.objectData != null && to.isInUse)
                            {
                                float d = Vector2.Distance(endPos, (Vector2)to.transform.position);
                                if (d <= radius)
                                {
                                    float t = Mathf.Clamp01(1f - d / radius);
                                    Vector2 dir = (Vector2)to.transform.position - endPos;
                                    Vector2 nDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
                                    try { to.OnHit(Mathf.Lerp(220f, 560f, t), nDir * 14f, new Vector3(endPos.x, endPos.y, 0f), 1.5f, 2); } catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    _inSpecialDamage = false;
                }
            }

            if (!info.VisualOnly)
            {
                try
                {
                    GameController.instance?.PlayerNoise(new Vector3(endPos.x, endPos.y, 0f), 36f, false, true, info.ShooterZLevel, info.Shooter);
                }
                catch { }
            }
            else
            {
                PlayRemoteExplosionAudioFallback(endPos, 1.0f);
            }
        }

        private static void TriggerNtw20ImpactBurst(TrackedBulletInfo info, Vector2 endPos, Vector2 normal, BasicCharacterController victim)
        {
            SpawnRingPulse(endPos, info.Wz, new Color(1.0f, 0.78f, 0.32f, 0.90f), 0.16f, 1.95f, 0.18f, info.Layer, info.SortLayerId, info.Order + 6);
            for (int i = 0; i < 12; i++)
            {
                Vector2 vel = Rotate2D(normal, UnityEngine.Random.Range(-85f, 85f)) * UnityEngine.Random.Range(3.4f, 8.6f);
                Color32 c = (i % 3 == 0) ? new Color32(255, 240, 175, 255) : new Color32(255, 162, 68, 255);
                EmitSpark(endPos, info.Wz, vel, c, UnityEngine.Random.Range(0.07f, 0.12f), 0.22f, info.Layer, info.SortLayerId, info.Order + 5);
            }
            EmitSmoke(endPos, info.Wz, normal * 1.1f, new Color32(142, 138, 132, 92), 0.44f, 0.38f, info.Layer, info.SortLayerId, info.Order + 2);
            SpawnPulseLight(endPos, info.Wz, new Color(1.0f, 0.76f, 0.30f, 1f), 3.8f, 1.15f, 0.14f);
            SpawnGroundDecal(_empCraterDecalSprite, endPos, info.Wz, 1.65f, new Color(0.55f, 0.48f, 0.42f, 0.68f), 5.5f, 1.4f, info.Layer, info.SortLayerId, Math.Max(0, info.Order - 6), false);

            if (info.VisualOnly || _inSpecialDamage) return;
            try
            {
                const float radius = 1.65f;
                var cols = Physics2D.OverlapCircleAll(endPos, radius);
                if (cols != null && cols.Length > 0)
                {
                    var seen = new HashSet<IntPtr>();
                    if (victim != null) seen.Add(victim.Pointer);
                    if (info.Shooter != null) seen.Add(info.Shooter.Pointer);

                    _inSpecialDamage = true;
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || !seen.Add(ch.Pointer)) continue;
                        if (!IsValidHostileVictim(info.Shooter, ch)) continue;
                        if (Mathf.Abs(ch.standVz - info.StandVz) > 1) continue;
                        Vector2 tPos = (Vector2)ch.transform.position;
                        float d = Vector2.Distance(endPos, tPos);
                        if (d > radius + 0.2f) continue;
                        float t = Mathf.Clamp01(1f - d / radius);
                        float dmg = Mathf.Lerp(90f, 220f, t);
                        Vector2 push = (tPos - endPos).sqrMagnitude > 0.001f ? (tPos - endPos).normalized * 175f : Vector2.right * 120f;
                        var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                        ch.OnDirectedHit(dmg, tPos, push, bp, 1.1f, true, false, true, true, 5);
                    }
                }
            }
            catch { }
            finally
            {
                _inSpecialDamage = false;
            }
        }

        private static void TriggerArc7ChainLightning(TrackedBulletInfo info, Vector2 endPos, BasicCharacterController victim)
        {
            SpawnContinuousArc(info.StartPos, endPos, info.Wz, info.Layer, info.SortLayerId, info.Order + 4, 0.30f, 0.24f);
            SpawnPulseLight(endPos, info.Wz, new Color(0.36f, 0.88f, 1.0f, 1f), 4.2f, 1.15f, 0.14f);
            EmitSharedSparkBurst(endPos, info.Wz, Vector2.right, 8, 180f, 2.2f, 5.8f, new Color32(138, 240, 255, 255), 0.06f, 0.11f, 0.20f, info.Layer, info.SortLayerId, info.Order + 5);

            if (!info.VisualOnly && victim != null && IsValidHostileVictim(info.Shooter, victim))
            {
                try { victim.AddBuff_Overlay(3, 0.012f); } catch { }
            }

            if (_inSpecialDamage) return;
            try
            {
                var seen = new HashSet<IntPtr>();
                if (info.Shooter != null) seen.Add(info.Shooter.Pointer);
                if (victim != null) seen.Add(victim.Pointer);

                Vector2 curOrigin = victim != null ? (Vector2)victim.transform.position : endPos;
                int refVz = victim != null ? victim.standVz : info.StandVz;

                _inSpecialDamage = true;
                for (int hop = 0; hop < 4; hop++)
                {
                    var cols = Physics2D.OverlapCircleAll(curOrigin, 4.2f);
                    if (cols == null || cols.Length == 0) break;

                    BasicCharacterController nextTarget = null;
                    float bestSq = float.MaxValue;
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var ch = col.GetComponentInParent<BasicCharacterController>();
                        if (ch == null || seen.Contains(ch.Pointer)) continue;
                        if (!IsValidHostileVictim(info.Shooter, ch)) continue;
                        if (Mathf.Abs(ch.standVz - refVz) > 1) continue;
                        float dSq = ((Vector2)ch.transform.position - curOrigin).sqrMagnitude;
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            nextTarget = ch;
                        }
                    }

                    if (nextTarget == null) break;
                    seen.Add(nextTarget.Pointer);
                    Vector2 tPos = (Vector2)nextTarget.transform.position;
                    float width = Mathf.Max(0.16f, 0.28f - hop * 0.03f);
                    SpawnContinuousArc(curOrigin, tPos, info.Wz, info.Layer, info.SortLayerId, info.Order + 5, width, 0.22f);
                    EmitSpark(tPos, info.Wz, UnityEngine.Random.insideUnitCircle * 3.0f, new Color32(142, 240, 255, 255), 0.10f, 0.20f, info.Layer, info.SortLayerId, info.Order + 6);

                    if (!info.VisualOnly)
                    {
                        float mult = Mathf.Max(0.32f, 0.72f - hop * 0.10f);
                        float dmg = Mathf.Clamp(info.BaseDamage * mult, 36f, 420f);
                        var bp = nextTarget.characterBodyParts != null && nextTarget.characterBodyParts.Length > 0 ? nextTarget.characterBodyParts[0] : null;
                        Vector2 push = (tPos - curOrigin).sqrMagnitude > 0.001f ? (tPos - curOrigin).normalized * 110f : Vector2.right * 80f;
                        nextTarget.OnDirectedHit(dmg, tPos, push, bp, 1.0f, true, false, true, true, 3);
                        try { nextTarget.AddBuff_Overlay(3, 0.012f); } catch { }
                    }

                    curOrigin = tPos;
                }
            }
            catch { }
            finally
            {
                _inSpecialDamage = false;
            }
        }

        private static void SpawnThermitePool(TrackedBulletInfo info, Vector2 center, bool visualOnly = false)
        {
            if (_thermitePools.Count >= MaxActiveThermitePools)
            {
                if (_thermitePools[0].DecalGo != null) UnityEngine.Object.Destroy(_thermitePools[0].DecalGo);
                _thermitePools.RemoveAt(0);
            }

            EmitSharedSparkBurst(center, info.Wz, Vector2.up, 8, 180f, 1.6f, 4.5f, new Color32(255, 192, 74, 255), 0.07f, 0.13f, 0.28f, info.Layer, info.SortLayerId, info.Order + 3);
            SpawnPulseLight(center, info.Wz, new Color(1.0f, 0.52f, 0.14f, 1f), 3.4f, 0.95f, 0.25f);

            GameObject go = null;
            SpriteRenderer sr = null;
            float baseScale = 0.85f;
            if (_thermitePoolDecalSprite != null)
            {
                go = new GameObject("ArsenalThermitePoolDecal");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = info.Layer;
                go.transform.position = new Vector3(center.x, center.y, info.Wz);
                go.transform.rotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                go.transform.localScale = new Vector3(baseScale, baseScale * 0.84f, 1f);
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = _thermitePoolDecalSprite;
                sr.color = new Color(1.0f, 0.92f, 0.80f, 0.90f);
                sr.sortingLayerID = info.SortLayerId;
                sr.sortingOrder = Math.Max(0, info.Order - 6);
            }

            _thermitePools.Add(new ThermitePoolHazard
            {
                Pos = center,
                Wz = info.Wz,
                Shooter = info.Shooter,
                StandVz = info.StandVz,
                Layer = info.Layer,
                SortLayerId = info.SortLayerId,
                Order = info.Order,
                RemainingTime = 6.5f,
                NextBurnTickIn = 0.15f,
                NextSparkTickIn = 0.08f,
                DecalGo = go,
                DecalSr = sr,
                BaseScale = baseScale,
                VisualOnly = visualOnly
            });
        }

        internal static void TriggerCritSparkBurst(Vector3 pos)
        {
            EnsureAssetsLoaded();
            int layer = 0, sortLayerId = 0, order = 20;
            try
            {
                var sr = GameController.instance?.playerCharacter?.rangedWeapon?.weaponSpriteRenderer;
                if (sr != null)
                {
                    layer = sr.gameObject.layer;
                    sortLayerId = sr.sortingLayerID;
                    order = sr.sortingOrder + 4;
                }
            }
            catch { }

            Vector2 p = (Vector2)pos;
            for (int i = 0; i < 3; i++)
            {
                Vector2 vel = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(2.4f, 5.8f);
                Color32 col = (i == 0) ? new Color32(255, 240, 230, 255) : new Color32(255, 76, 86, 255);
                EmitSpark(p, pos.z, vel, col, UnityEngine.Random.Range(0.06f, 0.11f), 0.16f, layer, sortLayerId, order);
            }
        }

        internal static void TriggerOverloadBlowupEffect(Vector3 boomPos, BasicRangedWeapon rw)
        {
            EnsureAssetsLoaded();
            int layer = 0, sortLayerId = 0, order = 18;
            try
            {
                var sr = rw != null ? rw.weaponSpriteRenderer : null;
                if (sr != null)
                {
                    layer = sr.gameObject.layer;
                    sortLayerId = sr.sortingLayerID;
                    order = sr.sortingOrder + 4;
                }
            }
            catch { }

            Vector2 pos = (Vector2)boomPos;
            float wz = boomPos.z;
            SpawnRingPulse(pos, wz, new Color(1.0f, 0.34f, 0.62f, 0.96f), 0.30f, 4.8f, 0.30f, layer, sortLayerId, order + 2);
            SpawnRingPulse(pos, wz, new Color(0.54f, 0.92f, 1.0f, 0.90f), 0.22f, 3.6f, 0.22f, layer, sortLayerId, order + 3);
            for (int i = 0; i < 24; i++)
            {
                Vector2 vel = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(3.5f, 11.5f);
                Color32 col = (i % 3 == 0)
                    ? new Color32(255, 224, 148, 255)
                    : ((i % 2 == 0) ? new Color32(255, 88, 178, 255) : new Color32(138, 238, 255, 255));
                EmitSpark(pos, wz, vel, col, UnityEngine.Random.Range(0.08f, 0.15f), 0.28f, layer, sortLayerId, order + 4);
            }
            EmitSharedSmokeBurst(pos, wz, Vector2.up, 8, 180f, 0.8f, 3.2f, new Color32(82, 76, 78, 145), 0.40f, 0.68f, 0.65f, layer, sortLayerId, order + 1);
            SpawnPulseLight(pos, wz, new Color(1.0f, 0.40f, 0.68f, 1f), 6.2f, 1.80f, 0.34f);
            SpawnGroundDecal(_empCraterDecalSprite, pos, wz, 2.4f, new Color(0.48f, 0.42f, 0.50f, 0.82f), 7.0f, 1.8f, layer, sortLayerId, Math.Max(0, order - 8), false);
            try { GameController.instance?.SonarWaveEffect(pos, 4.0f, -25f, 5.0f, 0.018f, 0.28f, false); } catch { }
        }

        private static GameObject ResolveExplodePrefab()
        {
            if (_cachedExplodePrefab != null) return _cachedExplodePrefab;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.explosionBrickEffectPrefab != null)
                {
                    _cachedExplodePrefab = gc.explosionBrickEffectPrefab;
                    return _cachedExplodePrefab;
                }
                var g600 = Resources.Load<GameObject>("Item/Throwable/600");
                if (g600 != null)
                {
                    var bg = g600.GetComponent<BasicGrenade>();
                    if (bg != null && bg.explodePref != null) _cachedExplodePrefab = bg.explodePref;
                }
            }
            catch { }
            return _cachedExplodePrefab;
        }

        private static Sprite BuildThermitePoolSprite(int sz)
        {
            try
            {
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var cols = new Color[sz * sz];
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float ang = Mathf.Atan2(dy, dx);
                        float wobble = 0.82f + 0.14f * Mathf.Sin(ang * 5f + 0.7f) + 0.06f * Mathf.Cos(ang * 9f);
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / wobble;
                        if (d > 1.0f)
                        {
                            cols[y * sz + x] = Color.clear;
                        }
                        else if (d < 0.38f)
                        {
                            cols[y * sz + x] = new Color(1.0f, 0.90f, 0.45f, 0.94f);
                        }
                        else if (d < 0.72f)
                        {
                            cols[y * sz + x] = new Color(1.0f, 0.42f, 0.10f, 0.88f);
                        }
                        else
                        {
                            float edge = Mathf.Clamp01((1.0f - d) / 0.28f);
                            cols[y * sz + x] = new Color(0.55f, 0.14f, 0.06f, 0.78f * edge);
                        }
                    }
                }
                tex.SetPixels((Il2CppStructArray<Color>)cols);
                tex.Apply(false, false);
                _pinned.Add(tex);

                var sp = Sprite.Create(tex, new Rect(0f, 0f, sz, sz), new Vector2(0.5f, 0.5f), 32f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinned.Add(sp);
                return sp;
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyAcidMeltStack(BasicCharacterController victim)
        {
            if (victim == null || victim.deadFlag) return;
            IntPtr ptr = victim.Pointer;
            if (_acidDots.TryGetValue(ptr, out var st) && st != null)
            {
                st.Target = victim;
                st.Stacks = Math.Min(3, st.Stacks + 1);
                st.RemainingTime = 4.0f;
            }
            else
            {
                if (_acidDots.Count > 64) _acidDots.Clear();
                _acidDots[ptr] = new AcidDotState
                {
                    Target = victim,
                    Stacks = 1,
                    RemainingTime = 4.0f,
                    NextTickIn = 0.50f
                };
            }
        }

        internal static void Tick()
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);

            TickRpg7Rockets(dt);
            TickPlx9PlasmaOrbs(dt);
            TickActiveSprays(dt);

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
                float u = Mathf.Clamp01(b.Elapsed / Mathf.Max(0.01f, b.Duration));
                float alpha = 1f - u * u;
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

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Elapsed += dt;
                if (r.Elapsed >= r.Duration || r.Go == null || r.Sr == null)
                {
                    if (r.Go != null) UnityEngine.Object.Destroy(r.Go);
                    _rings.RemoveAt(i);
                    continue;
                }
                float u = Mathf.Clamp01(r.Elapsed / Mathf.Max(0.01f, r.Duration));
                float sc = Mathf.Lerp(r.StartScale, r.EndScale, 1f - (1f - u) * (1f - u));
                r.Go.transform.localScale = new Vector3(sc, sc, 1f);
                var c = r.BaseColor;
                c.a *= (1f - u) * (1f - u);
                r.Sr.color = c;
            }

            if (_acidDots.Count > 0 && !_inSpecialDamage)
            {
                _tempDotKeys.Clear();
                foreach (var kv in _acidDots)
                {
                    var st = kv.Value;
                    if (st == null || st.Target == null || st.Target.deadFlag || st.RemainingTime <= 0f)
                    {
                        _tempDotKeys.Add(kv.Key);
                        continue;
                    }
                    st.RemainingTime -= dt;
                    st.NextTickIn -= dt;
                    if (st.NextTickIn <= 0f)
                    {
                        st.NextTickIn = 0.50f;
                        try
                        {
                            _inSpecialDamage = true;
                            Vector2 tPos = (Vector2)st.Target.transform.position;
                            var bp = st.Target.characterBodyParts != null && st.Target.characterBodyParts.Length > 0 ? st.Target.characterBodyParts[0] : null;
                            st.Target.OnDirectedHit(65f * st.Stacks, tPos, Vector2.zero, bp, 1.0f, true, false, false, true, 3);
                            EmitSpark(tPos + UnityEngine.Random.insideUnitCircle * 0.25f, st.Target.transform.position.z,
                                new Vector2(0f, 1.1f), new Color32(184, 217, 70, 255), 0.08f, 0.24f, 0, 0, 15);
                            EmitSpark(tPos + UnityEngine.Random.insideUnitCircle * 0.25f, st.Target.transform.position.z,
                                new Vector2(0.3f, 0.9f), new Color32(150, 192, 48, 255), 0.07f, 0.22f, 0, 0, 15);
                        }
                        catch { }
                        finally
                        {
                            _inSpecialDamage = false;
                        }
                    }
                    if (st.RemainingTime <= 0f) _tempDotKeys.Add(kv.Key);
                }
                for (int i = 0; i < _tempDotKeys.Count; i++) _acidDots.Remove(_tempDotKeys[i]);
            }

            // 暴雨不灭高温铝热火池：无视雨势持续灼烧池内敌方并冒泡焰粒
            for (int i = _thermitePools.Count - 1; i >= 0; i--)
            {
                var p = _thermitePools[i];
                p.RemainingTime -= dt;
                if (p.RemainingTime <= 0f)
                {
                    if (p.DecalGo != null) UnityEngine.Object.Destroy(p.DecalGo);
                    _thermitePools.RemoveAt(i);
                    continue;
                }

                if (p.DecalGo != null && p.DecalSr != null)
                {
                    float pulse = 1f + 0.045f * Mathf.Sin(Time.unscaledTime * 7.5f + i);
                    p.DecalGo.transform.localScale = new Vector3(p.BaseScale * pulse, p.BaseScale * 0.84f * pulse, 1f);
                    if (p.RemainingTime < 1.2f)
                    {
                        float a = Mathf.Clamp01(p.RemainingTime / 1.2f);
                        p.DecalSr.color = new Color(1.0f, 0.92f, 0.80f, 0.90f * a);
                    }
                }

                p.NextSparkTickIn -= dt;
                if (p.NextSparkTickIn <= 0f)
                {
                    p.NextSparkTickIn = 0.14f;
                    Vector2 spPos = p.Pos + UnityEngine.Random.insideUnitCircle * 0.95f;
                    Color32 col = UnityEngine.Random.value < 0.4f ? new Color32(255, 224, 128, 255) : new Color32(255, 118, 36, 255);
                    EmitSpark(spPos, p.Wz, new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(1.2f, 2.4f)), col, 0.09f, 0.28f, p.Layer, p.SortLayerId, p.Order + 4);
                }

                p.NextBurnTickIn -= dt;
                if (!p.VisualOnly && p.NextBurnTickIn <= 0f && !_inSpecialDamage)
                {
                    p.NextBurnTickIn = 0.45f;
                    try
                    {
                        var cols = Physics2D.OverlapCircleAll(p.Pos, 1.65f);
                        if (cols != null && cols.Length > 0)
                        {
                            var burned = new HashSet<IntPtr>();
                            if (p.Shooter != null) burned.Add(p.Shooter.Pointer);
                            _inSpecialDamage = true;
                            for (int cIdx = 0; cIdx < cols.Length; cIdx++)
                            {
                                var col = cols[cIdx];
                                if (col == null) continue;
                                var ch = col.GetComponentInParent<BasicCharacterController>();
                                if (ch == null || !burned.Add(ch.Pointer)) continue;
                                if (!IsValidHostileVictim(p.Shooter, ch)) continue;
                                if (Mathf.Abs(ch.standVz - p.StandVz) > 1) continue;
                                Vector2 tPos = (Vector2)ch.transform.position;
                                var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                                ch.OnDirectedHit(52f, tPos, Vector2.zero, bp, 1.0f, true, false, false, true, 3);
                                try { ch.AddBuff_Overlay(1, 0.015f); } catch { }
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        _inSpecialDamage = false;
                    }
                }
            }
        }

        internal static void ResetSession()
        {
            _trackedBullets.Clear();
            _acidDots.Clear();
            _activeSprays.Clear();
            _sprayOrigClipStack.Clear();
            _lastSprayAudioAt.Clear();
            for (int i = 0; i < _rpgRockets.Count; i++)
            {
                if (_rpgRockets[i].Go != null) UnityEngine.Object.Destroy(_rpgRockets[i].Go);
            }
            _rpgRockets.Clear();
            for (int i = 0; i < _plasmaOrbs.Count; i++)
            {
                if (_plasmaOrbs[i].Go != null) UnityEngine.Object.Destroy(_plasmaOrbs[i].Go);
            }
            _plasmaOrbs.Clear();
            for (int i = 0; i < _thermitePools.Count; i++)
            {
                if (_thermitePools[i].DecalGo != null) UnityEngine.Object.Destroy(_thermitePools[i].DecalGo);
            }
            _thermitePools.Clear();
            _inSpecialDamage = false;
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
            for (int i = 0; i < _rings.Count; i++)
            {
                if (_rings[i].Go != null) UnityEngine.Object.Destroy(_rings[i].Go);
            }
            _rings.Clear();
        }

        internal static void PushContinuousSprayAudioThrottle(BasicRangedWeapon rw)
        {
            AudioClip pushedOrig = null;
            if (rw != null && rw.weaponAttr != null && rw.fireClip != null)
            {
                int wid = rw.weaponAttr.itemId;
                float cooldown = 0f;
                if (wid == Phase2PilotContent.IdGunIndThermiteFlamer && Phase2PilotContent.IsValidModRuntimeId(wid))
                    cooldown = 0.42f;
                else if (wid == Phase2PilotContent.IdGunIndAcidThrower && Phase2PilotContent.IsValidModRuntimeId(wid))
                    cooldown = 0.24f;

                if (cooldown > 0f)
                {
                    float now = Time.unscaledTime;
                    if (_lastSprayAudioAt.TryGetValue(rw.Pointer, out float lastAt) && (now - lastAt) < cooldown)
                    {
                        pushedOrig = rw.fireClip;
                        rw.fireClip = null;
                    }
                    else
                    {
                        _lastSprayAudioAt[rw.Pointer] = now;
                    }
                }
            }
            _sprayOrigClipStack.Push(pushedOrig);
        }

        internal static void PopContinuousSprayAudioThrottle(BasicRangedWeapon rw)
        {
            if (_sprayOrigClipStack.Count == 0) return;
            var orig = _sprayOrigClipStack.Pop();
            if (rw != null && orig != null)
            {
                rw.fireClip = orig;
            }
        }

        private static void SuppressVanillaBullet(BasicBullet bullet)
        {
            if (bullet == null) return;
            try
            {
                var tr = bullet.trailRenderer;
                if (tr != null)
                {
                    tr.enabled = false;
                    tr.Clear();
                }
            }
            catch { }
            try
            {
                var srs = bullet.GetComponentsInChildren<SpriteRenderer>(true);
                if (srs != null)
                {
                    for (int i = 0; i < srs.Length; i++)
                        if (srs[i] != null) srs[i].enabled = false;
                }
                var lrs = bullet.GetComponentsInChildren<LineRenderer>(true);
                if (lrs != null)
                {
                    for (int i = 0; i < lrs.Length; i++)
                        if (lrs[i] != null) lrs[i].enabled = false;
                }
            }
            catch { }
            try
            {
                bullet.bulletDamage = 0f;
                bullet.bulletSpeed = 0.01f;
                bullet.bulletRange = 0.01f;
                bullet.DestroyBullet();
            }
            catch { }
        }

        private static bool IsBlockingEnvironmentCollider(Collider2D col)
        {
            if (col == null || col.isTrigger) return false;
            if (col.GetComponentInParent<BasicCharacterController>() != null) return false;
            if (col.GetComponent<TilemapCollider2D>() != null) return true;
            if (col.GetComponentInParent<TerrainObject>() != null) return true;
            int layer = col.gameObject.layer;
            int bLayer = LayerMask.NameToLayer("Building");
            int dLayer = LayerMask.NameToLayer("Doors");
            int oLayer = LayerMask.NameToLayer("BuildingOcclusion");
            int wLayer = LayerMask.NameToLayer("Wall");
            return (bLayer >= 0 && layer == bLayer)
                || (dLayer >= 0 && layer == dLayer)
                || (oLayer >= 0 && layer == oLayer)
                || (wLayer >= 0 && layer == wLayer);
        }

        private static void SpawnRpg7Rocket(
            Vector2 startPos, Vector2 dir, float wz, BasicCharacterController shooter,
            sbyte zLvl, int standVz, float baseDamage, int layer, int sortLayerId, int order, bool visualOnly = false)
        {
            EnsureAssetsLoaded();
            if (_rpgRockets.Count >= 8)
            {
                if (_rpgRockets[0].Go != null) UnityEngine.Object.Destroy(_rpgRockets[0].Go);
                _rpgRockets.RemoveAt(0);
            }

            Vector2 spawnPos = startPos + dir * 0.28f;
            var go = new GameObject("ArsenalPg7vRocket");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(spawnPos.x, spawnPos.y, wz);
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _rpgRocketSprite;
            sr.sortingLayerID = sortLayerId;
            sr.sortingOrder = order + 5;
            sr.color = Color.white;

            _rpgRockets.Add(new ActiveRpgRocket
            {
                Go = go,
                Sr = sr,
                Pos = spawnPos,
                Dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right,
                Speed = 17.5f,
                MaxSpeed = 34.0f,
                Accel = 26.0f,
                Travelled = 0f,
                MaxDist = 28.0f,
                Elapsed = 0f,
                MaxLife = 1.80f,
                BaseDamage = baseDamage,
                Wz = wz,
                Shooter = shooter,
                ShooterZLevel = zLvl,
                StandVz = standVz,
                Layer = layer,
                SortLayerId = sortLayerId,
                Order = order,
                TrailEmitAcc = 0.02f,
                SmokeEmitAcc = 0.03f,
                LightTickAcc = 0.06f,
                VisualOnly = visualOnly
            });
        }

        private static void TickRpg7Rockets(float dt)
        {
            if (_rpgRockets.Count == 0) return;
            for (int i = _rpgRockets.Count - 1; i >= 0; i--)
            {
                var r = _rpgRockets[i];
                if (r == null || r.Go == null)
                {
                    _rpgRockets.RemoveAt(i);
                    continue;
                }

                r.Elapsed += dt;
                r.Speed = Mathf.Min(r.MaxSpeed, r.Speed + r.Accel * dt);
                float stepLen = r.Speed * dt;
                Vector2 prevPos = r.Pos;
                Vector2 nextPos = prevPos + r.Dir * stepLen;

                bool hit = false;
                Vector2 hitPos = nextPos;
                float bestDist = float.MaxValue;

                try
                {
                    var hits = Physics2D.RaycastAll(prevPos, r.Dir, stepLen + 0.16f);
                    if (hits != null && hits.Length > 0)
                    {
                        for (int h = 0; h < hits.Length; h++)
                        {
                            var col = hits[h].collider;
                            if (col == null) continue;
                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null)
                            {
                                if (IsValidHostileVictim(r.Shooter, ch) && Mathf.Abs(ch.standVz - r.StandVz) <= 1)
                                {
                                    if (hits[h].distance < bestDist)
                                    {
                                        bestDist = hits[h].distance;
                                        hitPos = hits[h].point;
                                        hit = true;
                                    }
                                }
                                continue;
                            }
                            if (IsBlockingEnvironmentCollider(col) && hits[h].distance < bestDist)
                            {
                                bestDist = hits[h].distance;
                                hitPos = hits[h].point;
                                hit = true;
                            }
                        }
                    }
                }
                catch { }

                if (hit || (r.Travelled + stepLen) >= r.MaxDist || r.Elapsed >= r.MaxLife)
                {
                    if (!hit) hitPos = nextPos;
                    UnityEngine.Object.Destroy(r.Go);
                    _rpgRockets.RemoveAt(i);
                    var synthInfo = new TrackedBulletInfo
                    {
                        Kind = CrossoverWeaponKind.Rpg7,
                        StartPos = prevPos,
                        Wz = r.Wz,
                        Shooter = r.Shooter,
                        ShooterZLevel = r.ShooterZLevel,
                        StandVz = r.StandVz,
                        BaseDamage = r.BaseDamage,
                        Layer = r.Layer,
                        SortLayerId = r.SortLayerId,
                        Order = r.Order,
                        VisualOnly = r.VisualOnly
                    };
                    TriggerRpg7Explosion(synthInfo, hitPos);
                    continue;
                }

                r.Pos = nextPos;
                r.Travelled += stepLen;
                r.Go.transform.position = new Vector3(nextPos.x, nextPos.y, r.Wz);

                Vector2 tailPos = nextPos - r.Dir * 0.32f;
                r.TrailEmitAcc += dt;
                if (r.TrailEmitAcc >= 0.012f)
                {
                    r.TrailEmitAcc = 0f;
                    for (int s = 0; s < 2; s++)
                    {
                        Vector2 sv = -r.Dir * UnityEngine.Random.Range(3.2f, 7.2f)
                            + Rotate2D(-r.Dir, UnityEngine.Random.Range(-22f, 22f)) * 1.4f;
                        Color32 sc = s == 0 ? new Color32(255, 236, 150, 255) : new Color32(255, 134, 42, 255);
                        EmitSpark(tailPos, r.Wz, sv, sc, UnityEngine.Random.Range(0.08f, 0.14f), 0.16f, r.Layer, r.SortLayerId, r.Order + 4);
                    }
                }

                r.SmokeEmitAcc += dt;
                if (r.SmokeEmitAcc >= 0.022f)
                {
                    r.SmokeEmitAcc = 0f;
                    Vector2 smVel = -r.Dir * UnityEngine.Random.Range(0.8f, 2.2f) + UnityEngine.Random.insideUnitCircle * 0.65f;
                    EmitSmoke(tailPos, r.Wz, smVel, new Color32(198, 194, 188, 128), UnityEngine.Random.Range(0.32f, 0.56f), 0.58f, r.Layer, r.SortLayerId, r.Order + 3);
                }

                r.LightTickAcc += dt;
                if (r.LightTickAcc >= 0.055f)
                {
                    r.LightTickAcc = 0f;
                    SpawnPulseLight(tailPos, r.Wz, new Color(1.0f, 0.60f, 0.20f, 1f), 3.6f, 0.90f, 0.08f);
                }
            }
        }

        private static void SpawnPlx9PlasmaOrb(
            Vector2 startPos, Vector2 dir, float wz, BasicCharacterController shooter,
            sbyte zLvl, int standVz, float baseDamage, float chargeRatio, bool isPurple,
            int layer, int sortLayerId, int order, bool visualOnly = false)
        {
            EnsureAssetsLoaded();
            if (_plasmaOrbs.Count >= 12)
            {
                if (_plasmaOrbs[0].Go != null) UnityEngine.Object.Destroy(_plasmaOrbs[0].Go);
                _plasmaOrbs.RemoveAt(0);
            }

            Vector2 normDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            Vector2 spawnPos = startPos + normDir * 0.26f;

            var go = new GameObject(isPurple ? "ArsenalPlx9PlasmaOrb_Purple" : "ArsenalPlx9PlasmaOrb_Blue");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.layer = layer;
            go.transform.position = new Vector3(spawnPos.x, spawnPos.y, wz);
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(normDir.y, normDir.x) * Mathf.Rad2Deg);

            float baseScale = isPurple ? 1.14f : 0.86f;
            go.transform.localScale = new Vector3(baseScale, baseScale, 1f);

            var sharedMat = EnsurePlasmaSharedMaterial();
            var outerSr = go.AddComponent<SpriteRenderer>();
            outerSr.sprite = _plasmaOrbOuterSprite ?? _rpgRocketSprite;
            outerSr.sortingLayerID = sortLayerId;
            outerSr.sortingOrder = order + 6;
            outerSr.color = isPurple ? new Color(0.78f, 0.24f, 1.0f, 0.98f) : new Color(0.20f, 0.82f, 1.0f, 0.96f);
            if (sharedMat != null) outerSr.sharedMaterial = sharedMat;

            var coreGo = new GameObject("Core");
            coreGo.hideFlags = HideFlags.HideAndDontSave;
            coreGo.layer = layer;
            coreGo.transform.SetParent(go.transform, false);
            coreGo.transform.localPosition = Vector3.zero;
            float coreScale = isPurple ? 0.68f : 0.62f;
            coreGo.transform.localScale = new Vector3(coreScale, coreScale, 1f);

            var coreSr = coreGo.AddComponent<SpriteRenderer>();
            coreSr.sprite = _plasmaOrbCoreSprite ?? _plasmaOrbOuterSprite;
            coreSr.sortingLayerID = sortLayerId;
            coreSr.sortingOrder = order + 7;
            coreSr.color = isPurple ? new Color(1.0f, 0.92f, 1.0f, 1.0f) : new Color(0.92f, 0.99f, 1.0f, 1.0f);
            if (sharedMat != null) coreSr.sharedMaterial = sharedMat;

            var tr = go.AddComponent<TrailRenderer>();
            tr.time = isPurple ? 0.18f : 0.14f;
            tr.widthMultiplier = isPurple ? 0.48f : 0.36f;
            tr.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.08f);
            tr.minVertexDistance = 0.08f;
            tr.numCapVertices = 2;
            tr.sortingLayerID = sortLayerId;
            tr.sortingOrder = order + 5;
            if (sharedMat != null) tr.sharedMaterial = sharedMat;

            var grad = new Gradient();
            if (isPurple)
            {
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.0f, 0.92f, 1.0f), 0.0f),
                        new GradientColorKey(new Color(0.76f, 0.22f, 1.0f), 0.42f),
                        new GradientColorKey(new Color(0.32f, 0.08f, 0.65f), 1.0f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.95f, 0.0f),
                        new GradientAlphaKey(0.80f, 0.42f),
                        new GradientAlphaKey(0f, 1.0f)
                    });
            }
            else
            {
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.90f, 0.99f, 1.0f), 0.0f),
                        new GradientColorKey(new Color(0.18f, 0.78f, 1.0f), 0.42f),
                        new GradientColorKey(new Color(0.06f, 0.38f, 0.78f), 1.0f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.92f, 0.0f),
                        new GradientAlphaKey(0.76f, 0.42f),
                        new GradientAlphaKey(0f, 1.0f)
                    });
            }
            tr.colorGradient = grad;

            _plasmaOrbs.Add(new ActivePlasmaOrb
            {
                Go = go,
                OuterSr = outerSr,
                CoreSr = coreSr,
                Trail = tr,
                Pos = spawnPos,
                Dir = normDir,
                Speed = isPurple ? 11.5f : 9.5f,
                MaxSpeed = isPurple ? 44.0f : 36.0f,
                Accel = isPurple ? 44.0f : 34.0f,
                Travelled = 0f,
                MaxDist = isPurple ? 40.0f : 34.0f,
                Elapsed = 0f,
                MaxLife = 1.65f,
                BaseScale = baseScale,
                BaseDamage = baseDamage,
                ChargeRatio = chargeRatio,
                IsPurple = isPurple,
                Wz = wz,
                Shooter = shooter,
                ShooterZLevel = zLvl,
                StandVz = standVz,
                Layer = layer,
                SortLayerId = sortLayerId,
                Order = order,
                TrailEmitAcc = 0.015f,
                LightTickAcc = 0.05f,
                VisualOnly = visualOnly
            });
        }

        private static void TickPlx9PlasmaOrbs(float dt)
        {
            if (_plasmaOrbs.Count == 0) return;
            for (int i = _plasmaOrbs.Count - 1; i >= 0; i--)
            {
                var orb = _plasmaOrbs[i];
                if (orb == null || orb.Go == null)
                {
                    _plasmaOrbs.RemoveAt(i);
                    continue;
                }

                orb.Elapsed += dt;
                orb.Speed = Mathf.Min(orb.MaxSpeed, orb.Speed + orb.Accel * dt);
                float stepLen = orb.Speed * dt;
                Vector2 prevPos = orb.Pos;
                Vector2 nextPos = prevPos + orb.Dir * stepLen;

                bool hit = false;
                Vector2 hitPos = nextPos;
                float bestDist = float.MaxValue;

                try
                {
                    var hits = Physics2D.RaycastAll(prevPos, orb.Dir, stepLen + 0.22f);
                    if (hits != null && hits.Length > 0)
                    {
                        for (int h = 0; h < hits.Length; h++)
                        {
                            var col = hits[h].collider;
                            if (col == null) continue;
                            var ch = col.GetComponentInParent<BasicCharacterController>();
                            if (ch != null)
                            {
                                if (IsValidHostileVictim(orb.Shooter, ch) && Mathf.Abs(ch.standVz - orb.StandVz) <= 1)
                                {
                                    if (hits[h].distance < bestDist)
                                    {
                                        bestDist = hits[h].distance;
                                        hitPos = hits[h].point;
                                        hit = true;
                                    }
                                }
                                continue;
                            }
                            if (IsBlockingEnvironmentCollider(col) && hits[h].distance < bestDist)
                            {
                                bestDist = hits[h].distance;
                                hitPos = hits[h].point;
                                hit = true;
                            }
                        }
                    }

                    // 兜底球体半径碰撞检测，避免粗大等离子炮弹擦肩穿透
                    if (!hit)
                    {
                        float orbRadius = orb.IsPurple ? 0.42f : 0.34f;
                        var cols = Physics2D.OverlapCircleAll(nextPos, orbRadius);
                        if (cols != null && cols.Length > 0)
                        {
                            for (int c = 0; c < cols.Length; c++)
                            {
                                var col = cols[c];
                                if (col == null) continue;
                                var ch = col.GetComponentInParent<BasicCharacterController>();
                                if (ch != null && IsValidHostileVictim(orb.Shooter, ch) && Mathf.Abs(ch.standVz - orb.StandVz) <= 1)
                                {
                                    hit = true;
                                    hitPos = nextPos;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }

                if (hit || (orb.Travelled + stepLen) >= orb.MaxDist || orb.Elapsed >= orb.MaxLife)
                {
                    if (!hit) hitPos = nextPos;
                    UnityEngine.Object.Destroy(orb.Go);
                    _plasmaOrbs.RemoveAt(i);
                    TriggerPlx9PlasmaOrbExplosion(
                        hitPos, orb.Wz, orb.Shooter, orb.ShooterZLevel, orb.StandVz,
                        orb.BaseDamage, orb.IsPurple, orb.Layer, orb.SortLayerId, orb.Order, orb.VisualOnly);
                    continue;
                }

                orb.Pos = nextPos;
                orb.Travelled += stepLen;
                orb.Go.transform.position = new Vector3(nextPos.x, nextPos.y, orb.Wz);

                float speedT = Mathf.Clamp01((orb.Speed - 9.5f) / Mathf.Max(1f, orb.MaxSpeed - 9.5f));
                float pulse = 1.0f + 0.08f * Mathf.Sin(orb.Elapsed * (orb.IsPurple ? 34f : 24f));
                orb.Go.transform.localScale = new Vector3(
                    orb.BaseScale * Mathf.Lerp(1.0f, 1.55f, speedT) * pulse,
                    orb.BaseScale * Mathf.Lerp(1.0f, 0.80f, speedT) * pulse,
                    1f);

                Vector2 tailPos = nextPos - orb.Dir * 0.22f;
                orb.TrailEmitAcc += dt;
                if (orb.TrailEmitAcc >= 0.014f)
                {
                    orb.TrailEmitAcc = 0f;
                    for (int s = 0; s < 2; s++)
                    {
                        Vector2 sv = -orb.Dir * UnityEngine.Random.Range(2.4f, 6.0f)
                            + Rotate2D(-orb.Dir, UnityEngine.Random.Range(-30f, 30f)) * 1.6f;
                        Color32 sc = orb.IsPurple
                            ? (s == 0 ? new Color32(255, 224, 255, 255) : new Color32(214, 72, 255, 255))
                            : (s == 0 ? new Color32(236, 252, 255, 255) : new Color32(58, 206, 255, 255));
                        EmitSpark(tailPos, orb.Wz, sv, sc, UnityEngine.Random.Range(0.07f, 0.13f), 0.18f, orb.Layer, orb.SortLayerId, orb.Order + 4);
                    }
                }

                orb.LightTickAcc += dt;
                if (orb.LightTickAcc >= 0.050f)
                {
                    orb.LightTickAcc = 0f;
                    Color lCol = orb.IsPurple ? new Color(0.82f, 0.28f, 1.0f, 1f) : new Color(0.24f, 0.84f, 1.0f, 1f);
                    SpawnPulseLight(nextPos, orb.Wz, lCol, orb.IsPurple ? 4.4f : 3.6f, orb.IsPurple ? 1.15f : 0.90f, 0.08f);
                }
            }
        }

        private static void EmitSprayParticle(bool isFlame, Vector2 pos, float wz, Vector2 vel, float size, float life, int layer, int sortLayerId, int order)
        {
            EnsureSharedParticles();
            var ps = isFlame ? _psFlameJet : _psAcidJet;
            var psr = isFlame ? _psrFlameJet : _psrAcidJet;
            if (ps == null) return;
            if (psr != null)
            {
                psr.gameObject.layer = layer;
                psr.sortingLayerID = sortLayerId;
                psr.sortingOrder = order;
            }
            var ep = new ParticleSystem.EmitParams();
            ep.applyShapeToPosition = false;
            ep.position = new Vector3(pos.x, pos.y, wz);
            ep.velocity = new Vector3(vel.x, vel.y, 0f);
            ep.startSize = size;
            ep.startLifetime = life;
            ep.rotation = UnityEngine.Random.Range(0f, 360f);
            ep.startColor = Color.white;
            ps.Emit(ep, 1);
        }

        private static void RefreshOrStartSprayJet(
            CrossoverWeaponKind kind, BasicRangedWeapon rw, BasicCharacterController shooter,
            Vector2 startPos, Vector2 dir, float wz, sbyte zLvl, int standVz,
            float baseDamage, int layer, int sortLayerId, int order, bool visualOnly = false, IntPtr overrideKey = default)
        {
            IntPtr key = overrideKey != IntPtr.Zero ? overrideKey : (rw != null ? rw.Pointer : IntPtr.Zero);
            if (key == IntPtr.Zero) return;
            if (_activeSprays.TryGetValue(key, out var existing) && existing != null)
            {
                existing.Weapon = rw;
                existing.Kind = kind;
                existing.Shooter = shooter;
                existing.Pos = startPos;
                existing.Dir = dir;
                existing.Wz = wz;
                existing.ShooterZLevel = zLvl;
                existing.StandVz = standVz;
                existing.BaseDamage = Mathf.Max(existing.BaseDamage, baseDamage);
                existing.Layer = layer;
                existing.SortLayerId = sortLayerId;
                existing.Order = order;
                existing.VisualOnly = visualOnly;
                existing.ExpireAt = Time.time + 0.17f;
                return;
            }

            _activeSprays[key] = new ActiveSprayJet
            {
                WeaponPtr = key,
                Weapon = rw,
                Shooter = shooter,
                Kind = kind,
                Pos = startPos,
                Dir = dir,
                Wz = wz,
                ShooterZLevel = zLvl,
                StandVz = standVz,
                BaseDamage = baseDamage,
                Layer = layer,
                SortLayerId = sortLayerId,
                Order = order,
                ExpireAt = Time.time + 0.17f,
                EmitAcc = 4f,
                SparkAcc = 2f,
                LightAcc = 0.08f,
                DamageAcc = 0.11f,
                HazardAcc = 0.28f,
                VisualOnly = visualOnly
            };
        }

        private static void TickActiveSprays(float dt)
        {
            if (_activeSprays.Count == 0) return;
            _tempSprayKeys.Clear();
            float now = Time.time;

            foreach (var kv in _activeSprays)
            {
                var jet = kv.Value;
                if (jet == null || now > jet.ExpireAt ||
                    (!jet.VisualOnly && (jet.Weapon == null || !jet.Weapon.gameObject.activeInHierarchy)) ||
                    (jet.Shooter != null && jet.Shooter.deadFlag))
                {
                    _tempSprayKeys.Add(kv.Key);
                    continue;
                }

                bool isFlame = jet.Kind == CrossoverWeaponKind.Flamer;
                Vector2 origin = jet.Pos;
                Vector2 dir = jet.Dir.sqrMagnitude > 0.001f ? jet.Dir.normalized : Vector2.right;
                try
                {
                    if (jet.Weapon != null && jet.Weapon.gameObject.activeInHierarchy && jet.Weapon.gunPoint != null)
                    {
                        origin = (Vector2)jet.Weapon.gunPoint.position;
                        jet.Wz = jet.Weapon.gunPoint.position.z;
                        Vector2 gpRight = (Vector2)jet.Weapon.gunPoint.right;
                        if (gpRight.sqrMagnitude > 0.001f)
                        {
                            gpRight.Normalize();
                            if (Vector2.Angle(gpRight, dir) <= 75f)
                            {
                                dir = gpRight;
                                jet.Dir = dir;
                            }
                        }
                    }
                    jet.Pos = origin;
                }
                catch { }

                float maxReach = isFlame ? 8.2f : 7.4f;
                float reach = maxReach;
                try
                {
                    var wallHits = Physics2D.RaycastAll(origin, dir, maxReach);
                    if (wallHits != null && wallHits.Length > 0)
                    {
                        for (int wi = 0; wi < wallHits.Length; wi++)
                        {
                            var col = wallHits[wi].collider;
                            if (col != null && IsBlockingEnvironmentCollider(col) && wallHits[wi].distance < reach)
                                reach = wallHits[wi].distance;
                        }
                    }
                }
                catch { }
                reach = Mathf.Max(0.45f, reach - 0.10f);

                // 1) 高密度连续喷流絮状粒子（165~180/s，寿命精准贴合不穿墙）
                jet.EmitAcc += dt * (isFlame ? 180f : 165f);
                int emitCount = Mathf.Min(12, Mathf.FloorToInt(jet.EmitAcc));
                jet.EmitAcc -= emitCount;
                float halfSpread = isFlame ? 11.5f : 13.0f;
                for (int e = 0; e < emitCount; e++)
                {
                    Vector2 pDir = Rotate2D(dir, UnityEngine.Random.Range(-halfSpread, halfSpread));
                    float spd = UnityEngine.Random.Range(isFlame ? 10.5f : 9.5f, isFlame ? 15.5f : 13.8f);
                    float life = Mathf.Clamp((reach / Mathf.Max(4.0f, spd)) * UnityEngine.Random.Range(0.86f, 1.06f), 0.07f, isFlame ? 0.62f : 0.66f);
                    float sz = UnityEngine.Random.Range(isFlame ? 0.54f : 0.48f, isFlame ? 0.94f : 0.84f);
                    EmitSprayParticle(isFlame, origin + pDir * UnityEngine.Random.Range(0.05f, 0.25f), jet.Wz,
                        pDir * spd, sz, life, jet.Layer, jet.SortLayerId, jet.Order + 3);
                }

                // 2) 炽热飞溅火星 / 强酸液珠点缀
                jet.SparkAcc += dt * (isFlame ? 68f : 55f);
                int spCount = Mathf.Min(5, Mathf.FloorToInt(jet.SparkAcc));
                jet.SparkAcc -= spCount;
                for (int s = 0; s < spCount; s++)
                {
                    Vector2 sDir = Rotate2D(dir, UnityEngine.Random.Range(-halfSpread * 1.25f, halfSpread * 1.25f));
                    float sSpd = UnityEngine.Random.Range(7.5f, 14.5f);
                    float sLife = Mathf.Clamp((reach / Mathf.Max(4.0f, sSpd)) * 0.9f, 0.08f, 0.45f);
                    Color32 col = isFlame
                        ? ((s % 2 == 0) ? new Color32(255, 228, 128, 255) : new Color32(255, 118, 36, 255))
                        : ((s % 2 == 0) ? new Color32(190, 232, 82, 255) : new Color32(128, 210, 56, 255));
                    EmitSpark(origin + sDir * 0.14f, jet.Wz, sDir * sSpd, col, UnityEngine.Random.Range(0.07f, 0.12f), sLife,
                        jet.Layer, jet.SortLayerId, jet.Order + 4);
                }

                // 3) 持续暖橙/荧绿光照脉动
                jet.LightAcc += dt;
                if (jet.LightAcc >= 0.07f)
                {
                    jet.LightAcc = 0f;
                    Color lCol = isFlame ? new Color(1.0f, 0.56f, 0.18f, 1f) : new Color(0.58f, 0.86f, 0.22f, 1f);
                    SpawnPulseLight(origin + dir * Mathf.Min(1.25f, reach * 0.45f), jet.Wz, lCol, isFlame ? 4.2f : 3.4f, isFlame ? 1.15f : 0.82f, 0.10f);
                }

                // 4) 锥形范围 AoE 持续伤害 + 地面燃烧火池/强酸池 + Buff 叠加（远端 VisualOnly 仅渲染地面贴花与光效，绝不扣血）
                jet.DamageAcc += dt;
                jet.HazardAcc += dt;
                if (jet.DamageAcc >= 0.11f && (jet.VisualOnly || !_inSpecialDamage))
                {
                    jet.DamageAcc -= 0.11f;
                    bool spawnPool = jet.HazardAcc >= (isFlame ? 0.38f : 0.42f);
                    Vector2 poolPos = origin + dir * (reach * 0.85f);
                    bool poolPosLocked = false;

                    if (!jet.VisualOnly)
                    {
                        try
                        {
                            var cols = Physics2D.OverlapCircleAll(origin + dir * (reach * 0.5f), reach * 0.58f);
                            if (cols != null && cols.Length > 0)
                            {
                                var hitSet = new HashSet<IntPtr>();
                                if (jet.Shooter != null) hitSet.Add(jet.Shooter.Pointer);
                                _inSpecialDamage = true;

                                float refDmg = isFlame ? 195f : 165f;
                                float curDmg = (jet.Weapon != null && jet.Weapon.damage > 10f) ? jet.Weapon.damage : Mathf.Max(refDmg, jet.BaseDamage);
                                float perTickDmg = Mathf.Max(85f, curDmg * 0.65f);
                                int apLevel = isFlame ? 2 : 3;

                                for (int cIdx = 0; cIdx < cols.Length; cIdx++)
                                {
                                    var col = cols[cIdx];
                                    if (col == null) continue;
                                    var ch = col.GetComponentInParent<BasicCharacterController>();
                                    if (ch == null || !hitSet.Add(ch.Pointer)) continue;
                                    if (!IsValidHostileVictim(jet.Shooter, ch)) continue;
                                    if (Mathf.Abs(ch.standVz - jet.StandVz) > 1) continue;

                                    Vector2 tPos = (Vector2)ch.transform.position;
                                    Vector2 delta = tPos - origin;
                                    float dist = delta.magnitude;
                                    if (dist > reach + 0.35f) continue;
                                    Vector2 nDir = dist > 0.01f ? delta / dist : dir;
                                    if (dist > 0.55f && Vector2.Angle(dir, nDir) > 19f) continue;

                                    bool blockedByWall = false;
                                    if (dist > 0.25f)
                                    {
                                        var wallCheck = Physics2D.RaycastAll(origin, nDir, dist);
                                        if (wallCheck != null)
                                        {
                                            for (int w = 0; w < wallCheck.Length; w++)
                                            {
                                                if (IsBlockingEnvironmentCollider(wallCheck[w].collider) && wallCheck[w].distance < dist - 0.1f)
                                                {
                                                    blockedByWall = true;
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                    if (blockedByWall) continue;

                                    var bp = ch.characterBodyParts != null && ch.characterBodyParts.Length > 0 ? ch.characterBodyParts[0] : null;
                                    ch.OnDirectedHit(perTickDmg, tPos, nDir * (isFlame ? 68f : 42f), bp, 1.0f, true, false, false, true, apLevel);
                                    if (isFlame)
                                    {
                                        try { ch.AddBuff_Overlay(1, 0.025f); } catch { }
                                    }
                                    else
                                    {
                                        ApplyAcidMeltStack(ch);
                                    }
                                    if (!poolPosLocked)
                                    {
                                        poolPos = tPos;
                                        poolPosLocked = true;
                                    }
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            _inSpecialDamage = false;
                        }
                    }

                    if (spawnPool)
                    {
                        jet.HazardAcc = 0f;
                        if (isFlame)
                        {
                            var synthInfo = new TrackedBulletInfo
                            {
                                Kind = CrossoverWeaponKind.Flamer,
                                Wz = jet.Wz,
                                Shooter = jet.Shooter,
                                StandVz = jet.StandVz,
                                Layer = jet.Layer,
                                SortLayerId = jet.SortLayerId,
                                Order = jet.Order
                            };
                            SpawnThermitePool(synthInfo, poolPos, jet.VisualOnly);
                        }
                        else
                        {
                            SpawnAcidSplashAndPool(poolPos, jet.Wz, jet.Layer, jet.SortLayerId, jet.Order);
                        }
                    }
                }
            }

            for (int i = 0; i < _tempSprayKeys.Count; i++)
            {
                _activeSprays.Remove(_tempSprayKeys[i]);
            }
        }

        internal static void EmitSharedSmokeBurst(
            Vector2 pos, float wz, Vector2 dir, int count, float spreadDeg,
            float minSpd, float maxSpd, Color32 col, float minSize, float maxSize,
            float life, int layer, int sortLayerId, int order)
        {
            if (count <= 0) return;
            Vector2 fwd = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            for (int i = 0; i < count; i++)
            {
                Vector2 d = spreadDeg > 0.01f ? Rotate2D(fwd, UnityEngine.Random.Range(-spreadDeg, spreadDeg)) : fwd;
                float spd = UnityEngine.Random.Range(minSpd, maxSpd);
                float sz = UnityEngine.Random.Range(minSize, maxSize);
                EmitSmoke(pos, wz, d * spd, col, sz, life, layer, sortLayerId, order);
            }
        }

        internal static void EmitSharedSparkBurst(
            Vector2 pos, float wz, Vector2 dir, int count, float spreadDeg,
            float minSpd, float maxSpd, Color32 col, float minSize, float maxSize,
            float life, int layer, int sortLayerId, int order)
        {
            if (count <= 0) return;
            Vector2 fwd = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            for (int i = 0; i < count; i++)
            {
                Vector2 d = spreadDeg > 0.01f ? Rotate2D(fwd, UnityEngine.Random.Range(-spreadDeg, spreadDeg)) : fwd;
                float spd = UnityEngine.Random.Range(minSpd, maxSpd);
                float sz = UnityEngine.Random.Range(minSize, maxSize);
                EmitSpark(pos, wz, d * spd, col, sz, life, layer, sortLayerId, order);
            }
        }

        internal static void SpawnRingPulse(
            Vector2 pos, float wz, Color col, float startScale, float endScale,
            float duration, int layer, int sortLayerId, int order)
        {
            try
            {
                var sp = EnsureRingPulseSprite();
                if (sp == null) return;
                if (_rings.Count >= MaxActiveRings)
                {
                    if (_rings[0].Go != null) UnityEngine.Object.Destroy(_rings[0].Go);
                    _rings.RemoveAt(0);
                }

                var go = new GameObject("ArsenalTacticalRingFx");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = layer;
                go.transform.position = new Vector3(pos.x, pos.y, wz);
                float s0 = Mathf.Max(0.05f, startScale);
                go.transform.localScale = new Vector3(s0, s0, 1f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.color = col;
                sr.sortingLayerID = sortLayerId;
                sr.sortingOrder = order;

                _rings.Add(new TimedRingFx
                {
                    Go = go,
                    Sr = sr,
                    BaseColor = col,
                    StartScale = s0,
                    EndScale = Mathf.Max(s0, endScale),
                    Elapsed = 0f,
                    Duration = Mathf.Max(0.04f, duration)
                });
            }
            catch { }
        }

        private static Vector2 Rotate2D(Vector2 v, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static void EmitRpg7MuzzleBlast(Vector2 startPos, Vector2 dir, float wz, int layer, int sortLayerId, int order)
        {
            Vector2 backDir = -dir;
            Vector2 backblastPos = startPos + backDir * 1.35f;
            for (int i = 0; i < 14; i++)
            {
                Vector2 vel = Rotate2D(backDir, UnityEngine.Random.Range(-30f, 30f)) * UnityEngine.Random.Range(5.5f, 11.5f);
                Color32 c = (i % 3 == 0) ? new Color32(255, 232, 154, 255) : new Color32(255, 136, 52, 255);
                EmitSpark(backblastPos, wz, vel, c, UnityEngine.Random.Range(0.08f, 0.15f), 0.24f, layer, sortLayerId, order + 2);
            }
            for (int i = 0; i < 7; i++)
            {
                Vector2 vel = Rotate2D(backDir, UnityEngine.Random.Range(-28f, 28f)) * UnityEngine.Random.Range(2.4f, 6.2f);
                EmitSmoke(backblastPos, wz, vel, new Color32(150, 146, 140, 132), UnityEngine.Random.Range(0.45f, 0.74f), 0.56f, layer, sortLayerId, order + 1);
            }
            EmitSmoke(startPos + dir * 0.20f, wz, dir * 1.6f, new Color32(185, 178, 168, 96), 0.44f, 0.40f, layer, sortLayerId, order + 1);
            SpawnPulseLight(backblastPos, wz, new Color(1.0f, 0.65f, 0.24f, 1f), 4.6f, 1.30f, 0.15f);
        }

        private static void EmitPlx9MuzzleFlash(Vector2 startPos, Vector2 dir, float wz, bool isPurple, int layer, int sortLayerId, int order)
        {
            if (isPurple)
            {
                for (int i = 0; i < 14; i++)
                {
                    Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-44f, 44f)) * UnityEngine.Random.Range(4.2f, 9.8f);
                    Color32 c = (i % 3 == 0) ? new Color32(255, 232, 255, 255) : new Color32(218, 92, 255, 255);
                    EmitSpark(startPos, wz, vel, c, UnityEngine.Random.Range(0.08f, 0.14f), 0.24f, layer, sortLayerId, order + 2);
                }
                SpawnRingPulse(startPos + dir * 0.22f, wz, new Color(0.84f, 0.28f, 1.0f, 0.96f), 0.20f, 1.45f, 0.16f, layer, sortLayerId, order + 3);
                SpawnPulseLight(startPos + dir * 0.42f, wz, new Color(0.84f, 0.26f, 1.0f, 1f), 5.8f, 1.65f, 0.18f);
                try { GameController.instance?.SonarWaveEffect(startPos, 2.8f, -22f, 4.2f, 0.014f, 0.20f, false); } catch { }
            }
            else
            {
                for (int i = 0; i < 8; i++)
                {
                    Vector2 vel = Rotate2D(dir, UnityEngine.Random.Range(-34f, 34f)) * UnityEngine.Random.Range(3.2f, 7.6f);
                    Color32 c = (i % 3 == 0) ? new Color32(236, 252, 255, 255) : new Color32(72, 214, 255, 255);
                    EmitSpark(startPos, wz, vel, c, UnityEngine.Random.Range(0.07f, 0.12f), 0.20f, layer, sortLayerId, order + 2);
                }
                SpawnRingPulse(startPos + dir * 0.18f, wz, new Color(0.24f, 0.86f, 1.0f, 0.92f), 0.16f, 1.05f, 0.14f, layer, sortLayerId, order + 3);
                SpawnPulseLight(startPos + dir * 0.35f, wz, new Color(0.26f, 0.86f, 1.0f, 1f), 4.4f, 1.20f, 0.14f);
            }
        }

        private static void ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz)
        {
            layer = 0;
            sortLayerId = 0;
            order = 18;
            wz = 0f;
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p == null) return;
                wz = p.transform.position.z;
                layer = p.gameObject.layer;
                var rw = p.rangedWeapon;
                var sr = rw != null ? rw.weaponSpriteRenderer : p.GetComponentInChildren<SpriteRenderer>();
                if (sr != null)
                {
                    layer = sr.gameObject.layer;
                    sortLayerId = sr.sortingLayerID;
                    order = sr.sortingOrder + 2;
                    wz = sr.transform.position.z;
                }
            }
            catch { }
        }

        private static void PlayRemoteExplosionAudioFallback(Vector2 pos, float volume)
        {
            try
            {
                var ac = AudioController.instance;
                var clip = ac != null ? ac.weaponBlastClip : null;
                if (ac != null && clip != null)
                {
                    ac.PlayAt(clip, new Vector3(pos.x, pos.y, 0f), volume, AudioSpatial.Large, 0f, AudioCategory.Sfx);
                }
            }
            catch { }
        }

        // ======================================================================
        // 远端 4 号专线纯视觉同步入口（VisualOnly = true，严禁造成伤害或 Buff）
        // ======================================================================

        internal static void SpawnRemotePlx9PlasmaOrb(Vector2 pos, Vector2 dir, float chargeRatio, bool isPurple, sbyte zLevel)
        {
            EnsureAssetsLoaded();
            ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz);
            Vector2 normDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            EmitPlx9MuzzleFlash(pos, normDir, wz, isPurple, layer, sortLayerId, order);
            SpawnPlx9PlasmaOrb(pos, normDir, wz, null, zLevel, 0, 0f, chargeRatio, isPurple, layer, sortLayerId, order, visualOnly: true);
        }

        internal static void SpawnRemoteRpg7Rocket(Vector2 pos, Vector2 dir, sbyte zLevel)
        {
            EnsureAssetsLoaded();
            ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz);
            Vector2 normDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            EmitRpg7MuzzleBlast(pos, normDir, wz, layer, sortLayerId, order);
            SpawnRpg7Rocket(pos, normDir, wz, null, zLevel, 0, 0f, layer, sortLayerId, order, visualOnly: true);
        }

        internal static void RefreshRemoteSprayJet(int originPid, byte sprayKind, Vector2 pos, Vector2 dir, sbyte zLevel)
        {
            EnsureAssetsLoaded();
            ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz);
            var kind = sprayKind == ArsenalNetSync.SPRAY_KIND_ACID ? CrossoverWeaponKind.AcidThrower : CrossoverWeaponKind.Flamer;
            Vector2 normDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;

            HumanCharacterController remoteHc = null;
            BasicRangedWeapon remoteRw = null;
            try
            {
                var nps = ZedZone.Net.NetPlayerSync.instance;
                if (nps != null && nps.TryGetRemoteController(originPid, out remoteHc) && remoteHc != null)
                {
                    remoteRw = remoteHc.rangedWeapon;
                }
            }
            catch { }

            IntPtr remoteKey = new IntPtr(-100000 - originPid);
            RefreshOrStartSprayJet(
                kind, remoteRw, remoteHc, pos, normDir, wz, zLevel,
                remoteHc != null ? remoteHc.standVz : 0, 0f,
                layer, sortLayerId, order, visualOnly: true, overrideKey: remoteKey);
        }

        internal static void TriggerRemoteOverloadBlowup(Vector2 boomPos, sbyte zLevel)
        {
            EnsureAssetsLoaded();
            ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz);
            TriggerOverloadBlowupEffect(new Vector3(boomPos.x, boomPos.y, wz), null);
        }

        internal static void TriggerRemoteGaussArc(Vector2 startPos, Vector2 endPos, bool isOvercharged, sbyte zLevel)
        {
            EnsureAssetsLoaded();
            ResolveLocalPlayerRenderContext(out int layer, out int sortLayerId, out int order, out float wz);
            SpawnContinuousArc(startPos, endPos, wz, layer, sortLayerId, order + 4,
                isOvercharged ? 0.44f : 0.32f, isOvercharged ? 0.34f : 0.26f);
            if (isOvercharged)
            {
                SpawnRingPulse(endPos, wz, new Color(0.92f, 0.44f, 1.0f, 0.85f), 0.28f, 2.8f, 0.22f, layer, sortLayerId, order + 6);
            }
        }
    }
}
