using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    internal static class TitanAudioSynth
    {
        private const int SampleRate = 22050;

        private static readonly List<UnityEngine.Object> PinnedClips = new List<UnityEngine.Object>(16);
        private static readonly System.Random Rng = new System.Random();
        private static int _lastVulcanIdx = -1;

        internal static AudioClip[] ClipVulcanVariants { get; private set; }
        internal static AudioClip[] ClipMechStepVariants { get; private set; }
        internal static AudioClip ClipVulcanShot { get; private set; }
        internal static AudioClip ClipGrenadeLaunch { get; private set; }
        internal static AudioClip ClipGrenadeBlast { get; private set; }
        internal static AudioClip ClipMechStep { get; private set; }
        internal static AudioClip ClipShockwaveStomp { get; private set; }
        internal static AudioClip ClipReactorHum { get; private set; }
        internal static AudioClip ClipServoWhir { get; private set; }
        internal static AudioClip ClipUiSwitch { get; private set; }
        internal static AudioClip ClipChainsawStart { get; private set; }
        internal static AudioClip ClipChainsawIdleLoop { get; private set; }
        internal static AudioClip ClipChainsawRevLoop { get; private set; }
        internal static AudioClip ClipChainsawCutWoodLoop { get; private set; }
        internal static AudioClip ClipChainsawCutFleshLoop { get; private set; }
        internal static AudioClip ClipTrackRoll { get; private set; }
        internal static AudioClip ClipRailgunShot { get; private set; }
        internal static AudioClip ClipRailgunChargeLoop { get; private set; }
        internal static AudioClip ClipRailgunFullLock { get; private set; }
        internal static AudioClip ClipRailgunFireLow { get; private set; }
        internal static AudioClip ClipRailgunFireMid { get; private set; }
        internal static AudioClip ClipRailgunFireMax { get; private set; }
        internal static AudioClip ClipRailgunOverheat { get; private set; }
        internal static AudioClip ClipFlamerIgnite { get; private set; }
        internal static AudioClip ClipFlamerLoop { get; private set; }
        internal static AudioClip ClipAcidMortarLaunch { get; private set; }
        internal static AudioClip ClipAcidSplash { get; private set; }
        internal static AudioClip ClipSwarmLaunch { get; private set; }
        internal static AudioClip ClipSwarmImpact { get; private set; }
        internal static AudioClip ClipEmpBurst { get; private set; }
        internal static AudioClip ClipEmpShieldHum { get; private set; }
        internal static AudioClip ClipRhinoCharge { get; private set; }
        internal static AudioClip ClipThrusterStep { get; private set; }
        internal static AudioClip ClipThrusterLeap { get; private set; }
        internal static AudioClip ClipFortressArmor { get; private set; }
        internal static AudioClip ClipReconCritLock { get; private set; }
        internal static AudioClip ClipCoreFusionLoop { get; private set; }
        internal static AudioClip ClipCoreNaniteRepair { get; private set; }

        private static bool _initialized;

        internal static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                string baseDir = !string.IsNullOrEmpty(ZedTitanMechPlugin.ModDirectory)
                    ? ZedTitanMechPlugin.ModDirectory
                    : Path.Combine(Paths.GameRootPath, "Mods", "ZedTitanMech");
                string sfxDir = Path.Combine(baseDir, "assets", "sfx");
                int loadedAiCount = 0;

                var vulcanList = new List<AudioClip>(4);
                for (int i = 1; i <= 4; i++)
                {
                    var c = TryLoadMechWav(sfxDir, $"sfx_vulcan_fire_{i}.wav");
                    if (c != null)
                    {
                        vulcanList.Add(c);
                        loadedAiCount++;
                    }
                }
                if (vulcanList.Count == 0)
                {
                    var fallbackFire = TryLoadMechWav(sfxDir, "sfx_vulcan_fire.wav");
                    if (fallbackFire != null)
                    {
                        vulcanList.Add(fallbackFire);
                        loadedAiCount++;
                    }
                }
                if (vulcanList.Count > 0)
                {
                    ClipVulcanVariants = vulcanList.ToArray();
                    ClipVulcanShot = ClipVulcanVariants[0];
                }
                else
                {
                    ClipVulcanShot = BuildVulcanClip();
                    ClipVulcanVariants = new[] { ClipVulcanShot };
                }

                var gl = TryLoadMechWav(sfxDir, "sfx_grenade_launch.wav");
                if (gl != null) { ClipGrenadeLaunch = gl; loadedAiCount++; }
                else ClipGrenadeLaunch = BuildGrenadeLaunchClip();

                var gb = TryLoadMechWav(sfxDir, "sfx_grenade_blast.wav");
                if (gb != null) { ClipGrenadeBlast = gb; loadedAiCount++; }
                else ClipGrenadeBlast = BuildExplosionClip("TitanGrenadeBlast", 0.52f, 88f, 0.9f);

                var stepList = new List<AudioClip>(2);
                for (int i = 1; i <= 2; i++)
                {
                    var st = TryLoadMechWav(sfxDir, $"sfx_mech_step_{i}.wav");
                    if (st != null)
                    {
                        stepList.Add(st);
                        loadedAiCount++;
                    }
                }
                if (stepList.Count > 0)
                {
                    ClipMechStepVariants = stepList.ToArray();
                    ClipMechStep = ClipMechStepVariants[0];
                }
                else
                {
                    ClipMechStep = BuildMechStepClip();
                    ClipMechStepVariants = new[] { ClipMechStep };
                }

                var stomp = TryLoadMechWav(sfxDir, "sfx_mech_stomp.wav");
                if (stomp != null) { ClipShockwaveStomp = stomp; loadedAiCount++; }
                else ClipShockwaveStomp = BuildExplosionClip("TitanShockwaveStomp", 0.65f, 54f, 1.0f);

                var reactor = TryLoadMechWav(sfxDir, "sfx_mech_reactor_loop.wav");
                if (reactor != null) { ClipReactorHum = reactor; loadedAiCount++; }
                else ClipReactorHum = BuildReactorHumClip();

                var servo = TryLoadMechWav(sfxDir, "sfx_mech_servo_whir_loop.wav");
                if (servo != null) { ClipServoWhir = servo; loadedAiCount++; }
                else ClipServoWhir = BuildServoWhirClip();

                var uiSw = TryLoadMechWav(sfxDir, "sfx_mech_ui_switch.wav");
                if (uiSw != null) { ClipUiSwitch = uiSw; loadedAiCount++; }
                else ClipUiSwitch = BuildUiSwitchClip();

                string industrySfxDir = null;
                try
                {
                    if (!string.IsNullOrEmpty(Paths.GameRootPath))
                        industrySfxDir = Path.Combine(Paths.GameRootPath, "Mods", "ZedIndustry", "assets", "sfx");
                }
                catch { }

                AudioClip LoadChainsawOrFallback(string file, Func<AudioClip> synthFallback)
                {
                    var clip = TryLoadMechWav(sfxDir, file);
                    if (clip == null && !string.IsNullOrEmpty(industrySfxDir))
                        clip = TryLoadMechWav(industrySfxDir, file);
                    if (clip != null)
                    {
                        loadedAiCount++;
                        return clip;
                    }
                    return synthFallback();
                }

                ClipChainsawStart = LoadChainsawOrFallback("sfx_chainsaw_start.wav", () => BuildExplosionClip("TitanSawStart", 0.35f, 130f, 0.72f));
                ClipChainsawIdleLoop = LoadChainsawOrFallback("sfx_chainsaw_idle_loop.wav", () => BuildSawLoopClip("TitanSawIdle", 52f, 0.45f));
                ClipChainsawRevLoop = LoadChainsawOrFallback("sfx_chainsaw_rev_loop.wav", () => BuildSawLoopClip("TitanSawRev", 104f, 0.85f));
                ClipChainsawCutWoodLoop = LoadChainsawOrFallback("sfx_chainsaw_cut_wood_loop.wav", () => BuildSawLoopClip("TitanSawCutWood", 88f, 0.95f));
                ClipChainsawCutFleshLoop = LoadChainsawOrFallback("sfx_chainsaw_cut_flesh_loop.wav", () => BuildSawLoopClip("TitanSawCutFlesh", 82f, 0.98f));

                AudioClip LoadOrFallback(string file, Func<AudioClip> synthFallback)
                {
                    var clip = TryLoadMechWav(sfxDir, file);
                    if (clip != null)
                    {
                        loadedAiCount++;
                        return clip;
                    }
                    return synthFallback != null ? synthFallback() : null;
                }

                ClipTrackRoll = LoadOrFallback("sfx_track_roll_loop.wav", BuildTrackRollClip);
                ClipRailgunChargeLoop = LoadOrFallback("sfx_railgun_charge_loop.wav", null);
                ClipRailgunFullLock = LoadOrFallback("sfx_railgun_full_lock.wav", null);
                ClipRailgunFireLow = LoadOrFallback("sfx_railgun_fire_low.wav", BuildRailgunClip);
                ClipRailgunFireMid = LoadOrFallback("sfx_railgun_fire_mid.wav", BuildRailgunClip);
                ClipRailgunFireMax = LoadOrFallback("sfx_railgun_fire_max.wav", BuildRailgunClip);
                ClipRailgunShot = ClipRailgunFireMax;
                ClipRailgunOverheat = LoadOrFallback("sfx_railgun_overheat.wav", null);
                ClipFlamerIgnite = LoadOrFallback("sfx_flamer_ignite.wav", null);
                ClipFlamerLoop = LoadOrFallback("sfx_flamer_loop.wav", BuildFlamerClip);
                ClipAcidMortarLaunch = LoadOrFallback("sfx_acid_mortar_launch.wav", BuildGrenadeLaunchClip);
                ClipAcidSplash = LoadOrFallback("sfx_acid_splash.wav", () => ClipGrenadeBlast);
                ClipSwarmLaunch = LoadOrFallback("sfx_swarm_launch.wav", BuildGrenadeLaunchClip);
                ClipSwarmImpact = LoadOrFallback("sfx_swarm_impact.wav", () => ClipGrenadeBlast);
                ClipEmpBurst = LoadOrFallback("sfx_emp_burst.wav", BuildEmpBurstClip);
                ClipEmpShieldHum = LoadOrFallback("sfx_emp_shield_hum.wav", null);
                ClipRhinoCharge = LoadOrFallback("sfx_rhino_charge.wav", () => ClipShockwaveStomp);
                ClipThrusterStep = LoadOrFallback("sfx_thruster_step.wav", () => ClipMechStep);
                ClipThrusterLeap = LoadOrFallback("sfx_thruster_leap.wav", () => ClipGrenadeLaunch);
                ClipFortressArmor = LoadOrFallback("sfx_fortress_armor.wav", null);
                ClipReconCritLock = LoadOrFallback("sfx_recon_crit_lock.wav", null);
                ClipCoreFusionLoop = LoadOrFallback("sfx_core_fusion_loop.wav", () => ClipReactorHum);
                ClipCoreNaniteRepair = LoadOrFallback("sfx_core_nanite_repair.wav", null);

                ZedTitanMechPlugin.LogSource?.LogInfo(
                    $"[ZedTitanMech] 已加载 {loadedAiCount} 组 AI 与模块化专属机甲音效母带（含热锯 5 轨＋电磁炮蓄力三档/过热/全部件音轨）");
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] 音效初始化异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static AudioClip NextVulcanClip()
        {
            if (!_initialized) EnsureInitialized();
            var pool = ClipVulcanVariants;
            if (pool == null || pool.Length == 0) return ClipVulcanShot;
            if (pool.Length == 1) return pool[0];

            int pick;
            if (_lastVulcanIdx >= 0 && _lastVulcanIdx < pool.Length)
            {
                pick = Rng.Next(pool.Length - 1);
                if (pick >= _lastVulcanIdx) pick++;
            }
            else
            {
                pick = Rng.Next(pool.Length);
            }
            _lastVulcanIdx = pick;
            return pool[pick];
        }

        [HideFromIl2Cpp]
        internal static AudioClip GetStepClip(int half)
        {
            if (!_initialized) EnsureInitialized();
            var pool = ClipMechStepVariants;
            if (pool == null || pool.Length == 0) return ClipMechStep;
            int idx = Math.Abs(half) % pool.Length;
            return pool[idx];
        }

        private static AudioClip TryLoadMechWav(string sfxDir, string fileName)
        {
            try
            {
                if (string.IsNullOrEmpty(sfxDir) || string.IsNullOrEmpty(fileName)) return null;
                string fullPath = Path.Combine(sfxDir, fileName);
                if (!File.Exists(fullPath)) return null;

                AudioClip clip = null;
                try
                {
                    string err;
                    clip = ModAudioRegistry.LoadClipFromFile(fullPath, 1.0f, 1.0f, true, out err);
                }
                catch
                {
                    clip = null;
                }

                if (clip == null)
                {
                    clip = ParseRiffWavManual(fullPath, Path.GetFileNameWithoutExtension(fileName));
                }

                if (clip != null)
                {
                    clip.hideFlags = HideFlags.HideAndDontSave;
                    if (!PinnedClips.Contains(clip))
                    {
                        PinnedClips.Add(clip);
                    }
                }
                return clip;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning($"[ZedTitanMech] 加载机甲音效 {fileName} 异常: {ex.Message}");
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

        private static AudioClip CreateMonoClip(string name, float durationSec, Func<float, float, int, float> generator)
        {
            int count = Mathf.Max(256, Mathf.RoundToInt(durationSec * SampleRate));
            float[] buf = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float u = (float)i / count;
                buf[i] = Mathf.Clamp(generator(t, u, i), -0.95f, 0.95f);
            }

            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData((Il2CppStructArray<float>)buf, 0);
            PinnedClips.Add(clip);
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

        private static AudioClip BuildVulcanClip()
        {
            return CreateMonoClip("TitanVulcan30mm", 0.11f, (t, u, i) =>
            {
                float punchFreq = Mathf.Lerp(210f, 58f, Mathf.Pow(u, 0.35f));
                float body = Mathf.Sin(2f * Mathf.PI * punchFreq * t) * Mathf.Exp(-t * 38f);
                float click = Mathf.Sin(2f * Mathf.PI * 1150f * t) * Mathf.Exp(-t * 140f);
                float crack = HashNoise(i, 0x30A1u) * Mathf.Exp(-t * 42f);
                return (body * 0.58f + click * 0.25f + crack * 0.45f) * (1f - u);
            });
        }

        private static AudioClip BuildGrenadeLaunchClip()
        {
            return CreateMonoClip("TitanGrenadeLaunch", 0.16f, (t, u, i) =>
            {
                float thumpF = Mathf.Lerp(160f, 52f, Mathf.Pow(u, 0.45f));
                float thump = Mathf.Sin(2f * Mathf.PI * thumpF * t) * Mathf.Exp(-t * 24f);
                float whoosh = HashNoise(i, 0x7711u) * Mathf.Exp(-t * 18f) * Mathf.Sin(u * Mathf.PI);
                return (thump * 0.72f + whoosh * 0.38f);
            });
        }

        private static AudioClip BuildMechStepClip()
        {
            return CreateMonoClip("TitanHeavyStep", 0.25f, (t, u, i) =>
            {
                float bassF = Mathf.Lerp(105f, 30f, Mathf.Pow(u, 0.36f));
                float thud = Mathf.Sin(2f * Mathf.PI * bassF * t) * Mathf.Exp(-t * 15f);
                float servoHiss = HashNoise(i, 0x91E2u) * Mathf.Exp(-t * 24f) * (0.4f + 0.6f * Mathf.Sin(u * Mathf.PI));
                float pistonLatch = (Mathf.Sin(2f * Mathf.PI * 340f * t) + 0.55f * Mathf.Sin(2f * Mathf.PI * 610f * t)) * Mathf.Exp(-t * 36f);
                float attack = Mathf.Clamp01(t / 0.006f);
                return (float)Math.Tanh((thud * 0.92f + pistonLatch * 0.24f + servoHiss * 0.32f) * 1.15f) * attack * (1f - u * u);
            });
        }

        private static AudioClip BuildReactorHumClip()
        {
            return CreateMonoClip("TitanReactorHum", 2.2f, (t, u, i) =>
            {
                float mod = 0.86f + 0.14f * Mathf.Sin(2f * Mathf.PI * 1.5f * t);
                float pulse = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * 15f * t);
                float f1 = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.34f;
                float f2 = Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.42f;
                float f3 = Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.24f;
                float f4 = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.12f;
                float grit = HashNoise(i, 0x41B9u) * 0.08f * pulse;
                return (float)Math.Tanh((f1 + f2 + f3 + f4) * pulse * mod * 0.72f + grit);
            });
        }

        private static AudioClip BuildServoWhirClip()
        {
            return CreateMonoClip("TitanServoWhir", 1.8f, (t, u, i) =>
            {
                float s1 = Mathf.Sin(2f * Mathf.PI * 125f * t) * 0.40f;
                float s2 = Mathf.Sin(2f * Mathf.PI * 232.78f * t) * 0.44f;
                float s3 = Mathf.Sin(2f * Mathf.PI * 376.11f * t) * 0.30f;
                float s4 = Mathf.Sin(2f * Mathf.PI * 526.11f * t) * 0.14f;
                float air = HashNoise(i, 0x73D2u) * 0.08f;
                return (float)Math.Tanh((s1 + s2 + s3 + s4 + air) * 0.85f) * 0.75f;
            });
        }

        private static AudioClip BuildUiSwitchClip()
        {
            return CreateMonoClip("TitanUiSwitch", 0.08f, (t, u, i) =>
            {
                float latch1 = Mathf.Sin(2f * Mathf.PI * 780f * t) * Mathf.Exp(-t * 95f);
                float latch2 = Mathf.Sin(2f * Mathf.PI * 1420f * Mathf.Max(0f, t - 0.015f)) * (t >= 0.015f ? Mathf.Exp(-(t - 0.015f) * 110f) : 0f);
                float body = Mathf.Sin(2f * Mathf.PI * 190f * t) * Mathf.Exp(-t * 48f);
                return (latch1 * 0.45f + latch2 * 0.40f + body * 0.35f) * (1f - u);
            });
        }

        private static AudioClip BuildExplosionClip(string name, float duration, float baseHz, float power)
        {
            return CreateMonoClip(name, duration, (t, u, i) =>
            {
                float f = Mathf.Lerp(baseHz * 1.9f, baseHz * 0.45f, Mathf.Pow(u, 0.35f));
                float sub = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 6.5f);
                float rumble = HashNoise(i, 0xE51Fu) * Mathf.Exp(-t * 8.0f);
                float sub2 = Mathf.Sin(2f * Mathf.PI * (baseHz * 0.65f) * t) * Mathf.Exp(-t * 4.5f);
                float env = Mathf.Clamp01(t / 0.006f) * (1f - u);
                return (float)Math.Tanh((sub * 0.65f + sub2 * 0.40f + rumble * 0.85f) * power) * env * 0.92f;
            });
        }

        private static AudioClip BuildTrackRollClip()
        {
            // Heavy armored track link clatter + low-frequency crawler drive rumble (2.0s seamless periodic loop)
            return CreateMonoClip("TitanTrackRollLoop", 2.0f, (t, u, i) =>
            {
                float linkPhase = Mathf.Repeat(t * 14f, 1.0f);
                float clack = Mathf.Exp(-linkPhase * 16f) * (Mathf.Sin(2f * Mathf.PI * 195f * t) * 0.42f + Mathf.Sin(2f * Mathf.PI * 370f * t) * 0.22f);
                float subGrowl = Mathf.Sin(2f * Mathf.PI * 42f * t) * 0.44f + Mathf.Sin(2f * Mathf.PI * 63f * t) * 0.28f;
                float grind = HashNoise(i, 0x5A31u) * (0.20f + 0.16f * Mathf.Exp(-linkPhase * 10f));
                return (float)Math.Tanh((subGrowl + clack * 0.72f + grind) * 0.92f) * 0.78f;
            });
        }

        private static AudioClip BuildRailgunClip()
        {
            return CreateMonoClip("TitanRailgun105mm", 0.56f, (t, u, i) =>
            {
                float snap = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(2600f, 180f, Mathf.Pow(u, 0.22f)) * t) * Mathf.Exp(-t * 24f);
                float boom = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(145f, 32f, Mathf.Pow(u, 0.35f)) * t) * Mathf.Exp(-t * 7.5f);
                float crack = HashNoise(i, 0x8F41u) * Mathf.Exp(-t * 14f);
                float whine = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1100f, 440f, u) * t) * Mathf.Exp(-t * 6.0f) * 0.24f;
                float env = Mathf.Clamp01(t / 0.004f) * (1f - u);
                return (float)Math.Tanh((snap * 0.70f + boom * 0.85f + crack * 0.78f + whine) * 1.15f) * env * 0.92f;
            });
        }

        private static AudioClip BuildFlamerClip()
        {
            return CreateMonoClip("TitanFlamerWhoosh", 0.24f, (t, u, i) =>
            {
                float env = Mathf.Sin(u * Mathf.PI);
                float roar = HashNoise(i, 0xA217u) * 0.72f;
                float low = Mathf.Sin(2f * Mathf.PI * 92f * t) * 0.32f;
                return (float)Math.Tanh((roar + low) * 1.10f) * env * 0.82f;
            });
        }

        private static AudioClip BuildEmpBurstClip()
        {
            return CreateMonoClip("TitanEmpBurst", 0.62f, (t, u, i) =>
            {
                float dropHz = Mathf.Lerp(980f, 46f, Mathf.Pow(u, 0.28f));
                float pulse = Mathf.Sin(2f * Mathf.PI * dropHz * t) * Mathf.Exp(-t * 8.5f);
                float arc = Mathf.Sin(2f * Mathf.PI * 1680f * t) * Mathf.Exp(-t * 26f) * (0.6f + 0.4f * HashNoise(i, 0xCC91u));
                float sub = Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 5.2f);
                float env = Mathf.Clamp01(t / 0.004f) * (1f - u);
                return (float)Math.Tanh((pulse * 0.65f + arc * 0.48f + sub * 0.82f) * 1.10f) * env * 0.92f;
            });
        }

        private static AudioClip BuildSawLoopClip(string name, float baseHz, float power)
        {
            return CreateMonoClip(name, 1.2f, (t, u, i) =>
            {
                float saw1 = Mathf.Repeat(t * baseHz, 1.0f) * 2f - 1f;
                float saw2 = Mathf.Repeat(t * (baseHz * 2.01f), 1.0f) * 2f - 1f;
                float grit = HashNoise(i, 0x3D49u) * 0.38f;
                return (float)Math.Tanh((saw1 * 0.52f + saw2 * 0.34f + grit) * power * 1.15f) * 0.76f;
            });
        }
    }
}
