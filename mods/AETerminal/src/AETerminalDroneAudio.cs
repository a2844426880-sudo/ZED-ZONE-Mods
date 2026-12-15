using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace AETerminal
{
    internal static class AETerminalDroneAudio
    {
        private static readonly List<UnityEngine.Object> PinnedClips = new List<UnityEngine.Object>(8);
        private static bool _initialized;

        internal static AudioClip ClipWaspLoop { get; private set; }
        internal static AudioClip ClipMuleLoop { get; private set; }
        internal static AudioClip ClipSkycraneLoop { get; private set; }
        internal static AudioClip ClipGunshipLoop { get; private set; }

        internal static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                int loadedCount = 0;

                ClipWaspLoop = TryLoadDroneWav("sfx_drone_wasp_loop.wav");
                if (ClipWaspLoop != null) loadedCount++;

                ClipMuleLoop = TryLoadDroneWav("sfx_drone_mule_loop.wav");
                if (ClipMuleLoop != null) loadedCount++;

                ClipSkycraneLoop = TryLoadDroneWav("sfx_drone_skycrane_loop.wav");
                if (ClipSkycraneLoop != null) loadedCount++;

                ClipGunshipLoop = TryLoadDroneWav("sfx_drone_gunship_loop.wav");
                if (ClipGunshipLoop != null) loadedCount++;

                AETerminalPlugin.LogSource?.LogInfo(
                    $"[SmartTerminal] 已加载 {loadedCount}/4 组 Omni 1.2 Flash AI 无人机运行音效母带 " +
                    $"(wasp={(ClipWaspLoop != null ? ClipWaspLoop.length : 0f):F2}s, " +
                    $"mule={(ClipMuleLoop != null ? ClipMuleLoop.length : 0f):F2}s, " +
                    $"skycrane={(ClipSkycraneLoop != null ? ClipSkycraneLoop.length : 0f):F2}s, " +
                    $"gunship={(ClipGunshipLoop != null ? ClipGunshipLoop.length : 0f):F2}s)");
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 无人机音效初始化异常: " + ex.Message);
            }
        }

        private static string ResolveWavPath(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            var candidates = new List<string>(4);
            try
            {
                string asmDir = Path.GetDirectoryName(typeof(AETerminalPlugin).Assembly.Location);
                if (!string.IsNullOrEmpty(asmDir))
                    candidates.Add(Path.Combine(asmDir, "assets", "sfx", fileName));
            }
            catch { }

            try
            {
                if (!string.IsNullOrEmpty(Paths.GameRootPath))
                {
                    candidates.Add(Path.Combine(Paths.GameRootPath, "Mods", "AETerminal", "assets", "sfx", fileName));
                    candidates.Add(Path.GetFullPath(Path.Combine(
                        Paths.GameRootPath, "..", "..", "workshop", "content", "1211600", "3837536724", "AETerminal", "assets", "sfx", fileName)));
                }
            }
            catch { }

            for (int i = 0; i < candidates.Count; i++)
            {
                string p = candidates[i];
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            return null;
        }

        private static AudioClip TryLoadDroneWav(string fileName)
        {
            try
            {
                string fullPath = ResolveWavPath(fileName);
                if (string.IsNullOrEmpty(fullPath))
                {
                    AETerminalPlugin.LogSource?.LogWarning($"[SmartTerminal] 未找到无人机音效母带: {fileName}");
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
                            AETerminalPlugin.LogSource?.LogWarning($"[SmartTerminal] ModAudioRegistry 解码 {fileName} 未成功({err})，尝试手动 WAV 解析");
                    }
                }
                catch
                {
                    clip = null;
                }

                if (clip == null)
                {
                    try
                    {
                        clip = ParseRiffWavManual(fullPath, Path.GetFileNameWithoutExtension(fileName));
                    }
                    catch
                    {
                        clip = null;
                    }
                }

                if (clip != null && clip.samples > 0 && clip.length > 0.05f)
                {
                    if (!viaRegistry)
                        clip.hideFlags = HideFlags.HideAndDontSave;
                    if (!PinnedClips.Contains(clip))
                        PinnedClips.Add(clip);
                    return clip;
                }

                AETerminalPlugin.LogSource?.LogWarning($"[SmartTerminal] 解码无人机音效母带失败: {fullPath}");
                return null;
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning($"[SmartTerminal] 加载无人机音效 {fileName} 异常: {ex.Message}");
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
                {
                    samples[i] = BitConverter.ToSingle(bytes, dataOffset + i * 4);
                }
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
    }

    public partial class AETerminalManager
    {
        private GameObject _droneAudioRigGo = null;
        private AudioSource _waspLoopSource = null;
        private AudioSource _muleLoopSource = null;
        private AudioSource _padStandbyLoopSource = null;
        private AudioSource _heavyMissionLoopSource = null;

        private float _waspVolSmoothed = 0f;
        private float _muleVolSmoothed = 0f;
        private float _padVolSmoothed = 0f;
        private float _heavyVolSmoothed = 0f;
        private bool _loggedBaseDroneAudioOnce = false;
        private float _worldAudioDiagElapsed = 0f;
        private bool _loggedWorldAudioSnapshotOnce = false;
        private int _droneAudioInitFailCount = 0;
        private float _droneAudioRetryAfterUnscaledTime = 0f;
        private bool _droneAudioPermanentlyDisabled = false;

        private int _droneVolWaspPct = 60;
        private int _droneVolMulePct = 65;
        private int _droneVolSkycranePct = 75;
        private int _droneVolGunshipPct = 75;
        private readonly int[] _droneVolPrevNonZeroPct = new int[] { 60, 65, 75, 75 };
        private bool _enableDrone3DMode = true;
        private bool _droneAudioPopupOpen = false;
        public bool IsDroneAudioPopupOpen { [HideFromIl2Cpp] get { return _droneAudioPopupOpen; } }
        private Rect _droneAudioPopupRect = new Rect(0, 0, 428f, 432f);
        private int _droneAudioPopupOpenedFrame = -10;
        private int _droneVolDraggingIdx = -1;
        private bool _droneVolDirtyNeedSave = false;
        private Rect _toolbarDroneAudioBtnRect = new Rect(0, 0, 0, 0);

        [HideFromIl2Cpp]
        private int GetDroneVolPct(int idx)
        {
            switch (idx)
            {
                case 0: return _droneVolWaspPct;
                case 1: return _droneVolMulePct;
                case 2: return _droneVolSkycranePct;
                case 3: return _droneVolGunshipPct;
                default: return 100;
            }
        }

        [HideFromIl2Cpp]
        private void SetDroneVolPct(int idx, int val, bool saveNow)
        {
            int clamped = Mathf.Clamp(val, 0, 100);
            if (idx < 0 || idx > 3) return;
            if (clamped > 0) _droneVolPrevNonZeroPct[idx] = clamped;
            switch (idx)
            {
                case 0: _droneVolWaspPct = clamped; break;
                case 1: _droneVolMulePct = clamped; break;
                case 2: _droneVolSkycranePct = clamped; break;
                case 3: _droneVolGunshipPct = clamped; break;
            }
            if (saveNow)
            {
                _droneVolDirtyNeedSave = false;
                SaveNetworkConfig();
            }
            else
            {
                _droneVolDirtyNeedSave = true;
            }
        }

        [HideFromIl2Cpp]
        private static bool IsDroneChannelAlive(AudioSource src)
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

        [HideFromIl2Cpp]
        private AudioSource CreateDroneLoopChannel(string channelName, AudioClip initialClip, int priority)
        {
            if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime)
                return null;

            GameObject chGo = null;
            try
            {
                var ac = AudioController.instance;
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;

                chGo = new GameObject("AE_DroneAudio_" + channelName);
                chGo.hideFlags = HideFlags.None;
                if (ac != null)
                {
                    chGo.transform.SetParent(ac.transform, false);
                }
                else if (player != null)
                {
                    chGo.transform.SetParent(player.transform, false);
                }
                chGo.transform.position = Vector3.zero;
                chGo.SetActive(true);

                var src = chGo.AddComponent<AudioSource>();
                if (ac != null && ac.audioSource != null && ac.audioSource.outputAudioMixerGroup != null)
                {
                    src.outputAudioMixerGroup = ac.audioSource.outputAudioMixerGroup;
                }

                // Only touch AudioSource members verified present in GameAssembly.dll
                // (Unity 2023.1 IL2CPP strips spatialize/bypass*/ignoreListener*/panStereo/get_loop/get_isVirtual/get_time).
                src.enabled = true;
                src.mute = false;
                src.playOnAwake = false;
                src.loop = true;
                src.spatialBlend = 0f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 500f;
                src.maxDistance = 5000f;
                src.dopplerLevel = 0f;
                src.spread = 0f;
                src.reverbZoneMix = 0f;
                src.priority = priority;
                src.volume = 0f;
                src.pitch = 1f;
                if (initialClip != null)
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
                _droneAudioInitFailCount++;
                _droneAudioRetryAfterUnscaledTime = Time.unscaledTime + 15f;
                if (_droneAudioInitFailCount >= 3)
                {
                    _droneAudioPermanentlyDisabled = true;
                    try
                    {
                        AETerminalPlugin.LogSource?.LogWarning(
                            $"[SmartTerminal] 无人机声道初始化连续失败 {_droneAudioInitFailCount} 次，已自动降级静音以保护帧率 ({channelName}): {ex.GetType().Name}: {ex.Message}");
                    }
                    catch { }
                }
                else if (_droneAudioInitFailCount == 1)
                {
                    try
                    {
                        AETerminalPlugin.LogSource?.LogWarning(
                            $"[SmartTerminal] 创建无人机声道 {channelName} 异常，已清理临时对象并在 15s 后重试: {ex.GetType().Name}: {ex.Message}");
                    }
                    catch { }
                }
                return null;
            }
        }

        [HideFromIl2Cpp]
        private void SafeDisposeStaleChannel(AudioSource s)
        {
            if (s == null) return;
            try
            {
                if (s.isPlaying) s.Stop();
            }
            catch { }
            try
            {
                var ac = AudioController.instance;
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                var go = s.gameObject;
                if (go != null &&
                    go != _droneAudioRigGo &&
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

        [HideFromIl2Cpp]
        private void EnsureDroneAudioRig()
        {
            if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime)
                return;

            AETerminalDroneAudio.EnsureInitialized();
            if (!IsDroneChannelAlive(_waspLoopSource))
            {
                SafeDisposeStaleChannel(_waspLoopSource);
                _waspLoopSource = CreateDroneLoopChannel("Wasp", AETerminalDroneAudio.ClipWaspLoop, 28);
                if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime) return;
            }
            if (!IsDroneChannelAlive(_muleLoopSource))
            {
                SafeDisposeStaleChannel(_muleLoopSource);
                _muleLoopSource = CreateDroneLoopChannel("Mule", AETerminalDroneAudio.ClipMuleLoop, 20);
                if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime) return;
            }
            if (!IsDroneChannelAlive(_padStandbyLoopSource))
            {
                SafeDisposeStaleChannel(_padStandbyLoopSource);
                _padStandbyLoopSource = CreateDroneLoopChannel("PadSkycrane", AETerminalDroneAudio.ClipSkycraneLoop, 22);
                if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime) return;
            }
            if (!IsDroneChannelAlive(_heavyMissionLoopSource))
            {
                SafeDisposeStaleChannel(_heavyMissionLoopSource);
                _heavyMissionLoopSource = CreateDroneLoopChannel("HeavyMission", AETerminalDroneAudio.ClipSkycraneLoop, 14);
            }
        }

        [HideFromIl2Cpp]
        private void DestroyDroneAudioRig()
        {
            SilenceAllDroneAudioImmediate();
            SafeDisposeStaleChannel(_waspLoopSource);
            SafeDisposeStaleChannel(_muleLoopSource);
            SafeDisposeStaleChannel(_padStandbyLoopSource);
            SafeDisposeStaleChannel(_heavyMissionLoopSource);
            if (_droneAudioRigGo != null)
            {
                try { UnityEngine.Object.Destroy(_droneAudioRigGo); } catch { }
                _droneAudioRigGo = null;
            }
            _waspLoopSource = null;
            _muleLoopSource = null;
            _padStandbyLoopSource = null;
            _heavyMissionLoopSource = null;
        }

        [HideFromIl2Cpp]
        private void SilenceAllDroneAudioImmediate()
        {
            _loggedBaseDroneAudioOnce = false;
            _worldAudioDiagElapsed = 0f;
            _loggedWorldAudioSnapshotOnce = false;
            _waspVolSmoothed = 0f;
            _muleVolSmoothed = 0f;
            _padVolSmoothed = 0f;
            _heavyVolSmoothed = 0f;
            AudioSource[] sources = new AudioSource[]
            {
                _waspLoopSource, _muleLoopSource, _padStandbyLoopSource, _heavyMissionLoopSource
            };
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                if (s == null) continue;
                try
                {
                    s.volume = 0f;
                    if (s.isPlaying) s.Stop();
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static bool DriveLoopAudioChannel(
            AudioSource src,
            AudioClip clip,
            ref float smoothedVol,
            float targetVol,
            float targetPitch,
            float targetPan,
            float sfxScale,
            float dt,
            bool paused,
            out Exception failure)
        {
            failure = null;
            if (src == null) return true;

            try
            {
                if (clip == null)
                {
                    smoothedVol = 0f;
                    src.volume = 0f;
                    if (src.isPlaying) src.Stop();
                    return true;
                }

                if (paused)
                {
                    src.volume = 0f;
                    return true;
                }

                float rate = targetVol > smoothedVol ? 5.5f : 3.2f;
                smoothedVol = Mathf.MoveTowards(smoothedVol, Mathf.Clamp01(targetVol), dt * rate);

                if (smoothedVol <= 0.0015f && targetVol <= 0.0001f)
                {
                    smoothedVol = 0f;
                    src.volume = 0f;
                    return true;
                }

                float finalVol = Mathf.Clamp01(smoothedVol * sfxScale);
                float finalPitch = Mathf.MoveTowards(src.pitch, Mathf.Clamp(targetPitch, 0.72f, 1.32f), dt * 1.6f);

                // Avoid stripped AudioSource members (spatialize, get_loop, panStereo).
                // Keep spatialBlend=0 (2D non-panning; distance attenuation handled cleanly by smoothedVol).
                if (src.mute) src.mute = false;
                if (src.spatialBlend > 0.001f) src.spatialBlend = 0f;
                src.volume = finalVol;
                src.pitch = finalPitch;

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

        [HideFromIl2Cpp]
        private void HandleDriveAudioFailure(string stage, Exception ex)
        {
            _droneAudioInitFailCount++;
            _droneAudioRetryAfterUnscaledTime = Time.unscaledTime + 15f;
            if (ex is NotSupportedException || _droneAudioInitFailCount >= 3)
            {
                _droneAudioPermanentlyDisabled = true;
                DestroyDroneAudioRig();
                try
                {
                    AETerminalPlugin.LogSource?.LogWarning(
                        $"[SmartTerminal] 无人机声道驱动异常 ({stage})，已自动降级静音防止掉帧: {ex?.GetType().Name}: {ex?.Message}");
                }
                catch { }
            }
            else if (_droneAudioInitFailCount == 1)
            {
                SilenceAllDroneAudioImmediate();
                try
                {
                    AETerminalPlugin.LogSource?.LogWarning(
                        $"[SmartTerminal] 无人机声道驱动瞬态异常 ({stage})，15s 后重试: {ex?.GetType().Name}: {ex?.Message}");
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static float SmoothRange01(float edge0, float edge1, float x)
        {
            float t = Mathf.InverseLerp(edge0, edge1, x);
            return t * t * (3f - 2f * t);
        }

        [HideFromIl2Cpp]
        private static void SilenceChannelImmediate(AudioSource src, ref float smoothedVol)
        {
            smoothedVol = 0f;
            if (src == null) return;
            try
            {
                src.volume = 0f;
                if (src.isPlaying) src.Stop();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static string DescribeDroneChannel(AudioSource s)
        {
            if (s == null) return "null";
            try
            {
                return $"play={s.isPlaying},vol={s.volume:F2},samples={s.timeSamples},blend={s.spatialBlend:F2}";
            }
            catch
            {
                return "err";
            }
        }

        [HideFromIl2Cpp]
        private void UpdateAllDroneOperatingAudio()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            bool inLiveWorld = (MapController.instance != null && player != null && player.gameObject != null && player.gameObject.activeInHierarchy);
            bool gameReady = (gc != null && GameController.initFinishFlag && inLiveWorld && !player.deadFlag);
            bool gamePaused = !gameReady || (Time.timeScale <= 0.001f);

            if (!gameReady)
            {
                SilenceAllDroneAudioImmediate();
                return;
            }

            if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime)
            {
                return;
            }

            if (_droneVolWaspPct <= 0 && _droneVolMulePct <= 0 && _droneVolSkycranePct <= 0 && _droneVolGunshipPct <= 0)
            {
                SilenceAllDroneAudioImmediate();
                return;
            }

            EnsureDroneAudioRig();
            if (_droneAudioPermanentlyDisabled || Time.unscaledTime < _droneAudioRetryAfterUnscaledTime)
            {
                return;
            }
            Vector2 playerPos = player.transform.position;
            Vector3 listenerAnchorPos = new Vector3(playerPos.x, playerPos.y, 0f);
            if (_waspLoopSource != null) _waspLoopSource.transform.position = listenerAnchorPos;
            if (_muleLoopSource != null) _muleLoopSource.transform.position = listenerAnchorPos;
            if (_padStandbyLoopSource != null) _padStandbyLoopSource.transform.position = listenerAnchorPos;
            if (_heavyMissionLoopSource != null) _heavyMissionLoopSource.transform.position = listenerAnchorPos;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (dt <= 0.0001f) dt = 0.016f;

            float ambientSfxScale = 1f;
            float heavySfxScale = 1f;
            try
            {
                float rawVol = AudioController.CategoryVolume(AudioCategory.Sfx);
                if (rawVol <= 0.001f)
                {
                    ambientSfxScale = 0f;
                    heavySfxScale = 0f;
                }
                else
                {
                    float clampedVol = Mathf.Clamp01(rawVol);
                    ambientSfxScale = Mathf.Lerp(0.45f, 1.0f, clampedVol);
                    heavySfxScale = Mathf.Lerp(0.72f, 1.0f, clampedVol);
                }
            }
            catch
            {
                ambientSfxScale = 1f;
                heavySfxScale = 1f;
            }

            int playerZ = player.characterData != null ? player.characterData.zLevel : 0;
            float screenDiag = 42.0f;
            try
            {
                var cam = Camera.main;
                if (cam != null && cam.orthographic && cam.orthographicSize > 1f)
                {
                    float hh = cam.orthographicSize;
                    float hw = hh * Mathf.Max(1.0f, cam.aspect);
                    screenDiag = Mathf.Max(42.0f, Mathf.Sqrt(hw * hw + hh * hh));
                }
            }
            catch { }

            // 1. 「微蜂」随身自动拾取无人机 (companion_wasp · 隐藏或禁用时瞬时静音)
            bool waspVisible =
                _enablePickupDroneVisual &&
                _autoPickupMode > 0 &&
                !player.drivingVehicle &&
                _pickupDroneRootObj != null &&
                _pickupDroneRootObj.activeInHierarchy &&
                ((_enableDrone3DMode && _pickupDrone3DRig != null) || (_pickupDroneBodySr != null && _pickupDroneBodySr.enabled));
            float userWaspVol = Mathf.Clamp01(_droneVolWaspPct * 0.01f);
            if (gamePaused || !waspVisible || userWaspVol <= 0.001f)
            {
                SilenceChannelImmediate(_waspLoopSource, ref _waspVolSmoothed);
            }
            else
            {
                float waspTargetPan = (_pickupDroneWorldPos.x - playerPos.x) / 6.5f;
                float waspTargetVol;
                float waspTargetPitch;
                if (_activePickupDroneTask != null)
                {
                    if (_pickupDronePhase == 1)
                    {
                        waspTargetVol = 0.38f;
                        waspTargetPitch = 1.12f;
                    }
                    else
                    {
                        waspTargetVol = 0.32f;
                        waspTargetPitch = 1.05f;
                    }
                }
                else
                {
                    waspTargetVol = 0.22f;
                    waspTargetPitch = 0.98f;
                }
                waspTargetVol *= userWaspVol;
                Exception audioErr;
                if (!DriveLoopAudioChannel(
                    _waspLoopSource,
                    AETerminalDroneAudio.ClipWaspLoop,
                    ref _waspVolSmoothed,
                    waspTargetVol,
                    waspTargetPitch,
                    waspTargetPan,
                    ambientSfxScale,
                    dt,
                    false,
                    out audioErr))
                {
                    HandleDriveAudioFailure("Wasp", audioErr);
                    return;
                }
            }

            // 2. 「工蜂」基地仓储物流穿梭无人机 (base_mule · 轻柔低噪驻场 + 隐藏或离场超距瞬时静音)
            bool muleVisible =
                _enableDroneVisual &&
                _droneRootObj != null &&
                _droneRootObj.activeInHierarchy &&
                ((_enableDrone3DMode && _drone3DRig != null) || (_droneBodySr != null && _droneBodySr.enabled));
            float userMuleVol = Mathf.Clamp01(_droneVolMulePct * 0.01f);
            bool muleFoundForDiag = false;
            float muleDistForDiag = -1f;
            if (gamePaused || !muleVisible || userMuleVol <= 0.001f)
            {
                SilenceChannelImmediate(_muleLoopSource, ref _muleVolSmoothed);
            }
            else
            {
                Vector2 mulePos = _dronePosInitialized ? _droneWorldPos : (Vector2)_droneRootObj.transform.position;
                float dist = Vector2.Distance(mulePos, playerPos);
                muleFoundForDiag = true;
                muleDistForDiag = dist;
                float muleMaxRange = 15.0f;
                float atten = dist < muleMaxRange ? (1f - SmoothRange01(2.2f, muleMaxRange, dist)) : 0f;
                float uiDuck = _droneAudioPopupOpen ? 1.0f : ((_windowOpen || _airdropWindowOpen) ? 0.50f : 1.0f);
                float muleTargetPan = (mulePos.x - playerPos.x) / 14.0f;
                float muleTargetVol;
                float muleTargetPitch;
                if (_activeDroneTask != null)
                {
                    bool carrying = (_activeDroneTask.ItemId >= 0);
                    muleTargetVol = (carrying ? 0.35f : 0.28f) * atten * uiDuck;
                    muleTargetPitch = carrying ? 1.06f : 1.02f;
                }
                else
                {
                    muleTargetVol = 0.20f * atten * uiDuck;
                    muleTargetPitch = 0.97f;
                }
                muleTargetVol *= userMuleVol;
                Exception audioErr;
                if (!DriveLoopAudioChannel(
                    _muleLoopSource,
                    AETerminalDroneAudio.ClipMuleLoop,
                    ref _muleVolSmoothed,
                    muleTargetVol,
                    muleTargetPitch,
                    muleTargetPan,
                    ambientSfxScale,
                    dt,
                    false,
                    out audioErr))
                {
                    HandleDriveAudioFailure("Mule", audioErr);
                    return;
                }
            }

            // 3. 停机坪驻停「天鹤」重型空投机：落坪熄火驻停时不发声，仅在丢出信号球升空执行任务时由空中通道发声
            SilenceChannelImmediate(_padStandbyLoopSource, ref _padVolSmoothed);

            // 4. 空中执行空投/返航任务的「天鹤」(heavy_skycrane) / 火力轰炸「雷霆」(heavy_gunship)
            // 超大声场覆盖整个原版最小缩放全屏范围及视距外远近场进离场衰减（确保 Mode 2 退远躲炸弹也能清楚听见）
            bool missionAirborneVisible = (_airdropDroneGo != null && _airdropDroneGo.activeInHierarchy);
            bool missionPreArrival = (_airdropStage == AirdropStage.BeaconWaiting && (_stageDuration - _stageElapsed) <= 1.5f);
            bool missionIsGunship = missionAirborneVisible
                ? _airdropDroneIsGunship
                : (_activeMissionMode == AirdropMode.Tactical);
            float userHeavyVol = Mathf.Clamp01((missionIsGunship ? _droneVolGunshipPct : _droneVolSkycranePct) * 0.01f);
            if (gamePaused || (!missionAirborneVisible && !missionPreArrival) || userHeavyVol <= 0.001f)
            {
                SilenceChannelImmediate(_heavyMissionLoopSource, ref _heavyVolSmoothed);
            }
            else
            {
                float heavyTargetVol = 0f;
                float heavyTargetPitch = 1.0f;
                float heavyTargetPan = 0f;
                AudioClip heavyClip = missionIsGunship
                    ? AETerminalDroneAudio.ClipGunshipLoop
                    : AETerminalDroneAudio.ClipSkycraneLoop;

                float innerFullRadius = Mathf.Max(32.0f, screenDiag * 0.80f);
                float fullScreenRadius = Mathf.Max(64.0f, screenDiag * 1.45f);
                float maxHearRadius = Mathf.Max(120.0f, screenDiag * 2.65f);

                if (missionAirborneVisible)
                {
                    Vector2 hPos = _airdropDroneGo.transform.position;
                    float dist = Vector2.Distance(hPos, playerPos);
                    if (dist < maxHearRadius)
                    {
                        float atten;
                        if (dist <= innerFullRadius)
                            atten = Mathf.Lerp(1.0f, 0.90f, SmoothRange01(4.0f, innerFullRadius, dist));
                        else if (dist <= fullScreenRadius)
                            atten = Mathf.Lerp(0.90f, 0.62f, SmoothRange01(innerFullRadius, fullScreenRadius, dist));
                        else
                            atten = Mathf.Lerp(0.62f, 0.0f, SmoothRange01(fullScreenRadius, maxHearRadius, dist));

                        heavyTargetPan = (hPos.x - playerPos.x) / Mathf.Max(38.0f, screenDiag);

                        if (_airdropStage == AirdropStage.DroneApproaching)
                        {
                            heavyTargetVol = 0.96f * atten;
                            heavyTargetPitch = 1.05f;
                        }
                        else if (_airdropStage == AirdropStage.Mode2Warning || _airdropStage == AirdropStage.Mode2PostThrowWait)
                        {
                            heavyTargetVol = 1.00f * atten;
                            float prog = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                            heavyTargetPitch = Mathf.Lerp(0.98f, 1.04f, prog);
                        }
                        else if (_airdropStage == AirdropStage.Mode1Returning)
                        {
                            float prog = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                            heavyTargetVol = (prog >= 0.45f ? 0.98f : 0.94f) * atten;
                            heavyTargetPitch = prog >= 0.45f ? 1.08f : 1.03f;
                        }
                        else if (_airdropStage == AirdropStage.DroneDeparting || _mode1DroneDeparting)
                        {
                            heavyTargetVol = 0.94f * atten;
                            heavyTargetPitch = 1.08f;
                        }
                        else
                        {
                            heavyTargetVol = 0.94f * atten;
                            heavyTargetPitch = 1.00f;
                        }
                    }
                }
                else
                {
                    float preT = Mathf.Clamp01(1.0f - Mathf.Max(0f, _stageDuration - _stageElapsed) / 1.5f);
                    Vector2 dirFromBase = (_boundTerminalPos - _beaconLandPos);
                    if (dirFromBase.sqrMagnitude < 4f) dirFromBase = new Vector2(-1f, 0.65f);
                    else dirFromBase.Normalize();
                    Vector2 prePos = Vector2.Lerp(_beaconLandPos + dirFromBase * 52f, _beaconLandPos + dirFromBase * 28f, preT);
                    float dist = Vector2.Distance(prePos, playerPos);
                    if (dist < maxHearRadius)
                    {
                        float atten = 1.0f - SmoothRange01(innerFullRadius, maxHearRadius, dist);
                        heavyTargetPan = (prePos.x - playerPos.x) / Mathf.Max(38.0f, screenDiag);
                        heavyTargetVol = Mathf.Lerp(0.12f, 0.52f, preT) * atten;
                        heavyTargetPitch = 1.04f;
                    }
                }
                heavyTargetVol *= userHeavyVol;
                Exception audioErr;
                if (!DriveLoopAudioChannel(
                    _heavyMissionLoopSource,
                    heavyClip,
                    ref _heavyVolSmoothed,
                    heavyTargetVol,
                    heavyTargetPitch,
                    heavyTargetPan,
                    heavySfxScale,
                    dt,
                    false,
                    out audioErr))
                {
                    HandleDriveAudioFailure("Heavy", audioErr);
                    return;
                }
            }

            if (!gamePaused)
            {
                _worldAudioDiagElapsed += dt;

                if (!_loggedBaseDroneAudioOnce)
                {
                    bool muleAudible = _muleLoopSource != null && _muleLoopSource.isPlaying && _muleLoopSource.volume >= 0.03f && _muleLoopSource.timeSamples > 2048;
                    if (muleAudible)
                    {
                        _loggedBaseDroneAudioOnce = true;
                        try
                        {
                            AETerminalPlugin.LogSource?.LogInfo(
                                $"[SmartTerminal] 基地无人机声道已出声: ambientScale={ambientSfxScale:F2}, " +
                                $"mule({DescribeDroneChannel(_muleLoopSource)})");
                        }
                        catch { }
                    }
                }

                if (!_loggedWorldAudioSnapshotOnce && _worldAudioDiagElapsed >= 4.0f)
                {
                    _loggedWorldAudioSnapshotOnce = true;
                    try
                    {
                        AETerminalPlugin.LogSource?.LogInfo(
                            $"[SmartTerminal] 无人机声道 4s 状态快照: playerPos=({playerPos.x:F1},{playerPos.y:F1},z={playerZ}), " +
                            $"ambientScale={ambientSfxScale:F2}, heavyScale={heavySfxScale:F2}, " +
                            $"mule(found={muleFoundForDiag},dist={muleDistForDiag:F1},{DescribeDroneChannel(_muleLoopSource)}), " +
                            $"pad(parkedSilent,{DescribeDroneChannel(_padStandbyLoopSource)}), " +
                            $"wasp({DescribeDroneChannel(_waspLoopSource)})");
                    }
                    catch { }
                }
            }
        }
    }
}
