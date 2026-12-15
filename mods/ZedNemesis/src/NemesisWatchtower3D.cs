using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedNemesis
{
    internal enum WatchtowerLampMode : byte
    {
        Off = 0,
        On = 1,
        Alarm = 2,
    }

    internal enum WatchtowerBeaconMode : byte
    {
        Off = 0,
        Amber = 1,
        Red = 2,
    }

    internal static class NemesisWatchtower3DLibrary
    {
        private const int AtlasWidth = 256;
        private const int AtlasHeight = 512;
        private const int MaxMatCount = 21;

        internal const float CameraPitchDeg = 48f;
        internal const float MountOffsetY = 7.812f;
        internal const float FocusOffsetY = 0.42f;
        internal const float OrthoHalfSize = 1.15f;
        internal const float WorldQuadSize = 2.12f;
        internal const int RtPixels = 128;

        private static readonly Vector3 KeyLightDirBp = new Vector3(-0.52f, -0.46f, 0.72f).normalized;
        private static readonly Vector3 RimLightDirBp = new Vector3(0.62f, 0.36f, 0.56f).normalized;

        private static bool _loadAttempted;
        private static bool _loaded;

        private static readonly Dictionary<string, Mesh> Submeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        private static Vector3 _yawPivotUnity;
        private static Vector3 _pitchPivotUnity;
        private static Vector3 _lampMouthLocalUnity;

        private static Texture2D _atlasTex;
        private static Shader _meshShader;
        private static Material _emissiveMeshMat;
        private static Shader _quadShader;
        private static Mesh _unitQuadMesh;

        private static GameObject _matrixHelperGo;
        private static Camera _matrixHelperCam;
        private static CommandBuffer _sharedRasterCmd;
        private static Matrix4x4 _stageViewMatrix;
        private static Matrix4x4 _stageProjMatrix;
        private static bool _matricesReady;

        private static int _nextSlot = 1;
        private static readonly Queue<int> _freeSlots = new Queue<int>();

        internal static Vector3 YawPivotUnity => _yawPivotUnity;
        internal static Vector3 PitchPivotUnity => _pitchPivotUnity;
        internal static Vector3 LampMouthLocalUnity => _lampMouthLocalUnity;

        internal static int RentSlot()
        {
            if (_freeSlots.Count > 0) return _freeSlots.Dequeue();
            return _nextSlot++;
        }

        internal static void ReturnSlot(int slot)
        {
            if (slot > 0) _freeSlots.Enqueue(slot);
        }

        internal static CommandBuffer GetSharedRasterCommandBuffer()
        {
            if (_sharedRasterCmd == null)
            {
                _sharedRasterCmd = new CommandBuffer();
                _sharedRasterCmd.name = "NemesisWatchtower3DRaster";
            }
            return _sharedRasterCmd;
        }

        internal static void GetStageMatrices(out Matrix4x4 viewMatrix, out Matrix4x4 projMatrix)
        {
            if (!_matricesReady || _matrixHelperCam == null || _matrixHelperGo == null)
            {
                float pitchRad = CameraPitchDeg * Mathf.Deg2Rad;
                Vector3 camPos = new Vector3(0f, FocusOffsetY + 14f * Mathf.Sin(pitchRad), -14f * Mathf.Cos(pitchRad));
                Quaternion camRot = Quaternion.Euler(CameraPitchDeg, 0f, 0f);

                if (_matrixHelperGo == null)
                {
                    _matrixHelperGo = new GameObject("Nemesis_Watchtower3DMatrixHelper");
                    _matrixHelperGo.hideFlags = HideFlags.HideAndDontSave;
                    UnityEngine.Object.DontDestroyOnLoad(_matrixHelperGo);
                    _matrixHelperGo.SetActive(false);
                }

                _matrixHelperCam = _matrixHelperGo.GetComponent<Camera>() ?? _matrixHelperGo.AddComponent<Camera>();
                _matrixHelperCam.enabled = false;
                _matrixHelperCam.cullingMask = 0;
                _matrixHelperCam.orthographic = true;
                _matrixHelperCam.orthographicSize = OrthoHalfSize;
                _matrixHelperCam.aspect = 1.0f;
                _matrixHelperCam.nearClipPlane = 0.5f;
                _matrixHelperCam.farClipPlane = 45f;

                _matrixHelperGo.transform.position = camPos;
                _matrixHelperGo.transform.rotation = camRot;

                _stageViewMatrix = _matrixHelperCam.worldToCameraMatrix;
                // CommandBuffer.SetViewProjectionMatrices requires raw OpenGL projectionMatrix;
                // GfxDevice handles vertical flip + reverse-Z + culling automatically when targeting a RenderTexture.
                _stageProjMatrix = _matrixHelperCam.projectionMatrix;
                _matricesReady = true;
            }

            viewMatrix = _stageViewMatrix;
            projMatrix = _stageProjMatrix;
        }

        internal static bool EnsureReady(
            out Material emissiveMat,
            out Texture2D atlasTex,
            out Shader meshShader)
        {
            emissiveMat = _emissiveMeshMat;
            atlasTex = _atlasTex;
            meshShader = _meshShader;

            if (_loaded && emissiveMat != null && atlasTex != null && Submeshes.Count > 0)
                return true;
            if (_loadAttempted) return false;
            _loadAttempted = true;

            try
            {
                string[] candidates =
                {
                    Path.Combine(ZedNemesisPlugin.ModDirectory ?? "", "assets", "watchtower_3d_blueprint.json"),
                    Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "ZedNemesis", "assets", "watchtower_3d_blueprint.json"),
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
                    ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到 watchtower_3d_blueprint.json，探照灯哨塔回退 2D 精灵显示。");
                    return false;
                }

                string json = File.ReadAllText(bpPath, System.Text.Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (!root.TryGetProperty("liveries", out var livsEl) ||
                    !livsEl.TryGetProperty("iron_order_tower", out var livEl))
                    return false;

                (_atlasTex, _meshShader, _emissiveMeshMat) = BuildAtlasAndTemplateMaterial(livEl);
                if (_atlasTex == null || _emissiveMeshMat == null) return false;

                _yawPivotUnity = MapPointBpToUnity(new Vector3(0f, 0f, 0.14f));
                _pitchPivotUnity = MapPointBpToUnity(new Vector3(0f, 0f, 0.65f));
                _lampMouthLocalUnity = MapPointBpToUnity(new Vector3(0f, -0.53f, 0f));

                if (root.TryGetProperty("joints", out var jointsEl))
                {
                    if (jointsEl.TryGetProperty("yaw_pivot", out var yp) && yp.GetArrayLength() >= 3)
                        _yawPivotUnity = MapPointBpToUnity(new Vector3(yp[0].GetSingle(), yp[1].GetSingle(), yp[2].GetSingle()));
                    if (jointsEl.TryGetProperty("pitch_pivot", out var pp) && pp.GetArrayLength() >= 3)
                        _pitchPivotUnity = MapPointBpToUnity(new Vector3(pp[0].GetSingle(), pp[1].GetSingle(), pp[2].GetSingle()));
                    if (jointsEl.TryGetProperty("lamp_mouth_local", out var mp) && mp.GetArrayLength() >= 3)
                        _lampMouthLocalUnity = MapPointBpToUnity(new Vector3(mp[0].GetSingle(), mp[1].GetSingle(), mp[2].GetSingle()));
                }

                Submeshes.Clear();
                if (!root.TryGetProperty("submeshes", out var subsEl)) return false;
                foreach (var smProp in subsEl.EnumerateObject())
                {
                    var mesh = BuildSubmeshUnityMesh(smProp.Name, smProp.Value);
                    if (mesh != null) Submeshes[smProp.Name] = mesh;
                }

                _loaded = Submeshes.ContainsKey("tower_base") &&
                          Submeshes.ContainsKey("turret_yaw") &&
                          Submeshes.ContainsKey("lamp_housing") &&
                          Submeshes.ContainsKey("tower_ruined");

                if (_loaded)
                {
                    ZedNemesisPlugin.LogSource?.LogInfo(
                        $"[ZedNemesis] 3D 实时旋转探照灯哨塔蓝图加载成功（{Submeshes.Count} 个子网格）！");
                }

                emissiveMat = _emissiveMeshMat;
                atlasTex = _atlasTex;
                meshShader = _meshShader;
                return _loaded;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 加载 3D 哨塔蓝图异常: " + ex.Message);
                return false;
            }
        }

        internal static bool TryGetSubmesh(string nodeName, out Mesh mesh)
        {
            return Submeshes.TryGetValue(nodeName, out mesh) && mesh != null;
        }

        internal static Material CreateInstanceBodyMaterial()
        {
            if (_atlasTex == null) return null;
            Shader sh = _meshShader ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            var mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = "NemesisWatchtowerBodyMat";
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            mat.mainTexture = _atlasTex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _atlasTex);
            return mat;
        }

        internal static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "NemesisWatchtowerQuad";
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

        private static Vector3 MapPointBpToUnity(Vector3 bp) => new Vector3(-bp.x, bp.z, -bp.y);

        private static Mesh BuildSubmeshUnityMesh(string nodeName, JsonElement smEl)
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

                // Mirror winding flip to preserve outward facing after MapPointBpToUnity (det = -1)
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
                    bool emissive = matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 17 || matId == 18;
                    float ndotl = Mathf.Clamp01(Vector3.Dot(bpNorm, KeyLightDirBp));
                    float ndotrim = Mathf.Clamp01(Vector3.Dot(bpNorm, RimLightDirBp));
                    float hemi = 0.5f + 0.5f * bpNorm.z;
                    float score = emissive ? 1.0f : Mathf.Clamp01(0.28f * hemi + 0.50f * ndotl + 0.22f * ndotrim);
                    int col = Mathf.Clamp(Mathf.RoundToInt(score * 15f), 0, 15);
                    var uvConst = new Vector2((col * 16f + 8f) / AtlasWidth, vCenter);
                    outUvs[bIdx] = uvConst; outUvs[bIdx + 1] = uvConst; outUvs[bIdx + 2] = uvConst;
                }
                ti++;
            }

            var mesh = new Mesh();
            mesh.name = "NemesisWatchtower_" + nodeName;
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)outVerts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)outNormals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)outUvs);
            mesh.SetTriangles((Il2CppStructArray<int>)outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static (Texture2D, Shader, Material) BuildAtlasAndTemplateMaterial(JsonElement livEl)
        {
            Color32 ReadRgb(string key, Color32 def)
            {
                if (!livEl.TryGetProperty(key, out var cEl) || cEl.GetArrayLength() < 3) return def;
                return new Color32((byte)cEl[0].GetInt32(), (byte)cEl[1].GetInt32(), (byte)cEl[2].GetInt32(), 255);
            }

            var cols = new Color32[MaxMatCount];
            cols[0] = ReadRgb("armor_main", new Color32(82, 88, 94, 255));
            cols[1] = ReadRgb("armor_light", new Color32(114, 120, 124, 255));
            cols[2] = ReadRgb("armor_dark", new Color32(46, 50, 56, 255));
            cols[3] = ReadRgb("frame", new Color32(35, 39, 44, 255));
            cols[4] = ReadRgb("chrome", new Color32(158, 168, 176, 255));
            cols[5] = ReadRgb("brass", new Color32(188, 134, 56, 255));
            cols[6] = ReadRgb("trim", new Color32(162, 46, 44, 255));
            cols[7] = ReadRgb("hazard_a", new Color32(204, 152, 46, 255));
            Color32 hazardB = ReadRgb("hazard_b", new Color32(26, 28, 32, 255));
            cols[8] = ReadRgb("glow_visor", new Color32(255, 62, 58, 255));
            cols[9] = ReadRgb("glow_lamp", new Color32(255, 244, 198, 255));
            cols[10] = ReadRgb("glow_core", new Color32(92, 224, 246, 255));
            cols[11] = ReadRgb("rocket_tip", new Color32(176, 48, 44, 255));
            cols[12] = ReadRgb("bore", new Color32(16, 18, 22, 255));
            cols[13] = ReadRgb("muzzle_flash", new Color32(255, 206, 92, 255));
            cols[14] = ReadRgb("skin", new Color32(168, 136, 108, 255));
            cols[15] = ReadRgb("armor_main", new Color32(82, 88, 94, 255));
            cols[16] = ReadRgb("glass_off", new Color32(58, 72, 82, 255));
            cols[17] = ReadRgb("beacon_amber", new Color32(255, 174, 42, 255));
            cols[18] = ReadRgb("alarm_red", new Color32(255, 48, 42, 255));
            cols[19] = ReadRgb("concrete", new Color32(118, 120, 112, 255));
            cols[20] = ReadRgb("wreck_char", new Color32(34, 32, 31, 255));
            Color32 specTint = ReadRgb("spec_tint", new Color32(220, 228, 236, 255));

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

                bool emissive = matId == 8 || matId == 9 || matId == 10 || matId == 13 || matId == 17 || matId == 18;
                Color32 src = cols[matId];
                for (int col = 0; col < 16; col++)
                {
                    float u = col / 15f;
                    float mul = emissive ? 1.0f : (0.50f + 0.72f * u);
                    float spec = (!emissive && (matId == 4 || matId == 5)) ? Mathf.Pow(u, 6f) * 34f : Mathf.Pow(u, 8f) * 12f;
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
            tex.name = "NemesisWatchtowerAtlas";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Unlit/Texture")
                     ?? Shader.Find("Sprites/Default");
            Material emMat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            emMat.name = "NemesisWatchtowerEmissiveMat";
            emMat.hideFlags = HideFlags.HideAndDontSave;
            emMat.color = Color.white;
            if (emMat.HasProperty("_BaseColor")) emMat.SetColor("_BaseColor", Color.white);
            if (emMat.HasProperty("_Surface")) emMat.SetFloat("_Surface", 0f);
            if (emMat.HasProperty("_ZWrite")) emMat.SetInt("_ZWrite", 1);
            if (emMat.HasProperty("_Cull")) emMat.SetInt("_Cull", 2);
            emMat.mainTexture = tex;
            if (emMat.HasProperty("_BaseMap")) emMat.SetTexture("_BaseMap", tex);

            return (tex, sh, emMat);
        }
    }

    internal sealed class NemesisWatchtowerRig3D
    {
        private readonly int _slot;
        private readonly RenderTexture _rt;
        private readonly Material _instanceBodyMat;
        private readonly Material _emissiveMat;
        private readonly Matrix4x4 _viewMatrix;
        private readonly Matrix4x4 _projMatrix;

        private readonly GameObject _quadGo;
        private readonly MeshRenderer _quadMr;
        private readonly Material _quadMat;

        private bool _hasRenderedOnce;
        private float _lastYawDeg = -999f;
        private float _lastPitchDeg = -999f;
        private WatchtowerLampMode _lastLampMode = (WatchtowerLampMode)255;
        private WatchtowerBeaconMode _lastBeaconMode = (WatchtowerBeaconMode)255;
        private bool _lastRuined;
        private bool _lastHitFlash;
        private float _lastAmbientIntensity = -1f;
        private float _nextRenderTime = -1f;
        private int _lastScreenW = -1;
        private int _lastScreenH = -1;
        private float _lastAlpha = 1f;
        private bool _disposed;

        private static int _camCacheFrame = -1;
        private static bool _camBoundsValid;
        private static Vector2 _camCenter;
        private static Vector2 _camHalfExtents;

        private NemesisWatchtowerRig3D(
            int slot,
            RenderTexture rt,
            Material instanceBodyMat,
            Material emissiveMat,
            Matrix4x4 viewMatrix,
            Matrix4x4 projMatrix,
            GameObject quadGo,
            MeshRenderer quadMr,
            Material quadMat)
        {
            _slot = slot;
            _rt = rt;
            _instanceBodyMat = instanceBodyMat;
            _emissiveMat = emissiveMat;
            _viewMatrix = viewMatrix;
            _projMatrix = projMatrix;
            _quadGo = quadGo;
            _quadMr = quadMr;
            _quadMat = quadMat;
        }

        internal static NemesisWatchtowerRig3D TryCreate(Transform worldParent)
        {
            if (worldParent == null) return null;
            if (!NemesisWatchtower3DLibrary.EnsureReady(out var emMat, out _, out _))
                return null;

            Material bodyMat = NemesisWatchtower3DLibrary.CreateInstanceBodyMaterial();
            if (bodyMat == null) return null;

            int slot = NemesisWatchtower3DLibrary.RentSlot();
            NemesisWatchtower3DLibrary.GetStageMatrices(out var viewMat, out var projMat);

            int rtPx = NemesisWatchtower3DLibrary.RtPixels;
            var rt = new RenderTexture(rtPx, rtPx, 16, RenderTextureFormat.ARGB32);
            rt.name = $"NemesisWatchtowerRT_{slot}";
            rt.filterMode = FilterMode.Point;
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.antiAliasing = 1;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();

            float pitchRad = NemesisWatchtower3DLibrary.CameraPitchDeg * Mathf.Deg2Rad;
            float quadLocalY = NemesisWatchtower3DLibrary.MountOffsetY + NemesisWatchtower3DLibrary.FocusOffsetY * Mathf.Cos(pitchRad);

            var quadGo = new GameObject($"NemesisWatchtower3DQuad_{slot}");
            quadGo.hideFlags = HideFlags.HideAndDontSave;
            quadGo.transform.SetParent(worldParent, false);
            quadGo.transform.localPosition = new Vector3(0f, quadLocalY, 0f);
            quadGo.transform.localRotation = Quaternion.identity;
            quadGo.transform.localScale = new Vector3(
                NemesisWatchtower3DLibrary.WorldQuadSize,
                NemesisWatchtower3DLibrary.WorldQuadSize,
                1f);

            var quadMf = quadGo.AddComponent<MeshFilter>();
            quadMf.sharedMesh = NemesisWatchtower3DLibrary.GetOrCreateUnitQuadMesh();

            Shader quadSh = NemesisWatchtower3DLibrary.GetQuadShader();
            Material quadMat = quadSh != null ? new Material(quadSh) : new Material(Shader.Find("Standard"));
            quadMat.name = $"NemesisWatchtowerQuadMat_{slot}";
            quadMat.hideFlags = HideFlags.HideAndDontSave;
            quadMat.color = Color.white;
            quadMat.mainTexture = rt;
            if (quadMat.HasProperty("_BaseMap")) quadMat.SetTexture("_BaseMap", rt);

            var quadMr = quadGo.AddComponent<MeshRenderer>();
            quadMr.sharedMaterial = quadMat;
            quadMr.shadowCastingMode = ShadowCastingMode.Off;
            quadMr.receiveShadows = false;

            return new NemesisWatchtowerRig3D(
                slot, rt, bodyMat, emMat, viewMat, projMat, quadGo, quadMr, quadMat);
        }

        internal void SyncSorting(int worldLayer, int sortingLayerId, int sortingOrder)
        {
            if (_disposed || _quadGo == null || _quadMr == null) return;
            if (_quadGo.transform.rotation != Quaternion.identity)
                _quadGo.transform.rotation = Quaternion.identity;
            if (_quadGo.layer != worldLayer) _quadGo.layer = worldLayer;
            if (_quadMr.sortingLayerID != sortingLayerId) _quadMr.sortingLayerID = sortingLayerId;
            if (_quadMr.sortingOrder != sortingOrder) _quadMr.sortingOrder = sortingOrder;
        }

        internal void SetVisible(bool visible)
        {
            if (_disposed || _quadMr == null) return;
            if (_quadMr.enabled != visible) _quadMr.enabled = visible;
        }

        internal void SetAlpha(float alpha)
        {
            if (_disposed || _quadMat == null) return;
            float clamped = Mathf.Clamp01(alpha);
            if (Mathf.Abs(clamped - _lastAlpha) <= 0.004f) return;
            _lastAlpha = clamped;
            var col = new Color(1f, 1f, 1f, clamped);
            _quadMat.color = col;
            if (_quadMat.HasProperty("_Color")) _quadMat.SetColor("_Color", col);
            if (_quadMat.HasProperty("_BaseColor")) _quadMat.SetColor("_BaseColor", col);
        }

        internal Vector2 ComputeLampMouthOffset2D(float yawAngleDeg, float pitchDownDeg)
        {
            float rad = yawAngleDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.right;
            Quaternion yawRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            Quaternion pitchRot = Quaternion.Euler(pitchDownDeg, 0f, 0f);
            Matrix4x4 lampMat = Matrix4x4.TRS(NemesisWatchtower3DLibrary.PitchPivotUnity, yawRot * pitchRot, Vector3.one);

            Vector3 p3 = lampMat.MultiplyPoint3x4(NemesisWatchtower3DLibrary.LampMouthLocalUnity);
            float pitchRad = NemesisWatchtower3DLibrary.CameraPitchDeg * Mathf.Deg2Rad;
            float worldScale = NemesisWatchtower3DLibrary.WorldQuadSize / (2f * NemesisWatchtower3DLibrary.OrthoHalfSize);
            float quadLocalY = NemesisWatchtower3DLibrary.MountOffsetY + NemesisWatchtower3DLibrary.FocusOffsetY * Mathf.Cos(pitchRad);
            float projRelY = (p3.y - NemesisWatchtower3DLibrary.FocusOffsetY) * Mathf.Cos(pitchRad) + p3.z * Mathf.Sin(pitchRad);
            return new Vector2(
                p3.x * worldScale,
                quadLocalY + projRelY * worldScale);
        }

        private static bool IsNearMainCameraView(Vector3 worldPos, float margin)
        {
            int frame = Time.frameCount;
            if (_camCacheFrame != frame)
            {
                _camCacheFrame = frame;
                _camBoundsValid = false;
                try
                {
                    Camera mainCam = CameraControl.mainCam ?? Camera.main;
                    if (mainCam != null && mainCam.orthographic && mainCam.orthographicSize > 0.1f)
                    {
                        Vector3 cp = mainCam.transform.position;
                        float hh = mainCam.orthographicSize;
                        float hw = hh * Mathf.Max(0.5f, mainCam.aspect);
                        _camCenter = new Vector2(cp.x, cp.y);
                        _camHalfExtents = new Vector2(hw, hh);
                        _camBoundsValid = true;
                    }
                }
                catch { _camBoundsValid = false; }
            }
            if (!_camBoundsValid) return true;
            return Mathf.Abs(worldPos.x - _camCenter.x) <= _camHalfExtents.x + margin
                && Mathf.Abs(worldPos.y - _camCenter.y) <= _camHalfExtents.y + margin;
        }

        internal void UpdateAndRender(
            float yawAngleDeg,
            float pitchDownDeg,
            WatchtowerLampMode lampMode,
            WatchtowerBeaconMode beaconMode,
            bool ruined,
            bool hitFlashing,
            float ambientIntensity,
            float now,
            bool forceRender = false)
        {
            if (_disposed || _rt == null || _instanceBodyMat == null || _quadGo == null) return;
            if (_quadGo.transform.rotation != Quaternion.identity)
                _quadGo.transform.rotation = Quaternion.identity;

            if (!forceRender && !IsNearMainCameraView(_quadGo.transform.position, 9f))
                return;

            bool screenChanged = _lastScreenW != Screen.width || _lastScreenH != Screen.height;
            bool stateChanged = !_hasRenderedOnce
                             || screenChanged
                             || ruined != _lastRuined
                             || hitFlashing != _lastHitFlash
                             || lampMode != _lastLampMode
                             || beaconMode != _lastBeaconMode
                             || Mathf.Abs(ambientIntensity - _lastAmbientIntensity) >= 0.04f;

            bool angleChanged = Mathf.Abs(Mathf.DeltaAngle(_lastYawDeg, yawAngleDeg)) >= 0.60f
                             || Mathf.Abs(_lastPitchDeg - pitchDownDeg) >= 0.30f;

            if (!forceRender && !stateChanged)
            {
                if (ruined || !angleChanged) return;
                if (now < _nextRenderTime) return;
            }

            _nextRenderTime = now + 0.036f;
            RasterizeToRenderTexture(
                yawAngleDeg,
                pitchDownDeg,
                lampMode,
                beaconMode,
                ruined,
                hitFlashing,
                ambientIntensity);
        }

        private void RasterizeToRenderTexture(
            float yawAngleDeg,
            float pitchDownDeg,
            WatchtowerLampMode lampMode,
            WatchtowerBeaconMode beaconMode,
            bool ruined,
            bool hitFlashing,
            float ambientIntensity)
        {
            if (_disposed || _rt == null || _instanceBodyMat == null) return;
            if (!_rt.IsCreated()) _rt.Create();

            var cmd = NemesisWatchtower3DLibrary.GetSharedRasterCommandBuffer();
            if (cmd == null) return;

            // Compute subtle day/night ambient tint on tower metal body (while emissive lens/beacon stay 100% full bright)
            float ambT = Mathf.Clamp01((ambientIntensity - 0.25f) / 0.70f);
            Color nightBody = new Color(0.40f, 0.46f, 0.58f, 1f);
            Color bodyTint = Color.Lerp(nightBody, Color.white, ambT);
            if (hitFlashing)
                bodyTint = new Color(1.0f, 0.62f, 0.56f, 1f);

            _instanceBodyMat.color = bodyTint;
            if (_instanceBodyMat.HasProperty("_BaseColor"))
                _instanceBodyMat.SetColor("_BaseColor", bodyTint);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                if (ruined)
                {
                    // Ruined wreckage is rendered cleanly by the 2D collapsed watchtower sprite
                }
                else
                {
                    if (NemesisWatchtower3DLibrary.TryGetSubmesh("tower_base", out var mBase))
                        cmd.DrawMesh(mBase, Matrix4x4.identity, _instanceBodyMat, 0, 0);

                    if (NemesisWatchtower3DLibrary.TryGetSubmesh("beacon_housing", out var mBcnH))
                        cmd.DrawMesh(mBcnH, Matrix4x4.identity, _instanceBodyMat, 0, 0);

                    string beaconNode = beaconMode == WatchtowerBeaconMode.Red
                        ? "beacon_red"
                        : (beaconMode == WatchtowerBeaconMode.Amber ? "beacon_amber" : "beacon_off");
                    Material beaconMat = (beaconMode == WatchtowerBeaconMode.Off || _emissiveMat == null)
                        ? _instanceBodyMat
                        : _emissiveMat;
                    if (NemesisWatchtower3DLibrary.TryGetSubmesh(beaconNode, out var mBcnL))
                        cmd.DrawMesh(mBcnL, Matrix4x4.identity, beaconMat, 0, 0);

                    float rad = yawAngleDeg * Mathf.Deg2Rad;
                    Vector3 fwd = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                    if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.right;
                    Quaternion yawRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    Quaternion pitchRot = Quaternion.Euler(pitchDownDeg, 0f, 0f);

                    Matrix4x4 yawMat = Matrix4x4.TRS(NemesisWatchtower3DLibrary.YawPivotUnity, yawRot, Vector3.one);
                    Matrix4x4 lampMat = Matrix4x4.TRS(NemesisWatchtower3DLibrary.PitchPivotUnity, yawRot * pitchRot, Vector3.one);

                    if (NemesisWatchtower3DLibrary.TryGetSubmesh("turret_yaw", out var mTurret))
                        cmd.DrawMesh(mTurret, yawMat, _instanceBodyMat, 0, 0);

                    if (NemesisWatchtower3DLibrary.TryGetSubmesh("lamp_housing", out var mLamp))
                        cmd.DrawMesh(mLamp, lampMat, _instanceBodyMat, 0, 0);

                    string lensNode = lampMode == WatchtowerLampMode.Alarm
                        ? "lamp_lens_alarm"
                        : (lampMode == WatchtowerLampMode.On ? "lamp_lens_on" : "lamp_lens_off");
                    Material lensMat = (lampMode == WatchtowerLampMode.Off || _emissiveMat == null)
                        ? _instanceBodyMat
                        : _emissiveMat;
                    if (NemesisWatchtower3DLibrary.TryGetSubmesh(lensNode, out var mLens))
                        cmd.DrawMesh(mLens, lampMat, lensMat, 0, 0);
                }

                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }

            _hasRenderedOnce = true;
            _lastYawDeg = yawAngleDeg;
            _lastPitchDeg = pitchDownDeg;
            _lastLampMode = lampMode;
            _lastBeaconMode = beaconMode;
            _lastRuined = ruined;
            _lastHitFlash = hitFlashing;
            _lastAmbientIntensity = ambientIntensity;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
        }

        internal void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_quadGo != null) { try { UnityEngine.Object.Destroy(_quadGo); } catch { } }
            if (_quadMat != null) { try { UnityEngine.Object.Destroy(_quadMat); } catch { } }
            if (_instanceBodyMat != null) { try { UnityEngine.Object.Destroy(_instanceBodyMat); } catch { } }
            if (_rt != null)
            {
                try { _rt.Release(); } catch { }
                try { UnityEngine.Object.Destroy(_rt); } catch { }
            }
            NemesisWatchtower3DLibrary.ReturnSlot(_slot);
        }
    }
}
