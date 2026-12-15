using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace AETerminal
{
    internal sealed class Drone3DRotorJoint
    {
        public string NodeName;
        public Vector3 PivotLocal;
        public Quaternion BaseTilt;
        public float SpinDir;
        public float Speed;
    }

    internal sealed class Drone3DModelData
    {
        public string Id;
        public Dictionary<string, Mesh> Submeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        public List<Drone3DRotorJoint> Rotors = new List<Drone3DRotorJoint>();
        public bool HasRadarPivot;
        public Vector3 RadarPivotLocal;
    }

    internal sealed class Drone3DLiveryAtlas
    {
        public string Id;
        public Texture2D AtlasTexture;
        public Material SharedMeshMaterial;
    }

    internal static class Drone3DBlueprintLibrary
    {
        private const int AtlasWidth = 256;   // 16 brightness columns x 16px
        private const int AtlasHeight = 512;  // 32 material rows x 16px (supports 22 materials cleanly)
        private const int MaxMatCount = 22;
        private const int OffscreenStageLayer = 19; // Isolated 3D layer (matches ZED ZONE VehicleModel / ZedTitanMech)

        private static readonly Vector3 KeyLightDirBp = new Vector3(-0.52f, -0.46f, 0.72f).normalized;
        private static readonly Vector3 RimLightDirBp = new Vector3(0.62f, 0.36f, 0.56f).normalized;

        private static bool _loadAttempted;
        private static bool _loaded;
        private static string _loadedPath = "";

        private static readonly Dictionary<string, Drone3DModelData> _models = new Dictionary<string, Drone3DModelData>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Drone3DLiveryAtlas> _liveries = new Dictionary<string, Drone3DLiveryAtlas>(StringComparer.Ordinal);
        private static Mesh _unitQuadMesh;
        private static Shader _quadSpriteShader;
        private static Shader _unlitMeshShader;

        private static GameObject _matrixHelperGo;
        private static Camera _matrixHelperCam;
        private static CommandBuffer _sharedRasterCmd;

        private static int _nextStageSlot = 1;
        private static readonly Queue<int> _freeStageSlots = new Queue<int>();

        internal static bool IsReady => _loaded && _models.Count > 0 && _liveries.Count > 0;
        internal static int StageLayer => OffscreenStageLayer;

        internal static CommandBuffer GetSharedRasterCommandBuffer()
        {
            if (_sharedRasterCmd == null)
            {
                _sharedRasterCmd = new CommandBuffer();
                _sharedRasterCmd.name = "AEDrone3DRaster";
            }
            return _sharedRasterCmd;
        }

        internal static void ComputeOffscreenStageMatrices(
            float orthoHalfSize,
            float camFocusOffsetY,
            out Matrix4x4 viewMatrix,
            out Matrix4x4 projMatrix)
        {
            const float pitchDeg = 48f;
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            Vector3 camPos = new Vector3(0f, camFocusOffsetY + 14f * Mathf.Sin(pitchRad), -14f * Mathf.Cos(pitchRad));
            Quaternion camRot = Quaternion.Euler(pitchDeg, 0f, 0f);

            if (_matrixHelperCam == null || _matrixHelperGo == null)
            {
                _matrixHelperGo = new GameObject("AE_Drone3DMatrixHelper");
                _matrixHelperGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_matrixHelperGo);
                _matrixHelperGo.SetActive(false);

                _matrixHelperCam = _matrixHelperGo.AddComponent<Camera>();
                _matrixHelperCam.enabled = false;
                _matrixHelperCam.cullingMask = 0;
                _matrixHelperCam.orthographic = true;
                _matrixHelperCam.aspect = 1.0f;
                _matrixHelperCam.nearClipPlane = 0.5f;
                _matrixHelperCam.farClipPlane = 45f;
            }

            _matrixHelperGo.transform.position = camPos;
            _matrixHelperGo.transform.rotation = camRot;
            _matrixHelperCam.orthographic = true;
            _matrixHelperCam.orthographicSize = orthoHalfSize;
            _matrixHelperCam.aspect = 1.0f;
            _matrixHelperCam.nearClipPlane = 0.5f;
            _matrixHelperCam.farClipPlane = 45f;

            viewMatrix = _matrixHelperCam.worldToCameraMatrix;
            // CommandBuffer.SetViewProjectionMatrices expects raw OpenGL-convention projectionMatrix;
            // Unity's native GfxDevice automatically applies GetGPUProjectionMatrix(..., true) and winding flip when targeting a RenderTexture.
            projMatrix = _matrixHelperCam.projectionMatrix;
        }

        internal static int RentStageSlot()
        {
            if (_freeStageSlots.Count > 0) return _freeStageSlots.Dequeue();
            return _nextStageSlot++;
        }

        internal static void ReturnStageSlot(int slot)
        {
            if (slot > 0) _freeStageSlots.Enqueue(slot);
        }

        internal static string ResolveBlueprintJsonPath()
        {
            var candidates = new List<string>(4);
            try
            {
                string asmDir = Path.GetDirectoryName(typeof(AETerminalPlugin).Assembly.Location);
                if (!string.IsNullOrEmpty(asmDir))
                    candidates.Add(Path.Combine(asmDir, "assets", "drone_blueprints.json"));
            }
            catch { }

            try
            {
                if (!string.IsNullOrEmpty(BepInEx.Paths.GameRootPath))
                {
                    candidates.Add(Path.Combine(BepInEx.Paths.GameRootPath, "Mods", "AETerminal", "assets", "drone_blueprints.json"));
                    candidates.Add(Path.GetFullPath(Path.Combine(
                        BepInEx.Paths.GameRootPath, "..", "..", "workshop", "content", "1211600", "3837536724", "AETerminal", "assets", "drone_blueprints.json")));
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

        internal static bool EnsureLoaded()
        {
            if (_loaded) return true;
            if (_loadAttempted) return false;
            _loadAttempted = true;

            try
            {
                string jsonPath = ResolveBlueprintJsonPath();
                if (string.IsNullOrEmpty(jsonPath))
                {
                    AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 未找到 drone_blueprints.json，无人机将保持 2D 兜底渲染。");
                    return false;
                }

                _loadedPath = jsonPath;
                string json = File.ReadAllText(jsonPath, System.Text.Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                _liveries.Clear();
                if (root.TryGetProperty("liveries", out var livsEl))
                {
                    foreach (var prop in livsEl.EnumerateObject())
                    {
                        var atlas = BuildLiveryAtlas(prop.Name, prop.Value);
                        if (atlas != null) _liveries[prop.Name] = atlas;
                    }
                }
                if (_liveries.Count == 0)
                {
                    AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] drone_blueprints.json 缺少涂装配色。");
                    return false;
                }

                _models.Clear();
                if (root.TryGetProperty("models", out var modelsEl))
                {
                    foreach (var mProp in modelsEl.EnumerateObject())
                    {
                        var md = ParseDroneModel(mProp.Name, mProp.Value);
                        if (md != null && md.Submeshes.Count > 0)
                            _models[mProp.Name] = md;
                    }
                }

                _loaded = _models.Count > 0;
                if (_loaded)
                {
                    AETerminalPlugin.LogSource?.LogInfo(
                        $"[SmartTerminal] 3D 无人机硬表面蓝图加载成功: {_models.Count} 款机体, {_liveries.Count} 套涂装 ({_loadedPath})");
                }
                return _loaded;
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 加载 3D 无人机蓝图失败（将回退 2D）: " + ex.Message);
                return false;
            }
        }

        internal static bool TryGetModelAndLivery(string modelId, string liveryId, out Drone3DModelData model, out Drone3DLiveryAtlas livery)
        {
            model = null;
            livery = null;
            if (!EnsureLoaded()) return false;
            if (string.IsNullOrEmpty(modelId) || !_models.TryGetValue(modelId, out model) || model == null)
                return false;

            if (!string.IsNullOrEmpty(liveryId) && _liveries.TryGetValue(liveryId, out livery) && livery != null)
                return true;

            if (_liveries.TryGetValue("wasteland_olive", out livery) && livery != null)
                return true;

            foreach (var kv in _liveries)
            {
                livery = kv.Value;
                if (livery != null) return true;
            }
            return false;
        }

        internal static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "AEDroneDisplayQuad";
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

        internal static Shader GetQuadSpriteShader()
        {
            if (_quadSpriteShader != null) return _quadSpriteShader;
            _quadSpriteShader = Shader.Find("Sprites/Default")
                             ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                             ?? Shader.Find("UI/Default");
            return _quadSpriteShader;
        }

        internal static Shader GetUnlitMeshShader()
        {
            if (_unlitMeshShader != null) return _unlitMeshShader;
            string[] candidates =
            {
                "Unlit/Texture",
                "Universal Render Pipeline/Unlit",
                "Sprites/Default",
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                _unlitMeshShader = Shader.Find(candidates[i]);
                if (_unlitMeshShader != null) break;
            }
            return _unlitMeshShader;
        }

        private static Drone3DModelData ParseDroneModel(string modelId, JsonElement mEl)
        {
            var data = new Drone3DModelData { Id = modelId };

            if (mEl.TryGetProperty("joints", out var jointsEl))
            {
                if (jointsEl.TryGetProperty("rotors", out var rotorsEl) && rotorsEl.ValueKind == JsonValueKind.Array)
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

                        data.Rotors.Add(new Drone3DRotorJoint
                        {
                            NodeName = node,
                            PivotLocal = piv,
                            BaseTilt = ConvertBpEulerToUnity(tiltBp.x, tiltBp.y, tiltBp.z),
                            SpinDir = spinDir,
                            Speed = speed,
                        });
                    }
                }

                if (jointsEl.TryGetProperty("radar_pivot", out var rpEl) && rpEl.ValueKind == JsonValueKind.Array && rpEl.GetArrayLength() >= 3)
                {
                    data.HasRadarPivot = true;
                    data.RadarPivotLocal = MapPointBpToUnity(new Vector3(rpEl[0].GetSingle(), rpEl[1].GetSingle(), rpEl[2].GetSingle()));
                }
            }

            if (mEl.TryGetProperty("submeshes", out var subsEl))
            {
                foreach (var smProp in subsEl.EnumerateObject())
                {
                    string nodeName = smProp.Name;
                    if (string.Equals(nodeName, "pad_base", StringComparison.Ordinal))
                        continue;

                    var mesh = BuildSubmeshUnityMesh(modelId, nodeName, smProp.Value);
                    if (mesh != null) data.Submeshes[nodeName] = mesh;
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
            {
                bpVerts[vi++] = new Vector3(vItem[0].GetSingle(), vItem[1].GetSingle(), vItem[2].GetSingle());
            }

            int triCount = trisEl.GetArrayLength();
            if (triCount == 0) return null;

            // Duplicate vertices per triangle so every bevel facet carries crisp hard-surface shading and exact material UV.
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

                Vector3 bp0 = bpVerts[i0];
                Vector3 bp1 = bpVerts[i1];
                Vector3 bp2 = bpVerts[i2];

                Vector3 bpNorm = Vector3.Cross(bp1 - bp0, bp2 - bp0);
                if (bpNorm.sqrMagnitude > 1e-10f) bpNorm.Normalize();
                else bpNorm = Vector3.forward;

                Vector3 u0 = MapPointBpToUnity(bp0);
                Vector3 u1 = MapPointBpToUnity(bp1);
                Vector3 u2 = MapPointBpToUnity(bp2);

                // Reverse winding [i0, i2, i1] because det(MapPointBpToUnity) = -1
                Vector3 un0 = u0;
                Vector3 un1 = u2;
                Vector3 un2 = u1;

                Vector3 uNorm = Vector3.Cross(un1 - un0, un2 - un0);
                if (uNorm.sqrMagnitude > 1e-10f) uNorm.Normalize();
                else uNorm = Vector3.up;

                int baseIdx = ti * 3;
                outVerts[baseIdx] = un0;
                outVerts[baseIdx + 1] = un1;
                outVerts[baseIdx + 2] = un2;

                outNormals[baseIdx] = uNorm;
                outNormals[baseIdx + 1] = uNorm;
                outNormals[baseIdx + 2] = uNorm;

                outTris[baseIdx] = baseIdx;
                outTris[baseIdx + 1] = baseIdx + 1;
                outTris[baseIdx + 2] = baseIdx + 2;

                float vCenter = (matId * 16f + 8f) / AtlasHeight;
                if (matId == 7) // Hazard stripes
                {
                    float uA = 0.5f + (bp0.x + bp0.y + bp0.z) * 0.24f;
                    float uB = 0.5f + (bp2.x + bp2.y + bp2.z) * 0.24f;
                    float uC = 0.5f + (bp1.x + bp1.y + bp1.z) * 0.24f;
                    outUvs[baseIdx] = new Vector2(Mathf.Clamp(uA, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 1] = new Vector2(Mathf.Clamp(uB, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 2] = new Vector2(Mathf.Clamp(uC, 0.03f, 0.97f), vCenter);
                }
                else
                {
                    float lightScore = ComputeFacetShadeUnit(matId, bpNorm);
                    int col = Mathf.Clamp(Mathf.RoundToInt(lightScore * 15f), 0, 15);
                    float uCenter = (col * 16f + 8f) / AtlasWidth;
                    var uvConst = new Vector2(uCenter, vCenter);
                    outUvs[baseIdx] = uvConst;
                    outUvs[baseIdx + 1] = uvConst;
                    outUvs[baseIdx + 2] = uvConst;
                }

                ti++;
            }

            var mesh = new Mesh();
            mesh.name = $"AEDrone_{modelId}_{nodeName}";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)outVerts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)outNormals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)outUvs);
            mesh.SetTriangles((Il2CppStructArray<int>)outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float ComputeFacetShadeUnit(int matId, Vector3 bpNorm)
        {
            if (matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 15 || matId == 18 || matId == 21)
                return 1.0f;
            float ndotl = Mathf.Clamp01(Vector3.Dot(bpNorm, KeyLightDirBp));
            float ndotrim = Mathf.Clamp01(Vector3.Dot(bpNorm, RimLightDirBp));
            float hemi = 0.5f + 0.5f * bpNorm.z;
            float raw = 0.26f * hemi + 0.52f * ndotl + 0.22f * ndotrim;
            return Mathf.Clamp01(raw);
        }

        private static Vector3 MapPointBpToUnity(Vector3 bp)
        {
            return new Vector3(-bp.x, bp.z, -bp.y);
        }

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

        private static Drone3DLiveryAtlas BuildLiveryAtlas(string id, JsonElement livEl)
        {
            Color32 ReadRgb(string key, Color32 def)
            {
                if (!livEl.TryGetProperty(key, out var cEl) || cEl.GetArrayLength() < 3) return def;
                return new Color32((byte)cEl[0].GetInt32(), (byte)cEl[1].GetInt32(), (byte)cEl[2].GetInt32(), 255);
            }

            bool isDark = string.Equals(id, "obsidian_guard", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(id, "iron_order", StringComparison.OrdinalIgnoreCase);

            var cols = new Color32[MaxMatCount];
            cols[0] = ReadRgb("armor_main", new Color32(71, 77, 58, 255));
            cols[1] = ReadRgb("armor_light", new Color32(95, 102, 77, 255));
            cols[2] = ReadRgb("armor_dark", new Color32(45, 49, 38, 255));
            cols[3] = ReadRgb("frame", new Color32(39, 43, 48, 255));
            cols[4] = ReadRgb("chrome", new Color32(164, 174, 186, 255));
            cols[5] = ReadRgb("brass", new Color32(182, 134, 54, 255));
            cols[6] = ReadRgb("trim", new Color32(196, 144, 42, 255));
            cols[7] = ReadRgb("hazard_a", new Color32(204, 148, 38, 255));
            Color32 hazardB = ReadRgb("hazard_b", new Color32(26, 28, 31, 255));
            cols[8] = ReadRgb("glow_visor", new Color32(252, 182, 54, 255));
            cols[9] = new Color32(255, 240, 158, 255); // glow_lamp (lit)
            cols[10] = ReadRgb("glow_core", new Color32(64, 218, 246, 255));
            cols[11] = ReadRgb("rocket_tip", new Color32(182, 48, 40, 255));
            cols[12] = ReadRgb("bore", new Color32(16, 18, 21, 255));
            cols[13] = new Color32(255, 206, 72, 255); // muzzle_flash
            cols[14] = ReadRgb("skin", new Color32(210, 166, 132, 255));
            cols[15] = new Color32(72, 234, 255, 255);  // energy_cyan
            cols[16] = new Color32(92, 232, 74, 255);   // acid_green
            cols[17] = new Color32(255, 136, 38, 255);  // plasma_orange
            cols[18] = new Color32(255, 58, 64, 255);   // laser_red
            cols[19] = new Color32(212, 218, 226, 255); // white_armor
            cols[20] = cols[6];                         // rotor_tip
            cols[21] = new Color32(30, 245, 110, 255);  // lamp_green (emissive emerald)

            Color32 specTint = ReadRgb("spec_tint", new Color32(222, 228, 212, 255));

            var pixels = new Color32[AtlasWidth * AtlasHeight];
            var bgFill = new Color32(32, 34, 38, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bgFill;

            float amb = isDark ? 0.52f : 0.45f;
            float span = isDark ? 0.72f : 0.66f;

            for (int matId = 0; matId < MaxMatCount; matId++)
            {
                int y0 = matId * 16;
                int y1 = y0 + 16;

                if (matId == 7)
                {
                    for (int x = 0; x < AtlasWidth; x++)
                    {
                        bool useA = ((x / 8) % 2) == 0;
                        Color32 c = useA ? cols[7] : hazardB;
                        for (int y = y0; y < y1; y++) pixels[y * AtlasWidth + x] = c;
                    }
                    continue;
                }

                bool isEmissive = matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 15 || matId == 18 || matId == 21;
                Color32 src = cols[matId];

                for (int col = 0; col < 16; col++)
                {
                    float u = col / 15f;
                    float mul = isEmissive ? 1.0f : (amb + span * u);
                    float spec = (!isEmissive && (matId == 4 || matId == 5 || matId == 6))
                        ? Mathf.Pow(u, 6f) * 38f
                        : Mathf.Pow(u, 8f) * 14f;

                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(src.r * mul + specTint.r * (spec / 255f)), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(src.g * mul + specTint.g * (spec / 255f)), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(src.b * mul + specTint.b * (spec / 255f)), 0, 255);
                    var cellCol = new Color32(r, g, b, 255);

                    int x0 = col * 16;
                    for (int y = y0; y < y1; y++)
                    {
                        int rowStart = y * AtlasWidth + x0;
                        for (int px = 0; px < 16; px++)
                            pixels[rowStart + px] = cellCol;
                    }
                }
            }

            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false);
            tex.name = "AEDroneAtlas_" + id;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);

            Shader sh = GetUnlitMeshShader();
            Material mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = "AEDrone3DMat_" + id;
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);

            return new Drone3DLiveryAtlas
            {
                Id = id,
                AtlasTexture = tex,
                SharedMeshMaterial = mat,
            };
        }
    }

    internal sealed class Drone3DRigInstance
    {
        private sealed class RotorRuntime
        {
            public Mesh RotorMesh;
            public Vector3 PivotLocal;
            public Quaternion BaseTilt;
            public float SpinDir;
            public float Speed;
        }

        private static int s_camCacheFrame = -1;
        private static bool s_camBoundsValid;
        private static Vector2 s_camCenter;
        private static Vector2 s_camHalfExtents;

        private readonly int _stageSlot;
        private readonly RenderTexture _rt;
        private readonly Material _sharedMeshMat;
        private readonly Matrix4x4 _viewMatrix;
        private readonly Matrix4x4 _projMatrix;

        private readonly Mesh _hullMesh;
        private readonly Mesh _payloadMesh;
        private readonly Mesh _lampGreenMesh;
        private readonly Mesh _lampRedMesh;
        private readonly Mesh _radarMesh;
        private readonly Vector3 _radarPivotLocal;
        private readonly RotorRuntime[] _rotors;

        private readonly GameObject _quadGo;
        private readonly MeshRenderer _quadMr;
        private readonly Material _quadMat;

        private float _nextRenderTime = -1f;
        private readonly float _renderInterval;
        private bool _lampExpired;
        private bool _lastLampExpired;
        private bool _hasRenderedOnce;
        private Quaternion _lastBodyRot = Quaternion.identity;
        private float _lastRotorSpinDeg;
        private float _lastRadarYawDeg;
        private bool _lastPayloadVis;
        private int _lastScreenW = -1;
        private int _lastScreenH = -1;
        private bool _disposed;

        public GameObject QuadGameObject => _quadGo;

        private Drone3DRigInstance(
            int stageSlot,
            RenderTexture rt,
            Material sharedMeshMat,
            Matrix4x4 viewMatrix,
            Matrix4x4 projMatrix,
            Mesh hullMesh,
            Mesh payloadMesh,
            Mesh lampGreenMesh,
            Mesh lampRedMesh,
            Mesh radarMesh,
            Vector3 radarPivotLocal,
            RotorRuntime[] rotors,
            GameObject quadGo,
            MeshRenderer quadMr,
            Material quadMat,
            float renderInterval)
        {
            _stageSlot = stageSlot;
            _rt = rt;
            _sharedMeshMat = sharedMeshMat;
            _viewMatrix = viewMatrix;
            _projMatrix = projMatrix;
            _hullMesh = hullMesh;
            _payloadMesh = payloadMesh;
            _lampGreenMesh = lampGreenMesh;
            _lampRedMesh = lampRedMesh;
            _radarMesh = radarMesh;
            _radarPivotLocal = radarPivotLocal;
            _rotors = rotors ?? Array.Empty<RotorRuntime>();
            _quadGo = quadGo;
            _quadMr = quadMr;
            _quadMat = quadMat;
            _renderInterval = renderInterval;
        }

        internal static Drone3DRigInstance TryCreate(
            string modelId,
            string liveryId,
            Transform worldParent,
            float worldQuadSize,
            float orthoHalfSize,
            float camFocusOffsetY,
            int rtPixels = 192,
            float renderInterval = 0.032f,
            Vector3 quadLocalPos = default)
        {
            if (worldParent == null) return null;
            if (!Drone3DBlueprintLibrary.TryGetModelAndLivery(modelId, liveryId, out var model, out var livery))
                return null;
            if (livery == null || livery.SharedMeshMaterial == null) return null;

            model.Submeshes.TryGetValue("hull", out var hullMesh);
            if (hullMesh == null) return null;

            model.Submeshes.TryGetValue("payload", out var payloadMesh);
            model.Submeshes.TryGetValue("lamp_green", out var lampGreenMesh);
            model.Submeshes.TryGetValue("lamp_red", out var lampRedMesh);
            model.Submeshes.TryGetValue("radar_bar", out var radarMesh);

            var rotorList = new List<RotorRuntime>(model.Rotors.Count);
            for (int i = 0; i < model.Rotors.Count; i++)
            {
                var rj = model.Rotors[i];
                if (!model.Submeshes.TryGetValue(rj.NodeName, out var rMesh) || rMesh == null) continue;
                rotorList.Add(new RotorRuntime
                {
                    RotorMesh = rMesh,
                    PivotLocal = rj.PivotLocal,
                    BaseTilt = rj.BaseTilt,
                    SpinDir = rj.SpinDir,
                    Speed = rj.Speed,
                });
            }

            int slot = Drone3DBlueprintLibrary.RentStageSlot();
            Drone3DBlueprintLibrary.ComputeOffscreenStageMatrices(orthoHalfSize, camFocusOffsetY, out var viewMat, out var projMat);

            var rt = new RenderTexture(rtPixels, rtPixels, 16, RenderTextureFormat.ARGB32);
            rt.name = $"AEDroneRT_{modelId}_{slot}";
            rt.filterMode = FilterMode.Point;
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.antiAliasing = 1;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();

            var quadGo = new GameObject($"AE_Drone3DQuad_{modelId}");
            quadGo.hideFlags = HideFlags.HideAndDontSave;
            quadGo.transform.SetParent(worldParent, false);
            quadGo.transform.localPosition = quadLocalPos;
            quadGo.transform.localRotation = Quaternion.identity;
            quadGo.transform.localScale = new Vector3(worldQuadSize, worldQuadSize, 1f);

            var quadMf = quadGo.AddComponent<MeshFilter>();
            quadMf.sharedMesh = Drone3DBlueprintLibrary.GetOrCreateUnitQuadMesh();

            var quadSh = Drone3DBlueprintLibrary.GetQuadSpriteShader();
            Material quadMat = quadSh != null ? new Material(quadSh) : new Material(Shader.Find("Standard"));
            quadMat.name = $"AEDroneQuadMat_{modelId}_{slot}";
            quadMat.hideFlags = HideFlags.HideAndDontSave;
            quadMat.color = Color.white;
            quadMat.mainTexture = rt;
            if (quadMat.HasProperty("_BaseMap")) quadMat.SetTexture("_BaseMap", rt);

            var quadMr = quadGo.AddComponent<MeshRenderer>();
            quadMr.sharedMaterial = quadMat;
            quadMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadMr.receiveShadows = false;

            return new Drone3DRigInstance(
                slot,
                rt,
                livery.SharedMeshMaterial,
                viewMat,
                projMat,
                hullMesh,
                payloadMesh,
                lampGreenMesh,
                lampRedMesh,
                radarMesh,
                model.RadarPivotLocal,
                rotorList.ToArray(),
                quadGo,
                quadMr,
                quadMat,
                renderInterval);
        }

        private static bool IsPositionNearMainCameraView(Vector3 worldPos, float margin)
        {
            int frame = Time.frameCount;
            if (s_camCacheFrame != frame)
            {
                s_camCacheFrame = frame;
                s_camBoundsValid = false;
                try
                {
                    Camera mainCam = CameraControl.mainCam ?? Camera.main;
                    if (mainCam != null && mainCam.orthographic && mainCam.orthographicSize > 0.1f)
                    {
                        Vector3 cp = mainCam.transform.position;
                        float hh = mainCam.orthographicSize;
                        float hw = hh * Mathf.Max(0.5f, mainCam.aspect);
                        s_camCenter = new Vector2(cp.x, cp.y);
                        s_camHalfExtents = new Vector2(hw, hh);
                        s_camBoundsValid = true;
                    }
                }
                catch { s_camBoundsValid = false; }
            }
            if (!s_camBoundsValid) return true;
            return Mathf.Abs(worldPos.x - s_camCenter.x) <= s_camHalfExtents.x + margin
                && Mathf.Abs(worldPos.y - s_camCenter.y) <= s_camHalfExtents.y + margin;
        }

        private void RasterizeToRenderTexture(Quaternion bodyRot, float rotorSpinDeg, float radarYawDeg, bool payloadVisible)
        {
            if (_disposed || _rt == null || _sharedMeshMat == null) return;
            if (!_rt.IsCreated()) _rt.Create();

            var cmd = Drone3DBlueprintLibrary.GetSharedRasterCommandBuffer();
            if (cmd == null) return;

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                Matrix4x4 bodyMat = Matrix4x4.TRS(Vector3.zero, bodyRot, Vector3.one);
                if (_hullMesh != null)
                    cmd.DrawMesh(_hullMesh, bodyMat, _sharedMeshMat, 0, 0);

                if (payloadVisible && _payloadMesh != null)
                    cmd.DrawMesh(_payloadMesh, bodyMat, _sharedMeshMat, 0, 0);

                Mesh lampMesh = _lampExpired ? _lampRedMesh : _lampGreenMesh;
                if (lampMesh != null)
                    cmd.DrawMesh(lampMesh, bodyMat, _sharedMeshMat, 0, 0);

                if (_radarMesh != null)
                {
                    Matrix4x4 radarMat = bodyMat * Matrix4x4.TRS(_radarPivotLocal, Quaternion.Euler(0f, -radarYawDeg, 0f), Vector3.one);
                    cmd.DrawMesh(_radarMesh, radarMat, _sharedMeshMat, 0, 0);
                }

                for (int i = 0; i < _rotors.Length; i++)
                {
                    var r = _rotors[i];
                    if (r.RotorMesh == null) continue;
                    Quaternion rRot = r.BaseTilt * Quaternion.Euler(0f, -rotorSpinDeg * r.SpinDir * r.Speed, 0f);
                    Matrix4x4 rotorMat = bodyMat * Matrix4x4.TRS(r.PivotLocal, rRot, Vector3.one);
                    cmd.DrawMesh(r.RotorMesh, rotorMat, _sharedMeshMat, 0, 0);
                }

                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }

            _hasRenderedOnce = true;
            _lastBodyRot = bodyRot;
            _lastRotorSpinDeg = rotorSpinDeg;
            _lastRadarYawDeg = radarYawDeg;
            _lastPayloadVis = payloadVisible;
            _lastLampExpired = _lampExpired;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
        }

        internal void SetStatusLampExpired(bool expired, bool forceRender = true)
        {
            if (_disposed) return;
            _lampExpired = expired;
            if (forceRender)
            {
                Quaternion rot = _hasRenderedOnce
                    ? _lastBodyRot
                    : Quaternion.LookRotation(new Vector3(0.55f, 0f, -0.83f).normalized, Vector3.up);
                RasterizeToRenderTexture(rot, _lastRotorSpinDeg, _lastRadarYawDeg, _lastPayloadVis);
            }
        }

        internal void SetActive(bool active)
        {
            if (_disposed) return;
            if (_quadGo != null && _quadGo.activeSelf != active) _quadGo.SetActive(active);
        }

        internal void SetQuadLocalPosition(Vector3 localPos)
        {
            if (_disposed || _quadGo == null) return;
            _quadGo.transform.localPosition = localPos;
        }

        internal void SyncSorting(int worldLayer, int sortingLayerId, int sortingOrder)
        {
            if (_disposed || _quadGo == null || _quadMr == null) return;
            if (_quadGo.layer != worldLayer) _quadGo.layer = worldLayer;
            if (_quadMr.sortingLayerID != sortingLayerId) _quadMr.sortingLayerID = sortingLayerId;
            if (_quadMr.sortingOrder != sortingOrder) _quadMr.sortingOrder = sortingOrder;
        }

        internal void UpdatePoseAndRender(
            Vector2 headingDir2D,
            float forwardPitchDeg,
            float bankRollDeg,
            float rotorSpinDeg,
            float radarYawDeg,
            bool payloadVisible,
            float unscaledNow,
            bool forceRenderNow = false)
        {
            if (_disposed || _rt == null) return;

            // Cancel any 2D parent rotation on the world Quad so the 3D projection never warps or spins sideways in 2D
            if (_quadGo != null && _quadGo.transform.parent != null)
            {
                _quadGo.transform.rotation = Quaternion.identity;
            }

            Vector3 fwd = new Vector3(headingDir2D.x, 0f, headingDir2D.y);
            if (fwd.sqrMagnitude < 1e-5f) fwd = new Vector3(0.55f, 0f, -0.83f);
            fwd.Normalize();

            Quaternion bodyRot = Quaternion.LookRotation(fwd, Vector3.up)
                               * Quaternion.Euler(forwardPitchDeg, 0f, bankRollDeg);

            bool rtLost = !_rt.IsCreated() || _lastScreenW != Screen.width || _lastScreenH != Screen.height;
            bool poseUnchanged = _hasRenderedOnce
                              && !rtLost
                              && payloadVisible == _lastPayloadVis
                              && _lampExpired == _lastLampExpired
                              && Quaternion.Angle(bodyRot, _lastBodyRot) < 0.15f
                              && Mathf.Abs(Mathf.DeltaAngle(rotorSpinDeg, _lastRotorSpinDeg)) < 0.6f
                              && Mathf.Abs(Mathf.DeltaAngle(radarYawDeg, _lastRadarYawDeg)) < 0.6f;

            if (!forceRenderNow && poseUnchanged) return;

            if (!forceRenderNow && _hasRenderedOnce && !rtLost && _quadGo != null)
            {
                if (!IsPositionNearMainCameraView(_quadGo.transform.position, 4.5f))
                    return;
            }

            if (forceRenderNow || rtLost || unscaledNow >= _nextRenderTime)
            {
                _nextRenderTime = unscaledNow + _renderInterval;
                RasterizeToRenderTexture(bodyRot, rotorSpinDeg, radarYawDeg, payloadVisible);
            }
        }

        internal void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_quadGo != null) UnityEngine.Object.Destroy(_quadGo);
            if (_quadMat != null) UnityEngine.Object.Destroy(_quadMat);
            if (_rt != null)
            {
                try { _rt.Release(); } catch { }
                UnityEngine.Object.Destroy(_rt);
            }
            Drone3DBlueprintLibrary.ReturnStageSlot(_stageSlot);
        }
    }
}
