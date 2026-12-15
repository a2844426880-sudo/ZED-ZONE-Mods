using System;
using UnityEngine;

namespace ZedTitanMech
{
    /// <summary>
    /// 泰坦重型高频热能链锯战刃 · 4声道多轨 AI 音频引擎：
    /// 复用 Omni 1.2 Flash 原生拟音母带（点火启动 / 怠速待命 / 高转轰鸣 / 锯切木石与血肉负荷叠层），
    /// 并以低沉重工业音调（~0.84x）呈现机甲巨型热锯厚重质感。
    /// 严格遵守 IL2CPP 音频属性只写不读铁律。
    /// </summary>
    internal static class TitanChainsawAudio
    {
        private static bool _audioPermanentlyDisabled;
        private static float _retryAfterUnscaledTime;
        private static int _initFailCount;

        private static AudioSource _srcOneShot;
        private static AudioSource _srcIdle;
        private static AudioSource _srcRev;
        private static AudioSource _srcCut;
        private static AudioClip _lastCutClip;

        private static float _idleVolSmoothed;
        private static float _revVolSmoothed;
        private static float _cutVolSmoothed;
        private static float _revPitchSmoothed = 0.88f;
        private static float _cutPitchSmoothed = 0.86f;

        private static float _nextStartRevAt;
        private static float _woodContactUntil;
        private static float _fleshContactUntil;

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

        private static AudioSource CreateChannel(Transform anchor, string channelName, AudioClip initialClip, bool loop, int priority)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime)
                return null;

            GameObject chGo = null;
            try
            {
                var ac = AudioController.instance;
                chGo = new GameObject("ZedTitan_SawAudio_" + channelName);
                chGo.hideFlags = HideFlags.None;
                if (ac != null) chGo.transform.SetParent(ac.transform, false);
                else if (anchor != null) chGo.transform.SetParent(anchor, false);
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
                src.pitch = 0.86f;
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
                var go = s.gameObject;
                if (go != null && (ac == null || go != ac.gameObject))
                    UnityEngine.Object.Destroy(go);
                else
                    UnityEngine.Object.Destroy(s);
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
                ZedTitanMechPlugin.LogSource?.LogWarning($"[ZedTitanMech] 链锯声道驱动异常 ({stage})，已静默保护帧率: {ex?.GetType().Name}: {ex?.Message}");
            }
            else if (_initFailCount == 1)
            {
                StopAllChannelsOnly();
                ZedTitanMechPlugin.LogSource?.LogWarning($"[ZedTitanMech] 创建链锯声道 {stage} 瞬态异常，15s 后重试: {ex?.GetType().Name}: {ex?.Message}");
            }
        }

        private static void EnsureChannels(Transform anchor)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime)
                return;

            TitanAudioSynth.EnsureInitialized();

            if (!IsChannelAlive(_srcOneShot))
            {
                SafeDisposeChannel(_srcOneShot);
                _srcOneShot = CreateChannel(anchor, "OneShot", null, false, 24);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcIdle))
            {
                SafeDisposeChannel(_srcIdle);
                _srcIdle = CreateChannel(anchor, "IdleLoop", TitanAudioSynth.ClipChainsawIdleLoop, true, 32);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcRev))
            {
                SafeDisposeChannel(_srcRev);
                _srcRev = CreateChannel(anchor, "RevLoop", TitanAudioSynth.ClipChainsawRevLoop, true, 20);
                if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            }
            if (!IsChannelAlive(_srcCut))
            {
                SafeDisposeChannel(_srcCut);
                _srcCut = CreateChannel(anchor, "CutLoop", TitanAudioSynth.ClipChainsawCutWoodLoop, true, 16);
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

            float masterSfx;
            if (hasCatVol)
            {
                if (catVol <= 0.001f) return 0f;
                masterSfx = hasGcVol ? Mathf.Clamp01(catVol * Mathf.Lerp(0.65f, 1.0f, gcVol)) : catVol;
            }
            else
            {
                masterSfx = hasGcVol ? gcVol : 1f;
            }
            int wpnPct = ZedTitanMechPlugin.CfgVolWeaponPct != null ? Mathf.Clamp(ZedTitanMechPlugin.CfgVolWeaponPct.Value, 0, 100) : 75;
            return Mathf.Clamp01(masterSfx * (wpnPct * 0.01f));
        }

        internal static void NotifyStartRev(Transform anchor)
        {
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;
            float now = Time.unscaledTime;
            if (now < _nextStartRevAt) return;
            _nextStartRevAt = now + 0.35f;

            try
            {
                EnsureChannels(anchor);
                var clipStart = TitanAudioSynth.ClipChainsawStart;
                if (clipStart == null || _srcOneShot == null) return;
                float sfx = GetEffectiveSfxVolume();
                if (sfx <= 0.001f) return;

                if (_srcOneShot.mute) _srcOneShot.mute = false;
                if (_srcOneShot.spatialBlend > 0.001f) _srcOneShot.spatialBlend = 0f;
                _srcOneShot.volume = 1f;
                _srcOneShot.pitch = UnityEngine.Random.Range(0.84f, 0.90f);
                _srcOneShot.PlayOneShot(clipStart, Mathf.Clamp01(0.86f * sfx));
            }
            catch (Exception ex)
            {
                HandleChannelFailure("NotifyStartRev", ex);
            }
        }

        internal static void NotifyCutContact(bool hitFlesh, bool hitWood)
        {
            float until = Time.unscaledTime + 0.24f;
            if (hitFlesh && until > _fleshContactUntil) _fleshContactUntil = until;
            if (hitWood && until > _woodContactUntil) _woodContactUntil = until;
        }

        internal static void UpdateAudio(Transform anchor, bool mechHasBladeEquipped, bool sawing, bool pausedOrBlocked)
        {
            if (_audioPermanentlyDisabled) return;

            if (!mechHasBladeEquipped || pausedOrBlocked)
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

            EnsureChannels(anchor);
            if (_audioPermanentlyDisabled || Time.unscaledTime < _retryAfterUnscaledTime) return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.08f);
            float now = Time.unscaledTime;
            var clipCutFlesh = TitanAudioSynth.ClipChainsawCutFleshLoop;
            var clipCutWood = TitanAudioSynth.ClipChainsawCutWoodLoop;
            var clipIdle = TitanAudioSynth.ClipChainsawIdleLoop;
            var clipRev = TitanAudioSynth.ClipChainsawRevLoop;

            bool inFlesh = sawing && now <= _fleshContactUntil && clipCutFlesh != null;
            bool inWood = sawing && !inFlesh && now <= _woodContactUntil && clipCutWood != null;
            bool inAnyCut = inFlesh || inWood;

            // Gentle thermal-blade idle rumble when holding trigger off
            float targetIdleVol = sawing ? 0f : 0.14f;
            float idleRate = targetIdleVol > _idleVolSmoothed ? 4.5f : 8.5f;
            _idleVolSmoothed = Mathf.MoveTowards(_idleVolSmoothed, targetIdleVol, dt * idleRate);

            // Heavy Titan high-RPM roar under open air vs heavy tooth bite load
            float targetRevVol = sawing ? (inAnyCut ? 0.56f : 0.78f) : 0f;
            float targetRevPitch = sawing ? (inAnyCut ? 0.78f : 0.88f) : 0.84f;
            float revRate = targetRevVol > _revVolSmoothed ? 10.0f : 7.5f;
            _revVolSmoothed = Mathf.MoveTowards(_revVolSmoothed, targetRevVol, dt * revRate);
            _revPitchSmoothed = Mathf.MoveTowards(_revPitchSmoothed, targetRevPitch, dt * 6.0f);

            AudioClip desiredCutClip = inFlesh ? clipCutFlesh : (inWood ? clipCutWood : (_lastCutClip ?? clipCutWood));
            if (inFlesh || inWood) _lastCutClip = desiredCutClip;
            float targetCutVol = inFlesh ? 0.94f : (inWood ? 0.88f : 0f);
            float targetCutPitch = inFlesh ? 0.86f : 0.84f;
            float cutRate = targetCutVol > _cutVolSmoothed ? 14.0f : 7.0f;
            _cutVolSmoothed = Mathf.MoveTowards(_cutVolSmoothed, targetCutVol, dt * cutRate);
            _cutPitchSmoothed = Mathf.MoveTowards(_cutPitchSmoothed, targetCutPitch, dt * 7.0f);

            if (!DriveLoopChannel(_srcIdle, clipIdle, ref _idleVolSmoothed, 0.85f, sfx, out Exception errIdle))
            {
                HandleChannelFailure("DriveIdle", errIdle);
                return;
            }
            if (!DriveLoopChannel(_srcRev, clipRev, ref _revVolSmoothed, _revPitchSmoothed, sfx, out Exception errRev))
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
                src.pitch = Mathf.Clamp(pitch, 0.65f, 1.32f);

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
            _revPitchSmoothed = 0.88f;
            _cutPitchSmoothed = 0.86f;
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
