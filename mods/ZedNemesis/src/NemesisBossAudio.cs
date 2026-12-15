using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Networking;

namespace ZedNemesis
{
    internal enum BossBgmTrackId
    {
        None = 0,
        BossP1 = 1,
        BossP2 = 2,
        BossP3 = 3,
        BossP3Hard = 4,
    }

    internal static class NemesisBossAudio
    {
        private sealed class TrackSpec
        {
            public BossBgmTrackId Id;
            public string FileName;
            public int LoopStartSample;
            public int LoopEndSample;
            public float BaseGain;
        }

        private static readonly Dictionary<BossBgmTrackId, TrackSpec> Specs = new Dictionary<BossBgmTrackId, TrackSpec>
        {
            [BossBgmTrackId.BossP1] = new TrackSpec
            {
                Id = BossBgmTrackId.BossP1,
                FileName = "iron_commander_boss_p1.ogg",
                LoopStartSample = 3330035,
                LoopEndSample = 6870899,
                BaseGain = 1.00f,
            },
            [BossBgmTrackId.BossP2] = new TrackSpec
            {
                Id = BossBgmTrackId.BossP2,
                FileName = "iron_commander_boss_p2.ogg",
                LoopStartSample = 4132876,
                LoopEndSample = 6935448,
                BaseGain = 1.00f,
            },
            [BossBgmTrackId.BossP3] = new TrackSpec
            {
                Id = BossBgmTrackId.BossP3,
                FileName = "iron_commander_boss_p3.ogg",
                LoopStartSample = 1730925,
                LoopEndSample = 7316925,
                BaseGain = 1.00f,
            },
            [BossBgmTrackId.BossP3Hard] = new TrackSpec
            {
                Id = BossBgmTrackId.BossP3Hard,
                FileName = "iron_commander_boss_p3_hard.ogg",
                LoopStartSample = 1671522,
                LoopEndSample = 7444612,
                BaseGain = 1.00f,
            },
        };

        private static readonly Dictionary<BossBgmTrackId, AudioClip> CachedBgmClips = new Dictionary<BossBgmTrackId, AudioClip>();
        private static readonly Dictionary<BossBgmTrackId, UnityWebRequest> PendingUwr = new Dictionary<BossBgmTrackId, UnityWebRequest>();
        private static readonly List<AudioClip> _vulcanClips = new List<AudioClip>(4);
        private static readonly List<AudioClip> _keepAlive = new List<AudioClip>(16);

        private static bool _sfxInitialized;
        private static int _lastVulcanIdx = -1;

        internal static AudioClip ClipGunshipPassby { get; private set; }
        internal static AudioClip ClipStrafeBurst { get; private set; }
        internal static AudioClip ClipOrbitalBeep { get; private set; }
        internal static AudioClip ClipOrbitalBeam { get; private set; }
        internal static AudioClip ClipCrashImpact { get; private set; }
        internal static AudioClip ClipSpeakerGlitch { get; private set; }
        internal static AudioClip ClipMechLand { get; private set; }
        internal static AudioClip ClipSwarmLaunch { get; private set; }
        internal static AudioClip ClipSwarmImpact { get; private set; }

        private static GameObject _bgmHostGo;
        private static AudioSource _srcMain;
        private static AudioSource _srcFadeOut;
        private static BossBgmTrackId _desiredTrack = BossBgmTrackId.None;
        private static BossBgmTrackId _playingTrack = BossBgmTrackId.None;
        private static float _fadeOutAlpha;
        private static float _mainFadeInAlpha = 1f;
        private static float _spatialVolumeMul = 1f;
        private static float _glitchDampUntil;
        private static bool _vanillaBgmSuppressed;

        private static int _loadedBossRealCount;

        private static AudioClip TryLoadBossSfx(string sfxDir, string fileName, Func<AudioClip> fallbackBuilder)
        {
            if (!string.IsNullOrEmpty(sfxDir))
            {
                string path = Path.Combine(sfxDir, fileName);
                AudioClip clip = NemesisAudioSynth.LoadRealWavClip(path, Path.GetFileNameWithoutExtension(fileName));
                if (clip != null)
                {
                    _keepAlive.Add(clip);
                    _loadedBossRealCount++;
                    return clip;
                }
            }
            var fb = fallbackBuilder?.Invoke();
            if (fb != null) _keepAlive.Add(fb);
            return fb;
        }

        internal static void EnsureInitialized()
        {
            if (_sfxInitialized) return;
            _sfxInitialized = true;
            _loadedBossRealCount = 0;
            try
            {
                NemesisAudioSynth.EnsureInitialized();

                // Load independent Vulcan gatling SFX variants + real physical Boss SFX WAVs in Mods\ZedNemesis\assets\sfx\
                string sfxDir = ResolveAssetDir("sfx");
                if (!string.IsNullOrEmpty(sfxDir))
                {
                    for (int i = 1; i <= 4; i++)
                    {
                        string path = Path.Combine(sfxDir, $"sfx_vulcan_fire_{i}.wav");
                        AudioClip clip = NemesisAudioSynth.LoadRealWavClip(path, $"sfx_vulcan_fire_{i}");
                        if (clip != null)
                        {
                            _vulcanClips.Add(clip);
                            _keepAlive.Add(clip);
                        }
                    }
                }

                ClipGunshipPassby = TryLoadBossSfx(sfxDir, "sfx_gunship_passby.wav", BuildGunshipPassby);
                ClipStrafeBurst = TryLoadBossSfx(sfxDir, "sfx_strafe_burst.wav", BuildStrafeBurst);
                ClipOrbitalBeep = TryLoadBossSfx(sfxDir, "sfx_orbital_beep.wav", BuildOrbitalBeep);
                ClipOrbitalBeam = TryLoadBossSfx(sfxDir, "sfx_orbital_beam.wav", BuildOrbitalBeam);
                ClipCrashImpact = TryLoadBossSfx(sfxDir, "sfx_crash_impact.wav", BuildCrashImpact);
                ClipSpeakerGlitch = TryLoadBossSfx(sfxDir, "sfx_speaker_glitch.wav", BuildSpeakerGlitch);
                ClipMechLand = TryLoadBossSfx(sfxDir, "sfx_mech_land.wav", BuildMechLand);
                ClipSwarmLaunch = TryLoadBossSfx(sfxDir, "sfx_swarm_launch.wav", BuildSwarmLaunch);
                ClipSwarmImpact = TryLoadBossSfx(sfxDir, "sfx_swarm_impact.wav", BuildSwarmImpact);

                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] BossAudio SFX loaded: {_loadedBossRealCount}/9 real WAV + {_vulcanClips.Count} vulcan WAV (2D playback)");
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] BossAudio init warning: " + ex.Message);
            }
        }

        private static string ResolveAssetDir(string subFolder)
        {
            string[] candidates =
            {
                Path.Combine(ZedNemesisPlugin.ModDirectory ?? "", "assets", subFolder),
                Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "ZedNemesis", "assets", subFolder),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) && Directory.Exists(candidates[i]))
                    return candidates[i];
            }
            return null;
        }

        private static void EnsureBgmHost()
        {
            if (_bgmHostGo != null && _srcMain != null && _srcFadeOut != null) return;
            _bgmHostGo = new GameObject("NemesisBossBgmHost");
            _bgmHostGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_bgmHostGo);
            _bgmHostGo.transform.position = Vector3.zero;

            _srcMain = CreateClean2DAudioSource(_bgmHostGo);
            _srcFadeOut = CreateClean2DAudioSource(_bgmHostGo);
        }

        private static AudioSource CreateClean2DAudioSource(GameObject host)
        {
            var src = host.AddComponent<AudioSource>();
            // PITFALLS 15.6 & 15.28: write-only fields, zero spatialBlend, zero 3D attenuation
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.spread = 0f;
            src.reverbZoneMix = 0f;
            src.volume = 0.01f;
            src.pitch = 1f;
            return src;
        }

        internal static void PreloadAllBossBgm()
        {
            EnsureInitialized();
            string musicDir = ResolveAssetDir("music");
            if (string.IsNullOrEmpty(musicDir)) return;

            foreach (var kv in Specs)
            {
                if (CachedBgmClips.ContainsKey(kv.Key) || PendingUwr.ContainsKey(kv.Key)) continue;
                string fullPath = Path.Combine(musicDir, kv.Value.FileName);
                if (!File.Exists(fullPath)) continue;
                try
                {
                    string fileUri = new Uri(fullPath).AbsoluteUri;
                    var uwr = UnityWebRequestMultimedia.GetAudioClip(fileUri, AudioType.OGGVORBIS);
                    uwr.SendWebRequest();
                    PendingUwr[kv.Key] = uwr;
                }
                catch { }
            }
        }

        private static void SetVanillaBgmSuppressed(bool suppress)
        {
            try
            {
                var bgm = BGMController.instance;
                if (bgm == null) return;
                if (suppress)
                {
                    if (bgm.audioSource != null) bgm.audioSource.mute = true;
                    if (bgm.audioSource_location != null) bgm.audioSource_location.mute = true;
                    if (bgm.audioSource_combat != null) bgm.audioSource_combat.mute = true;
                    _vanillaBgmSuppressed = true;
                }
                else if (_vanillaBgmSuppressed)
                {
                    if (bgm.audioSource != null) bgm.audioSource.mute = false;
                    if (bgm.audioSource_location != null) bgm.audioSource_location.mute = false;
                    if (bgm.audioSource_combat != null) bgm.audioSource_combat.mute = false;
                    try { bgm.ApplyVolumeSettings(); } catch { }
                    _vanillaBgmSuppressed = false;
                }
            }
            catch { }
        }

        internal static void RequestBossBgm(BossBgmTrackId track)
        {
            if (track == BossBgmTrackId.None)
            {
                StopBossBgm();
                return;
            }
            EnsureBgmHost();
            PreloadAllBossBgm();
            SetVanillaBgmSuppressed(true);
            if (_desiredTrack == track) return;
            _desiredTrack = track;
            _spatialVolumeMul = 1f;
            TryActivateDesiredTrack();
        }

        internal static void StopBossBgm()
        {
            _desiredTrack = BossBgmTrackId.None;
            _playingTrack = BossBgmTrackId.None;
            _fadeOutAlpha = 0f;
            _spatialVolumeMul = 1f;
            try
            {
                if (_srcMain != null && _srcMain.isPlaying) _srcMain.Stop();
                if (_srcFadeOut != null && _srcFadeOut.isPlaying) _srcFadeOut.Stop();
            }
            catch { }
            SetVanillaBgmSuppressed(false);
        }

        internal static void UpdatePhase1SpeakerSpatial(Vector2 playerPos, Vector2 nearestUgvPos, bool hasAliveUgv, float dt)
        {
            if (!hasAliveUgv)
            {
                _spatialVolumeMul = Mathf.MoveTowards(_spatialVolumeMul, 0.78f, dt * 1.4f);
                return;
            }

            float dist = Vector2.Distance(playerPos, nearestUgvPos);
            // Distance-based gain via Mathf.InverseLerp (never Mathf.SmoothStep!)
            float proximity = 1f - Mathf.InverseLerp(4f, 36f, dist);
            float targetMul = Mathf.Lerp(0.76f, 1.00f, proximity);
            if (Time.time < _glitchDampUntil)
            {
                targetMul *= 0.48f;
            }

            _spatialVolumeMul = Mathf.MoveTowards(_spatialVolumeMul, targetMul, dt * 3.0f);
        }

        internal static void TriggerSpeakerStaticGlitch(Vector2 pos)
        {
            EnsureInitialized();
            _glitchDampUntil = Time.time + 0.28f;
            NemesisAudioSynth.PlayAt(ClipSpeakerGlitch, pos, 0.72f);
        }

        private static void TryActivateDesiredTrack()
        {
            if (_desiredTrack == BossBgmTrackId.None || _srcMain == null) return;
            if (_playingTrack == _desiredTrack && _srcMain.isPlaying) return;
            if (!CachedBgmClips.TryGetValue(_desiredTrack, out var clip) || clip == null) return;

            // Crossfade current playing track to secondary channel
            try
            {
                if (_srcMain.isPlaying && _srcMain.clip != null && _srcFadeOut != null)
                {
                    _srcFadeOut.clip = _srcMain.clip;
                    int curSamp = _srcMain.timeSamples;
                    if (curSamp >= 0 && curSamp < _srcMain.clip.samples) _srcFadeOut.timeSamples = curSamp;
                    _srcFadeOut.volume = Mathf.Max(0.05f, _srcMain.volume);
                    _srcFadeOut.Play();
                    _fadeOutAlpha = 1f;
                }
            }
            catch { }

            _playingTrack = _desiredTrack;
            _mainFadeInAlpha = 0.08f;
            try
            {
                _srcMain.Stop();
                _srcMain.clip = clip;
                _srcMain.timeSamples = 0;
                _srcMain.volume = Mathf.Max(0.05f, ComputeMainVolume() * _mainFadeInAlpha);
                _srcMain.Play();
            }
            catch { }
        }

        private static float ComputeMainVolume()
        {
            float baseGain = Specs.TryGetValue(_playingTrack, out var sp) ? sp.BaseGain : 1.00f;
            float bgmVol = 1.0f;
            try
            {
                var gc = GameController.instance;
                if (gc != null) bgmVol = Mathf.Clamp01(gc.bgmVolume);
            }
            catch { }

            if (bgmVol <= 0.005f) return 0f;
            float userGain = Mathf.Clamp01(Mathf.Pow(bgmVol, 0.72f));
            float spMul = _playingTrack == BossBgmTrackId.BossP1 ? _spatialVolumeMul : 1f;
            return Mathf.Clamp(baseGain * userGain * spMul, 0.01f, 1.0f);
        }

        internal static void Tick(float dt)
        {
            PollPendingDecodes();
            if (_desiredTrack != BossBgmTrackId.None || _playingTrack != BossBgmTrackId.None)
            {
                SetVanillaBgmSuppressed(true);
            }
            if (_desiredTrack != BossBgmTrackId.None && _playingTrack != _desiredTrack)
            {
                TryActivateDesiredTrack();
            }

            if (_bgmHostGo != null && _bgmHostGo.transform.position != Vector3.zero)
            {
                _bgmHostGo.transform.position = Vector3.zero;
            }

            if (_srcFadeOut != null && _fadeOutAlpha > 0f)
            {
                _fadeOutAlpha = Mathf.Max(0f, _fadeOutAlpha - dt * 1.15f);
                if (_fadeOutAlpha <= 0.01f)
                {
                    if (_srcFadeOut.isPlaying) _srcFadeOut.Stop();
                }
                else
                {
                    _srcFadeOut.volume = Mathf.Clamp(0.55f * _fadeOutAlpha, 0.01f, 1f);
                }
            }

            if (_srcMain == null || _playingTrack == BossBgmTrackId.None) return;
            if (!CachedBgmClips.TryGetValue(_playingTrack, out var clip) || clip == null) return;

            _mainFadeInAlpha = Mathf.Min(1f, _mainFadeInAlpha + dt * 1.35f);
            _srcMain.volume = Mathf.Clamp01(ComputeMainVolume() * _mainFadeInAlpha);

            // Unity Intro + Seamless Loop (NEVER read AudioSource.time which is stripped in IL2CPP!)
            if (Specs.TryGetValue(_playingTrack, out var spec))
            {
                int totalSamples = clip.samples;
                int loopStart = Mathf.Clamp(spec.LoopStartSample, 0, Mathf.Max(0, totalSamples - 4096));
                int loopEnd = Mathf.Clamp(spec.LoopEndSample, loopStart + 4096, totalSamples);
                try
                {
                    if (!_srcMain.isPlaying)
                    {
                        _srcMain.clip = clip;
                        _srcMain.timeSamples = loopStart;
                        _srcMain.Play();
                    }
                    else
                    {
                        int cur = _srcMain.timeSamples;
                        if (cur >= loopEnd - 2048 || cur >= totalSamples - 2048)
                        {
                            _srcMain.timeSamples = loopStart;
                        }
                    }
                }
                catch { }
            }
        }

        private static void PollPendingDecodes()
        {
            if (PendingUwr.Count == 0) return;
            List<BossBgmTrackId> doneKeys = null;
            foreach (var kv in PendingUwr)
            {
                if (kv.Value == null || kv.Value.isDone)
                {
                    if (doneKeys == null) doneKeys = new List<BossBgmTrackId>(4);
                    doneKeys.Add(kv.Key);
                }
            }
            if (doneKeys == null) return;

            for (int i = 0; i < doneKeys.Count; i++)
            {
                var id = doneKeys[i];
                var uwr = PendingUwr[id];
                PendingUwr.Remove(id);
                if (uwr == null) continue;
                try
                {
                    if (uwr.result == UnityWebRequest.Result.Success)
                    {
                        var clip = DownloadHandlerAudioClip.GetContent(uwr);
                        if (clip != null && clip.samples > 0 && clip.frequency > 0)
                        {
                            clip.hideFlags = HideFlags.HideAndDontSave;
                            CachedBgmClips[id] = clip;
                            _keepAlive.Add(clip);
                        }
                    }
                }
                catch { }
                finally
                {
                    try { uwr.Dispose(); } catch { }
                }
            }
        }

        internal static void PlayVulcanFire(Vector2 pos, float vol = 0.72f)
        {
            EnsureInitialized();
            if (_vulcanClips.Count > 0)
            {
                int idx = UnityEngine.Random.Range(0, _vulcanClips.Count);
                if (_vulcanClips.Count > 1 && idx == _lastVulcanIdx) idx = (idx + 1) % _vulcanClips.Count;
                _lastVulcanIdx = idx;
                NemesisAudioSynth.Play2D(_vulcanClips[idx], pos, Mathf.Clamp(vol * 1.10f, 0.10f, 1.0f), 48f, 0.96f, 1.04f);
                return;
            }
            NemesisAudioSynth.Play2D(NemesisAudioSynth.ClipP90Burst, pos, Mathf.Clamp(vol * 1.10f, 0.10f, 1.0f), 48f);
        }

        internal static void PlayAtGlobal(AudioClip clip, Vector2 pos, float vol = 0.78f, float maxDist = 75f)
        {
            NemesisAudioSynth.Play2D(clip, pos, Mathf.Clamp(vol * 1.15f, 0.10f, 1.0f), maxDist, 0.98f, 1.02f);
        }

        // ------------------------------------------------------------------
        // Procedural Boss Warhead / Gunship / Orbital Laser SFX Generators
        // ------------------------------------------------------------------
        private static AudioClip CreateMono(string name, float durationSec, Func<float, float, int, float> gen)
        {
            const int sr = 22050;
            int n = Mathf.Max(256, Mathf.RoundToInt(durationSec * sr));
            float[] buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float u = (float)i / n;
                buf[i] = Mathf.Clamp(gen(t, u, i), -0.94f, 0.94f);
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData((Il2CppStructArray<float>)buf, 0);
            _keepAlive.Add(clip);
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

        private static AudioClip BuildGunshipPassby() => CreateMono("NemesisGunshipPass", 1.10f, (t, u, i) =>
        {
            float env = Mathf.Sin(u * Mathf.PI);
            float chop = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * 26f * t);
            float f = Mathf.Lerp(130f, 68f, u);
            float turb = Mathf.Sin(2f * Mathf.PI * f * t) * 0.45f;
            float air = HashNoise(i, 0x41F1u) * 0.65f * chop;
            return (float)Math.Tanh((turb + air) * 1.4f) * env * 0.80f;
        });

        private static AudioClip BuildStrafeBurst() => CreateMono("NemesisStrafeBurst", 0.24f, (t, u, i) =>
        {
            float f = Mathf.Lerp(210f, 52f, u);
            float thud = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 14f);
            float crack = HashNoise(i, 0x57AAu) * Mathf.Exp(-t * 20f);
            return (float)Math.Tanh((thud * 0.85f + crack * 0.90f) * 1.35f) * (1f - u);
        });

        private static AudioClip BuildOrbitalBeep() => CreateMono("NemesisOrbitalBeep", 0.14f, (t, u, i) =>
        {
            float ping = Mathf.Sin(2f * Mathf.PI * 1680f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 2520f * t) * 0.3f;
            return ping * Mathf.Sin(u * Mathf.PI) * 0.55f;
        });

        private static AudioClip BuildOrbitalBeam() => CreateMono("NemesisOrbitalBeam", 0.95f, (t, u, i) =>
        {
            float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 38f, Mathf.Pow(u, 0.35f)) * t) * Mathf.Exp(-t * 2.8f);
            float plasma = (Mathf.Sin(2f * Mathf.PI * 310f * t) + 0.5f * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 195f * t))) * Mathf.Exp(-t * 4.2f);
            float hiss = HashNoise(i, 0x0B17u) * Mathf.Exp(-t * 3.4f);
            return (float)Math.Tanh((sub * 0.95f + plasma * 0.65f + hiss * 0.78f) * 1.55f) * (1f - u * 0.95f);
        });

        private static AudioClip BuildCrashImpact() => CreateMono("NemesisCrashImpact", 1.25f, (t, u, i) =>
        {
            float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 28f, Mathf.Pow(u, 0.25f)) * t) * Mathf.Exp(-t * 3.1f);
            float crunch = HashNoise(i, 0xCA5Au) * Mathf.Exp(-t * 4.5f);
            float clang = Mathf.Sin(2f * Mathf.PI * 440f * t) * Mathf.Exp(-t * 11f) * 0.4f;
            return (float)Math.Tanh((boom * 1.05f + crunch * 0.92f + clang) * 1.4f) * (1f - u);
        });

        private static AudioClip BuildSpeakerGlitch() => CreateMono("NemesisSpeakerGlitch", 0.30f, (t, u, i) =>
        {
            float zap = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * (340f + 220f * HashNoise(i / 64, 0x81u)) * t)) * 0.45f;
            float crack = HashNoise(i, 0x5EA1u) * 0.75f;
            return (zap + crack) * Mathf.Exp(-t * 7.5f) * (1f - u);
        });

        private static AudioClip BuildMechLand() => CreateMono("NemesisMechLand", 0.55f, (t, u, i) =>
        {
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 34f, u) * t) * Mathf.Exp(-t * 7.5f);
            float clank = (Mathf.Sin(2f * Mathf.PI * 290f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 520f * t)) * Mathf.Exp(-t * 14f);
            float dust = HashNoise(i, 0xAA33u) * Mathf.Exp(-t * 9f);
            return (float)Math.Tanh((thud * 1.1f + clank * 0.55f + dust * 0.5f) * 1.4f) * (1f - u);
        });

        private static AudioClip BuildSwarmLaunch() => CreateMono("NemesisSwarmLaunch", 0.26f, (t, u, i) =>
        {
            float chirp = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(540f, 185f, Mathf.Pow(u, 0.55f)) * t) * Mathf.Exp(-t * 11f);
            float whoosh = HashNoise(i, 0x31E2u) * Mathf.Sin(u * Mathf.PI) * 0.65f;
            return (float)Math.Tanh((chirp * 0.72f + whoosh * 0.85f) * 1.35f) * (1f - u * 0.9f);
        });

        private static AudioClip BuildSwarmImpact() => CreateMono("NemesisSwarmImpact", 0.42f, (t, u, i) =>
        {
            float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(155f, 36f, Mathf.Pow(u, 0.4f)) * t) * Mathf.Exp(-t * 6.5f);
            float blast = HashNoise(i, 0x99F1u) * Mathf.Exp(-t * 8.2f);
            return (float)Math.Tanh((sub * 1.05f + blast * 0.90f) * 1.45f) * (1f - u);
        });
    }
}
