using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    internal sealed class NemesisDroneRotorJoint
    {
        public string NodeName;
        public Vector3 PivotLocal;
        public Quaternion BaseTilt;
        public float SpinDir;
        public float Speed;
    }

    internal sealed class NemesisDrone3DModel
    {
        public Dictionary<string, Mesh> Submeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        public List<NemesisDroneRotorJoint> Rotors = new List<NemesisDroneRotorJoint>();
    }

    internal static class NemesisDrone3DLibrary
    {
        private const int AtlasWidth = 256;
        private const int AtlasHeight = 512;
        private const int MaxMatCount = 21;
        private const int OffscreenStageLayer = 19;

        private static readonly Vector3 KeyLightDirBp = new Vector3(-0.52f, -0.46f, 0.72f).normalized;
        private static readonly Vector3 RimLightDirBp = new Vector3(0.62f, 0.36f, 0.56f).normalized;

        private static bool _loadAttempted;
        private static bool _loaded;
        private static NemesisDrone3DModel _kamikazeModel;
        private static Material _ironOrderMat;
        private static Texture2D _ironOrderAtlasTex;
        private static Mesh _unitQuadMesh;
        private static Shader _quadShader;

        private static int _nextSlot = 1;
        private static readonly Queue<int> _freeSlots = new Queue<int>();

        internal static int StageLayer => OffscreenStageLayer;

        internal static int RentSlot()
        {
            if (_freeSlots.Count > 0) return _freeSlots.Dequeue();
            return _nextSlot++;
        }

        internal static void ReturnSlot(int slot)
        {
            if (slot > 0) _freeSlots.Enqueue(slot);
        }

        internal static bool EnsureKamikazeReady(out NemesisDrone3DModel model, out Material mat)
        {
            model = _kamikazeModel;
            mat = _ironOrderMat;
            if (_loaded && model != null && mat != null) return true;
            if (_loadAttempted) return false;
            _loadAttempted = true;

            try
            {
                string[] candidates =
                {
                    Path.Combine(ZedNemesisPlugin.ModDirectory ?? "", "assets", "drone_blueprints.json"),
                    Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "ZedNemesis", "assets", "drone_blueprints.json"),
                    Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "AETerminal", "assets", "drone_blueprints.json"),
                };

                string bpPath = null;
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i]))
                    {
                        bpPath = candidates[i];
                        break;
                    }
                }
                if (string.IsNullOrEmpty(bpPath))
                {
                    ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到 drone_blueprints.json，自爆无人机保留 2D 兜底。");
                    return false;
                }

                string json = File.ReadAllText(bpPath, System.Text.Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (!root.TryGetProperty("liveries", out var livsEl) ||
                    !livsEl.TryGetProperty("iron_order", out var ironEl))
                    return false;

                (_ironOrderAtlasTex, _ironOrderMat) = BuildIronOrderMaterial(ironEl);
                if (_ironOrderMat == null) return false;

                if (!root.TryGetProperty("models", out var modelsEl) ||
                    !modelsEl.TryGetProperty("nemesis_kamikaze", out var kEl))
                    return false;

                _kamikazeModel = ParseModel("nemesis_kamikaze", kEl);
                _loaded = _kamikazeModel != null && _kamikazeModel.Submeshes.Count > 0;
                if (_loaded)
                    ZedNemesisPlugin.LogSource?.LogInfo("[ZedNemesis] 3D「断路者」磁暴自爆无人机蓝图加载成功！");

                model = _kamikazeModel;
                mat = _ironOrderMat;
                return _loaded;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 加载 3D 自爆无人机蓝图异常: " + ex.Message);
                return false;
            }
        }

        internal static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "NemesisDroneQuad";
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetVertices((Il2CppStructArray<Vector3>)new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
            });
            m.SetUVs(0, (Il2CppStructArray<Vector2>)new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            });
            m.SetTriangles((Il2CppStructArray<int>)new int[] { 0, 2, 1, 0, 3, 2 }, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            _unitQuadMesh = m;
            return _unitQuadMesh;
        }

        internal static Shader GetQuadShader()
        {
            if (_quadShader != null) return _quadShader;
            _quadShader = Shader.Find("Sprites/Default")
                       ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                       ?? Shader.Find("UI/Default");
            return _quadShader;
        }

        private static NemesisDrone3DModel ParseModel(string modelId, JsonElement mEl)
        {
            var data = new NemesisDrone3DModel();
            if (mEl.TryGetProperty("joints", out var jointsEl) &&
                jointsEl.TryGetProperty("rotors", out var rotorsEl) &&
                rotorsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var rEl in rotorsEl.EnumerateArray())
                {
                    string node = rEl.TryGetProperty("node", out var nEl) ? nEl.GetString() : "";
                    if (string.IsNullOrEmpty(node)) continue;

                    Vector3 piv = Vector3.zero;
                    if (rEl.TryGetProperty("pivot", out var pivEl) && pivEl.GetArrayLength() >= 3)
                        piv = MapPointBpToUnity(new Vector3(pivEl[0].GetSingle(), pivEl[1].GetSingle(), pivEl[2].GetSingle()));

                    Vector3 tiltBp = Vector3.zero;
                    if (rEl.TryGetProperty("tilt_xyz", out var tEl) && tEl.GetArrayLength() >= 3)
                        tiltBp = new Vector3(tEl[0].GetSingle(), tEl[1].GetSingle(), tEl[2].GetSingle());

                    float spinDir = rEl.TryGetProperty("spin_dir", out var sdEl) ? sdEl.GetSingle() : 1f;
                    float speed = rEl.TryGetProperty("speed", out var spEl) ? spEl.GetSingle() : 1f;

                    data.Rotors.Add(new NemesisDroneRotorJoint
                    {
                        NodeName = node,
                        PivotLocal = piv,
                        BaseTilt = ConvertBpEulerToUnity(tiltBp.x, tiltBp.y, tiltBp.z),
                        SpinDir = spinDir,
                        Speed = speed,
                    });
                }
            }

            if (mEl.TryGetProperty("submeshes", out var subsEl))
            {
                foreach (var smProp in subsEl.EnumerateObject())
                {
                    if (string.Equals(smProp.Name, "pad_base", StringComparison.Ordinal)) continue;
                    var mesh = BuildSubmeshUnityMesh(modelId, smProp.Name, smProp.Value);
                    if (mesh != null) data.Submeshes[smProp.Name] = mesh;
                }
            }
            return data;
        }

        private static Mesh BuildSubmeshUnityMesh(string modelId, string nodeName, JsonElement smEl)
        {
            var vertsEl = smEl.GetProperty("verts");
            var trisEl = smEl.GetProperty("tris");
            var matsEl = smEl.GetProperty("mats");

            int rawVCount = vertsEl.GetArrayLength();
            if (rawVCount == 0) return null;
            var bpVerts = new Vector3[rawVCount];
            int vi = 0;
            foreach (var vItem in vertsEl.EnumerateArray())
                bpVerts[vi++] = new Vector3(vItem[0].GetSingle(), vItem[1].GetSingle(), vItem[2].GetSingle());

            int triCount = trisEl.GetArrayLength();
            if (triCount == 0) return null;

            int outVCount = triCount * 3;
            var outVerts = new Vector3[outVCount];
            var outNormals = new Vector3[outVCount];
            var outUvs = new Vector2[outVCount];
            var outTris = new int[outVCount];

            int ti = 0;
            using var triEnum = trisEl.EnumerateArray();
            using var matEnum = matsEl.EnumerateArray();
            while (triEnum.MoveNext() && matEnum.MoveNext())
            {
                var tArr = triEnum.Current;
                int i0 = tArr[0].GetInt32();
                int i1 = tArr[1].GetInt32();
                int i2 = tArr[2].GetInt32();
                int matId = Mathf.Clamp(matEnum.Current.GetInt32(), 0, MaxMatCount - 1);

                Vector3 bp0 = bpVerts[i0], bp1 = bpVerts[i1], bp2 = bpVerts[i2];
                Vector3 bpNorm = Vector3.Cross(bp1 - bp0, bp2 - bp0);
                if (bpNorm.sqrMagnitude > 1e-10f) bpNorm.Normalize();
                else bpNorm = Vector3.forward;

                Vector3 un0 = MapPointBpToUnity(bp0);
                Vector3 un1 = MapPointBpToUnity(bp2);
                Vector3 un2 = MapPointBpToUnity(bp1);
                Vector3 uNorm = Vector3.Cross(un1 - un0, un2 - un0);
                if (uNorm.sqrMagnitude > 1e-10f) uNorm.Normalize();
                else uNorm = Vector3.up;

                int bIdx = ti * 3;
                outVerts[bIdx] = un0; outVerts[bIdx + 1] = un1; outVerts[bIdx + 2] = un2;
                outNormals[bIdx] = uNorm; outNormals[bIdx + 1] = uNorm; outNormals[bIdx + 2] = uNorm;
                outTris[bIdx] = bIdx; outTris[bIdx + 1] = bIdx + 1; outTris[bIdx + 2] = bIdx + 2;

                float vCenter = (matId * 16f + 8f) / AtlasHeight;
                if (matId == 7)
                {
                    outUvs[bIdx] = new Vector2(Mathf.Clamp(0.5f + (bp0.x + bp0.y + bp0.z) * 0.24f, 0.03f, 0.97f), vCenter);
                    outUvs[bIdx + 1] = new Vector2(Mathf.Clamp(0.5f + (bp2.x + bp2.y + bp2.z) * 0.24f, 0.03f, 0.97f), vCenter);
                    outUvs[bIdx + 2] = new Vector2(Mathf.Clamp(0.5f + (bp1.x + bp1.y + bp1.z) * 0.24f, 0.03f, 0.97f), vCenter);
                }
                else
                {
                    bool emissive = matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 15 || matId == 18;
                    float ndotl = Mathf.Clamp01(Vector3.Dot(bpNorm, KeyLightDirBp));
                    float ndotrim = Mathf.Clamp01(Vector3.Dot(bpNorm, RimLightDirBp));
                    float hemi = 0.5f + 0.5f * bpNorm.z;
                    float score = emissive ? 1.0f : Mathf.Clamp01(0.26f * hemi + 0.52f * ndotl + 0.22f * ndotrim);
                    int col = Mathf.Clamp(Mathf.RoundToInt(score * 15f), 0, 15);
                    var uvConst = new Vector2((col * 16f + 8f) / AtlasWidth, vCenter);
                    outUvs[bIdx] = uvConst; outUvs[bIdx + 1] = uvConst; outUvs[bIdx + 2] = uvConst;
                }
                ti++;
            }

            var mesh = new Mesh();
            mesh.name = $"NemesisDrone_{modelId}_{nodeName}";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)outVerts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)outNormals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)outUvs);
            mesh.SetTriangles((Il2CppStructArray<int>)outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 MapPointBpToUnity(Vector3 bp) => new Vector3(-bp.x, bp.z, -bp.y);

        private static Quaternion ConvertBpEulerToUnity(float txDeg, float tyDeg, float tzDeg)
        {
            if (Mathf.Abs(txDeg) < 0.001f && Mathf.Abs(tyDeg) < 0.001f && Mathf.Abs(tzDeg) < 0.001f)
                return Quaternion.identity;

            Vector3 RotateBp(Vector3 v)
            {
                if (Mathf.Abs(txDeg) > 0.001f)
                {
                    float r = txDeg * Mathf.Deg2Rad;
                    float c = Mathf.Cos(r), s = Mathf.Sin(r);
                    v = new Vector3(v.x, v.y * c - v.z * s, v.y * s + v.z * c);
                }
                if (Mathf.Abs(tyDeg) > 0.001f)
                {
                    float r = tyDeg * Mathf.Deg2Rad;
                    float c = Mathf.Cos(r), s = Mathf.Sin(r);
                    v = new Vector3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
                }
                if (Mathf.Abs(tzDeg) > 0.001f)
                {
                    float r = tzDeg * Mathf.Deg2Rad;
                    float c = Mathf.Cos(r), s = Mathf.Sin(r);
                    v = new Vector3(v.x * c - v.y * s, v.x * s + v.y * c, v.z);
                }
                return v;
            }

            Vector3 fwdU = MapPointBpToUnity(RotateBp(new Vector3(0f, -1f, 0f)));
            Vector3 upU = MapPointBpToUnity(RotateBp(new Vector3(0f, 0f, 1f)));
            if (fwdU.sqrMagnitude < 1e-6f || upU.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.LookRotation(fwdU.normalized, upU.normalized);
        }

        private static (Texture2D, Material) BuildIronOrderMaterial(JsonElement livEl)
        {
            Color32 ReadRgb(string key, Color32 def)
            {
                if (!livEl.TryGetProperty(key, out var cEl) || cEl.GetArrayLength() < 3) return def;
                return new Color32((byte)cEl[0].GetInt32(), (byte)cEl[1].GetInt32(), (byte)cEl[2].GetInt32(), 255);
            }

            var cols = new Color32[MaxMatCount];
            cols[0] = ReadRgb("armor_main", new Color32(52, 56, 66, 255));
            cols[1] = ReadRgb("armor_light", new Color32(168, 42, 46, 255));
            cols[2] = ReadRgb("armor_dark", new Color32(30, 33, 40, 255));
            cols[3] = ReadRgb("frame", new Color32(38, 42, 49, 255));
            cols[4] = ReadRgb("chrome", new Color32(172, 184, 198, 255));
            cols[5] = ReadRgb("brass", new Color32(204, 128, 46, 255));
            cols[6] = ReadRgb("trim", new Color32(218, 56, 56, 255));
            cols[7] = ReadRgb("hazard_a", new Color32(216, 54, 48, 255));
            Color32 hazardB = ReadRgb("hazard_b", new Color32(24, 26, 32, 255));
            cols[8] = ReadRgb("glow_visor", new Color32(255, 52, 64, 255));
            cols[9] = new Color32(255, 110, 90, 255);
            cols[10] = ReadRgb("glow_core", new Color32(72, 232, 255, 255));
            cols[11] = ReadRgb("rocket_tip", new Color32(220, 48, 52, 255));
            cols[12] = ReadRgb("bore", new Color32(14, 16, 20, 255));
            cols[13] = new Color32(255, 206, 72, 255);
            cols[14] = ReadRgb("skin", new Color32(210, 166, 132, 255));
            cols[15] = new Color32(72, 234, 255, 255);
            cols[16] = new Color32(92, 232, 74, 255);
            cols[17] = new Color32(255, 136, 38, 255);
            cols[18] = new Color32(255, 58, 64, 255);
            cols[19] = new Color32(212, 218, 226, 255);
            cols[20] = cols[6];
            Color32 specTint = ReadRgb("spec_tint", new Color32(218, 228, 244, 255));

            var pixels = new Color32[AtlasWidth * AtlasHeight];
            var bg = new Color32(28, 30, 36, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg;

            for (int matId = 0; matId < MaxMatCount; matId++)
            {
                int y0 = matId * 16;
                int y1 = y0 + 16;
                if (matId == 7)
                {
                    for (int x = 0; x < AtlasWidth; x++)
                    {
                        Color32 c = ((x / 8) % 2) == 0 ? cols[7] : hazardB;
                        for (int y = y0; y < y1; y++) pixels[y * AtlasWidth + x] = c;
                    }
                    continue;
                }

                bool emissive = matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 15 || matId == 18;
                Color32 src = cols[matId];
                for (int col = 0; col < 16; col++)
                {
                    float u = col / 15f;
                    float mul = emissive ? 1.0f : (0.52f + 0.72f * u);
                    float spec = (!emissive && (matId == 4 || matId == 5 || matId == 6)) ? Mathf.Pow(u, 6f) * 38f : Mathf.Pow(u, 8f) * 14f;
                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(src.r * mul + specTint.r * (spec / 255f)), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(src.g * mul + specTint.g * (spec / 255f)), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(src.b * mul + specTint.b * (spec / 255f)), 0, 255);
                    var cellCol = new Color32(r, g, b, 255);
                    int x0 = col * 16;
                    for (int y = y0; y < y1; y++)
                    {
                        int rowStart = y * AtlasWidth + x0;
                        for (int px = 0; px < 16; px++) pixels[rowStart + px] = cellCol;
                    }
                }
            }

            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false);
            tex.name = "NemesisDroneAtlas_IronOrder";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Unlit/Texture")
                     ?? Shader.Find("Sprites/Default");
            Material mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = "NemesisKamikaze3DMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            return (tex, mat);
        }
    }

    internal sealed class NemesisKamikazeRig3D
    {
        private sealed class RotorRuntime
        {
            public Transform PivotTf;
            public Quaternion BaseTilt;
            public float SpinDir;
            public float Speed;
        }

        private readonly int _slot;
        private readonly GameObject _stageRootGo;
        private readonly Camera _stageCam;
        private readonly RenderTexture _rt;
        private readonly Transform _bodyPivotTf;
        private readonly List<RotorRuntime> _rotors = new List<RotorRuntime>();

        private readonly GameObject _quadGo;
        private readonly MeshRenderer _quadMr;
        private readonly Material _quadMat;
        private float _nextRenderTime = -1f;
        private bool _disposed;

        private NemesisKamikazeRig3D(
            int slot,
            GameObject stageRootGo,
            Camera stageCam,
            RenderTexture rt,
            Transform bodyPivotTf,
            List<RotorRuntime> rotors,
            GameObject quadGo,
            MeshRenderer quadMr,
            Material quadMat)
        {
            _slot = slot;
            _stageRootGo = stageRootGo;
            _stageCam = stageCam;
            _rt = rt;
            _bodyPivotTf = bodyPivotTf;
            _rotors.AddRange(rotors);
            _quadGo = quadGo;
            _quadMr = quadMr;
            _quadMat = quadMat;
        }

        internal static NemesisKamikazeRig3D TryCreate(Transform worldParent)
        {
            if (worldParent == null) return null;
            if (!NemesisDrone3DLibrary.EnsureKamikazeReady(out var model, out var sharedMat))
                return null;

            int slot = NemesisDrone3DLibrary.RentSlot();
            int stageLayer = NemesisDrone3DLibrary.StageLayer;

            // Orthogonal Y = 7600f so ZedNemesis stages never overlap AETerminal (Y = 5200f) on Layer 19
            var stageRootGo = new GameObject($"Nemesis_Kamikaze3DStage_{slot}");
            stageRootGo.hideFlags = HideFlags.HideAndDontSave;
            stageRootGo.layer = stageLayer;
            stageRootGo.transform.position = new Vector3(5200f + slot * 75f, 7600f, 0f);
            stageRootGo.transform.rotation = Quaternion.identity;
            stageRootGo.transform.localScale = Vector3.one;

            const float pitchDeg = 48f;
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            var camGo = new GameObject("StageCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            camGo.layer = stageLayer;
            camGo.transform.SetParent(stageRootGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 14f * Mathf.Sin(pitchRad), -14f * Mathf.Cos(pitchRad));
            camGo.transform.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);

            var rt = new RenderTexture(160, 160, 16, RenderTextureFormat.ARGB32);
            rt.name = $"NemesisKamikazeRT_{slot}";
            rt.filterMode = FilterMode.Point;
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.antiAliasing = 1;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();

            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 0.88f;
            cam.aspect = 1.0f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 45f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << stageLayer;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;

            var bodyGo = new GameObject("BodyPivot");
            bodyGo.hideFlags = HideFlags.HideAndDontSave;
            bodyGo.layer = stageLayer;
            bodyGo.transform.SetParent(stageRootGo.transform, false);

            void Attach(string nodeName, Transform parent)
            {
                if (!model.Submeshes.TryGetValue(nodeName, out var mesh) || mesh == null) return;
                var smGo = new GameObject("Mesh_" + nodeName);
                smGo.hideFlags = HideFlags.HideAndDontSave;
                smGo.layer = stageLayer;
                smGo.transform.SetParent(parent, false);
                var mf = smGo.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = smGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            Attach("hull", bodyGo.transform);
            Attach("payload", bodyGo.transform);

            var rotors = new List<RotorRuntime>(model.Rotors.Count);
            for (int i = 0; i < model.Rotors.Count; i++)
            {
                var rj = model.Rotors[i];
                var pivGo = new GameObject("RotorPivot_" + rj.NodeName);
                pivGo.hideFlags = HideFlags.HideAndDontSave;
                pivGo.layer = stageLayer;
                pivGo.transform.SetParent(bodyGo.transform, false);
                pivGo.transform.localPosition = rj.PivotLocal;
                pivGo.transform.localRotation = rj.BaseTilt;
                Attach(rj.NodeName, pivGo.transform);
                rotors.Add(new RotorRuntime
                {
                    PivotTf = pivGo.transform,
                    BaseTilt = rj.BaseTilt,
                    SpinDir = rj.SpinDir,
                    Speed = rj.Speed,
                });
            }

            var quadGo = new GameObject("NemesisKamikaze3DQuad");
            quadGo.hideFlags = HideFlags.HideAndDontSave;
            quadGo.transform.SetParent(worldParent, false);
            quadGo.transform.localPosition = Vector3.zero;
            quadGo.transform.localRotation = Quaternion.identity;
            quadGo.transform.localScale = new Vector3(1.50f, 1.50f, 1f);

            var quadMf = quadGo.AddComponent<MeshFilter>();
            quadMf.sharedMesh = NemesisDrone3DLibrary.GetOrCreateUnitQuadMesh();

            var sh = NemesisDrone3DLibrary.GetQuadShader();
            Material quadMat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            quadMat.name = $"NemesisKamikazeQuadMat_{slot}";
            quadMat.hideFlags = HideFlags.HideAndDontSave;
            quadMat.color = Color.white;
            quadMat.mainTexture = rt;
            if (quadMat.HasProperty("_BaseMap")) quadMat.SetTexture("_BaseMap", rt);

            var quadMr = quadGo.AddComponent<MeshRenderer>();
            quadMr.sharedMaterial = quadMat;
            quadMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadMr.receiveShadows = false;

            return new NemesisKamikazeRig3D(slot, stageRootGo, cam, rt, bodyGo.transform, rotors, quadGo, quadMr, quadMat);
        }

        internal void SyncSorting(int worldLayer, int sortingLayerId, int sortingOrder)
        {
            if (_disposed || _quadGo == null || _quadMr == null) return;
            if (_quadGo.layer != worldLayer) _quadGo.layer = worldLayer;
            if (_quadMr.sortingLayerID != sortingLayerId) _quadMr.sortingLayerID = sortingLayerId;
            if (_quadMr.sortingOrder != sortingOrder) _quadMr.sortingOrder = sortingOrder;
        }

        internal void SetTint(Color c)
        {
            if (!_disposed && _quadMat != null)
            {
                _quadMat.color = c;
            }
        }

        internal void UpdatePoseAndRender(Vector2 heading2D, float rotorSpinDeg, float now, bool forceRender = false)
        {
            if (_disposed || _bodyPivotTf == null || _stageCam == null) return;
            if (_quadGo != null) _quadGo.transform.rotation = Quaternion.identity;

            Vector3 fwd = new Vector3(heading2D.x, 0f, heading2D.y);
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            fwd.Normalize();

            _bodyPivotTf.localRotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(18f, 0f, 0f);
            for (int i = 0; i < _rotors.Count; i++)
            {
                var r = _rotors[i];
                if (r.PivotTf != null)
                    r.PivotTf.localRotation = r.BaseTilt * Quaternion.Euler(0f, -rotorSpinDeg * r.SpinDir * r.Speed, 0f);
            }

            if (forceRender || now >= _nextRenderTime)
            {
                _nextRenderTime = now + 0.032f;
                _stageCam.Render();
            }
        }

        internal void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_quadGo != null) UnityEngine.Object.Destroy(_quadGo);
            if (_stageRootGo != null) UnityEngine.Object.Destroy(_stageRootGo);
            if (_quadMat != null) UnityEngine.Object.Destroy(_quadMat);
            if (_rt != null)
            {
                try { _rt.Release(); } catch { }
                UnityEngine.Object.Destroy(_rt);
            }
            NemesisDrone3DLibrary.ReturnSlot(_slot);
        }
    }
}
