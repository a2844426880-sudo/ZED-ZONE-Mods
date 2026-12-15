using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    internal sealed class TitanLiveryPalette
    {
        public string Id;
        public string DisplayNameCn;
        public Texture2D AtlasLampOff;
        public Texture2D AtlasLampOn;
    }

    internal sealed class TitanPartNodeGeometry
    {
        public string PartId;
        public string NodeName;
        public Mesh Mesh;
        public Vector3[] CompactVerts;
        public Vector3[] ExactLocalVerts;
        public int[] SingleTris;
        public int[] DoubleTris;

        public bool IsHdMesh;
        public FilterMode HdFilterMode = FilterMode.Bilinear;
        public Texture2D HdTexOliveOff;
        public Texture2D HdTexOliveOn;
        public Texture2D HdTexObsidianOff;
        public Texture2D HdTexObsidianOn;

        public Vector3[] CpuVerts;
        public Vector3[] CpuNormals;
        public Vector2[] CpuUvs;
        public int[] CpuTris;
        public int HdTexWidth;
        public int HdTexHeight;
    }

    internal static class TitanBlueprintLoader
    {
        private const int MatCount = 26;
        private const int AtlasWidth = 512;   // 32 shade columns x 16px (smooth shading + micro steel grain)
        private const int AtlasHeight = 512;  // 32 material rows x 16px (supports up to 32 materials)

        internal static bool IsLoaded { get; private set; }
        internal static bool IsModularBlueprintLoaded { get; private set; }
        internal static string LastError { get; private set; }
        internal static Vector3[] SubmeshBoundPivot => _emptyPivot;
        private static readonly Vector3[] _emptyPivot = Array.Empty<Vector3>();

        // Legacy default-mech compatibility maps (default starter loadout)
        internal static readonly Dictionary<string, Mesh> MeshesByNode = new Dictionary<string, Mesh>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, Vector3[]> CompactVertsByNode = new Dictionary<string, Vector3[]>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, int[]> DoubleSidedTrisByNode = new Dictionary<string, int[]>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, string> NodePartIds = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, TitanLiveryPalette> Liveries = new Dictionary<string, TitanLiveryPalette>(StringComparer.Ordinal);

        // Full Stage 2B modular library: partId -> (nodeName -> geometry)
        internal static readonly Dictionary<string, Dictionary<string, TitanPartNodeGeometry>> PartGeometries =
            new Dictionary<string, Dictionary<string, TitanPartNodeGeometry>>(StringComparer.Ordinal);

        // Static Base Factory 889550 gantry meshes
        internal static readonly Dictionary<string, TitanPartNodeGeometry> FactoryEmptyMeshes =
            new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, TitanPartNodeGeometry> FactoryDockedMeshes =
            new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);

        internal static Vector3 HipLeftLocal = new Vector3(-0.78f, 2.32f, 0.0f);
        internal static Vector3 HipRightLocal = new Vector3(0.78f, 2.32f, 0.0f);
        internal static Vector3 ThighToKneeLocal = new Vector3(0.0f, -0.78f, 0.06f);
        internal static Vector3 ShinToAnkleLocal = new Vector3(0.0f, -1.10f, -0.07f);
        internal static Vector3 WaistPivotLocal = new Vector3(0.0f, 2.74f, 0.0f);
        internal static Vector3 MgBarrelPivotLocal = new Vector3(1.34f, 0.34f, 0.80f);
        internal static Vector3 LampLeftLocal = new Vector3(-0.52f, 0.79f, 0.71f);
        internal static Vector3 LampRightLocal = new Vector3(0.52f, 0.79f, 0.71f);
        internal static Vector3 VulcanMuzzleInTorsoLocal = new Vector3(1.34f, 0.34f, 2.12f);
        internal static Vector3 GrenadeMuzzleInTorsoLocal = new Vector3(-1.20f, 1.50f, 0.60f);

        private static readonly Vector3 KeyLightDirBp = new Vector3(0.52f, -0.60f, 0.74f).normalized;
        private static readonly Vector3 RimLightDirBp = new Vector3(-0.62f, 0.48f, 0.45f).normalized;

        internal static bool EnsureLoaded(string modDir)
        {
            if (IsLoaded) return true;
            LastError = null;
            try
            {
                string bpPath = FindBlueprintPath(modDir, out bool isModular);
                if (string.IsNullOrEmpty(bpPath) || !File.Exists(bpPath))
                {
                    LastError = "Blueprint JSON not found in " + (modDir ?? "(null)");
                    ZedTitanMechPlugin.LogError(LastError);
                    return false;
                }

                string json = File.ReadAllText(bpPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("joints", out var jointsEl))
                {
                    HipLeftLocal = ReadJoint(jointsEl, "hip_left", HipLeftLocal);
                    HipRightLocal = ReadJoint(jointsEl, "hip_right", HipRightLocal);
                    ThighToKneeLocal = ReadJoint(jointsEl, "thigh_to_knee", ThighToKneeLocal);
                    ShinToAnkleLocal = ReadJoint(jointsEl, "shin_to_ankle", ShinToAnkleLocal);
                    WaistPivotLocal = ReadJoint(jointsEl, "waist_pivot", WaistPivotLocal);
                    MgBarrelPivotLocal = ReadJoint(jointsEl, "mg_barrel_pivot", MgBarrelPivotLocal);
                    LampLeftLocal = ReadJoint(jointsEl, "lamp_left", LampLeftLocal);
                    LampRightLocal = ReadJoint(jointsEl, "lamp_right", LampRightLocal);
                }

                Liveries.Clear();
                if (root.TryGetProperty("liveries", out var livEl))
                {
                    foreach (var prop in livEl.EnumerateObject())
                    {
                        Liveries[prop.Name] = BuildLiveryPalette(prop.Name, prop.Value);
                    }
                }

                MeshesByNode.Clear();
                CompactVertsByNode.Clear();
                DoubleSidedTrisByNode.Clear();
                NodePartIds.Clear();
                PartGeometries.Clear();
                FactoryEmptyMeshes.Clear();
                FactoryDockedMeshes.Clear();

                if (isModular && root.TryGetProperty("parts", out var partsEl))
                {
                    IsModularBlueprintLoaded = true;
                    foreach (var partProp in partsEl.EnumerateObject())
                    {
                        string partId = partProp.Name;
                        var nodeDict = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
                        foreach (var smProp in partProp.Value.EnumerateObject())
                        {
                            string nodeName = smProp.Name;
                            var geom = BuildPartNodeGeometry(partId, nodeName, smProp.Value);
                            if (geom != null && geom.Mesh != null)
                            {
                                nodeDict[nodeName] = geom;
                            }
                        }
                        PartGeometries[partId] = nodeDict;
                    }

                    if (root.TryGetProperty("factory", out var facEl))
                    {
                        if (facEl.TryGetProperty("empty", out var empEl))
                        {
                            foreach (var smProp in empEl.EnumerateObject())
                            {
                                var g = BuildPartNodeGeometry("factory_empty", smProp.Name, smProp.Value);
                                if (g != null && g.Mesh != null) FactoryEmptyMeshes[smProp.Name] = g;
                            }
                        }
                        if (facEl.TryGetProperty("docked", out var docEl))
                        {
                            foreach (var smProp in docEl.EnumerateObject())
                            {
                                var g = BuildPartNodeGeometry("factory_docked", smProp.Name, smProp.Value);
                                if (g != null && g.Mesh != null) FactoryDockedMeshes[smProp.Name] = g;
                            }
                        }
                    }

                    LoadHdOverrides(modDir);

                    // Populate legacy compatibility maps using default starter 5 parts
                    var defaultNodes = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
                    CollectSubmeshesForLoadout(new TitanLoadoutState(), defaultNodes);
                    foreach (var kv in defaultNodes)
                    {
                        MeshesByNode[kv.Key] = kv.Value.Mesh;
                        CompactVertsByNode[kv.Key] = kv.Value.CompactVerts;
                        DoubleSidedTrisByNode[kv.Key] = kv.Value.DoubleTris;
                        NodePartIds[kv.Key] = kv.Value.PartId;
                    }
                }
                else if (root.TryGetProperty("submeshes", out var smEl))
                {
                    IsModularBlueprintLoaded = false;
                    foreach (var prop in smEl.EnumerateObject())
                    {
                        string nodeName = prop.Name;
                        string partId = prop.Value.TryGetProperty("part_id", out var pEl) ? (pEl.GetString() ?? nodeName) : nodeName;
                        var geom = BuildPartNodeGeometry(partId, nodeName, prop.Value);
                        if (geom != null && geom.Mesh != null)
                        {
                            MeshesByNode[nodeName] = geom.Mesh;
                            CompactVertsByNode[nodeName] = geom.CompactVerts;
                            DoubleSidedTrisByNode[nodeName] = geom.DoubleTris;
                            NodePartIds[nodeName] = partId;
                        }
                    }
                }

                IsLoaded = MeshesByNode.Count > 0 && Liveries.Count > 0;
                ZedTitanMechPlugin.LogInfo(
                    $"Blueprint loaded ({(IsModularBlueprintLoaded ? "Modular v3" : "Legacy")}): " +
                    $"parts={PartGeometries.Count}, factoryEmpty={FactoryEmptyMeshes.Count}, liveries={Liveries.Count}, path={bpPath}");
                return IsLoaded;
            }
            catch (Exception ex)
            {
                LastError = "Blueprint load failed: " + ex;
                ZedTitanMechPlugin.LogError(LastError);
                return false;
            }
        }

        private static string FindBlueprintPath(string modDir, out bool isModular)
        {
            isModular = true;
            if (!string.IsNullOrEmpty(modDir))
            {
                string pModular = Path.Combine(modDir, "assets", "modular_mech_blueprint.json");
                if (File.Exists(pModular)) return pModular;

                string pTool = Path.Combine(modDir, "..", "..", "ZedModKit", "tools", "MechPreviewStudio", "modular_mech_blueprint.json");
                if (File.Exists(pTool)) return pTool;
            }
            isModular = false;
            return !string.IsNullOrEmpty(modDir) ? Path.Combine(modDir, "assets", "mech_blueprint.json") : null;
        }

        internal static Texture2D ResolveHdTexture(TitanPartNodeGeometry geom, string liveryId, bool lampOn)
        {
            if (geom == null || !geom.IsHdMesh) return null;
            bool isObs = string.Equals(liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase);
            if (isObs)
            {
                if (lampOn)
                    return geom.HdTexObsidianOn ?? geom.HdTexObsidianOff ?? geom.HdTexOliveOn ?? geom.HdTexOliveOff;
                return geom.HdTexObsidianOff ?? geom.HdTexOliveOff;
            }
            if (lampOn)
                return geom.HdTexOliveOn ?? geom.HdTexOliveOff ?? geom.HdTexObsidianOn ?? geom.HdTexObsidianOff;
            return geom.HdTexOliveOff ?? geom.HdTexObsidianOff;
        }

        private sealed class CachedHdTexPixels
        {
            public int Width;
            public int Height;
            public Color32[] Pixels;
        }

        private static readonly Dictionary<IntPtr, CachedHdTexPixels> _hdTexPixelCache = new Dictionary<IntPtr, CachedHdTexPixels>(48);

        internal static Color32[] GetHdTexturePixelsCached(Texture2D tex, out int w, out int h)
        {
            w = 0;
            h = 0;
            if (tex == null) return null;
            IntPtr ptr = tex.Pointer;
            if (_hdTexPixelCache.TryGetValue(ptr, out var entry) && entry != null && entry.Pixels != null)
            {
                w = entry.Width;
                h = entry.Height;
                return entry.Pixels;
            }

            try
            {
                int tw = tex.width;
                int th = tex.height;
                if (tw <= 0 || th <= 0) return null;
                var ilPx = tex.GetPixels32();
                if (ilPx == null || ilPx.Length != tw * th) return null;
                var managed = new Color32[ilPx.Length];
                for (int i = 0; i < managed.Length; i++) managed[i] = ilPx[i];
                _hdTexPixelCache[ptr] = new CachedHdTexPixels { Width = tw, Height = th, Pixels = managed };
                w = tw;
                h = th;
                return managed;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogError($"Failed to read HD texture pixels ({tex.name}): {ex.Message}");
                return null;
            }
        }

        internal static bool TryGetFirstHdGeomForPart(string partId, out TitanPartNodeGeometry geom)
        {
            geom = null;
            if (string.IsNullOrEmpty(partId)) return false;
            if (!PartGeometries.TryGetValue(partId, out var dict) || dict == null) return false;
            foreach (var kv in dict)
            {
                if (kv.Value != null && kv.Value.IsHdMesh)
                {
                    geom = kv.Value;
                    return true;
                }
            }
            return false;
        }

        private static string FindHdMechDirectory(string modDir)
        {
            if (string.IsNullOrEmpty(modDir)) return null;
            string pDeployed = Path.Combine(modDir, "assets", "hd_mech");
            if (Directory.Exists(pDeployed)) return pDeployed;

            string pStaging = Path.Combine(modDir, "..", "..", "ZedModKit", "assets_staging", "hd_mech");
            if (Directory.Exists(pStaging)) return pStaging;
            return null;
        }

        private static void LoadHdOverrides(string modDir)
        {
            string hdRoot = FindHdMechDirectory(modDir);
            if (string.IsNullOrEmpty(hdRoot) || !Directory.Exists(hdRoot)) return;

            var sw = Stopwatch.StartNew();
            int loadedParts = 0;
            int loadedNodes = 0;
            int totalTris = 0;

            string[] partDirs = Directory.GetDirectories(hdRoot);
            for (int d = 0; d < partDirs.Length; d++)
            {
                string partDir = partDirs[d];
                string manifestPath = Path.Combine(partDir, "manifest.json");
                if (!File.Exists(manifestPath)) continue;

                try
                {
                    string mfJson = File.ReadAllText(manifestPath);
                    using var mfDoc = JsonDocument.Parse(mfJson);
                    var mfRoot = mfDoc.RootElement;

                    string partId = mfRoot.TryGetProperty("part_id", out var pidEl)
                        ? (pidEl.GetString() ?? Path.GetFileName(partDir))
                        : Path.GetFileName(partDir);
                    if (string.IsNullOrEmpty(partId)) continue;

                    FilterMode filterMode = FilterMode.Bilinear;
                    if (mfRoot.TryGetProperty("filter_mode", out var fmEl))
                    {
                        string fmStr = fmEl.GetString();
                        if (string.Equals(fmStr, "point", StringComparison.OrdinalIgnoreCase))
                            filterMode = FilterMode.Point;
                    }

                    if (!mfRoot.TryGetProperty("textures", out var texEl) || !mfRoot.TryGetProperty("nodes", out var nodesEl))
                        continue;

                    var localTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
                    Texture2D texOliveOff = ResolveManifestTexture(partDir, texEl, "wasteland_olive_off", filterMode, localTexCache);
                    Texture2D texOliveOn = ResolveManifestTexture(partDir, texEl, "wasteland_olive_on", filterMode, localTexCache);
                    Texture2D texObsOff = ResolveManifestTexture(partDir, texEl, "obsidian_guard_off", filterMode, localTexCache);
                    Texture2D texObsOn = ResolveManifestTexture(partDir, texEl, "obsidian_guard_on", filterMode, localTexCache);

                    if (texOliveOff == null && texObsOff == null) continue;

                    if (!PartGeometries.TryGetValue(partId, out var nodeDict) || nodeDict == null)
                    {
                        nodeDict = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
                        PartGeometries[partId] = nodeDict;
                    }

                    int partNodeHits = 0;
                    foreach (var nProp in nodesEl.EnumerateObject())
                    {
                        string nodeName = nProp.Name;
                        string tmFile = nProp.Value.GetString();
                        if (string.IsNullOrEmpty(nodeName) || string.IsNullOrEmpty(tmFile)) continue;

                        string tmPath = Path.Combine(partDir, tmFile);
                        if (!File.Exists(tmPath)) continue;

                        Mesh hdMesh = ReadTmeshFile(
                            tmPath,
                            $"TitanHD_{partId}_{nodeName}",
                            out int triCnt,
                            out Vector3[] cpuVerts,
                            out Vector3[] cpuNormals,
                            out Vector2[] cpuUvs,
                            out int[] cpuTris);
                        if (hdMesh == null) continue;

                        Texture2D refSizeTex = texOliveOff ?? texObsOff ?? texOliveOn ?? texObsOn;
                        int texW = refSizeTex != null ? refSizeTex.width : 1024;
                        int texH = refSizeTex != null ? refSizeTex.height : 1024;

                        if (nodeDict.TryGetValue(nodeName, out var existingGeom) && existingGeom != null)
                        {
                            // 严格保留原有低面代理壳 CompactVerts/ExactLocalVerts/SingleTris/DoubleTris，零额外 CPU 开销
                            if (existingGeom.Mesh != null)
                            {
                                try { UnityEngine.Object.Destroy(existingGeom.Mesh); } catch { }
                            }
                            existingGeom.Mesh = hdMesh;
                            existingGeom.IsHdMesh = true;
                            existingGeom.HdFilterMode = filterMode;
                            existingGeom.HdTexOliveOff = texOliveOff;
                            existingGeom.HdTexOliveOn = texOliveOn;
                            existingGeom.HdTexObsidianOff = texObsOff;
                            existingGeom.HdTexObsidianOn = texObsOn;
                            existingGeom.CpuVerts = cpuVerts;
                            existingGeom.CpuNormals = cpuNormals;
                            existingGeom.CpuUvs = cpuUvs;
                            existingGeom.CpuTris = cpuTris;
                            existingGeom.HdTexWidth = texW;
                            existingGeom.HdTexHeight = texH;
                        }
                        else
                        {
                            nodeDict[nodeName] = new TitanPartNodeGeometry
                            {
                                PartId = partId,
                                NodeName = nodeName,
                                Mesh = hdMesh,
                                CompactVerts = Array.Empty<Vector3>(),
                                ExactLocalVerts = Array.Empty<Vector3>(),
                                SingleTris = Array.Empty<int>(),
                                DoubleTris = Array.Empty<int>(),
                                IsHdMesh = true,
                                HdFilterMode = filterMode,
                                HdTexOliveOff = texOliveOff,
                                HdTexOliveOn = texOliveOn,
                                HdTexObsidianOff = texObsOff,
                                HdTexObsidianOn = texObsOn,
                                CpuVerts = cpuVerts,
                                CpuNormals = cpuNormals,
                                CpuUvs = cpuUvs,
                                CpuTris = cpuTris,
                                HdTexWidth = texW,
                                HdTexHeight = texH,
                            };
                        }

                        partNodeHits++;
                        loadedNodes++;
                        totalTris += triCnt;
                    }

                    if (partNodeHits > 0) loadedParts++;
                }
                catch (Exception ex)
                {
                    ZedTitanMechPlugin.LogError($"HD part override load failed ({partDir}): {ex.Message}");
                }
            }

            sw.Stop();
            if (loadedParts > 0)
            {
                ZedTitanMechPlugin.LogInfo(
                    $"HD 3D overrides loaded: parts={loadedParts}, nodes={loadedNodes}, totalTris={totalTris}, elapsedMs={sw.ElapsedMilliseconds}, path={hdRoot}");
            }
        }

        private static Texture2D ResolveManifestTexture(
            string partDir,
            JsonElement texEl,
            string key,
            FilterMode filterMode,
            Dictionary<string, Texture2D> cache)
        {
            if (!texEl.TryGetProperty(key, out var valEl)) return null;
            string fname = valEl.GetString();
            if (string.IsNullOrEmpty(fname)) return null;
            string fullPath = Path.Combine(partDir, fname);
            if (!File.Exists(fullPath)) return null;
            if (cache.TryGetValue(fullPath, out var cached) && cached != null) return cached;

            Texture2D tex = LoadHdPngTexture(fullPath, filterMode, Path.GetFileNameWithoutExtension(fname));
            if (tex != null) cache[fullPath] = tex;
            return tex;
        }

        private static Texture2D LoadHdPngTexture(string pngPath, FilterMode filterMode, string texName)
        {
            byte[] raw = File.ReadAllBytes(pngPath);
            if (raw == null || raw.Length < 16) return null;

            var il2cppBytes = new Il2CppStructArray<byte>(raw.Length);
            for (int i = 0; i < raw.Length; i++) il2cppBytes[i] = raw[i];

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.name = texName ?? "TitanHdTex";
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (!ImageConversion.LoadImage(tex, il2cppBytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.filterMode = filterMode;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        private static Mesh ReadTmeshFile(
            string tmeshPath,
            string meshName,
            out int triCount,
            out Vector3[] verts,
            out Vector3[] normals,
            out Vector2[] uvs,
            out int[] tris)
        {
            triCount = 0;
            verts = null;
            normals = null;
            uvs = null;
            tris = null;

            using var fs = File.OpenRead(tmeshPath);
            if (fs.Length < 16) return null;
            using var br = new BinaryReader(fs);

            byte m0 = br.ReadByte();
            byte m1 = br.ReadByte();
            byte m2 = br.ReadByte();
            byte m3 = br.ReadByte();
            if (m0 != (byte)'T' || m1 != (byte)'M' || m2 != (byte)'S' || m3 != (byte)'H')
            {
                ZedTitanMechPlugin.LogError($"Invalid tmesh magic in {tmeshPath}");
                return null;
            }

            ushort version = br.ReadUInt16();
            ushort flags = br.ReadUInt16();
            int vertexCount = br.ReadInt32();
            int indexCount = br.ReadInt32();

            if (version != 1 || vertexCount <= 0 || vertexCount >= 65535 || indexCount <= 0 || (indexCount % 3) != 0)
            {
                ZedTitanMechPlugin.LogError($"Invalid tmesh header in {tmeshPath}: v={version}, verts={vertexCount}, idx={indexCount}");
                return null;
            }

            long expectedBytes = 16L + (long)vertexCount * 32L + (long)indexCount * 4L;
            if (fs.Length < expectedBytes)
            {
                ZedTitanMechPlugin.LogError($"Truncated tmesh file {tmeshPath}: actual={fs.Length}, expected={expectedBytes}");
                return null;
            }

            bool isUnityLocal = (flags & 1) != 0;
            verts = new Vector3[vertexCount];
            normals = new Vector3[vertexCount];
            uvs = new Vector2[vertexCount];
            tris = new int[indexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                float x = br.ReadSingle();
                float y = br.ReadSingle();
                float z = br.ReadSingle();
                verts[i] = isUnityLocal ? new Vector3(x, y, z) : MapPointBpToUnity(new Vector3(x, y, z));
            }
            for (int i = 0; i < vertexCount; i++)
            {
                float nx = br.ReadSingle();
                float ny = br.ReadSingle();
                float nz = br.ReadSingle();
                Vector3 n = isUnityLocal ? new Vector3(nx, ny, nz) : MapPointBpToUnity(new Vector3(nx, ny, nz));
                normals[i] = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
            }
            for (int i = 0; i < vertexCount; i++)
            {
                float u = br.ReadSingle();
                float v = br.ReadSingle();
                uvs[i] = new Vector2(u, v);
            }
            for (int i = 0; i < indexCount; i += 3)
            {
                int i0 = br.ReadInt32();
                int i1 = br.ReadInt32();
                int i2 = br.ReadInt32();
                if (i0 < 0 || i0 >= vertexCount || i1 < 0 || i1 >= vertexCount || i2 < 0 || i2 >= vertexCount)
                {
                    ZedTitanMechPlugin.LogError($"Index out of range in {tmeshPath}");
                    return null;
                }
                if (isUnityLocal)
                {
                    tris[i] = i0;
                    tris[i + 1] = i1;
                    tris[i + 2] = i2;
                }
                else
                {
                    // BP -> Unity 行列式 -1，必须反转三角形绕序 [i0, i2, i1]
                    tris[i] = i0;
                    tris[i + 1] = i2;
                    tris[i + 2] = i1;
                }
            }

            triCount = indexCount / 3;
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

        internal static void CollectSubmeshesForLoadout(TitanLoadoutState loadout, Dictionary<string, TitanPartNodeGeometry> outNodes)
        {
            outNodes.Clear();
            if (loadout == null) return;

            if (IsModularBlueprintLoaded && PartGeometries.Count > 0)
            {
                void MergePart(string partId)
                {
                    if (string.IsNullOrEmpty(partId)) return;
                    if (!PartGeometries.TryGetValue(partId, out var dict) || dict == null) return;
                    foreach (var kv in dict)
                    {
                        if (string.Equals(kv.Key, "right_mg_flash", StringComparison.Ordinal)) continue;
                        outNodes[kv.Key] = kv.Value;
                    }
                }

                MergePart(loadout.LegsId);
                MergePart(loadout.TorsoId);
                MergePart(loadout.CoreId);
                MergePart(loadout.LeftShoulderId);
                MergePart(loadout.RightArmId);
                return;
            }

            // Legacy fallback when modular blueprint isn't present
            foreach (var kv in MeshesByNode)
            {
                if (string.Equals(kv.Key, "right_mg_flash", StringComparison.Ordinal)) continue;
                outNodes[kv.Key] = new TitanPartNodeGeometry
                {
                    PartId = NodePartIds.TryGetValue(kv.Key, out var pid) ? pid : kv.Key,
                    NodeName = kv.Key,
                    Mesh = kv.Value,
                    CompactVerts = CompactVertsByNode.TryGetValue(kv.Key, out var cv) ? cv : Array.Empty<Vector3>(),
                    DoubleTris = DoubleSidedTrisByNode.TryGetValue(kv.Key, out var dt) ? dt : Array.Empty<int>(),
                };
            }
        }

        internal static Mesh BuildSubmeshUnityMesh(string nodeName, JsonElement smEl)
        {
            var geom = BuildPartNodeGeometry("legacy", nodeName, smEl);
            if (geom != null)
            {
                CompactVertsByNode[nodeName] = geom.CompactVerts;
                DoubleSidedTrisByNode[nodeName] = geom.DoubleTris;
                return geom.Mesh;
            }
            return null;
        }

        internal static TitanPartNodeGeometry BuildPartNodeGeometry(string partId, string nodeName, JsonElement smEl)
        {
            var vertsEl = smEl.GetProperty("verts");
            var trisEl = smEl.GetProperty("tris");
            var matsEl = smEl.GetProperty("mats");

            int rawVCount = vertsEl.GetArrayLength();
            var bpVerts = new Vector3[rawVCount];
            var compactVerts = new Vector3[rawVCount];
            var exactLocalVerts = new Vector3[rawVCount];
            Vector3 centroid = Vector3.zero;
            int vi = 0;
            foreach (var vItem in vertsEl.EnumerateArray())
            {
                float bx = vItem[0].GetSingle();
                float by = vItem[1].GetSingle();
                float bz = vItem[2].GetSingle();
                Vector3 bp = new Vector3(bx, by, bz);
                bpVerts[vi] = bp;
                Vector3 uv = MapPointBpToUnity(bp);
                exactLocalVerts[vi] = uv;
                compactVerts[vi] = uv;
                centroid += uv;
                vi++;
            }
            if (rawVCount > 0)
            {
                centroid /= rawVCount;
                for (int k = 0; k < rawVCount; k++)
                {
                    compactVerts[k] = centroid + (compactVerts[k] - centroid) * 1.035f;
                }
            }

            int triCount = trisEl.GetArrayLength();
            if (triCount == 0) return null;

            int outVCount = triCount * 3;
            var outVerts = new Vector3[outVCount];
            var outNormals = new Vector3[outVCount];
            var outUvs = new Vector2[outVCount];
            var outTris = new int[outVCount];
            var singleTris = new int[triCount * 3];
            var doubleTris = new int[triCount * 6];

            int ti = 0;
            using var triEnum = trisEl.EnumerateArray();
            using var matEnum = matsEl.EnumerateArray();
            while (triEnum.MoveNext() && matEnum.MoveNext())
            {
                var tArr = triEnum.Current;
                int i0 = tArr[0].GetInt32();
                int i1 = tArr[1].GetInt32();
                int i2 = tArr[2].GetInt32();
                int matId = Mathf.Clamp(matEnum.Current.GetInt32(), 0, MatCount - 1);

                int sBase = ti * 3;
                singleTris[sBase] = i0;
                singleTris[sBase + 1] = i2;
                singleTris[sBase + 2] = i1;

                int dBase = ti * 6;
                doubleTris[dBase] = i0;
                doubleTris[dBase + 1] = i2;
                doubleTris[dBase + 2] = i1;
                doubleTris[dBase + 3] = i0;
                doubleTris[dBase + 4] = i1;
                doubleTris[dBase + 5] = i2;

                Vector3 bp0 = bpVerts[i0];
                Vector3 bp1 = bpVerts[i1];
                Vector3 bp2 = bpVerts[i2];

                Vector3 bpCross = Vector3.Cross(bp1 - bp0, bp2 - bp0);
                float triAreaBp = bpCross.magnitude * 0.5f;
                Vector3 bpNorm = bpCross.sqrMagnitude > 1e-10f ? bpCross.normalized : Vector3.forward;
                Vector3 triCenterBp = (bp0 + bp1 + bp2) * (1f / 3f);

                // Map blueprint (-bx, +bz, -by) -> Unity (+X=Right, +Y=Up, +Z=Forward)
                Vector3 u0 = MapPointBpToUnity(bp0);
                Vector3 u1 = MapPointBpToUnity(bp1);
                Vector3 u2 = MapPointBpToUnity(bp2);

                // Reverse winding [i0, i2, i1] because det(J) = -1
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
                if (matId == 7) // MAT_HAZARD: phase-wrapped 45-deg coordinate in blueprint space (0 overshoot/stretching)
                {
                    const float freq = 0.24f;
                    const float period = 16f / AtlasWidth;
                    float pA = (bp0.x + bp0.y + bp0.z) * freq;
                    float pB = (bp2.x + bp2.y + bp2.z) * freq;
                    float pC = (bp1.x + bp1.y + bp1.z) * freq;
                    float pMid = (pA + pB + pC) / 3f;
                    float shift = Mathf.Floor(pMid / period) * period;
                    float uA = 0.5f + (pA - shift);
                    float uB = 0.5f + (pB - shift);
                    float uC = 0.5f + (pC - shift);
                    outUvs[baseIdx] = new Vector2(Mathf.Clamp(uA, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 1] = new Vector2(Mathf.Clamp(uB, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 2] = new Vector2(Mathf.Clamp(uC, 0.03f, 0.97f), vCenter);
                }
                else if (matId == 23) // MAT_VENT_GRILLE: phase-wrapped industrial louver fin stripes
                {
                    const float vFreq = 0.21875f; // 14 fins/m -> 8px atlas cycle (8 / 512 * 14)
                    const float vPeriod = 8f / AtlasWidth;
                    float pA = (bp0.z + bp0.y * 0.8f + bp0.x * 0.35f) * vFreq;
                    float pB = (bp2.z + bp2.y * 0.8f + bp2.x * 0.35f) * vFreq;
                    float pC = (bp1.z + bp1.y * 0.8f + bp1.x * 0.35f) * vFreq;
                    float pMid = (pA + pB + pC) / 3f;
                    float shift = Mathf.Floor(pMid / vPeriod) * vPeriod;
                    float uA = 0.5f + (pA - shift);
                    float uB = 0.5f + (pB - shift);
                    float uC = 0.5f + (pC - shift);
                    outUvs[baseIdx] = new Vector2(Mathf.Clamp(uA, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 1] = new Vector2(Mathf.Clamp(uB, 0.03f, 0.97f), vCenter);
                    outUvs[baseIdx + 2] = new Vector2(Mathf.Clamp(uC, 0.03f, 0.97f), vCenter);
                }
                else
                {
                    float lightScore = ComputeFacetShadeUnit(matId, bpNorm, triCenterBp, triAreaBp, nodeName);
                    int col = Mathf.Clamp(Mathf.RoundToInt(lightScore * 31f), 0, 31);
                    float uCenter = (col * 16f + 8f) / AtlasWidth;
                    var uvConst = new Vector2(uCenter, vCenter);
                    outUvs[baseIdx] = uvConst;
                    outUvs[baseIdx + 1] = uvConst;
                    outUvs[baseIdx + 2] = uvConst;
                }

                ti++;
            }

            var mesh = new Mesh();
            mesh.name = $"TitanMesh_{partId}_{nodeName}";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices((Il2CppStructArray<Vector3>)outVerts);
            mesh.SetNormals((Il2CppStructArray<Vector3>)outNormals);
            mesh.SetUVs(0, (Il2CppStructArray<Vector2>)outUvs);
            mesh.SetTriangles((Il2CppStructArray<int>)outTris, 0);
            mesh.RecalculateBounds();
            if (ti != triCount)
            {
                Array.Resize(ref doubleTris, ti * 6);
                Array.Resize(ref singleTris, ti * 3);
            }

            return new TitanPartNodeGeometry
            {
                PartId = partId,
                NodeName = nodeName,
                Mesh = mesh,
                CompactVerts = compactVerts,
                ExactLocalVerts = exactLocalVerts,
                SingleTris = singleTris,
                DoubleTris = doubleTris,
            };
        }

        private static bool IsEmissiveMat(int matId, bool lampOn)
        {
            if (matId == 8 || matId == 10 || matId == 13 || matId == 15 || matId == 16 || matId == 17 || matId == 18 || matId == 25)
                return true;
            return matId == 9 && lampOn;
        }

        private static float ComputeFacetShadeUnit(int matId, Vector3 bpNorm, Vector3 triCenterBp, float triAreaBp, string nodeName)
        {
            if (IsEmissiveMat(matId, true)) return 1.0f;
            float ndotl = Mathf.Clamp01(Vector3.Dot(bpNorm, KeyLightDirBp));
            float ndotrim = Mathf.Clamp01(Vector3.Dot(bpNorm, RimLightDirBp));
            float hemi = 0.5f + 0.5f * bpNorm.z;
            float raw = 0.22f * hemi + 0.56f * ndotl + 0.22f * ndotrim;

            float ao = 1.0f;
            if (bpNorm.z < -0.25f)
            {
                ao *= 0.80f;
            }
            if (!string.IsNullOrEmpty(nodeName))
            {
                bool isInnerArmOrHip = (nodeName.StartsWith("right_", StringComparison.Ordinal) || nodeName.StartsWith("left_", StringComparison.Ordinal))
                    && Mathf.Abs(triCenterBp.x) < 1.15f && triCenterBp.z < 0.72f;
                bool isInnerTorsoCrevice = string.Equals(nodeName, "torso_hull", StringComparison.Ordinal)
                    && Mathf.Abs(triCenterBp.x) < 0.65f && triCenterBp.z < 0.28f;
                if (isInnerArmOrHip || isInnerTorsoCrevice)
                    ao *= 0.84f;
            }
            raw *= ao;

            if (triAreaBp < 0.018f && bpNorm.z > 0.10f && ndotl > 0.30f)
            {
                raw += 0.10f;
            }
            return Mathf.Clamp01(raw);
        }

        private static Vector3 MapPointBpToUnity(Vector3 bp)
        {
            return new Vector3(-bp.x, bp.z, -bp.y);
        }

        private static Vector3 ReadJoint(JsonElement jointsEl, string key, Vector3 fallback)
        {
            if (!jointsEl.TryGetProperty(key, out var arr) || arr.GetArrayLength() < 3) return fallback;
            return MapPointBpToUnity(new Vector3(arr[0].GetSingle(), arr[1].GetSingle(), arr[2].GetSingle()));
        }

        private static TitanLiveryPalette BuildLiveryPalette(string id, JsonElement livEl)
        {
            var pal = new TitanLiveryPalette
            {
                Id = id,
                DisplayNameCn = livEl.TryGetProperty("name_cn", out var nEl) ? nEl.GetString() : id,
            };

            Color32 ReadRgb(string key, Color32 def)
            {
                if (!livEl.TryGetProperty(key, out var cEl) || cEl.GetArrayLength() < 3) return def;
                return new Color32((byte)cEl[0].GetInt32(), (byte)cEl[1].GetInt32(), (byte)cEl[2].GetInt32(), 255);
            }

            bool isObsidian = string.Equals(id, "obsidian_guard", StringComparison.OrdinalIgnoreCase);
            var cols = new Color32[MatCount];
            cols[0] = ReadRgb("armor_main", new Color32(71, 77, 58, 255));
            cols[1] = ReadRgb("armor_light", new Color32(95, 102, 77, 255));
            cols[2] = ReadRgb("armor_dark", new Color32(45, 49, 38, 255));
            cols[3] = ReadRgb("frame", new Color32(39, 43, 48, 255));
            cols[4] = ReadRgb("chrome", new Color32(164, 174, 186, 255));
            cols[5] = ReadRgb("brass", new Color32(182, 134, 54, 255));
            cols[6] = ReadRgb("trim", new Color32(196, 144, 42, 255));
            cols[7] = ReadRgb("hazard_a", new Color32(204, 148, 38, 255));
            var hazardB = ReadRgb("hazard_b", new Color32(26, 28, 31, 255));
            cols[8] = ReadRgb("glow_visor", new Color32(252, 182, 54, 255));
            cols[9] = new Color32(146, 130, 82, 255); // Lamp off baseline
            cols[10] = ReadRgb("glow_core", new Color32(64, 218, 246, 255));
            cols[11] = ReadRgb("rocket_tip", new Color32(182, 48, 40, 255));
            cols[12] = ReadRgb("bore", new Color32(16, 18, 21, 255));
            cols[13] = new Color32(255, 206, 72, 255); // Muzzle flash
            cols[14] = ReadRgb("skin", new Color32(210, 166, 132, 255));
            cols[15] = ReadRgb("energy_cyan", new Color32(68, 228, 255, 255));
            cols[16] = ReadRgb("acid_green", new Color32(146, 244, 54, 255));
            cols[17] = ReadRgb("plasma_orange", new Color32(255, 118, 34, 255));
            cols[18] = ReadRgb("shield_cyan", new Color32(96, 232, 255, 255));
            cols[19] = ReadRgb("concrete", new Color32(78, 84, 94, 255));
            cols[20] = ReadRgb("tank_green", new Color32(64, 134, 82, 255));
            cols[21] = ReadRgb("tank_red", new Color32(188, 52, 42, 255));
            cols[22] = ReadRgb("white_armor", new Color32(196, 204, 218, 255));
            cols[23] = ReadRgb("vent_grille", new Color32(24, 28, 34, 255));
            cols[24] = ReadRgb("tactical_orange", new Color32(218, 122, 34, 255));
            cols[25] = ReadRgb("eye_cyan", new Color32(62, 236, 255, 255));
            var specTint = ReadRgb("spec_tint", new Color32(222, 228, 212, 255));

            pal.AtlasLampOff = BuildAtlasTexture($"TitanAtlas_{id}_Off", cols, hazardB, specTint, isObsidian, false);
            pal.AtlasLampOn = BuildAtlasTexture($"TitanAtlas_{id}_On", cols, hazardB, specTint, isObsidian, true);
            return pal;
        }

        private static Texture2D BuildAtlasTexture(string texName, Color32[] baseCols, Color32 hazardB, Color32 specTint, bool isObsidian, bool lampOn)
        {
            var pixels = new Color32[AtlasWidth * AtlasHeight];
            var bgFill = new Color32(32, 34, 38, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bgFill;

            float amb = isObsidian ? 0.46f : 0.40f;
            float span = isObsidian ? 0.74f : 0.72f;

            for (int matId = 0; matId < MatCount; matId++)
            {
                int y0 = matId * 16;
                int y1 = y0 + 16;

                if (matId == 7)
                {
                    for (int x = 0; x < AtlasWidth; x++)
                    {
                        bool useA = ((x / 8) % 2) == 0;
                        Color32 c = useA ? baseCols[7] : hazardB;
                        for (int y = y0; y < y1; y++)
                            pixels[y * AtlasWidth + x] = c;
                    }
                    continue;
                }

                if (matId == 23)
                {
                    Color32 finDark = baseCols[23];
                    var finLit = new Color32(84, 92, 104, 255);
                    for (int x = 0; x < AtlasWidth; x++)
                    {
                        bool isDark = ((x / 4) % 2) == 0;
                        Color32 c = isDark ? finDark : finLit;
                        for (int y = y0; y < y1; y++)
                            pixels[y * AtlasWidth + x] = c;
                    }
                    continue;
                }

                bool isEmissive = IsEmissiveMat(matId, lampOn);
                Color32 src = matId == 9
                    ? (lampOn ? new Color32(255, 242, 166, 255) : new Color32(142, 128, 86, 255))
                    : baseCols[matId];

                bool hasSteelGrain = !isEmissive && (matId <= 6 || matId == 22 || matId == 24);
                for (int col = 0; col < 32; col++)
                {
                    float u = col / 31f;
                    float mul = isEmissive ? 1.0f : (amb + span * u);
                    float spec = (!isEmissive && (matId == 4 || matId == 5 || matId == 6 || matId == 22))
                        ? Mathf.Pow(u, 5.5f) * 44f
                        : Mathf.Pow(u, 7.5f) * 18f;

                    int baseR = Mathf.RoundToInt(src.r * mul + specTint.r * (spec / 255f));
                    int baseG = Mathf.RoundToInt(src.g * mul + specTint.g * (spec / 255f));
                    int baseB = Mathf.RoundToInt(src.b * mul + specTint.b * (spec / 255f));

                    int x0 = col * 16;
                    for (int y = y0; y < y1; y++)
                    {
                        int rowStart = y * AtlasWidth + x0;
                        for (int px = 0; px < 16; px++)
                        {
                            int grain = hasSteelGrain ? ((((x0 + px) * 17 + y * 31 + matId * 13) & 7) - 3) : 0;
                            byte r = (byte)Mathf.Clamp(baseR + grain, 0, 255);
                            byte g = (byte)Mathf.Clamp(baseG + grain, 0, 255);
                            byte b = (byte)Mathf.Clamp(baseB + grain, 0, 255);
                            pixels[rowStart + px] = new Color32(r, g, b, 255);
                        }
                    }
                }
            }

            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false);
            tex.name = texName;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
            tex.Apply(false, false);
            return tex;
        }
    }
}
