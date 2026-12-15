using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedArsenal
{
    /// <summary>
    /// ZedArsenal v2.0.0 头盔物理声学与写实音频引擎：
    /// 1) 独立加载并托管 7 份高写实头盔/夜视物理音效（Altyn 面罩咔嗒锁扣、闷沉呼吸、钛盔跳弹、GPNVG 高压启动/关闭）
    /// 2) 当 Altyn 电焊盔放下防弹面罩时，绕开被 Unity 2023 IL2CPP 裁剪的 AudioLowPassFilter/AudioMixer，
    ///    直接基于未裁剪的 AudioClip.GetData/Create/SetData 执行二阶巴特沃斯数字低通滤波（fc=720 Hz）与声道缓存，
    ///    令枪声、爆炸、环境雨声与 3D 音效呈现真实厚重隔音闷响，同时保持 UI 与头盔内部声学完全清晰、零失真、零延迟。
    /// </summary>
    internal static class ArsenalArmorAudio
    {
        private const float LOWPASS_CUTOFF_HZ = 720.0f;
        private const float LOWPASS_Q = 0.70710678f;
        private const int MAX_MUFFLED_CACHE = 260;

        private static bool _sfxInitialized;
        private static GameObject _audioRootGo;
        private static AudioSource _oneShotSrc;
        private static AudioSource _breathSrc;

        private static AudioClip _clipVisorDown;
        private static AudioClip _clipVisorUp;
        private static AudioClip _clipBreathCalm;
        private static AudioClip _clipBreathHeavy;
        private static AudioClip _clipRicochetHit;
        private static AudioClip _clipNvgOn;
        private static AudioClip _clipNvgOff;

        private static readonly HashSet<IntPtr> _exemptClipPtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, AudioClip> _muffledCache = new Dictionary<IntPtr, AudioClip>();
        private static readonly Dictionary<IntPtr, AudioClip> _origExplosionClips = new Dictionary<IntPtr, AudioClip>();
        private static readonly List<UnityEngine.Object> _pinnedClips = new List<UnityEngine.Object>();

        [ThreadStatic]
        private static Stack<AudioClip> _weaponFireOrigStack;
        [ThreadStatic]
        private static Stack<AudioClip> _weaponReloadOrigStack;

        private static WeatherController _lastWeather;
        private static AudioClip _origRainClip;
        private static AudioClip _muffledRainClip;

        private static bool _wasAltynMuffleActive;
        private static float _breathTimer;
        private static float _breathCycleDur = 3.8f;
        private static bool _breathCurrentHeavy;
        private static float _smoothedFogPulse;

        internal static bool IsAltynMuffleActive
        {
            get
            {
                if (ZedArsenalPlugin.CfgEnableAltynAcousticMuffle != null &&
                    !ZedArsenalPlugin.CfgEnableAltynAcousticMuffle.Value)
                {
                    return false;
                }
                if (!ArsenalArmorSystem.IsSystemEnabled || !ArsenalArmorSystem.IsRegistered) return false;
                var gc = GameController.instance;
                var player = (gc != null && GameController.initFinishFlag) ? gc.playerCharacter : null;
                if (player == null || player.deadFlag) return false;
                return ArsenalArmorSystem.IsWearingAltyn(player) && ArsenalArmorSystem.IsAltynVisorDown;
            }
        }

        private static float GetGameSfxVolume()
        {
            try
            {
                var gc = GameController.instance;
                if (gc != null) return Mathf.Clamp01(gc.soundVolume);
            }
            catch { }
            return 1f;
        }

        private static void EnsureInitialized()
        {
            if (!_sfxInitialized)
            {
                _sfxInitialized = true;
                string sfxDir = ResolveSfxAssetsDir();
                if (Directory.Exists(sfxDir))
                {
                    _clipVisorDown = LoadWavClip(Path.Combine(sfxDir, "sfx_altyn_visor_down.wav"), "za_altyn_visor_down");
                    _clipVisorUp = LoadWavClip(Path.Combine(sfxDir, "sfx_altyn_visor_up.wav"), "za_altyn_visor_up");
                    _clipBreathCalm = LoadWavClip(Path.Combine(sfxDir, "sfx_altyn_breath_calm.wav"), "za_altyn_breath_calm");
                    _clipBreathHeavy = LoadWavClip(Path.Combine(sfxDir, "sfx_altyn_breath_heavy.wav"), "za_altyn_breath_heavy");
                    _clipRicochetHit = LoadWavClip(Path.Combine(sfxDir, "sfx_altyn_ricochet_hit.wav"), "za_altyn_ricochet_hit");
                    _clipNvgOn = LoadWavClip(Path.Combine(sfxDir, "sfx_nvg_power_on.wav"), "za_nvg_power_on");
                    _clipNvgOff = LoadWavClip(Path.Combine(sfxDir, "sfx_nvg_power_off.wav"), "za_nvg_power_off");
                }
            }

            if (_audioRootGo == null)
            {
                _audioRootGo = new GameObject("ZA_ArmorHelmetAudio");
                _audioRootGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_audioRootGo);

                _oneShotSrc = _audioRootGo.AddComponent<AudioSource>();
                _oneShotSrc.playOnAwake = false;
                _oneShotSrc.loop = false;
                _oneShotSrc.spatialBlend = 0f;
                _oneShotSrc.priority = 24;

                _breathSrc = _audioRootGo.AddComponent<AudioSource>();
                _breathSrc.playOnAwake = false;
                _breathSrc.loop = false;
                _breathSrc.spatialBlend = 0f;
                _breathSrc.priority = 64;
            }
        }

        private static string ResolveSfxAssetsDir()
        {
            string dir = Path.Combine(Phase2PilotContent.ResolveAssetsDirPath() ?? "", "sfx");
            if (Directory.Exists(dir)) return dir;
            string asmDir = Path.GetDirectoryName(typeof(ArsenalArmorAudio).Assembly.Location) ?? "";
            return Path.Combine(asmDir, "assets", "sfx");
        }

        private static AudioClip LoadWavClip(string path, string clipName)
        {
            if (!File.Exists(path)) return null;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                if (data.Length < 44) return null;
                if (Encoding.ASCII.GetString(data, 0, 4) != "RIFF" || Encoding.ASCII.GetString(data, 8, 4) != "WAVE")
                    return null;

                int pos = 12;
                int channels = 0;
                int sampleRate = 0;
                int bitsPerSample = 0;
                int dataOffset = -1;
                int dataSize = 0;

                while (pos + 8 <= data.Length)
                {
                    string chunkId = Encoding.ASCII.GetString(data, pos, 4);
                    int chunkSize = BitConverter.ToInt32(data, pos + 4);
                    int payload = pos + 8;
                    if (chunkSize < 0 || payload + chunkSize > data.Length) break;

                    if (chunkId == "fmt " && chunkSize >= 16)
                    {
                        short audioFormat = BitConverter.ToInt16(data, payload);
                        if (audioFormat != 1) return null; // 仅解析 16-bit PCM
                        channels = BitConverter.ToInt16(data, payload + 2);
                        sampleRate = BitConverter.ToInt32(data, payload + 4);
                        bitsPerSample = BitConverter.ToInt16(data, payload + 14);
                    }
                    else if (chunkId == "data")
                    {
                        dataOffset = payload;
                        dataSize = chunkSize;
                        break;
                    }

                    pos = payload + chunkSize + (chunkSize & 1);
                }

                if (dataOffset < 0 || dataSize <= 0 || channels <= 0 || sampleRate <= 0 || bitsPerSample != 16)
                    return null;

                int totalSamples = dataSize / 2;
                int frameCount = totalSamples / channels;
                if (frameCount <= 0) return null;

                var buf = new Il2CppStructArray<float>(totalSamples);
                const float invScale = 1f / 32768f;
                for (int i = 0; i < totalSamples; i++)
                {
                    short pcm = BitConverter.ToInt16(data, dataOffset + i * 2);
                    buf[i] = pcm * invScale;
                }

                var clip = AudioClip.Create(clipName, frameCount, channels, sampleRate, false);
                if (clip == null) return null;
                clip.SetData(buf, 0);
                clip.hideFlags = HideFlags.HideAndDontSave;
                _pinnedClips.Add(clip);
                _exemptClipPtrs.Add(clip.Pointer);
                return clip;
            }
            catch
            {
                return null;
            }
        }

        // ======================================================================
        // 1. 主动播放接口（开关夜视 / 面罩翻落 / 头部重击跳弹 / 内部呼吸）
        // ======================================================================
        internal static void PlayNvgToggleSound(bool turningOn)
        {
            EnsureInitialized();
            var clip = turningOn ? _clipNvgOn : _clipNvgOff;
            if (clip == null || _oneShotSrc == null) return;
            _oneShotSrc.PlayOneShot(clip, Mathf.Clamp01(0.72f * GetGameSfxVolume()));
        }

        internal static void PlayAltynVisorToggleSound(bool visorDown)
        {
            EnsureInitialized();
            var clip = visorDown ? _clipVisorDown : _clipVisorUp;
            if (clip == null || _oneShotSrc == null) return;
            _oneShotSrc.PlayOneShot(clip, Mathf.Clamp01(0.78f * GetGameSfxVolume()));
        }

        internal static void PlayAltynRicochetHitSound()
        {
            EnsureInitialized();
            if (_clipRicochetHit == null || _oneShotSrc == null) return;
            _oneShotSrc.PlayOneShot(_clipRicochetHit, Mathf.Clamp01(0.86f * GetGameSfxVolume()));
        }

        /// <summary>
        /// 远端队友切换 Altyn 面罩或 GPNVG-18 夜视仪时的空间 3D 提示音。
        /// cueKind: 1=面罩拉下, 2=面罩抬起, 3=夜视开启, 4=夜视关闭。
        /// </summary>
        internal static void PlayRemoteArmorCue(Vector2 pos, byte cueKind)
        {
            EnsureInitialized();
            AudioClip clip = null;
            float baseVol = 0.72f;
            switch (cueKind)
            {
                case 1: clip = _clipVisorDown; baseVol = 0.78f; break;
                case 2: clip = _clipVisorUp; baseVol = 0.78f; break;
                case 3: clip = _clipNvgOn; baseVol = 0.72f; break;
                case 4: clip = _clipNvgOff; baseVol = 0.72f; break;
            }
            if (clip == null) return;
            try
            {
                var ac = AudioController.instance;
                if (ac != null)
                {
                    ac.PlayAt(clip, new Vector3(pos.x, pos.y, 0f), Mathf.Clamp01(baseVol * GetGameSfxVolume()), AudioSpatial.Small, 0f, AudioCategory.Sfx);
                }
            }
            catch { }
        }

        internal static void TickAudio(HumanCharacterController player, out float breathFogPulse)
        {
            breathFogPulse = 0f;
            bool muffleNow = IsAltynMuffleActive;

            if (_wasAltynMuffleActive && !muffleNow)
            {
                StopBreathLoop();
                RestoreRainClipIfNeeded();
                _smoothedFogPulse = 0f;
            }
            _wasAltynMuffleActive = muffleNow;

            bool breathEnabled = ZedArsenalPlugin.CfgEnableAltynHelmetBreath == null ||
                                 ZedArsenalPlugin.CfgEnableAltynHelmetBreath.Value;
            if (!muffleNow || !breathEnabled || player == null || player.deadFlag)
            {
                if (_breathSrc != null && _breathSrc.isPlaying) StopBreathLoop();
                _smoothedFogPulse = Mathf.MoveTowards(_smoothedFogPulse, 0f, Time.unscaledDeltaTime * 2.2f);
                breathFogPulse = _smoothedFogPulse;
                return;
            }

            var gc = GameController.instance;
            bool softPaused = false;
            try { softPaused = gc != null && gc.isSoftPaused; } catch { }
            if (softPaused || Time.timeScale <= 0.01f)
            {
                if (_breathSrc != null && _breathSrc.isPlaying) StopBreathLoop();
                breathFogPulse = _smoothedFogPulse;
                return;
            }

            EnsureInitialized();
            if (_breathSrc == null || (_clipBreathCalm == null && _clipBreathHeavy == null))
            {
                return;
            }

            float energyRatio = 1f;
            try
            {
                var csd = player.characterData != null ? player.characterData.characterStatusData : null;
                if (csd != null && csd.maxEnergy > 1f)
                {
                    energyRatio = csd.energy / csd.maxEnergy;
                }
            }
            catch { }

            bool wantHeavy = energyRatio < 0.52f;
            float dt = Time.deltaTime;
            if (_breathTimer <= 0f || (wantHeavy && !_breathCurrentHeavy && _breathTimer > 0.35f))
            {
                _breathCurrentHeavy = wantHeavy;
                var clip = (_breathCurrentHeavy && _clipBreathHeavy != null) ? _clipBreathHeavy : _clipBreathCalm;
                if (clip != null)
                {
                    _breathCycleDur = _breathCurrentHeavy ? 2.05f : 3.80f;
                    _breathTimer = _breathCycleDur;
                    float breathGain = _breathCurrentHeavy ? 0.34f : 0.24f;
                    try
                    {
                        float cfgBreath = GameConfigs.faceMaskBreathVolume;
                        if (cfgBreath > 0.05f) breathGain *= Mathf.Clamp(cfgBreath / 0.5f, 0.55f, 1.35f);
                    }
                    catch { }
                    _breathSrc.volume = Mathf.Clamp01(breathGain * GetGameSfxVolume());
                    _breathSrc.clip = clip;
                    _breathSrc.Play();
                }
            }
            else
            {
                _breathTimer -= dt;
            }

            // 计算呼气同步雾气脉冲（只在呼气段缓缓哈出一层下沿水汽并消散）
            float elapsed = Mathf.Clamp(_breathCycleDur - _breathTimer, 0f, _breathCycleDur);
            float targetFog = 0.08f;
            if (_breathCurrentHeavy)
            {
                if (elapsed >= 0.72f && elapsed <= 1.65f)
                {
                    float u = (elapsed - 0.72f) / 0.93f;
                    targetFog = 0.14f + 0.86f * Mathf.Sin(Mathf.PI * u);
                }
            }
            else
            {
                if (elapsed >= 1.48f && elapsed <= 2.98f)
                {
                    float u = (elapsed - 1.48f) / 1.50f;
                    targetFog = 0.08f + 0.92f * Mathf.Sin(Mathf.PI * u);
                }
            }

            _smoothedFogPulse = Mathf.MoveTowards(_smoothedFogPulse, targetFog, dt * 1.4f);
            breathFogPulse = _smoothedFogPulse;
        }

        private static void StopBreathLoop()
        {
            _breathTimer = 0f;
            if (_breathSrc != null)
            {
                try { if (_breathSrc.isPlaying) _breathSrc.Stop(); } catch { }
            }
        }

        // ======================================================================
        // 2. 二阶巴特沃斯数字低通滤波器与缓存（fc=720Hz, Q=0.7071）
        // ======================================================================
        internal static AudioClip GetMuffledClip(AudioClip src, float maxLenSec = 14f)
        {
            if (src == null) return null;
            IntPtr ptr = src.Pointer;
            if (_exemptClipPtrs.Contains(ptr)) return src;
            if (_muffledCache.TryGetValue(ptr, out var cached) && cached != null) return cached;
            if (_muffledCache.Count >= MAX_MUFFLED_CACHE) return src;

            try
            {
                int samples = src.samples;
                int ch = src.channels;
                int freq = src.frequency;
                float len = src.length;
                if (samples <= 0 || ch <= 0 || freq <= 0 || len > maxLenSec) return src;

                if (src.loadState == AudioDataLoadState.Unloaded)
                {
                    if (!src.LoadAudioData()) return src;
                }

                int total = samples * ch;
                var buf = new Il2CppStructArray<float>(total);
                if (!src.GetData(buf, 0)) return src;

                double fc = Math.Min((double)LOWPASS_CUTOFF_HZ, freq * 0.40);
                double w0 = 2.0 * Math.PI * fc / freq;
                double cosW0 = Math.Cos(w0);
                double sinW0 = Math.Sin(w0);
                double alpha = sinW0 / (2.0 * LOWPASS_Q);
                double a0 = 1.0 + alpha;
                double b0 = ((1.0 - cosW0) * 0.5) / a0;
                double b1 = (1.0 - cosW0) / a0;
                double b2 = b0;
                double a1 = (-2.0 * cosW0) / a0;
                double a2 = (1.0 - alpha) / a0;

                for (int c = 0; c < ch; c++)
                {
                    double x1 = 0.0, x2 = 0.0, y1 = 0.0, y2 = 0.0;
                    for (int i = 0; i < samples; i++)
                    {
                        int idx = i * ch + c;
                        double x = buf[idx];
                        double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                        x2 = x1;
                        x1 = x;
                        y2 = y1;
                        y1 = y;
                        // 适度低频暖感补偿并做软限幅防止爆音
                        double scaled = y * 1.18;
                        buf[idx] = (float)Math.Tanh(scaled);
                    }
                }

                string mufName = "za_muf_" + (src.name ?? "clip");
                var dst = AudioClip.Create(mufName, samples, ch, freq, false);
                if (dst == null) return src;
                dst.SetData(buf, 0);
                dst.hideFlags = HideFlags.HideAndDontSave;
                _pinnedClips.Add(dst);
                _exemptClipPtrs.Add(dst.Pointer);
                _muffledCache[ptr] = dst;
                return dst;
            }
            catch
            {
                return src;
            }
        }

        // ======================================================================
        // 3. Harmony 音频管线拦截回调
        // ======================================================================
        internal static void OnBeforeAudioPlayAt(ref AudioClip clip, ref float volumeFloat, AudioCategory category)
        {
            if (clip == null || category == AudioCategory.UI || !IsAltynMuffleActive) return;
            if (_exemptClipPtrs.Contains(clip.Pointer)) return;
            var m = GetMuffledClip(clip, 14f);
            if (m != null) clip = m;
            volumeFloat *= 0.62f;
        }

        internal static void OnBeforeAudioPlayScaled(AudioController ctrl, ref AudioClip clip, ref float volumeScale)
        {
            if (clip == null || !IsAltynMuffleActive) return;
            try
            {
                if (ctrl != null && ctrl.IsUIClip(clip)) return;
            }
            catch { }
            if (_exemptClipPtrs.Contains(clip.Pointer)) return;
            var m = GetMuffledClip(clip, 14f);
            if (m != null) clip = m;
            volumeScale *= 0.66f;
        }

        internal static void PushWeaponFireMuffle(BasicRangedWeapon w)
        {
            if (_weaponFireOrigStack == null) _weaponFireOrigStack = new Stack<AudioClip>(4);
            if (w != null && IsAltynMuffleActive && w.fireClip != null && !_exemptClipPtrs.Contains(w.fireClip.Pointer))
            {
                var orig = w.fireClip;
                var m = GetMuffledClip(orig, 14f);
                if (m != null && m.Pointer != orig.Pointer)
                {
                    _weaponFireOrigStack.Push(orig);
                    w.fireClip = m;
                    return;
                }
            }
            _weaponFireOrigStack.Push(null);
        }

        internal static void AfterWeaponFireMuffle(BasicRangedWeapon w)
        {
            if (w == null || !IsAltynMuffleActive) return;
            if (w.audioSource != null)
            {
                w.audioSource.volume *= 0.68f;
            }
            var echoes = w.echoAudioSources;
            if (echoes != null)
            {
                for (int i = 0; i < echoes.Length; i++)
                {
                    var es = echoes[i];
                    if (es != null && es.isPlaying)
                    {
                        es.volume *= 0.62f;
                    }
                }
            }
        }

        internal static void PopWeaponFireMuffle(BasicRangedWeapon w)
        {
            if (_weaponFireOrigStack == null || _weaponFireOrigStack.Count == 0) return;
            var orig = _weaponFireOrigStack.Pop();
            if (w != null && orig != null)
            {
                w.fireClip = orig;
            }
        }

        internal static void PushWeaponReloadMuffle(BasicRangedWeapon w, bool isFinish)
        {
            if (_weaponReloadOrigStack == null) _weaponReloadOrigStack = new Stack<AudioClip>(4);
            if (w != null && IsAltynMuffleActive)
            {
                var orig = isFinish ? w.reloadFinishedClip : w.reloadClip;
                if (orig != null && !_exemptClipPtrs.Contains(orig.Pointer))
                {
                    var m = GetMuffledClip(orig, 14f);
                    if (m != null && m.Pointer != orig.Pointer)
                    {
                        _weaponReloadOrigStack.Push(orig);
                        if (isFinish) w.reloadFinishedClip = m;
                        else w.reloadClip = m;
                        return;
                    }
                }
            }
            _weaponReloadOrigStack.Push(null);
        }

        internal static void PopWeaponReloadMuffle(BasicRangedWeapon w, bool isFinish)
        {
            if (_weaponReloadOrigStack == null || _weaponReloadOrigStack.Count == 0) return;
            var orig = _weaponReloadOrigStack.Pop();
            if (w != null && orig != null)
            {
                if (isFinish) w.reloadFinishedClip = orig;
                else w.reloadClip = orig;
            }
        }

        internal static void OnBeforeExplosionAudio(BasicExplosion exp)
        {
            if (exp == null) return;
            var src = exp.audioSource;
            if (src == null || src.clip == null) return;
            IntPtr srcPtr = src.Pointer;

            if (IsAltynMuffleActive)
            {
                if (!_exemptClipPtrs.Contains(src.clip.Pointer))
                {
                    if (_origExplosionClips.Count > 128) _origExplosionClips.Clear();
                    _origExplosionClips[srcPtr] = src.clip;
                    var m = GetMuffledClip(src.clip, 14f);
                    if (m != null) src.clip = m;
                }
            }
            else
            {
                // 对象池复用到未带闷盔状态时还原原始清脆爆炸音源
                if (_origExplosionClips.TryGetValue(srcPtr, out var orig) && orig != null && src.clip.Pointer != orig.Pointer)
                {
                    src.clip = orig;
                }
            }
        }

        internal static void OnAfterExplosionAudio(BasicExplosion exp)
        {
            if (exp == null || !IsAltynMuffleActive) return;
            var src = exp.audioSource;
            if (src != null)
            {
                src.volume *= 0.64f;
            }
        }

        internal static void OnAfterFadeRainSource(WeatherController wc)
        {
            if (wc == null) return;
            var rainSrc = wc.rainAudioSource;
            if (rainSrc == null) return;
            _lastWeather = wc;

            if (IsAltynMuffleActive)
            {
                var cur = rainSrc.clip;
                if (cur != null && (_muffledRainClip == null || cur.Pointer != _muffledRainClip.Pointer))
                {
                    if (!_exemptClipPtrs.Contains(cur.Pointer))
                    {
                        _origRainClip = cur;
                        _muffledRainClip = GetMuffledClip(cur, 90f);
                    }
                    if (_muffledRainClip != null && cur.Pointer != _muffledRainClip.Pointer)
                    {
                        SwapRainSourceClip(rainSrc, _muffledRainClip);
                    }
                }
                try
                {
                    float cap = Mathf.Max(0f, wc.RainTargetVolume) * 0.48f;
                    if (rainSrc.volume > cap)
                    {
                        rainSrc.volume = cap;
                    }
                }
                catch { }
            }
            else
            {
                RestoreRainClipIfNeeded();
            }
        }

        private static void RestoreRainClipIfNeeded()
        {
            if (_lastWeather == null || _origRainClip == null) return;
            try
            {
                var rainSrc = _lastWeather.rainAudioSource;
                if (rainSrc != null && rainSrc.clip != null && rainSrc.clip.Pointer != _origRainClip.Pointer)
                {
                    SwapRainSourceClip(rainSrc, _origRainClip);
                }
            }
            catch { }
        }

        private static void SwapRainSourceClip(AudioSource src, AudioClip nextClip)
        {
            if (src == null || nextClip == null) return;
            bool wasPlaying = src.isPlaying;
            int smp = 0;
            try { smp = src.timeSamples; } catch { smp = 0; }
            src.clip = nextClip;
            try
            {
                int maxSmp = nextClip.samples;
                if (smp > 0 && smp < maxSmp) src.timeSamples = smp;
            }
            catch { }
            if (wasPlaying && !src.isPlaying)
            {
                src.Play();
            }
        }
    }
}
