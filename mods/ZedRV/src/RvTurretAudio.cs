using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    /// <summary>
    /// 房车车顶机枪塔 AI 拟音多通道播放引擎（轻型 7.62 vs 重型双联 .50 各自 4 个单发变体 WAV，10 声道轮询防连射截断与破音）。
    /// </summary>
    internal static class RvTurretAudio
    {
        private const int VoiceCount = 10;

        private static readonly List<UnityEngine.Object> PinnedObjects = new List<UnityEngine.Object>(16);
        private static readonly System.Random Rng = new System.Random();

        private static AudioClip[] _lightVariants;
        private static AudioClip[] _heavyVariants;
        private static int _lastLightIdx = -1;
        private static int _lastHeavyIdx = -1;
        private static bool _searched;

        private static GameObject _bankGo;
        private static readonly List<AudioSource> _voices = new List<AudioSource>(VoiceCount);
        private static int _voiceCursor;

        internal static bool HasAiLightClips => _lightVariants != null && _lightVariants.Length > 0;
        internal static bool HasAiHeavyClips => _heavyVariants != null && _heavyVariants.Length > 0;

        internal static void EnsureInitialized()
        {
            if (_searched) return;
            _searched = true;

            try
            {
                string sfxDir = ResolveSfxDir();
                if (string.IsNullOrEmpty(sfxDir) || !Directory.Exists(sfxDir)) return;

                var lList = new List<AudioClip>(4);
                var hList = new List<AudioClip>(4);
                for (int i = 1; i <= 4; i++)
                {
                    var lc = TryLoadWav(sfxDir, $"sfx_rv_turret_light_{i}.wav");
                    if (lc != null) lList.Add(lc);
                    var hc = TryLoadWav(sfxDir, $"sfx_rv_turret_heavy_{i}.wav");
                    if (hc != null) hList.Add(hc);
                }

                if (lList.Count > 0) _lightVariants = lList.ToArray();
                if (hList.Count > 0) _heavyVariants = hList.ToArray();

                if (lList.Count > 0 || hList.Count > 0)
                {
                    ZedRVPlugin.LogInfo($"已加载房车车顶机枪塔 AI 拟音包: 轻型={lList.Count}/4, 重型双联={hList.Count}/4, path={sfxDir}");
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("初始化房车机枪塔 AI 音效异常: " + ex.Message);
            }
        }

        private static string ResolveSfxDir()
        {
            string baseDir = !string.IsNullOrEmpty(ZedRVPlugin.ModDirectory) ? ZedRVPlugin.ModDirectory : "";
            if (!string.IsNullOrEmpty(baseDir))
            {
                string deployed = Path.Combine(baseDir, "assets", "sfx");
                if (Directory.Exists(deployed)) return deployed;

                string staging = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "ZedModKit", "assets_staging", "rv_sfx"));
                if (Directory.Exists(staging)) return staging;
            }
            return null;
        }

        internal static AudioClip NextClip(bool isHeavy)
        {
            if (!_searched) EnsureInitialized();
            var pool = isHeavy ? _heavyVariants : _lightVariants;
            if (pool == null || pool.Length == 0) return null;
            if (pool.Length == 1) return pool[0];

            ref int lastIdx = ref (isHeavy ? ref _lastHeavyIdx : ref _lastLightIdx);
            int pick;
            if (lastIdx >= 0 && lastIdx < pool.Length)
            {
                pick = Rng.Next(pool.Length - 1);
                if (pick >= lastIdx) pick++;
            }
            else
            {
                pick = Rng.Next(pool.Length);
            }
            lastIdx = pick;
            return pool[pick];
        }

        internal static bool PlayTurretShot(Vector2 worldPos, bool isHeavy, float gainMul = 0.88f)
        {
            AudioClip clip = NextClip(isHeavy);
            if (clip == null) return false;

            EnsureVoiceBank();
            if (_voices.Count == 0) return false;

            float effVol = Mathf.Clamp01(GetEffectiveSfxVolume() * gainMul);
            if (effVol <= 0.001f) return true;

            try
            {
                var src = _voices[_voiceCursor % _voices.Count];
                _voiceCursor = (_voiceCursor + 1) % _voices.Count;
                if (src != null)
                {
                    if (_bankGo != null)
                        _bankGo.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
                    src.Stop();
                    src.clip = clip;
                    src.volume = effVol;
                    src.pitch = isHeavy
                        ? UnityEngine.Random.Range(0.96f, 1.02f)
                        : UnityEngine.Random.Range(0.97f, 1.04f);
                    src.Play();
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static void Dispose()
        {
            try { if (_bankGo != null) UnityEngine.Object.Destroy(_bankGo); } catch { }
            _bankGo = null;
            _voices.Clear();
            _voiceCursor = 0;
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

            Dispose();
            _bankGo = new GameObject("ZedRV_TurretAudioBank");
            _bankGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_bankGo);
            for (int i = 0; i < VoiceCount; i++)
            {
                var src = _bankGo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.priority = 28;
                src.volume = 0.88f;
                _voices.Add(src);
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

            if (hasCat)
            {
                if (catVol <= 0.001f) return 0f;
                return hasGc ? Mathf.Clamp01(catVol * Mathf.Lerp(0.65f, 1.0f, gcVol)) : catVol;
            }
            return hasGc ? gcVol : 1f;
        }

        private static AudioClip TryLoadWav(string sfxDir, string fileName)
        {
            try
            {
                string fullPath = Path.Combine(sfxDir, fileName);
                if (!File.Exists(fullPath)) return null;

                AudioClip clip = null;
                try
                {
                    clip = ModAudioRegistry.LoadClipFromFile(fullPath, 1.0f, 1.0f, true, out _);
                }
                catch { clip = null; }

                if (clip == null)
                    clip = ParseRiffWavManual(fullPath, Path.GetFileNameWithoutExtension(fileName));

                if (clip != null)
                {
                    clip.hideFlags = HideFlags.HideAndDontSave;
                    if (!PinnedObjects.Contains(clip))
                        PinnedObjects.Add(clip);
                }
                return clip;
            }
            catch { return null; }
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
                    samples[i] = BitConverter.ToInt16(bytes, dataOffset + i * 2) / 32768f;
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
    }
}
