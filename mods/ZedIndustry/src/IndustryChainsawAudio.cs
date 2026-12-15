using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedIndustry
{
    /// <summary>
    /// 重型燃油链锯多轨 AI 音频引擎：
    /// 加载 Google Flow (Omni 1.2 Flash) 原生拟音母带并驱动 4 声道平滑混音
    /// （拉绳点火起步 / 轻柔手持怠速 / 全油门空转轰鸣 / 伐木切木与丧尸绞肉负荷叠层）。
    /// 严格规避 Unity 2023.1 IL2CPP 已被裁剪的属性（如 AudioSource.get_loop 等）。
    /// </summary>
    internal static class IndustryChainsawAudio
    {
        internal const string FILE_START = "sfx_chainsaw_start.wav";
        internal const string FILE_IDLE_LOOP = "sfx_chainsaw_idle_loop.wav";
        internal const string FILE_REV_LOOP = "sfx_chainsaw_rev_loop.wav";
        internal const string FILE_CUT_WOOD_LOOP = "sfx_chainsaw_cut_wood_loop.wav";
        internal const string FILE_CUT_FLESH_LOOP = "sfx_chainsaw_cut_flesh_loop.wav";

        internal static readonly string[] RequiredFiles = new[]
        {
            FILE_START,
            FILE_IDLE_LOOP,
            FILE_REV_LOOP,
            FILE_CUT_WOOD_LOOP,
            FILE_CUT_FLESH_LOOP,
        };

        private static readonly List<UnityEngine.Object> PinnedClips = new List<UnityEngine.Object>(8);
        private static bool _initialized;
        private static bool _audioPermanentlyDisabled;
        private static float _retryAfterUnscaledTime;
        private static int _initFailCount;

        internal static AudioClip ClipStart { get; private set; }
        internal static AudioClip ClipIdleLoop { get; private set; }
        internal static AudioClip ClipRevLoop { get; private set; }
        internal static AudioClip ClipCutWoodLoop { get; private set; }
        internal static AudioClip ClipCutFleshLoop { get; private set; }

        private static AudioSource _srcOneShot;
        private static AudioSource _srcIdle;
        private static AudioSource _srcRev;
        private static AudioSource _srcCut;
        private static AudioClip _lastCutClip;

        private static float _idleVolSmoothed;
        private static float _revVolSmoothed;
        private static float _cutVolSmoothed;
        private static float _revPitchSmoothed = 1f;
        private static float _cutPitchSmoothed = 1f;

        private static float _nextStartRevAt;
        private static float _woodContactUntil;
        private static float _fleshContactUntil;

        internal static void EnsureInitialized(string modDir = null)
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                int loaded = 0;
                ClipStart = TryLoadChainsawWav(FILE_START, modDir);
                if (ClipStart != null) loaded++;

                ClipIdleLoop = TryLoadChainsawWav(FILE_IDLE_LOOP, modDir);
                if (ClipIdleLoop != null) loaded++;

                ClipRevLoop = TryLoadChainsawWav(FILE_REV_LOOP, modDir);
                if (ClipRevLoop != null) loaded++;

                ClipCutWoodLoop = TryLoadChainsawWav(FILE_CUT_WOOD_LOOP, modDir);
                if (ClipCutWoodLoop != null) loaded++;

                ClipCutFleshLoop = TryLoadChainsawWav(FILE_CUT_FLESH_LOOP, modDir);
                if (ClipCutFleshLoop != null) loaded++;

                ZedIndustryPlugin.LogInfo(
                    $"已加载 {loaded}/5 轨 Omni 1.2 Flash AI 链锯音效母带 " +
                    $"(start={(ClipStart != null ? ClipStart.length : 0f):F2}s, " +
                    $"idle={(ClipIdleLoop != null ? ClipIdleLoop.length : 0f):F2}s, " +
                    $"rev={(ClipRevLoop != null ? ClipRevLoop.length : 0f):F2}s, " +
                    $"wood={(ClipCutWoodLoop != null ? ClipCutWoodLoop.length : 0f):F2}s, " +
                    $"flesh={(ClipCutFleshLoop != null ? ClipCutFleshLoop.length : 0f):F2}s)");
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("链锯 AI 音效初始化异常: " + ex.Message);
            }
        }

        private static string ResolveWavPath(string fileName, string modDir)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            var candidates = new List<string>(4);
            try
            {
                string effectiveDir = !string.IsNullOrEmpty(modDir) ? modDir : ZedIndustryPlugin.ModDirectory;
                if (!string.IsNullOrEmpty(effectiveDir))
                    candidates.Add(Path.Combine(effectiveDir, "assets", "sfx", fileName));
            }
            catch { }

            try
            {
                string asmDir = Path.GetDirectoryName(typeof(ZedIndustryPlugin).Assembly.Location);
                if (!string.IsNullOrEmpty(asmDir))
                    candidates.Add(Path.Combine(asmDir, "assets", "sfx", fileName));
            }
            catch { }

            try
            {
                if (!string.IsNullOrEmpty(Paths.GameRootPath))
                    candidates.Add(Path.Combine(Paths.GameRootPath, "Mods", "ZedIndustry", "assets", "sfx", fileName));
            }
            catch { }

            for (int i = 0; i < candidates.Count; i++)
            {
                string p = candidates[i];
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            return null;
        }

        private static AudioClip TryLoadChainsawWav(string fileName, string modDir)
        {
            try
            {
                string fullPath = ResolveWavPath(fileName, modDir);
                if (string.IsNullOrEmpty(fullPath))
                {
                    ZedIndustryPlugin.LogWarn($"未找到链锯音效母带: {fileName}");
                    return null;
                }

                AudioClip clip = null;
                bool viaRegistry = false;
                try
                {
                    string err;
                    clip = ModAudioRegistry.LoadClipFromFile(fullPath, 1.0f, 1.0f, true, out err);
                    if (clip != null && clip.samples > 0 && clip.length > 0.05f)
                    {
                        viaRegistry = true;
                    }
                    else
                    {
                        clip = null;
                        if (!string.IsNullOrEmpty(err))
                            ZedIndustryPlugin.LogWarn($"ModAudioRegistry 解码 {fileName} 未成功({err})，启用手动 WAV 解析兜底");
                    }
                }
                catch
                {
                    clip = null;
                }

                if (clip == null)
                {
                    try { clip = ParseRiffWavManual(fullPath, Path.GetFileNameWithoutExtension(fileName)); }
                    catch { clip = null; }
                }

                if (clip != null && clip.samples > 0 && clip.length > 0.05f)
                {
                    if (!viaRegistry)
                    {
                        try { clip.hideFlags = HideFlags.HideAndDontSave; } catch { }
                    }
                    if (!PinnedClips.Contains(clip))
                        PinnedClips.Add(clip);
                    return clip;
                }

                ZedIndustryPlugin.LogWarn($"解码链锯音效母带失败: {fullPath}");
                return null;
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn($"加载链锯音效 {fileName} 异常: {ex.Message}");
                return null;
            }
        }

        private static AudioClip ParseRiffWavManual(string fullPath, string clipName)
        {
            byte[] bytes = File.ReadAllBytes(fullPath);
            if (bytes.Length < 44) return null;
            if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" ||
                Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            {
                return null;
            }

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
                int totalSamples = dataSize / 2;
                samples = new float[totalSamples];
                for (int i = 0; i < totalSamples; i++)
                {
                    short s = BitConverter.ToInt16(bytes, dataOffset + i * 2);
                    samples[i] = s / 32768f;
                }
            }
            else if (audioFmt == 1 && bitsPerSample == 24)
            {
                int totalSamples = dataSize / 3;
                samples = new float[totalSamples];
                for (int i = 0; i < totalSamples; i++)
                {
                    int b0 = bytes[dataOffset + i * 3];
                    int b1 = bytes[dataOffset + i * 3 + 1];
                    int b2 = bytes[dataOffset + i * 3 + 2];
                    int v = b0 | (b1 << 8) | (b2 << 16);
                    if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                    samples[i] = v / 8388608f;
                }
            }
            else if (audioFmt == 3 && bitsPerSample == 32)
            {
                int totalSamples = dataSize / 4;
                samples = new float[totalSamples];
                for (int i = 0; i < totalSamples; i++)
                    samples[i] = BitConverter.ToSingle(bytes, dataOffset + i * 4);
            }
            else
            {
                return null;
            }

            int frames = samples.Length / channels;
            if (frames <= 0) return null;
            var clip = AudioClip.Create(clipName, frames, channels, sampleRate, false);
            clip.SetData((Il2CppStructArray<float>)samples, 0);
            return clip;
        }

        private static bool IsChannelAlive(AudioSource src)
        {
            try
            {
                return src != null && src.gameObject != null && src.gameObject.activeInHierarchy && src.enabled;
            }
            catch
            {
                return false;
            }
        }

        private static AudioSource CreateChannel(HumanCharacterController player, string channelName, AudioClip initialClip, bool loop, int priority)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime)
                return null;

            GameObject chGo = null;
            try
            {
                var ac = AudioController.instance;
                chGo = new GameObject("ZedIndustry_SawAudio_" + channelName);
                chGo.hideFlags = HideFlags.None;
                if (ac != null) chGo.transform.SetParent(ac.transform, false);
                else if (player != null) chGo.transform.SetParent(player.transform, false);
                chGo.transform.localPosition = Vector3.zero;
                chGo.SetActive(true);

                var src = chGo.AddComponent<AudioSource>();
                if (ac != null && ac.audioSource != null && ac.audioSource.outputAudioMixerGroup != null)
                {
                    src.outputAudioMixerGroup = ac.audioSource.outputAudioMixerGroup;
                }

                // Strictly write-only on stripped properties; never read get_loop/get_spread/get_reverbZoneMix/get_time.
                src.enabled = true;
                src.mute = false;
                src.playOnAwake = false;
                src.loop = loop;
                src.spatialBlend = 0f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 500f;
                src.maxDistance = 5000f;
                src.dopplerLevel = 0f;
                src.spread = 0f;
                src.reverbZoneMix = 0f;
                src.priority = priority;
                src.volume = loop ? 0f : 1f;
                src.pitch = 1f;
                if (loop && initialClip != null)
                {
                    src.clip = initialClip;
                    src.Play();
                }
                return src;
            }
            catch (Exception ex)
            {
                if (chGo != null)
                {
                    try { UnityEngine.Object.Destroy(chGo); } catch { }
                }
                HandleChannelFailure("Create_" + channelName, ex);
                return null;
            }
        }

        private static void SafeDisposeChannel(AudioSource s)
        {
            if (s == null) return;
            try { if (s.isPlaying) s.Stop(); } catch { }
            try
            {
                var ac = AudioController.instance;
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                var go = s.gameObject;
                if (go != null &&
                    (ac == null || go != ac.gameObject) &&
                    (player == null || go != player.gameObject))
                {
                    UnityEngine.Object.Destroy(go);
                }
                else
                {
                    UnityEngine.Object.Destroy(s);
                }
            }
            catch { }
        }

        private static void HandleChannelFailure(string stage, Exception ex)
        {
            _initFailCount++;
            _retryAfterUnscaledTime = Time.unscaledTime + 15f;
            if (ex is NotSupportedException || _initFailCount >= 3)
            {
                _audioPermanentlyDisabled = true;
                StopImmediate();
                ZedIndustryPlugin.LogWarn($"链锯声道驱动异常 ({stage})，已静默保护帧率: {ex?.GetType().Name}: {ex?.Message}");
            }
            else if (_initFailCount == 1)
            {
                StopAllChannelsOnly();
                ZedIndustryPlugin.LogWarn($"创建链锯声道 {stage} 瞬态异常，15s 后重试: {ex?.GetType().Name}: {ex?.Message}");
            }
        }

        private static void EnsureChannels(HumanCharacterController player)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime)
                return;

            EnsureInitialized(ZedIndustryPlugin.ModDirectory);

            if (!IsChannelAlive(_srcOneShot))
            {
                SafeDisposeChannel(_srcOneShot);
                _srcOneShot = CreateChannel(player, "OneShot", null, false, 24);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcIdle))
            {
                SafeDisposeChannel(_srcIdle);
                _srcIdle = CreateChannel(player, "IdleLoop", ClipIdleLoop, true, 32);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcRev))
            {
                SafeDisposeChannel(_srcRev);
                _srcRev = CreateChannel(player, "RevLoop", ClipRevLoop, true, 20);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcCut))
            {
                SafeDisposeChannel(_srcCut);
                _srcCut = CreateChannel(player, "CutLoop", ClipCutWoodLoop, true, 16);
            }
        }

        private static float GetEffectiveSfxVolume()
        {
            float gcVol = 1f;
            bool hasGcVol = false;
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    gcVol = Mathf.Clamp01(gc.soundVolume);
                    hasGcVol = true;
                }
            }
            catch { }

            float catVol = 1f;
            bool hasCatVol = false;
            try
            {
                catVol = Mathf.Clamp01(AudioController.CategoryVolume(AudioCategory.Sfx));
                hasCatVol = true;
            }
            catch { }

            if (hasCatVol)
            {
                if (catVol <= 0.001f) return 0f;
                return hasGcVol ? Mathf.Clamp01(catVol * Mathf.Lerp(0.65f, 1.0f, gcVol)) : catVol;
            }
            return hasGcVol ? gcVol : 1f;
        }

        internal static void NotifyStartRev(HumanCharacterController player)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            float now = Time.unscaledTime;
            if (now < _nextStartRevAt) return;
            _nextStartRevAt = now + 0.35f;

            try
            {
                EnsureChannels(player);
                if (ClipStart == null || _srcOneShot == null) return;
                float sfx = GetEffectiveSfxVolume();
                if (sfx <= 0.001f) return;

                if (_srcOneShot.mute) _srcOneShot.mute = false;
                if (_srcOneShot.spatialBlend > 0.001f) _srcOneShot.spatialBlend = 0f;
                _srcOneShot.volume = 1f;
                _srcOneShot.pitch = UnityEngine.Random.Range(0.96f, 1.05f);
                _srcOneShot.PlayOneShot(ClipStart, Mathf.Clamp01(0.84f * sfx));
            }
            catch (Exception ex)
            {
                HandleChannelFailure("NotifyStartRev", ex);
            }
        }

        internal static void NotifyCutContact(bool hitFlesh, bool hitWood)
        {
            float until = Time.unscaledTime + 0.22f;
            if (hitFlesh && until > _fleshContactUntil) _fleshContactUntil = until;
            if (hitWood && until > _woodContactUntil) _woodContactUntil = until;
        }

        internal static void UpdateAudio(HumanCharacterController player, bool holdingChainsaw, bool sawing, bool pausedOrBlocked)
        {
            if (_audioPermanentlyDisabled) return;

            if (!holdingChainsaw || pausedOrBlocked)
            {
                StopAllChannelsOnly();
                return;
            }

            float sfx = GetEffectiveSfxVolume();
            if (sfx <= 0.001f)
            {
                StopAllChannelsOnly();
                return;
            }

            if (Time.unscaledTime < _retryAfterUnscaledTime) return;

            EnsureChannels(player);
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.08f);
            float now = Time.unscaledTime;
            bool inFlesh = sawing && now <= _fleshContactUntil && ClipCutFleshLoop != null;
            bool inWood = sawing && !inFlesh && now <= _woodContactUntil && ClipCutWoodLoop != null;
            bool inAnyCut = inFlesh || inWood;

            // Idle purr only when holding chainsaw without squeezing throttle
            float targetIdleVol = sawing ? 0f : 0.16f;
            float idleRate = targetIdleVol > _idleVolSmoothed ? 4.5f : 8.5f;
            _idleVolSmoothed = Mathf.MoveTowards(_idleVolSmoothed, targetIdleVol, dt * idleRate);

            // High-RPM rev roars loud in open air, drops slightly in pitch & mixes cleanly under heavy bite load
            float targetRevVol = sawing ? (inAnyCut ? 0.54f : 0.74f) : 0f;
            float targetRevPitch = sawing ? (inAnyCut ? 0.90f : 1.02f) : 0.96f;
            float revRate = targetRevVol > _revVolSmoothed ? 10.0f : 7.5f;
            _revVolSmoothed = Mathf.MoveTowards(_revVolSmoothed, targetRevVol, dt * revRate);
            _revPitchSmoothed = Mathf.MoveTowards(_revPitchSmoothed, targetRevPitch, dt * 6.0f);

            // Biting timber or shredding flesh layer (retain previous clip during fade-out tail to avoid abrupt swap)
            AudioClip desiredCutClip = inFlesh ? ClipCutFleshLoop : (inWood ? ClipCutWoodLoop : (_lastCutClip ?? ClipCutWoodLoop));
            if (inFlesh || inWood) _lastCutClip = desiredCutClip;
            float targetCutVol = inFlesh ? 0.92f : (inWood ? 0.86f : 0f);
            float targetCutPitch = inFlesh ? 1.02f : 1.00f;
            float cutRate = targetCutVol > _cutVolSmoothed ? 14.0f : 7.0f;
            _cutVolSmoothed = Mathf.MoveTowards(_cutVolSmoothed, targetCutVol, dt * cutRate);
            _cutPitchSmoothed = Mathf.MoveTowards(_cutPitchSmoothed, targetCutPitch, dt * 7.0f);

            if (!DriveLoopChannel(_srcIdle, ClipIdleLoop, ref _idleVolSmoothed, 0.98f, sfx, out Exception errIdle))
            {
                HandleChannelFailure("DriveIdle", errIdle);
                return;
            }
            if (!DriveLoopChannel(_srcRev, ClipRevLoop, ref _revVolSmoothed, _revPitchSmoothed, sfx, out Exception errRev))
            {
                HandleChannelFailure("DriveRev", errRev);
                return;
            }
            if (!DriveLoopChannel(_srcCut, desiredCutClip, ref _cutVolSmoothed, _cutPitchSmoothed, sfx, out Exception errCut))
            {
                HandleChannelFailure("DriveCut", errCut);
            }
        }

        private static bool DriveLoopChannel(
            AudioSource src,
            AudioClip clip,
            ref float smoothedVol,
            float pitch,
            float sfxScale,
            out Exception failure)
        {
            failure = null;
            if (src == null) return true;

            try
            {
                if (clip == null || smoothedVol <= 0.002f)
                {
                    if (clip == null) smoothedVol = 0f;
                    src.volume = 0f;
                    if (smoothedVol <= 0.002f && src.isPlaying) src.Stop();
                    return true;
                }

                if (src.mute) src.mute = false;
                if (src.spatialBlend > 0.001f) src.spatialBlend = 0f;
                src.volume = Mathf.Clamp01(smoothedVol * sfxScale);
                src.pitch = Mathf.Clamp(pitch, 0.72f, 1.32f);

                if (src.clip != clip)
                {
                    if (src.isPlaying) src.Stop();
                    src.loop = true;
                    src.clip = clip;
                    src.Play();
                }
                else
                {
                    try { src.UnPause(); } catch { }
                    if (!src.isPlaying)
                    {
                        src.loop = true;
                        src.Play();
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                smoothedVol = 0f;
                try { src.volume = 0f; } catch { }
                failure = ex;
                return false;
            }
        }

        private static void StopAllChannelsOnly()
        {
            _idleVolSmoothed = 0f;
            _revVolSmoothed = 0f;
            _cutVolSmoothed = 0f;
            _revPitchSmoothed = 1f;
            _cutPitchSmoothed = 1f;
            _woodContactUntil = 0f;
            _fleshContactUntil = 0f;
            _lastCutClip = null;

            AudioSource[] all = { _srcIdle, _srcRev, _srcCut, _srcOneShot };
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                if (s == null) continue;
                try
                {
                    s.volume = 0f;
                    if (s.isPlaying) s.Stop();
                }
                catch { }
            }
        }

        internal static void StopImmediate()
        {
            StopAllChannelsOnly();
        }

        internal static void ResetSession()
        {
            StopAllChannelsOnly();
            SafeDisposeChannel(_srcOneShot);
            SafeDisposeChannel(_srcIdle);
            SafeDisposeChannel(_srcRev);
            SafeDisposeChannel(_srcCut);
            _srcOneShot = null;
            _srcIdle = null;
            _srcRev = null;
            _srcCut = null;
            _nextStartRevAt = 0f;
            _retryAfterUnscaledTime = 0f;
            _initFailCount = 0;
            _audioPermanentlyDisabled = false;
            _lastCutClip = null;
        }
    }
}
