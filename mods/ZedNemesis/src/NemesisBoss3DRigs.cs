using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZedNemesis
{
    internal sealed class Boss3DPartHullData
    {
        internal readonly Vector3[] SampleVerts;

        internal Boss3DPartHullData(Vector3[] sampleVerts)
        {
            SampleVerts = sampleVerts ?? Array.Empty<Vector3>();
        }
    }

    internal static class NemesisBoss3DLibrary
    {
        internal const float CameraPitchDeg = 48f;
        private const float CameraDist = 20f;

        private static bool _loadAttempted;
        private static bool _loadedOk;

        private static Shader _meshShader;
        private static Shader _quadShader;
        private static Mesh _unitQuadMesh;
        private static CommandBuffer _sharedCmd;
        private static GameObject _matrixHelperGo;
        private static Camera _matrixHelperCam;

        // UGV 3D assets
        internal static readonly Dictionary<string, Mesh> UgvMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, Boss3DPartHullData> UgvPartHulls = new Dictionary<string, Boss3DPartHullData>(StringComparer.Ordinal);
        internal static Texture2D UgvTexture;
        internal static Vector3 UgvTurretPivotUnity = new Vector3(0f, 0.74f, 0.04f);

        // Gunship & Wreck 3D assets
        internal static readonly Dictionary<string, Mesh> GunshipMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        internal static Texture2D GunshipTexture;
        internal static Texture2D WreckTexture;
        internal static Vector3 RotorLPivotUnity = new Vector3(-2.52f, 1.34f, 0.18f);
        internal static Vector3 RotorRPivotUnity = new Vector3(2.52f, 1.34f, 0.18f);

        // Iron Mech 3D assets (13 bones + 5 recolored Iron Order textures + 13 hull silhouettes)
        internal static readonly Dictionary<string, Mesh> MechMeshes = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, Boss3DPartHullData> MechPartHulls = new Dictionary<string, Boss3DPartHullData>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, Texture2D> MechPartTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, string> MechNodeToPart = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static Vector3 MechHipLeft = new Vector3(-0.78f, 2.32f, 0f);
        internal static Vector3 MechHipRight = new Vector3(0.78f, 2.32f, 0f);
        internal static Vector3 MechThighToKnee = new Vector3(0f, -0.78f, 0.06f);
        internal static Vector3 MechShinToAnkle = new Vector3(0f, -1.10f, -0.07f);
        internal static Vector3 MechWaistPivot = new Vector3(0f, 2.74f, 0f);
        internal static Vector3 MechMgBarrelPivot = new Vector3(1.34f, 0.34f, 0.80f);

        private static int _nextSlot = 1;
        private static readonly Queue<int> _freeSlots = new Queue<int>();

        internal static Vector3 MapPointBpToUnity(float bx, float by, float bz)
        {
            return new Vector3(-bx, bz, -by);
        }

        internal static int RentSlot()
        {
            if (_freeSlots.Count > 0) return _freeSlots.Dequeue();
            return _nextSlot++;
        }

        internal static void ReturnSlot(int slot)
        {
            if (slot > 0) _freeSlots.Enqueue(slot);
        }

        internal static CommandBuffer GetSharedCommandBuffer()
        {
            if (_sharedCmd == null)
            {
                _sharedCmd = new CommandBuffer();
                _sharedCmd.name = "NemesisBoss3DRaster";
            }
            return _sharedCmd;
        }

        internal static void GetStageMatrices(float focusY, float orthoHalfSize, out Matrix4x4 viewMat, out Matrix4x4 projMat)
        {
            if (_matrixHelperGo == null)
            {
                _matrixHelperGo = new GameObject("Nemesis_Boss3DMatrixHelper");
                _matrixHelperGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_matrixHelperGo);
                _matrixHelperGo.SetActive(false);
            }
            if (_matrixHelperCam == null)
            {
                _matrixHelperCam = _matrixHelperGo.GetComponent<Camera>() ?? _matrixHelperGo.AddComponent<Camera>();
                _matrixHelperCam.enabled = false;
                _matrixHelperCam.cullingMask = 0;
                _matrixHelperCam.orthographic = true;
                _matrixHelperCam.aspect = 1.0f;
                _matrixHelperCam.nearClipPlane = 0.5f;
                _matrixHelperCam.farClipPlane = 60f;
            }

            float pitchRad = CameraPitchDeg * Mathf.Deg2Rad;
            _matrixHelperGo.transform.position = new Vector3(0f, focusY + CameraDist * Mathf.Sin(pitchRad), -CameraDist * Mathf.Cos(pitchRad));
            _matrixHelperGo.transform.rotation = Quaternion.Euler(CameraPitchDeg, 0f, 0f);
            _matrixHelperCam.orthographicSize = orthoHalfSize;

            viewMat = _matrixHelperCam.worldToCameraMatrix;
            projMat = _matrixHelperCam.projectionMatrix;
        }

        internal static Shader GetMeshShader()
        {
            if (_meshShader != null) return _meshShader;
            _meshShader = Shader.Find("Universal Render Pipeline/Unlit")
                       ?? Shader.Find("Unlit/Texture")
                       ?? Shader.Find("Sprites/Default")
                       ?? Shader.Find("Standard");
            return _meshShader;
        }

        internal static Material CreateTexturedMeshMaterial(Texture2D tex, string matName)
        {
            Shader sh = GetMeshShader();
            var mat = sh != null ? new Material(sh) : new Material(Shader.Find("Standard"));
            mat.name = matName;
            mat.hideFlags = HideFlags.HideAndDontSave;
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 2);
            if (tex != null)
            {
                mat.mainTexture = tex;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            }
            return mat;
        }

        internal static Shader GetQuadShader()
        {
            if (_quadShader != null) return _quadShader;
            _quadShader = Shader.Find("Sprites/Default")
                       ?? Shader.Find("Universal Render Pipeline/Unlit")
                       ?? Shader.Find("Unlit/Transparent");
            return _quadShader;
        }

        internal static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "NemesisBoss3DQuadMesh";
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetVertices((Il2CppStructArray<Vector3>)new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
            });
            m.SetNormals((Il2CppStructArray<Vector3>)new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
            });
            m.SetUVs(0, (Il2CppStructArray<Vector2>)new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            });
            m.SetTriangles((Il2CppStructArray<int>)new[] { 0, 2, 1, 0, 3, 2 }, 0);
            m.RecalculateBounds();
            _unitQuadMesh = m;
            return _unitQuadMesh;
        }

        private static string ResolveBoss3DRoot()
        {
            string[] cands =
            {
                Path.Combine(ZedNemesisPlugin.ModDirectory ?? "", "assets", "boss_3d"),
                Path.Combine(BepInEx.Paths.GameRootPath ?? "", "Mods", "ZedNemesis", "assets", "boss_3d"),
            };
            for (int i = 0; i < cands.Length; i++)
            {
                if (!string.IsNullOrEmpty(cands[i]) && Directory.Exists(cands[i]))
                    return cands[i];
            }
            return null;
        }

        internal static bool EnsureLoaded()
        {
            if (_loadedOk) return true;
            if (_loadAttempted) return false;
            _loadAttempted = true;

            string root = ResolveBoss3DRoot();
            if (string.IsNullOrEmpty(root))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] boss_3d directory missing; falling back to 2D visuals.");
                return false;
            }

            try
            {
                LoadUgv(Path.Combine(root, "ugv_drone"));
                LoadGunship(Path.Combine(root, "gunship"));
                LoadIronMech(Path.Combine(root, "iron_mech"));
                _loadedOk = UgvMeshes.Count > 0 || GunshipMeshes.Count > 0 || MechMeshes.Count > 0;
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] Boss3D assets loaded: UGV={UgvMeshes.Count}, Gunship={GunshipMeshes.Count}, IronMech={MechMeshes.Count}");
                return _loadedOk;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] Boss3D load exception: " + ex.Message);
                return false;
            }
        }

        private static void LoadUgv(string dir)
        {
            string mfPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(mfPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(mfPath));
            var r = doc.RootElement;

            if (r.TryGetProperty("turret_pivot_bp", out var tp) && tp.GetArrayLength() >= 3)
            {
                UgvTurretPivotUnity = MapPointBpToUnity(tp[0].GetSingle(), tp[1].GetSingle(), tp[2].GetSingle());
            }
            if (r.TryGetProperty("texture", out var txEl))
            {
                UgvTexture = LoadPngTexture(Path.Combine(dir, txEl.GetString() ?? ""), FilterMode.Bilinear, "NemesisUgvTex");
            }
            if (r.TryGetProperty("nodes", out var ndEl))
            {
                foreach (var kv in ndEl.EnumerateObject())
                {
                    var m = ReadTmeshFile(Path.Combine(dir, kv.Value.GetString() ?? ""), "Ugv_" + kv.Name, out var hull);
                    if (m != null) UgvMeshes[kv.Name] = m;
                    if (hull != null) UgvPartHulls[kv.Name] = hull;
                }
            }
        }

        private static void LoadGunship(string dir)
        {
            string mfPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(mfPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(mfPath));
            var r = doc.RootElement;

            if (r.TryGetProperty("rotor_l_pivot_bp", out var rlp) && rlp.GetArrayLength() >= 3)
            {
                RotorLPivotUnity = MapPointBpToUnity(rlp[0].GetSingle(), rlp[1].GetSingle(), rlp[2].GetSingle());
            }
            if (r.TryGetProperty("rotor_r_pivot_bp", out var rrp) && rrp.GetArrayLength() >= 3)
            {
                RotorRPivotUnity = MapPointBpToUnity(rrp[0].GetSingle(), rrp[1].GetSingle(), rrp[2].GetSingle());
            }
            if (r.TryGetProperty("texture", out var txEl))
            {
                GunshipTexture = LoadPngTexture(Path.Combine(dir, txEl.GetString() ?? ""), FilterMode.Bilinear, "NemesisGunshipTex");
            }
            if (r.TryGetProperty("wreck_texture", out var wtxEl))
            {
                WreckTexture = LoadPngTexture(Path.Combine(dir, wtxEl.GetString() ?? ""), FilterMode.Bilinear, "NemesisWreckTex");
            }
            if (r.TryGetProperty("nodes", out var ndEl))
            {
                foreach (var kv in ndEl.EnumerateObject())
                {
                    var m = ReadTmeshFile(Path.Combine(dir, kv.Value.GetString() ?? ""), "Gunship_" + kv.Name, out _);
                    if (m != null) GunshipMeshes[kv.Name] = m;
                }
            }
        }

        private static void LoadIronMech(string dir)
        {
            string mfPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(mfPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(mfPath));
            var r = doc.RootElement;

            if (r.TryGetProperty("part_textures", out var ptEl))
            {
                foreach (var kv in ptEl.EnumerateObject())
                {
                    var t = LoadPngTexture(Path.Combine(dir, kv.Value.GetString() ?? ""), FilterMode.Bilinear, "IronMech_" + kv.Name);
                    if (t != null) MechPartTextures[kv.Name] = t;
                }
            }
            if (r.TryGetProperty("node_to_part", out var npEl))
            {
                foreach (var kv in npEl.EnumerateObject())
                {
                    MechNodeToPart[kv.Name] = kv.Value.GetString() ?? "";
                }
            }
            if (r.TryGetProperty("nodes", out var ndEl))
            {
                foreach (var kv in ndEl.EnumerateObject())
                {
                    var m = ReadTmeshFile(Path.Combine(dir, kv.Value.GetString() ?? ""), "IronMech_" + kv.Name, out var hull);
                    if (m != null) MechMeshes[kv.Name] = m;
                    if (hull != null) MechPartHulls[kv.Name] = hull;
                }
            }
        }

        private static Texture2D LoadPngTexture(string path, FilterMode filterMode, string texName)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            byte[] raw = File.ReadAllBytes(path);
            if (raw == null || raw.Length < 16) return null;

            var il2 = new Il2CppStructArray<byte>(raw.Length);
            for (int i = 0; i < raw.Length; i++) il2[i] = raw[i];

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.name = texName;
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (!ImageConversion.LoadImage(tex, il2, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.filterMode = filterMode;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        private static Mesh ReadTmeshFile(string tmeshPath, string meshName, out Boss3DPartHullData hullData)
        {
            hullData = null;
            if (string.IsNullOrEmpty(tmeshPath) || !File.Exists(tmeshPath)) return null;
            using var fs = File.OpenRead(tmeshPath);
            if (fs.Length < 16) return null;
            using var br = new BinaryReader(fs);

            byte m0 = br.ReadByte();
            byte m1 = br.ReadByte();
            byte m2 = br.ReadByte();
            byte m3 = br.ReadByte();
            if (m0 != (byte)'T' || m1 != (byte)'M' || m2 != (byte)'S' || m3 != (byte)'H') return null;

            ushort version = br.ReadUInt16();
            ushort flags = br.ReadUInt16();
            int vertexCount = br.ReadInt32();
            int indexCount = br.ReadInt32();
            if (version != 1 || vertexCount <= 0 || vertexCount >= 65535 || indexCount <= 0 || (indexCount % 3) != 0)
                return null;
            if (fs.Length < 16L + vertexCount * 32L + indexCount * 4L) return null;

            bool isUnityLocal = (flags & 1) != 0;
            var verts = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            var tris = new int[indexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                float x = br.ReadSingle();
                float y = br.ReadSingle();
                float z = br.ReadSingle();
                verts[i] = isUnityLocal ? new Vector3(x, y, z) : MapPointBpToUnity(x, y, z);
            }
            hullData = BuildPartHullData(verts);
            for (int i = 0; i < vertexCount; i++)
            {
                float nx = br.ReadSingle();
                float ny = br.ReadSingle();
                float nz = br.ReadSingle();
                Vector3 n = isUnityLocal ? new Vector3(nx, ny, nz) : MapPointBpToUnity(nx, ny, nz);
                normals[i] = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
            }
            for (int i = 0; i < vertexCount; i++)
            {
                uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
            }
            for (int i = 0; i < indexCount; i += 3)
            {
                int i0 = br.ReadInt32();
                int i1 = br.ReadInt32();
                int i2 = br.ReadInt32();
                if (i0 < 0 || i0 >= vertexCount || i1 < 0 || i1 >= vertexCount || i2 < 0 || i2 >= vertexCount)
                    return null;
                if (isUnityLocal)
                {
                    tris[i] = i0;
                    tris[i + 1] = i1;
                    tris[i + 2] = i2;
                }
                else
                {
                    tris[i] = i0;
                    tris[i + 1] = i2;
                    tris[i + 2] = i1;
                }
            }

            var mesh = new Mesh();
            mesh.name = meshName;
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)verts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)normals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)uvs);
            mesh.SetTriangles((Il2CppStructArray<int>)tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Boss3DPartHullData BuildPartHullData(Vector3[] verts)
        {
            if (verts == null || verts.Length == 0) return new Boss3DPartHullData(Array.Empty<Vector3>());

            Vector3 min = verts[0];
            Vector3 max = verts[0];
            for (int i = 1; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (v.x < min.x) min.x = v.x;
                if (v.y < min.y) min.y = v.y;
                if (v.z < min.z) min.z = v.z;
                if (v.x > max.x) max.x = v.x;
                if (v.y > max.y) max.y = v.y;
                if (v.z > max.z) max.z = v.z;
            }
            Vector3 center = (min + max) * 0.5f;

            // 26 directional extreme indices (global convex shell approximation across all view angles)
            var dirBestScore = new float[26];
            var dirBestIdx = new int[26];
            for (int d = 0; d < 26; d++)
            {
                dirBestScore[d] = float.MinValue;
                dirBestIdx[d] = 0;
            }

            // 8 octants x (min/max x, y, z + radial max) = 56 octant-boundary extremes
            var octBestScore = new float[8, 7];
            var octBestIdx = new int[8, 7];
            for (int q = 0; q < 8; q++)
            {
                for (int m = 0; m < 7; m++)
                {
                    octBestScore[q, m] = float.MinValue;
                    octBestIdx[q, m] = -1;
                }
            }

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                int dIdx = 0;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dy == 0 && dz == 0) continue;
                            float s = v.x * dx + v.y * dy + v.z * dz;
                            if (s > dirBestScore[dIdx])
                            {
                                dirBestScore[dIdx] = s;
                                dirBestIdx[dIdx] = i;
                            }
                            dIdx++;
                        }
                    }
                }

                Vector3 rel = v - center;
                int oct = (rel.x >= 0f ? 1 : 0) | (rel.y >= 0f ? 2 : 0) | (rel.z >= 0f ? 4 : 0);
                if (-v.x > octBestScore[oct, 0]) { octBestScore[oct, 0] = -v.x; octBestIdx[oct, 0] = i; }
                if (v.x > octBestScore[oct, 1]) { octBestScore[oct, 1] = v.x; octBestIdx[oct, 1] = i; }
                if (-v.y > octBestScore[oct, 2]) { octBestScore[oct, 2] = -v.y; octBestIdx[oct, 2] = i; }
                if (v.y > octBestScore[oct, 3]) { octBestScore[oct, 3] = v.y; octBestIdx[oct, 3] = i; }
                if (-v.z > octBestScore[oct, 4]) { octBestScore[oct, 4] = -v.z; octBestIdx[oct, 4] = i; }
                if (v.z > octBestScore[oct, 5]) { octBestScore[oct, 5] = v.z; octBestIdx[oct, 5] = i; }
                float r2 = rel.sqrMagnitude;
                if (r2 > octBestScore[oct, 6]) { octBestScore[oct, 6] = r2; octBestIdx[oct, 6] = i; }
            }

            var picked = new List<Vector3>(72);
            const float dedupSqr = 0.045f * 0.045f;
            for (int d = 0; d < 26; d++)
            {
                AddSampleIfUnique(picked, verts[dirBestIdx[d]], dedupSqr);
            }
            for (int q = 0; q < 8; q++)
            {
                for (int m = 0; m < 7; m++)
                {
                    int idx = octBestIdx[q, m];
                    if (idx >= 0) AddSampleIfUnique(picked, verts[idx], dedupSqr);
                }
            }
            return new Boss3DPartHullData(picked.ToArray());
        }

        private static void AddSampleIfUnique(List<Vector3> dst, Vector3 v, float dedupSqr)
        {
            for (int i = 0; i < dst.Count; i++)
            {
                if ((dst[i] - v).sqrMagnitude <= dedupSqr) return;
            }
            dst.Add(v);
        }
    }

    internal abstract class NemesisOffscreenRigBase
    {
        protected sealed class ProjectedPartHull
        {
            public string Name;
            public Boss3DPartHullData Hull;
            public Matrix4x4 LocalPose;
            public bool PoseValid;
            public Vector2[] ProjScratch;
            public Vector2[] ConvexHull2D;
            public int HullCount;
            public float MinX, MaxX, MinY, MaxY;
        }

        protected readonly int _slot;
        protected readonly float _focusY;
        protected readonly float _orthoHalfSize;
        protected readonly float _worldQuadSize;
        protected readonly RenderTexture _rt;
        protected readonly GameObject _quadGo;
        protected readonly MeshRenderer _quadMr;
        protected readonly Material _quadMat;
        protected readonly Matrix4x4 _viewMatrix;
        protected readonly Matrix4x4 _projMatrix;
        protected float _nextRenderTime = -1f;
        protected bool _disposed;

        protected NemesisOffscreenRigBase(
            string prefix,
            int rtPixels,
            float focusY,
            float orthoHalfSize,
            float worldQuadSize,
            Transform parent)
        {
            _slot = NemesisBoss3DLibrary.RentSlot();
            _focusY = focusY;
            _orthoHalfSize = orthoHalfSize;
            _worldQuadSize = worldQuadSize;
            NemesisBoss3DLibrary.GetStageMatrices(focusY, orthoHalfSize, out _viewMatrix, out _projMatrix);

            _rt = new RenderTexture(rtPixels, rtPixels, 16, RenderTextureFormat.ARGB32);
            _rt.name = $"{prefix}_RT_{_slot}";
            _rt.filterMode = FilterMode.Bilinear;
            _rt.wrapMode = TextureWrapMode.Clamp;
            _rt.antiAliasing = 1;
            _rt.hideFlags = HideFlags.HideAndDontSave;
            _rt.Create();

            _quadGo = new GameObject($"{prefix}_Quad_{_slot}");
            _quadGo.hideFlags = HideFlags.HideAndDontSave;
            _quadGo.transform.SetParent(parent, false);
            _quadGo.transform.localPosition = Vector3.zero;
            _quadGo.transform.localRotation = Quaternion.identity;
            _quadGo.transform.localScale = new Vector3(worldQuadSize, worldQuadSize, 1f);

            var mf = _quadGo.AddComponent<MeshFilter>();
            mf.sharedMesh = NemesisBoss3DLibrary.GetOrCreateUnitQuadMesh();

            Shader qsh = NemesisBoss3DLibrary.GetQuadShader();
            _quadMat = qsh != null ? new Material(qsh) : new Material(Shader.Find("Standard"));
            _quadMat.name = $"{prefix}_QuadMat_{_slot}";
            _quadMat.hideFlags = HideFlags.HideAndDontSave;
            _quadMat.color = Color.white;
            _quadMat.mainTexture = _rt;
            if (_quadMat.HasProperty("_BaseMap")) _quadMat.SetTexture("_BaseMap", _rt);

            _quadMr = _quadGo.AddComponent<MeshRenderer>();
            _quadMr.sharedMaterial = _quadMat;
            _quadMr.shadowCastingMode = ShadowCastingMode.Off;
            _quadMr.receiveShadows = false;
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

        protected static Color ComputeAmbientAndHitTint(bool hitFlash)
        {
            float amb = 1f;
            try { amb = NemesisCitadelRuntime.GetAmbientGlobalIntensity(); } catch { amb = 1f; }
            float t = Mathf.Clamp01((amb - 0.25f) / 0.70f);
            Color tint = Color.Lerp(new Color(0.42f, 0.48f, 0.60f, 1f), Color.white, t);
            if (hitFlash) tint = new Color(1.0f, 0.56f, 0.50f, 1f);
            return tint;
        }

        protected static Quaternion Dir2DToUnityYaw(Vector2 dir2D)
        {
            Vector3 fwd = new Vector3(dir2D.x, 0f, dir2D.y);
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            return Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        protected static ProjectedPartHull[] CreateProjectedPartHulls(
            string[] nodeNames,
            Dictionary<string, Boss3DPartHullData> dict)
        {
            if (nodeNames == null || dict == null) return Array.Empty<ProjectedPartHull>();
            var list = new List<ProjectedPartHull>(nodeNames.Length);
            for (int i = 0; i < nodeNames.Length; i++)
            {
                string nm = nodeNames[i];
                if (!dict.TryGetValue(nm, out var hull) || hull == null || hull.SampleVerts == null || hull.SampleVerts.Length == 0)
                    continue;
                int n = hull.SampleVerts.Length;
                list.Add(new ProjectedPartHull
                {
                    Name = nm,
                    Hull = hull,
                    ProjScratch = new Vector2[n],
                    ConvexHull2D = new Vector2[Mathf.Max(8, n * 2)],
                    HullCount = 0,
                    PoseValid = false,
                });
            }
            return list.ToArray();
        }

        protected Vector2 GetQuadWorldPos2D()
        {
            return _quadGo != null ? (Vector2)_quadGo.transform.position : Vector2.zero;
        }

        protected void ProjectPartsAndBuildHulls(
            ProjectedPartHull[] parts,
            float expandPad,
            ref float gMinX,
            ref float gMaxX,
            ref float gMinY,
            ref float gMaxY,
            out bool anyValid)
        {
            gMinX = float.MaxValue;
            gMaxX = float.MinValue;
            gMinY = float.MaxValue;
            gMaxY = float.MinValue;
            anyValid = false;
            if (parts == null || parts.Length == 0 || _quadGo == null) return;

            Vector2 qPos = _quadGo.transform.position;
            Vector3 qScale = _quadGo.transform.localScale;
            float span = Mathf.Max(0.5f, 2f * _orthoHalfSize);
            float scaleX = qScale.x / span;
            float scaleY = qScale.y / span;
            float pitchRad = NemesisBoss3DLibrary.CameraPitchDeg * Mathf.Deg2Rad;
            float cosPitch = Mathf.Cos(pitchRad);
            float sinPitch = Mathf.Sin(pitchRad);

            for (int p = 0; p < parts.Length; p++)
            {
                var part = parts[p];
                if (part == null || !part.PoseValid || part.Hull == null)
                {
                    if (part != null) part.HullCount = 0;
                    continue;
                }
                var sv = part.Hull.SampleVerts;
                var sc = part.ProjScratch;
                if (sv == null || sc == null || sv.Length == 0)
                {
                    part.HullCount = 0;
                    continue;
                }

                Matrix4x4 m = part.LocalPose;
                for (int k = 0; k < sv.Length; k++)
                {
                    Vector3 v = sv[k];
                    float px = m.m00 * v.x + m.m01 * v.y + m.m02 * v.z + m.m03;
                    float py = m.m10 * v.x + m.m11 * v.y + m.m12 * v.z + m.m13;
                    float pz = m.m20 * v.x + m.m21 * v.y + m.m22 * v.z + m.m23;
                    float wx = qPos.x + px * scaleX;
                    float wy = qPos.y + ((py - _focusY) * cosPitch + pz * sinPitch) * scaleY;
                    sc[k] = new Vector2(wx, wy);
                }

                int cnt = BuildConvexHull2D(sc, sv.Length, part.ConvexHull2D);
                part.HullCount = cnt;
                if (cnt <= 0) continue;

                float pMinX = float.MaxValue, pMaxX = float.MinValue;
                float pMinY = float.MaxValue, pMaxY = float.MinValue;
                if (cnt >= 3 && expandPad > 0f)
                {
                    float cx = 0f, cy = 0f;
                    for (int k = 0; k < cnt; k++)
                    {
                        cx += part.ConvexHull2D[k].x;
                        cy += part.ConvexHull2D[k].y;
                    }
                    cx /= cnt;
                    cy /= cnt;
                    for (int k = 0; k < cnt; k++)
                    {
                        Vector2 pt = part.ConvexHull2D[k];
                        float dx = pt.x - cx;
                        float dy = pt.y - cy;
                        float len = Mathf.Sqrt(dx * dx + dy * dy);
                        if (len > 1e-4f)
                        {
                            pt.x += (dx / len) * expandPad;
                            pt.y += (dy / len) * expandPad;
                            part.ConvexHull2D[k] = pt;
                        }
                        if (pt.x < pMinX) pMinX = pt.x;
                        if (pt.x > pMaxX) pMaxX = pt.x;
                        if (pt.y < pMinY) pMinY = pt.y;
                        if (pt.y > pMaxY) pMaxY = pt.y;
                    }
                }
                else
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        Vector2 pt = part.ConvexHull2D[k];
                        if (pt.x < pMinX) pMinX = pt.x;
                        if (pt.x > pMaxX) pMaxX = pt.x;
                        if (pt.y < pMinY) pMinY = pt.y;
                        if (pt.y > pMaxY) pMaxY = pt.y;
                    }
                    pMinX -= expandPad; pMaxX += expandPad;
                    pMinY -= expandPad; pMaxY += expandPad;
                }

                part.MinX = pMinX;
                part.MaxX = pMaxX;
                part.MinY = pMinY;
                part.MaxY = pMaxY;

                if (pMinX < gMinX) gMinX = pMinX;
                if (pMaxX > gMaxX) gMaxX = pMaxX;
                if (pMinY < gMinY) gMinY = pMinY;
                if (pMaxY > gMaxY) gMaxY = pMaxY;
                anyValid = true;
            }
        }

        private static int BuildConvexHull2D(Vector2[] pts, int n, Vector2[] hullOut)
        {
            if (n <= 0) return 0;
            if (n == 1)
            {
                hullOut[0] = pts[0];
                return 1;
            }
            for (int i = 1; i < n; i++)
            {
                Vector2 key = pts[i];
                int j = i - 1;
                while (j >= 0 && (pts[j].x > key.x || (pts[j].x == key.x && pts[j].y > key.y)))
                {
                    pts[j + 1] = pts[j];
                    j--;
                }
                pts[j + 1] = key;
            }

            int k = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 pt = pts[i];
                while (k >= 2 && Cross2D(hullOut[k - 2], hullOut[k - 1], pt) <= 1e-6f) k--;
                hullOut[k++] = pt;
            }
            int lowerCount = k + 1;
            for (int i = n - 2; i >= 0; i--)
            {
                Vector2 pt = pts[i];
                while (k >= lowerCount && Cross2D(hullOut[k - 2], hullOut[k - 1], pt) <= 1e-6f) k--;
                hullOut[k++] = pt;
            }
            if (k > 1) k--;
            return k;
        }

        private static float Cross2D(Vector2 o, Vector2 a, Vector2 b)
        {
            return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
        }

        private static bool PointInConvexPolygon2D(Vector2 p, Vector2[] poly, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % count];
                if (Cross2D(a, b, p) < -1e-4f) return false;
            }
            return true;
        }

        private static bool SegmentIntersectsAabb2D(Vector2 a, Vector2 b, float minX, float maxX, float minY, float maxY)
        {
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            float tMin = 0f;
            float tMax = 1f;

            if (Mathf.Abs(dx) < 1e-6f)
            {
                if (a.x < minX || a.x > maxX) return false;
            }
            else
            {
                float inv = 1f / dx;
                float t1 = (minX - a.x) * inv;
                float t2 = (maxX - a.x) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tMin) tMin = t1;
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }

            if (Mathf.Abs(dy) < 1e-6f)
            {
                if (a.y < minY || a.y > maxY) return false;
            }
            else
            {
                float inv = 1f / dy;
                float t1 = (minY - a.y) * inv;
                float t2 = (maxY - a.y) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tMin) tMin = t1;
                if (t2 < tMax) tMax = t2;
                if (tMin > tMax) return false;
            }

            return true;
        }

        private static bool TrySegmentIntersectSegment2D(Vector2 p0, Vector2 p1, Vector2 q0, Vector2 q1, out float tSeg)
        {
            tSeg = 0f;
            float rx = p1.x - p0.x, ry = p1.y - p0.y;
            float sx = q1.x - q0.x, sy = q1.y - q0.y;
            float denom = rx * sy - ry * sx;
            if (Mathf.Abs(denom) < 1e-6f) return false;

            float qpx = q0.x - p0.x, qpy = q0.y - p0.y;
            float t = (qpx * sy - qpy * sx) / denom;
            float u = (qpx * ry - qpy * rx) / denom;
            if (t >= -1e-4f && t <= 1f + 1e-4f && u >= -1e-4f && u <= 1f + 1e-4f)
            {
                tSeg = Mathf.Clamp01(t);
                return true;
            }
            return false;
        }

        protected static bool TryRayTestProjectedParts(
            ProjectedPartHull[] parts,
            bool anyValid,
            float gMinX,
            float gMaxX,
            float gMinY,
            float gMaxY,
            Vector2 segA,
            Vector2 segB,
            Vector2 dir,
            float degeneratePad,
            out Vector2 hitPt,
            out float hitAlongT)
        {
            hitPt = segA;
            hitAlongT = float.MaxValue;
            if (!anyValid || parts == null || parts.Length == 0) return false;
            if (!SegmentIntersectsAabb2D(segA, segB, gMinX, gMaxX, gMinY, gMaxY)) return false;

            bool any = false;
            for (int p = 0; p < parts.Length; p++)
            {
                var part = parts[p];
                if (part == null || !part.PoseValid || part.HullCount <= 0) continue;
                if (!SegmentIntersectsAabb2D(segA, segB, part.MinX, part.MaxX, part.MinY, part.MaxY)) continue;

                int cnt = part.HullCount;
                var poly = part.ConvexHull2D;
                if (cnt >= 3)
                {
                    if (PointInConvexPolygon2D(segA, poly, cnt))
                    {
                        hitAlongT = 0f;
                        hitPt = segA;
                        return true;
                    }

                    for (int i = 0; i < cnt; i++)
                    {
                        Vector2 a = poly[i];
                        Vector2 b = poly[(i + 1) % cnt];
                        if (TrySegmentIntersectSegment2D(segA, segB, a, b, out float frac))
                        {
                            Vector2 candPt = Vector2.Lerp(segA, segB, frac);
                            float alongT = Vector2.Dot(candPt - segA, dir);
                            if (alongT >= -0.05f && alongT < hitAlongT)
                            {
                                hitAlongT = Mathf.Max(0f, alongT);
                                hitPt = candPt;
                                any = true;
                            }
                        }
                    }
                }
                else
                {
                    float r = Mathf.Max(0.18f, degeneratePad);
                    if (NemesisBossEntities.TestCircleHitAlongSeg(poly[0], r, segA, segB, dir, ref hitAlongT, ref hitPt))
                    {
                        any = true;
                    }
                }
            }
            return any;
        }

        internal virtual void Dispose()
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
            NemesisBoss3DLibrary.ReturnSlot(_slot);
        }
    }

    internal sealed class NemesisUgvRig3D : NemesisOffscreenRigBase
    {
        private static readonly string[] UgvNodeOrder = { "chassis", "turret" };
        private readonly Material _bodyMat;
        private readonly ProjectedPartHull[] _hitParts;
        private int _projCacheFrame = -1;
        private Vector2 _projCacheQuadPos;
        private bool _hasValidProjHull;
        private float _gMinX, _gMaxX, _gMinY, _gMaxY;

        private NemesisUgvRig3D(Transform parent, Material bodyMat)
            : base("NemesisUgv3D", 192, 0.50f, 1.50f, 2.75f, parent)
        {
            _bodyMat = bodyMat;
            float pitchRad = 48f * Mathf.Deg2Rad;
            _quadGo.transform.localPosition = new Vector3(0f, 0.50f * Mathf.Cos(pitchRad), 0f);
            _hitParts = CreateProjectedPartHulls(UgvNodeOrder, NemesisBoss3DLibrary.UgvPartHulls);
        }

        internal static NemesisUgvRig3D TryCreate(Transform parent)
        {
            if (parent == null || !NemesisBoss3DLibrary.EnsureLoaded()) return null;
            if (!NemesisBoss3DLibrary.UgvMeshes.ContainsKey("chassis") || NemesisBoss3DLibrary.UgvTexture == null)
                return null;

            var mat = NemesisBoss3DLibrary.CreateTexturedMeshMaterial(NemesisBoss3DLibrary.UgvTexture, "NemesisUgvBodyMat");
            return new NemesisUgvRig3D(parent, mat);
        }

        private void SetPartPose(int idx, Matrix4x4 mat)
        {
            if (idx < 0 || idx >= _hitParts.Length || _hitParts[idx] == null) return;
            _hitParts[idx].LocalPose = mat;
            _hitParts[idx].PoseValid = true;
        }

        internal void UpdatePoseMatrices(Vector2 bodyDir2D, Vector2 turretDir2D)
        {
            Quaternion bodyRot = Dir2DToUnityYaw(bodyDir2D);
            Quaternion turretRot = Dir2DToUnityYaw(turretDir2D);
            Vector3 tPivot = bodyRot * NemesisBoss3DLibrary.UgvTurretPivotUnity;

            SetPartPose(0, Matrix4x4.TRS(Vector3.zero, bodyRot, Vector3.one));
            SetPartPose(1, Matrix4x4.TRS(tPivot, turretRot, Vector3.one));
            _projCacheFrame = -1;
        }

        internal bool TryRayTestSilhouette(Vector2 segA, Vector2 segB, Vector2 dir, out Vector2 hitPt, out float hitAlongT)
        {
            hitPt = segA;
            hitAlongT = float.MaxValue;
            if (_disposed || _hitParts == null || _hitParts.Length == 0) return false;

            Vector2 curQ = GetQuadWorldPos2D();
            if (_projCacheFrame != Time.frameCount || (_projCacheQuadPos - curQ).sqrMagnitude > 1e-6f)
            {
                _projCacheQuadPos = curQ;
                ProjectPartsAndBuildHulls(_hitParts, 0.10f, ref _gMinX, ref _gMaxX, ref _gMinY, ref _gMaxY, out _hasValidProjHull);
                _projCacheFrame = Time.frameCount;
            }
            return TryRayTestProjectedParts(_hitParts, _hasValidProjHull, _gMinX, _gMaxX, _gMinY, _gMaxY, segA, segB, dir, 0.14f, out hitPt, out hitAlongT);
        }

        internal void Render(Vector2 bodyDir2D, Vector2 turretDir2D, bool hitFlash, float now, bool force = false)
        {
            if (_disposed || _rt == null || _bodyMat == null) return;
            UpdatePoseMatrices(bodyDir2D, turretDir2D);
            if (!force && now < _nextRenderTime) return;
            _nextRenderTime = now + 0.036f;

            if (!_rt.IsCreated()) _rt.Create();
            var cmd = NemesisBoss3DLibrary.GetSharedCommandBuffer();
            if (cmd == null) return;

            Color tint = ComputeAmbientAndHitTint(hitFlash);
            _bodyMat.color = tint;
            if (_bodyMat.HasProperty("_BaseColor")) _bodyMat.SetColor("_BaseColor", tint);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                if (NemesisBoss3DLibrary.UgvMeshes.TryGetValue("chassis", out var chMesh) && chMesh != null && _hitParts.Length > 0 && _hitParts[0].PoseValid)
                {
                    cmd.DrawMesh(chMesh, _hitParts[0].LocalPose, _bodyMat, 0, 0);
                }
                if (NemesisBoss3DLibrary.UgvMeshes.TryGetValue("turret", out var tuMesh) && tuMesh != null && _hitParts.Length > 1 && _hitParts[1].PoseValid)
                {
                    cmd.DrawMesh(tuMesh, _hitParts[1].LocalPose, _bodyMat, 0, 0);
                }
                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        internal override void Dispose()
        {
            if (_bodyMat != null) UnityEngine.Object.Destroy(_bodyMat);
            base.Dispose();
        }
    }

    internal sealed class NemesisGunshipRig3D : NemesisOffscreenRigBase
    {
        private readonly Material _bodyMat;

        private NemesisGunshipRig3D(Transform parent, Material bodyMat)
            : base("NemesisGunship3D", 512, 0.85f, 3.85f, 17.8f, parent)
        {
            _bodyMat = bodyMat;
        }

        internal static NemesisGunshipRig3D TryCreate(Transform parent)
        {
            if (parent == null || !NemesisBoss3DLibrary.EnsureLoaded()) return null;
            if (!NemesisBoss3DLibrary.GunshipMeshes.ContainsKey("fuselage") || NemesisBoss3DLibrary.GunshipTexture == null)
                return null;

            var mat = NemesisBoss3DLibrary.CreateTexturedMeshMaterial(NemesisBoss3DLibrary.GunshipTexture, "NemesisGunshipMat");
            return new NemesisGunshipRig3D(parent, mat);
        }

        internal void Render(Vector2 heading2D, float bankRollDeg, float pitchDeg, float rotorSpinDeg, bool hitFlash, float now, bool force = false)
        {
            if (_disposed || _rt == null || _bodyMat == null) return;
            if (!force && now < _nextRenderTime) return;
            _nextRenderTime = now + 0.032f;

            if (!_rt.IsCreated()) _rt.Create();
            var cmd = NemesisBoss3DLibrary.GetSharedCommandBuffer();
            if (cmd == null) return;

            Color tint = ComputeAmbientAndHitTint(hitFlash);
            _bodyMat.color = tint;
            if (_bodyMat.HasProperty("_BaseColor")) _bodyMat.SetColor("_BaseColor", tint);

            Quaternion airRot = Dir2DToUnityYaw(heading2D) * Quaternion.Euler(pitchDeg, 0f, bankRollDeg);
            Vector3 pivL = airRot * NemesisBoss3DLibrary.RotorLPivotUnity;
            Vector3 pivR = airRot * NemesisBoss3DLibrary.RotorRPivotUnity;
            Quaternion rotL = airRot * Quaternion.Euler(0f, rotorSpinDeg, 0f);
            Quaternion rotR = airRot * Quaternion.Euler(0f, -rotorSpinDeg, 0f);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                if (NemesisBoss3DLibrary.GunshipMeshes.TryGetValue("fuselage", out var fm) && fm != null)
                    cmd.DrawMesh(fm, Matrix4x4.TRS(Vector3.zero, airRot, Vector3.one), _bodyMat, 0, 0);
                if (NemesisBoss3DLibrary.GunshipMeshes.TryGetValue("rotor_l", out var rl) && rl != null)
                    cmd.DrawMesh(rl, Matrix4x4.TRS(pivL, rotL, Vector3.one), _bodyMat, 0, 0);
                if (NemesisBoss3DLibrary.GunshipMeshes.TryGetValue("rotor_r", out var rr) && rr != null)
                    cmd.DrawMesh(rr, Matrix4x4.TRS(pivR, rotR, Vector3.one), _bodyMat, 0, 0);

                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        internal override void Dispose()
        {
            if (_bodyMat != null) UnityEngine.Object.Destroy(_bodyMat);
            base.Dispose();
        }
    }

    internal sealed class NemesisGunshipWreckRig3D : NemesisOffscreenRigBase
    {
        private readonly Material _wreckMat;

        private NemesisGunshipWreckRig3D(Transform parent, Material wreckMat)
            : base("NemesisGunshipWreck3D", 512, 0.72f, 3.60f, 14.2f, parent)
        {
            _wreckMat = wreckMat;
        }

        internal static NemesisGunshipWreckRig3D TryCreate(Transform parent)
        {
            if (parent == null || !NemesisBoss3DLibrary.EnsureLoaded()) return null;
            if (!NemesisBoss3DLibrary.GunshipMeshes.ContainsKey("wreck") || NemesisBoss3DLibrary.WreckTexture == null)
                return null;

            var mat = NemesisBoss3DLibrary.CreateTexturedMeshMaterial(NemesisBoss3DLibrary.WreckTexture, "NemesisWreckMat");
            return new NemesisGunshipWreckRig3D(parent, mat);
        }

        internal void RenderStatic(float yawDeg, float now, bool force = false)
        {
            if (_disposed || _rt == null || _wreckMat == null) return;
            if (!force && now < _nextRenderTime) return;
            _nextRenderTime = now + 0.35f;

            if (!_rt.IsCreated()) _rt.Create();
            var cmd = NemesisBoss3DLibrary.GetSharedCommandBuffer();
            if (cmd == null) return;

            Color tint = ComputeAmbientAndHitTint(false);
            _wreckMat.color = tint;
            if (_wreckMat.HasProperty("_BaseColor")) _wreckMat.SetColor("_BaseColor", tint);

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                if (NemesisBoss3DLibrary.GunshipMeshes.TryGetValue("wreck", out var wm) && wm != null)
                {
                    cmd.DrawMesh(wm, Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, yawDeg, 0f), Vector3.one), _wreckMat, 0, 0);
                }
                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        internal override void Dispose()
        {
            if (_wreckMat != null) UnityEngine.Object.Destroy(_wreckMat);
            base.Dispose();
        }
    }

    internal sealed class NemesisIronMechRig3D : NemesisOffscreenRigBase
    {
        private static readonly string[] MechNodeOrder =
        {
            "pelvis_base",
            "leg_L_thigh", "leg_L_shin", "leg_L_foot",
            "leg_R_thigh", "leg_R_shin", "leg_R_foot",
            "torso_hull", "power_core", "left_shoulder_gl",
            "right_arm_mount", "right_mg_body", "right_mg_barrels",
        };

        private readonly Dictionary<string, Material> _partMats;
        private readonly ProjectedPartHull[] _hitParts;
        private readonly Dictionary<string, int> _partIndexMap;
        private int _projCacheFrame = -1;
        private Vector2 _projCacheQuadPos;
        private bool _hasValidProjHull;
        private float _gMinX, _gMaxX, _gMinY, _gMaxY;

        private NemesisIronMechRig3D(Transform parent, Dictionary<string, Material> partMats)
            : base("NemesisIronMech3D", 256, 2.30f, 2.95f, 5.45f, parent)
        {
            _partMats = partMats;
            float pitchRad = 48f * Mathf.Deg2Rad;
            _quadGo.transform.localPosition = new Vector3(0f, 2.30f * Mathf.Cos(pitchRad), 0f);
            _hitParts = CreateProjectedPartHulls(MechNodeOrder, NemesisBoss3DLibrary.MechPartHulls);
            _partIndexMap = new Dictionary<string, int>(_hitParts.Length, StringComparer.Ordinal);
            for (int i = 0; i < _hitParts.Length; i++)
            {
                if (_hitParts[i] != null && !string.IsNullOrEmpty(_hitParts[i].Name))
                    _partIndexMap[_hitParts[i].Name] = i;
            }
        }

        internal static NemesisIronMechRig3D TryCreate(Transform parent)
        {
            if (parent == null || !NemesisBoss3DLibrary.EnsureLoaded()) return null;
            if (NemesisBoss3DLibrary.MechMeshes.Count < 10 || NemesisBoss3DLibrary.MechPartTextures.Count == 0)
                return null;

            var mats = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (var kv in NemesisBoss3DLibrary.MechPartTextures)
            {
                mats[kv.Key] = NemesisBoss3DLibrary.CreateTexturedMeshMaterial(kv.Value, "IronMechMat_" + kv.Key);
            }
            return new NemesisIronMechRig3D(parent, mats);
        }

        private void RecordNodePose(string nodeName, Matrix4x4 xform)
        {
            if (_partIndexMap != null && _partIndexMap.TryGetValue(nodeName, out int idx) &&
                idx >= 0 && idx < _hitParts.Length && _hitParts[idx] != null)
            {
                _hitParts[idx].LocalPose = xform;
                _hitParts[idx].PoseValid = true;
            }
        }

        private void UpdatePoseMatrices(
            Vector2 legDir2D,
            Vector2 torsoDir2D,
            float walkPhase,
            float barrelSpinDeg,
            float recoilOffset)
        {
            Quaternion rLeg = Dir2DToUnityYaw(legDir2D);
            Quaternion rTorso = Dir2DToUnityYaw(torsoDir2D);

            bool walking = walkPhase > 0.001f;
            float wSin = Mathf.Sin(walkPhase * 2f * Mathf.PI);
            float wCos = Mathf.Cos(walkPhase * 2f * Mathf.PI);
            float lThighP = walking ? 22f * wCos : 0f;
            float rThighP = walking ? -22f * wCos : 0f;
            float lShinP = walking ? -28f * Mathf.Max(0f, wSin) - 8f * Mathf.Max(0f, -wCos) : 0f;
            float rShinP = walking ? -28f * Mathf.Max(0f, -wSin) - 8f * Mathf.Max(0f, wCos) : 0f;
            float lFootP = -(lThighP + lShinP) * 0.7f;
            float rFootP = -(rThighP + rShinP) * 0.7f;
            float lLift = walking ? Mathf.Max(0f, wSin) * 0.34f : 0f;
            float rLift = walking ? Mathf.Max(0f, -wSin) * 0.34f : 0f;
            float lStride = walking ? 0.56f * wCos : 0f;
            float rStride = walking ? -0.56f * wCos : 0f;
            float bodyBob = walking ? 0.07f * Mathf.Abs(wSin) - 0.03f : 0f;

            RecordNodePose("pelvis_base", Matrix4x4.TRS(new Vector3(0f, bodyBob, 0f), rLeg, Vector3.one));
            RecordLegChain(true, rLeg, NemesisBoss3DLibrary.MechHipLeft.x, lThighP, lShinP, lFootP, lLift, lStride, bodyBob);
            RecordLegChain(false, rLeg, NemesisBoss3DLibrary.MechHipRight.x, rThighP, rShinP, rFootP, rLift, rStride, bodyBob);

            Vector3 waistPos = new Vector3(0f, NemesisBoss3DLibrary.MechWaistPivot.y + bodyBob, 0f);
            Matrix4x4 torsoMat = Matrix4x4.TRS(waistPos, rTorso, Vector3.one);
            RecordNodePose("torso_hull", torsoMat);
            RecordNodePose("power_core", torsoMat);
            RecordNodePose("left_shoulder_gl", torsoMat);
            RecordNodePose("right_arm_mount", torsoMat);
            RecordNodePose("right_mg_body", torsoMat * Matrix4x4.TRS(new Vector3(0f, 0f, -recoilOffset), Quaternion.identity, Vector3.one));
            RecordNodePose("right_mg_barrels", torsoMat * Matrix4x4.TRS(
                NemesisBoss3DLibrary.MechMgBarrelPivot + new Vector3(0f, 0f, -recoilOffset),
                Quaternion.Euler(0f, 0f, barrelSpinDeg),
                Vector3.one));
            _projCacheFrame = -1;
        }

        private void RecordLegChain(
            bool isLeft,
            Quaternion rLegYaw,
            float hipX,
            float thighP,
            float shinP,
            float footP,
            float liftY,
            float strideZ,
            float bodyBob)
        {
            Vector3 hipLocal = new Vector3(0f, bodyBob, 0f) + (rLegYaw * new Vector3(hipX, NemesisBoss3DLibrary.MechHipLeft.y, -strideZ * 0.25f));
            Quaternion rThigh = rLegYaw * Quaternion.Euler(-thighP, 0f, 0f);
            Vector3 kneePos = hipLocal + (rThigh * NemesisBoss3DLibrary.MechThighToKnee);
            Quaternion rShin = rLegYaw * Quaternion.Euler(-(thighP + shinP), 0f, 0f);
            Vector3 anklePos = kneePos + (rShin * NemesisBoss3DLibrary.MechShinToAnkle);

            float dz = (0.38f + liftY) - anklePos.y;
            if (dz > -0.15f)
            {
                hipLocal.y += dz;
                kneePos.y += dz;
                anklePos.y += dz;
            }
            Quaternion rFoot = rLegYaw * Quaternion.Euler(-(thighP + shinP + footP), 0f, 0f);

            string pfx = isLeft ? "leg_L_" : "leg_R_";
            RecordNodePose(pfx + "thigh", Matrix4x4.TRS(hipLocal, rThigh, Vector3.one));
            RecordNodePose(pfx + "shin", Matrix4x4.TRS(kneePos, rShin, Vector3.one));
            RecordNodePose(pfx + "foot", Matrix4x4.TRS(anklePos, rFoot, Vector3.one));
        }

        internal bool TryRayTestSilhouette(Vector2 segA, Vector2 segB, Vector2 dir, out Vector2 hitPt, out float hitAlongT)
        {
            hitPt = segA;
            hitAlongT = float.MaxValue;
            if (_disposed || _hitParts == null || _hitParts.Length == 0) return false;

            Vector2 curQ = GetQuadWorldPos2D();
            if (_projCacheFrame != Time.frameCount || (_projCacheQuadPos - curQ).sqrMagnitude > 1e-6f)
            {
                _projCacheQuadPos = curQ;
                ProjectPartsAndBuildHulls(_hitParts, 0.12f, ref _gMinX, ref _gMaxX, ref _gMinY, ref _gMaxY, out _hasValidProjHull);
                _projCacheFrame = Time.frameCount;
            }
            return TryRayTestProjectedParts(_hitParts, _hasValidProjHull, _gMinX, _gMaxX, _gMinY, _gMaxY, segA, segB, dir, 0.16f, out hitPt, out hitAlongT);
        }

        internal void Render(
            Vector2 legDir2D,
            Vector2 torsoDir2D,
            float walkPhase,
            float barrelSpinDeg,
            float recoilOffset,
            bool hitFlash,
            float now,
            bool force = false)
        {
            if (_disposed || _rt == null) return;
            UpdatePoseMatrices(legDir2D, torsoDir2D, walkPhase, barrelSpinDeg, recoilOffset);
            if (!force && now < _nextRenderTime) return;
            _nextRenderTime = now + 0.036f;

            if (!_rt.IsCreated()) _rt.Create();
            var cmd = NemesisBoss3DLibrary.GetSharedCommandBuffer();
            if (cmd == null) return;

            Color tint = ComputeAmbientAndHitTint(hitFlash);
            foreach (var mat in _partMats.Values)
            {
                if (mat == null) continue;
                mat.color = tint;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            }

            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cmd.Clear();
                cmd.SetRenderTarget(new RenderTargetIdentifier(_rt));
                cmd.SetViewport(new Rect(0f, 0f, _rt.width, _rt.height));
                cmd.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cmd.SetViewProjectionMatrices(_viewMatrix, _projMatrix);

                for (int i = 0; i < _hitParts.Length; i++)
                {
                    var part = _hitParts[i];
                    if (part != null && part.PoseValid)
                    {
                        DrawNode(cmd, part.Name, part.LocalPose);
                    }
                }

                Graphics.ExecuteCommandBuffer(cmd);
            }
            catch { }
            finally
            {
                RenderTexture.active = prevActive;
            }
        }

        private void DrawNode(CommandBuffer cmd, string nodeName, Matrix4x4 xform)
        {
            if (!NemesisBoss3DLibrary.MechMeshes.TryGetValue(nodeName, out var mesh) || mesh == null) return;
            if (!NemesisBoss3DLibrary.MechNodeToPart.TryGetValue(nodeName, out var partId)) return;
            if (!_partMats.TryGetValue(partId, out var mat) || mat == null) return;
            cmd.DrawMesh(mesh, xform, mat, 0, 0);
        }

        internal override void Dispose()
        {
            foreach (var mat in _partMats.Values)
            {
                if (mat != null) UnityEngine.Object.Destroy(mat);
            }
            _partMats.Clear();
            base.Dispose();
        }
    }
}
