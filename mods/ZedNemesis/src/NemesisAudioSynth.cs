using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    internal static class NemesisAudioSynth
    {
        private const int SampleRate = 22050;
        private const int VoiceCount = 12;
        private static bool _initialized;
        private static readonly List<AudioClip> _keepAlive = new List<AudioClip>(32);

        private static GameObject _bankGo;
        private static readonly List<AudioSource> _voices = new List<AudioSource>(VoiceCount);
        private static int _voiceCursor;

        internal static AudioClip ClipLaserLock { get; private set; }
        internal static AudioClip ClipBarrettBoom { get; private set; }
        internal static AudioClip ClipP90Burst { get; private set; }
        internal static AudioClip ClipEmpBlast { get; private set; }
        internal static AudioClip ClipThermiteSlam { get; private set; }
        internal static AudioClip ClipShieldRicochet { get; private set; }
        internal static AudioClip ClipAcidSpit { get; private set; }
        internal static AudioClip ClipSacDetonate { get; private set; }
        internal static AudioClip ClipVoltZap { get; private set; }
        internal static AudioClip ClipBehemothCharge { get; private set; }
        internal static AudioClip ClipDogBark { get; private set; }
        internal static AudioClip ClipDogGrowl { get; private set; }

        private static int _loadedRealCount;
        private static float _loadedTotalSec;

        internal static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _loadedRealCount = 0;
            _loadedTotalSec = 0f;
            try
            {
                ClipLaserLock = TryLoadRealSfx("sfx_laser_lock.wav", BuildLaserLock);
                ClipBarrettBoom = TryLoadRealSfx("sfx_barrett_boom.wav", BuildBarrettBoom);
                ClipP90Burst = TryLoadRealSfx("sfx_p90_burst.wav", BuildP90Burst);
                ClipEmpBlast = TryLoadRealSfx("sfx_emp_blast.wav", BuildEmpBlast);
                ClipThermiteSlam = TryLoadRealSfx("sfx_thermite_slam.wav", BuildThermiteSlam);
                ClipShieldRicochet = TryLoadRealSfx("sfx_shield_ricochet.wav", BuildRicochet);
                ClipAcidSpit = TryLoadRealSfx("sfx_acid_spit.wav", BuildAcidSpit);
                ClipSacDetonate = TryLoadRealSfx("sfx_sac_detonate.wav", () => BuildExplosion("NemesisSacDetonate", 0.56f, 76f, 0.95f));
                ClipVoltZap = TryLoadRealSfx("sfx_volt_zap.wav", BuildVoltZap);
                ClipBehemothCharge = TryLoadRealSfx("sfx_behemoth_charge.wav", BuildBehemothCharge);
                ClipDogBark = TryLoadRealSfx("sfx_dog_bark.wav", BuildDogBark);
                ClipDogGrowl = TryLoadRealSfx("sfx_dog_growl.wav", BuildDogGrowl);

                EnsureVoiceBank();
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] NemesisAudioSynth SFX loaded: {_loadedRealCount}/12 real WAV files (total {_loadedTotalSec:F1}s, 2D-bank={_voices.Count})");
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 合成音效初始化异常: " + ex.Message);
            }
        }

        private static AudioClip TryLoadRealSfx(string fileName, Func<AudioClip> fallbackBuilder)
        {
            string[] candidates =
            {
                Path.Combine(ZedNemesisPlugin.ModDirectory ?? "", "assets", "sfx", fileName),
                Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "ZedNemesis", "assets", "sfx", fileName),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                AudioClip clip = LoadRealWavClip(path, Path.GetFileNameWithoutExtension(fileName));
                if (clip != null)
                {
                    _loadedRealCount++;
                    _loadedTotalSec += clip.length;
                    return clip;
                }
            }

            var fb = fallbackBuilder?.Invoke();
            if (fb != null) _keepAlive.Add(fb);
            return fb;
        }

        internal static AudioClip LoadRealWavClip(string path, string clipName)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            AudioClip clip = null;
            try
            {
                clip = ModAudioRegistry.LoadClipFromFile(path, 1.0f, 1.0f, true, out _);
                if (clip != null && (clip.samples <= 0 || clip.length <= 0.01f)) clip = null;
            }
            catch { clip = null; }

            if (clip == null)
            {
                clip = ParseRiffWavManual(path, clipName);
            }
            if (clip != null)
            {
                clip.hideFlags = HideFlags.HideAndDontSave;
                if (!_keepAlive.Contains(clip)) _keepAlive.Add(clip);
            }
            return clip;
        }

        private static AudioClip ParseRiffWavManual(string fullPath, string clipName)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                if (bytes.Length < 44) return null;
                if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" ||
                    Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
                    return null;

                int pos = 12;
                ushort audioFmt = 1;
                int channels = 1;
                int sampleRate = 44100;
                ushort bitsPerSample = 16;
                int dataOffset = -1;
                int dataSize = 0;

                while (pos + 8 <= bytes.Length)
                {
                    string chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
                    int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
                    int payload = pos + 8;
                    if (chunkSize < 0 || payload + chunkSize > bytes.Length) break;

                    if (chunkId == "fmt " && chunkSize >= 16)
                    {
                        audioFmt = BitConverter.ToUInt16(bytes, payload);
                        channels = BitConverter.ToUInt16(bytes, payload + 2);
                        sampleRate = BitConverter.ToInt32(bytes, payload + 4);
                        bitsPerSample = BitConverter.ToUInt16(bytes, payload + 14);
                    }
                    else if (chunkId == "data")
                    {
                        dataOffset = payload;
                        dataSize = chunkSize;
                        break;
                    }
                    pos = payload + chunkSize + (chunkSize & 1);
                }

                if (dataOffset < 0 || dataSize <= 0 || channels <= 0 || sampleRate <= 0) return null;

                float[] samples;
                if (audioFmt == 1 && bitsPerSample == 16)
                {
                    int n = dataSize / 2;
                    samples = new float[n];
                    for (int i = 0; i < n; i++)
                        samples[i] = BitConverter.ToInt16(bytes, dataOffset + i * 2) / 32768f;
                }
                else if (audioFmt == 1 && bitsPerSample == 24)
                {
                    int n = dataSize / 3;
                    samples = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        int v = bytes[dataOffset + i * 3] | (bytes[dataOffset + i * 3 + 1] << 8) | (bytes[dataOffset + i * 3 + 2] << 16);
                        if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                        samples[i] = v / 8388608f;
                    }
                }
                else if (audioFmt == 3 && bitsPerSample == 32)
                {
                    int n = dataSize / 4;
                    samples = new float[n];
                    for (int i = 0; i < n; i++)
                        samples[i] = BitConverter.ToSingle(bytes, dataOffset + i * 4);
                }
                else
                {
                    return null;
                }

                int frames = samples.Length / channels;
                if (frames <= 0) return null;
                var clip = AudioClip.Create(clipName, frames, channels, sampleRate, false);
                if (clip == null) return null;
                clip.SetData((Il2CppStructArray<float>)samples, 0);
                return clip;
            }
            catch { return null; }
        }

        private static void EnsureVoiceBank()
        {
            if (_bankGo != null && _voices.Count == VoiceCount)
            {
                bool allOk = true;
                for (int i = 0; i < _voices.Count; i++)
                {
                    if (_voices[i] == null) { allOk = false; break; }
                }
                if (allOk) return;
            }

            try { if (_bankGo != null) UnityEngine.Object.Destroy(_bankGo); } catch { }
            _bankGo = null;
            _voices.Clear();
            _voiceCursor = 0;

            try
            {
                _bankGo = new GameObject("NemesisSfx2DBank");
                _bankGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_bankGo);
                for (int i = 0; i < VoiceCount; i++)
                {
                    var src = _bankGo.AddComponent<AudioSource>();
                    // Write-only IL2CPP safe whitelist (Pitfalls 15.6 & 15.28)
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0f;
                    src.dopplerLevel = 0f;
                    src.spread = 0f;
                    src.reverbZoneMix = 0f;
                    src.priority = 24;
                    _voices.Add(src);
                }
            }
            catch
            {
                try { if (_bankGo != null) UnityEngine.Object.Destroy(_bankGo); } catch { }
                _bankGo = null;
                _voices.Clear();
            }
        }

        private static float GetEffectiveSfxVolume()
        {
            float gcVol = 1f;
            bool hasGc = false;
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    gcVol = Mathf.Clamp01(gc.soundVolume);
                    hasGc = true;
                }
            }
            catch { }

            float catVol = 1f;
            bool hasCat = false;
            try
            {
                catVol = Mathf.Clamp01(AudioController.CategoryVolume(AudioCategory.Sfx));
                hasCat = true;
            }
            catch { }

            float raw = hasCat
                ? (catVol <= 0.001f ? 0f : (hasGc ? catVol * Mathf.Lerp(0.65f, 1.0f, gcVol) : catVol))
                : (hasGc ? gcVol : 1f);

            if (raw <= 0.005f) return 0f;
            return Mathf.Clamp01(Mathf.Pow(raw, 0.78f));
        }

        internal static void Play2D(
            AudioClip clip,
            Vector2 pos,
            float vol = 0.72f,
            float maxDist = 42f,
            float pitchMin = 0.96f,
            float pitchMax = 1.04f)
        {
            if (clip == null) return;
            EnsureVoiceBank();
            if (_voices.Count == 0) return;

            float distAtten = 1f;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.playerCharacter != null)
                {
                    float dist = Vector2.Distance(pos, (Vector2)gc.playerCharacter.transform.position);
                    if (dist > maxDist) return;
                    if (dist > 10f)
                    {
                        float t = Mathf.Clamp01((dist - 10f) / Mathf.Max(1f, maxDist - 10f));
                        distAtten = Mathf.Lerp(1.0f, 0.25f, t);
                    }
                }
            }
            catch { }

            float effVol = Mathf.Clamp01(vol * distAtten * GetEffectiveSfxVolume());
            if (effVol <= 0.005f) return;

            try
            {
                var src = _voices[_voiceCursor % _voices.Count];
                _voiceCursor = (_voiceCursor + 1) % _voices.Count;
                if (src != null)
                {
                    src.Stop();
                    src.clip = clip;
                    src.volume = effVol;
                    src.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
                    src.Play();
                }
            }
            catch { }
        }

        internal static void PlayAt(AudioClip clip, Vector2 pos, float vol = 0.55f)
        {
            Play2D(clip, pos, Mathf.Clamp(vol * 1.15f, 0.10f, 1.0f), 42f);
        }

        private static AudioClip CreateMono(string name, float durationSec, Func<float, float, int, float> gen)
        {
            int n = Mathf.Max(256, Mathf.RoundToInt(durationSec * SampleRate));
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / n;
                buf[i] = Mathf.Clamp(gen(t, u, i), -0.94f, 0.94f);
            }
            var clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData((Il2CppStructArray<float>)buf, 0);
            return clip;
        }

        private static float HashNoise(int idx, uint seed)
        {
            uint x = (uint)idx ^ seed;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return ((x & 0xFFFFu) / 32767.5f) - 1.0f;
        }

        private static AudioClip BuildLaserLock() => CreateMono("NemesisLaserLock", 0.16f, (t, u, i) =>
        {
            float f = Mathf.Lerp(980f, 1740f, u);
            float ping = Mathf.Sin(2f * Mathf.PI * f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 2f * t);
            return ping * 0.42f * Mathf.Sin(u * Mathf.PI);
        });

        private static AudioClip BuildBarrettBoom() => CreateMono("NemesisBarrettBoom", 0.38f, (t, u, i) =>
        {
            float f = Mathf.Lerp(260f, 44f, Mathf.Pow(u, 0.28f));
            float thump = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 9.5f);
            float crack = HashNoise(i, 0x50B2u) * Mathf.Exp(-t * 22f);
            float sharp = Mathf.Sin(2f * Mathf.PI * 1280f * t) * Mathf.Exp(-t * 65f);
            return (float)Math.Tanh((thump * 0.9f + crack * 0.85f + sharp * 0.35f) * 1.3f) * (1f - u);
        });

        private static AudioClip BuildP90Burst() => CreateMono("NemesisP90Pop", 0.08f, (t, u, i) =>
        {
            float f = Mathf.Lerp(320f, 95f, u);
            float body = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 48f);
            float snap = HashNoise(i, 0x5728u) * Mathf.Exp(-t * 58f);
            return (body * 0.55f + snap * 0.55f) * (1f - u);
        });

        private static AudioClip BuildEmpBlast() => CreateMono("NemesisEmpBlast", 0.42f, (t, u, i) =>
        {
            float f = Mathf.Lerp(920f, 110f, Mathf.Pow(u, 0.55f));
            float buzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.32f;
            float sub = Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.5f;
            float zzz = HashNoise(i, 0xEE01u) * 0.35f;
            return (buzz + sub + zzz) * Mathf.Exp(-t * 5.5f) * (1f - u);
        });

        private static AudioClip BuildThermiteSlam() => CreateMono("NemesisThermiteSlam", 0.32f, (t, u, i) =>
        {
            float metal = (Mathf.Sin(2f * Mathf.PI * 390f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 685f * t)) * Mathf.Exp(-t * 16f);
            float slam = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 45f, u) * t) * Mathf.Exp(-t * 14f);
            float hiss = HashNoise(i, 0x7799u) * Mathf.Exp(-t * 10f);
            return (metal * 0.42f + slam * 0.72f + hiss * 0.45f) * (1f - u);
        });

        private static AudioClip BuildRicochet() => CreateMono("NemesisShieldRicochet", 0.14f, (t, u, i) =>
        {
            float f = Mathf.Lerp(1860f, 1120f, u);
            float clang = Mathf.Sin(2f * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * (f * 1.41f) * t);
            return clang * 0.45f * Mathf.Exp(-t * 24f) * (1f - u);
        });

        private static AudioClip BuildAcidSpit() => CreateMono("NemesisAcidSpit", 0.22f, (t, u, i) =>
        {
            float f = Mathf.Lerp(540f, 190f, u);
            float glug = Mathf.Sin(2f * Mathf.PI * f * t + 3f * Mathf.Sin(2f * Mathf.PI * 28f * t));
            float spray = HashNoise(i, 0xAC1Du) * Mathf.Sin(u * Mathf.PI);
            return (glug * 0.42f + spray * 0.36f) * (1f - u);
        });

        private static AudioClip BuildVoltZap() => CreateMono("NemesisVoltZap", 0.19f, (t, u, i) =>
        {
            float f = 640f + 220f * Mathf.Sin(2f * Mathf.PI * 45f * t);
            float arc = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.28f;
            float crackle = HashNoise(i, 0xA2C5u) * 0.48f;
            return (arc + crackle) * Mathf.Exp(-t * 12f) * (1f - u);
        });

        private static AudioClip BuildBehemothCharge() => CreateMono("NemesisBehemothCharge", 0.50f, (t, u, i) =>
        {
            float f = Mathf.Lerp(92f, 48f, u) + 12f * Mathf.Sin(2f * Mathf.PI * 16f * t);
            float roar = (float)Math.Tanh(Mathf.Sin(2f * Mathf.PI * f * t) * 2.2f) * 0.65f;
            float grit = HashNoise(i, 0xBE4Eu) * 0.42f;
            return (roar + grit) * Mathf.Sin(u * Mathf.PI) * 0.85f;
        });

        private static AudioClip BuildExplosion(string name, float duration, float baseHz, float power) => CreateMono(name, duration, (t, u, i) =>
        {
            float f = Mathf.Lerp(baseHz * 1.9f, baseHz * 0.45f, Mathf.Pow(u, 0.35f));
            float sub = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 6.5f);
            float rumble = HashNoise(i, 0xE51Fu) * Mathf.Exp(-t * 8.0f);
            float env = Mathf.Clamp01(t / 0.006f) * (1f - u);
            return (float)Math.Tanh((sub * 0.68f + rumble * 0.82f) * power) * env * 0.90f;
        });

        private static AudioClip BuildDogBark() => CreateMono("NemesisDogBark", 0.30f, (t, u, i) =>
        {
            float s1 = (t < 0.11f) ? Mathf.Sin(Mathf.Clamp01(t / 0.11f) * Mathf.PI) : 0f;
            float s2 = (t >= 0.15f && t < 0.28f) ? Mathf.Sin(Mathf.Clamp01((t - 0.15f) / 0.13f) * Mathf.PI) : 0f;
            float env = Mathf.Max(s1, s2 * 0.82f);
            if (env <= 0.001f) return 0f;
            float localU = t < 0.13f ? Mathf.Clamp01(t / 0.11f) : Mathf.Clamp01((t - 0.15f) / 0.13f);
            float f = localU < 0.35f ? Mathf.Lerp(210f, 440f, localU / 0.35f) : Mathf.Lerp(440f, 175f, (localU - 0.35f) / 0.65f);
            float voice = Mathf.Sin(2f * Mathf.PI * f * t) * 0.62f + Mathf.Sin(2f * Mathf.PI * f * 2.02f * t) * 0.34f;
            float grit = HashNoise(i, 0xD09Bu) * 0.24f;
            return (float)Math.Tanh((voice + grit) * 1.45f) * env * 0.78f;
        });

        private static AudioClip BuildDogGrowl() => CreateMono("NemesisDogGrowl", 0.34f, (t, u, i) =>
        {
            float env = Mathf.Sin(u * Mathf.PI);
            float f = 108f + 16f * Mathf.Sin(2f * Mathf.PI * 26f * t);
            float voice = Mathf.Sin(2f * Mathf.PI * f * t) * 0.58f + Mathf.Sin(2f * Mathf.PI * (f * 1.98f) * t) * 0.30f;
            float rumble = HashNoise(i, 0x6A0Cu) * 0.20f;
            return (float)Math.Tanh((voice + rumble) * 1.35f) * env * 0.65f;
        });
    }
}
