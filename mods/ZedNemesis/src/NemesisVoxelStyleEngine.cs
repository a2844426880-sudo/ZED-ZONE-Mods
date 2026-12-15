using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    internal sealed class VoxelStyleDef
    {
        public byte StyleId;
        public string Code;
        public string FactionId;
        public string DisplayName;
        public string UnlockBlueprintId;
        public int RequiredReputation;
        public byte VanillaFallbackMaterial;
        public bool ContinuousTallFacade;

        public int BaseSlotIndex;
        public int SlotFacadeBase => BaseSlotIndex + 0;
        public int SlotFacadeMid => BaseSlotIndex + 1;
        public int SlotFacadeTop => BaseSlotIndex + 2;
        public int SlotFloorTop => BaseSlotIndex + 3;
        public int SlotRoofTop => BaseSlotIndex + 4;

        public string[] SlotPngPaths = new string[5];
        public string HudIconPngPath;
        public Sprite HudIconSprite { get; set; }
    }

    internal struct VoxelStyleBoxEntry
    {
        public int Vx0;
        public int Vy0;
        public int Vx1;
        public int Vy1;
        public int VzMin;
        public int VzMax;
        public byte StyleId;
    }

    internal static class NemesisVoxelStyleEngine
    {
        internal const int VANILLA_SLOT_COUNT = 25;
        internal const int SLOT_SIZE_PX = 128;
        internal const int SLOTS_PER_STYLE = 5;

        private sealed class ChunkStyleLedger
        {
            public readonly List<VoxelStyleBoxEntry> Boxes = new List<VoxelStyleBoxEntry>(16);
            public readonly Dictionary<int, byte> SingleOverrides = new Dictionary<int, byte>();
            private readonly Dictionary<int, List<int>> _colIndex = new Dictionary<int, List<int>>(256);
            public bool IndexDirty = true;

            public bool IsEmpty => Boxes.Count == 0 && SingleOverrides.Count == 0;

            public void EnsureColumnIndex()
            {
                if (!IndexDirty) return;
                IndexDirty = false;
                _colIndex.Clear();
                for (int i = 0; i < Boxes.Count; i++)
                {
                    var b = Boxes[i];
                    for (int vy = b.Vy0; vy <= b.Vy1; vy++)
                    {
                        for (int vx = b.Vx0; vx <= b.Vx1; vx++)
                        {
                            int ck = (vy << 8) | vx;
                            if (!_colIndex.TryGetValue(ck, out var lst))
                            {
                                lst = new List<int>(2);
                                _colIndex[ck] = lst;
                            }
                            lst.Add(i);
                        }
                    }
                }
            }

            public byte QueryStyle(int vx, int vy, int vz)
            {
                if ((uint)vx >= 192u || (uint)vy >= 192u || (uint)vz >= 128u) return 0;
                if (SingleOverrides.Count > 0)
                {
                    int key = ((vz & 0x7F) << 16) | ((vy & 0xFF) << 8) | (vx & 0xFF);
                    if (SingleOverrides.TryGetValue(key, out byte singleStyle))
                        return singleStyle;
                }
                if (Boxes.Count == 0) return 0;
                EnsureColumnIndex();
                int ck = (vy << 8) | vx;
                if (!_colIndex.TryGetValue(ck, out var idxList)) return 0;
                for (int k = idxList.Count - 1; k >= 0; k--)
                {
                    var b = Boxes[idxList[k]];
                    if (vz >= b.VzMin && vz <= b.VzMax) return b.StyleId;
                }
                return 0;
            }
        }

        private sealed class SplitRectQuad
        {
            public int U0, V0, U1, V1;
            public int Slot;
        }

        private static bool _registryLoaded;
        private static readonly List<VoxelStyleDef> OrderedStyles = new List<VoxelStyleDef>(16);
        private static readonly Dictionary<byte, VoxelStyleDef> StylesById = new Dictionary<byte, VoxelStyleDef>();
        private static readonly Dictionary<string, VoxelStyleDef> StylesByCode = new Dictionary<string, VoxelStyleDef>(StringComparer.OrdinalIgnoreCase);

        private static Texture2D _expandedAtlas;
        private static int _totalSlots = VANILLA_SLOT_COUNT;
        private static bool _expandedReady;
        private static bool _buildingAtlas;

        private static string _loadedPlanKey = string.Empty;
        private static readonly Dictionary<Vector2Int, ChunkStyleLedger> ChunkLedgers = new Dictionary<Vector2Int, ChunkStyleLedger>(16);

        // Scratch buffers to keep BuildRow rewrite allocation-free in the hot loop
        private static readonly int[] _cellSlotScratch = new int[192 * 128];
        private static readonly bool[] _cellDoneScratch = new bool[192 * 128];
        private static readonly List<SplitRectQuad> _splitQuadsScratch = new List<SplitRectQuad>(32);

        internal static bool EnsureRegistryLoaded(string modDir = null)
        {
            if (_registryLoaded) return OrderedStyles.Count > 0;
            _registryLoaded = true;
            OrderedStyles.Clear();
            StylesById.Clear();
            StylesByCode.Clear();

            string root = !string.IsNullOrEmpty(modDir) ? modDir : (!string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".");
            string voxelDir = Path.Combine(root, "assets", "voxel_styles");
            string regPath = Path.Combine(voxelDir, "voxel_style_registry.json");
            if (!File.Exists(regPath))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到体素材质注册表: " + regPath);
                return false;
            }

            try
            {
                string json = File.ReadAllText(regPath, Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("styles", out var stylesEl) || stylesEl.ValueKind != JsonValueKind.Array)
                    return false;

                string[] slotKeys = { "facade_base", "facade_mid", "facade_top", "floor_top", "roof_top" };
                int nextBaseSlot = VANILLA_SLOT_COUNT;
                foreach (var el in stylesEl.EnumerateArray())
                {
                    byte id = (byte)el.GetProperty("styleId").GetInt32();
                    string code = el.GetProperty("code").GetString() ?? string.Empty;
                    string faction = el.TryGetProperty("factionId", out var fEl) ? (fEl.GetString() ?? "iron_order") : "iron_order";
                    string disp = el.TryGetProperty("displayName", out var dEl) ? (dEl.GetString() ?? code) : code;
                    string bpId = el.TryGetProperty("unlockBlueprintId", out var bEl) ? (bEl.GetString() ?? "") : "";
                    int reqRep = el.TryGetProperty("requiredReputation", out var rEl) ? rEl.GetInt32() : 0;
                    byte fallbackMat = el.TryGetProperty("vanillaFallbackMaterial", out var mEl) ? (byte)mEl.GetInt32() : (byte)3;

                    var def = new VoxelStyleDef
                    {
                        StyleId = id,
                        Code = code,
                        FactionId = faction,
                        DisplayName = disp,
                        UnlockBlueprintId = bpId,
                        RequiredReputation = reqRep,
                        VanillaFallbackMaterial = fallbackMat,
                        ContinuousTallFacade = string.Equals(code, "iron_hangar_corrugated", StringComparison.OrdinalIgnoreCase),
                        BaseSlotIndex = nextBaseSlot,
                    };

                    if (el.TryGetProperty("slots", out var slotsEl) && slotsEl.ValueKind == JsonValueKind.Object)
                    {
                        for (int k = 0; k < 5; k++)
                        {
                            if (slotsEl.TryGetProperty(slotKeys[k], out var pEl))
                            {
                                string rel = pEl.GetString();
                                if (!string.IsNullOrEmpty(rel))
                                    def.SlotPngPaths[k] = Path.Combine(voxelDir, rel.Replace('/', Path.DirectorySeparatorChar));
                            }
                        }
                        if (slotsEl.TryGetProperty("hud_icon", out var hEl))
                        {
                            string hRel = hEl.GetString();
                            if (!string.IsNullOrEmpty(hRel))
                                def.HudIconPngPath = Path.Combine(voxelDir, hRel.Replace('/', Path.DirectorySeparatorChar));
                        }
                    }

                    OrderedStyles.Add(def);
                    StylesById[id] = def;
                    StylesByCode[code] = def;
                    nextBaseSlot += SLOTS_PER_STYLE;
                }

                _totalSlots = VANILLA_SLOT_COUNT + OrderedStyles.Count * SLOTS_PER_STYLE;
                ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 体素材质皮肤注册表加载完成: {OrderedStyles.Count} 套风格 (扩展图集 {SLOT_SIZE_PX}x{_totalSlots * SLOT_SIZE_PX}, {_totalSlots} 槽位)。");
                return OrderedStyles.Count > 0;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 解析体素皮肤注册表失败: " + ex.Message);
                return false;
            }
        }

        internal static VoxelStyleDef GetStyleById(byte id)
        {
            EnsureRegistryLoaded();
            return StylesById.TryGetValue(id, out var d) ? d : null;
        }

        internal static VoxelStyleDef GetStyleByCode(string code)
        {
            EnsureRegistryLoaded();
            if (string.IsNullOrEmpty(code)) return null;
            return StylesByCode.TryGetValue(code, out var d) ? d : null;
        }

        internal static IReadOnlyList<VoxelStyleDef> GetAllStyles()
        {
            EnsureRegistryLoaded();
            return OrderedStyles;
        }

        internal static List<VoxelStyleDef> GetStylesByFaction(string factionId)
        {
            EnsureRegistryLoaded();
            var list = new List<VoxelStyleDef>();
            for (int i = 0; i < OrderedStyles.Count; i++)
            {
                if (string.Equals(OrderedStyles[i].FactionId, factionId, StringComparison.OrdinalIgnoreCase))
                    list.Add(OrderedStyles[i]);
            }
            return list;
        }

        private static Color32[] ReadTexturePixelsSafe(Texture2D tex)
        {
            if (tex == null) return null;
            try
            {
                if (tex.isReadable)
                {
                    var il = tex.GetPixels32();
                    if (il != null && il.Length > 0)
                    {
                        var arr = new Color32[il.Length];
                        for (int i = 0; i < il.Length; i++) arr[i] = il[i];
                        return arr;
                    }
                }
            }
            catch { }

            // Fallback via temporary RenderTexture if texture wasn't readable
            try
            {
                int w = tex.width;
                int h = tex.height;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                var prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var cpu = new Texture2D(w, h, TextureFormat.RGBA32, false);
                cpu.ReadPixels(new Rect(0f, 0f, w, h), 0, 0, false);
                cpu.Apply(false, false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                var il = cpu.GetPixels32();
                UnityEngine.Object.DestroyImmediate(cpu);
                if (il == null) return null;
                var arr = new Color32[il.Length];
                for (int i = 0; i < il.Length; i++) arr[i] = il[i];
                return arr;
            }
            catch
            {
                return null;
            }
        }

        private static Color32[] LoadSlot128Pixels(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tmp, (Il2CppStructArray<byte>)bytes, false))
                {
                    UnityEngine.Object.DestroyImmediate(tmp);
                    return null;
                }
                int w = tmp.width;
                int h = tmp.height;
                var srcIl = tmp.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tmp);
                if (srcIl == null || srcIl.Length < w * h) return null;

                var dst = new Color32[SLOT_SIZE_PX * SLOT_SIZE_PX];
                if (w == SLOT_SIZE_PX && h == SLOT_SIZE_PX)
                {
                    for (int i = 0; i < dst.Length; i++) dst[i] = srcIl[i];
                }
                else
                {
                    for (int y = 0; y < SLOT_SIZE_PX; y++)
                    {
                        int sy = Math.Min(h - 1, y * h / SLOT_SIZE_PX);
                        for (int x = 0; x < SLOT_SIZE_PX; x++)
                        {
                            int sx = Math.Min(w - 1, x * w / SLOT_SIZE_PX);
                            dst[y * SLOT_SIZE_PX + x] = srcIl[sy * w + sx];
                        }
                    }
                }
                return dst;
            }
            catch
            {
                return null;
            }
        }

        internal static Texture2D EnsureExpandedAtlas(Texture2D vanillaAtlas)
        {
            if (!EnsureRegistryLoaded() || OrderedStyles.Count == 0)
                return vanillaAtlas;

            if (_expandedReady && _expandedAtlas != null)
            {
                if (VoxelMaterialAtlas.s_atlas != _expandedAtlas)
                    VoxelMaterialAtlas.s_atlas = _expandedAtlas;
                return _expandedAtlas;
            }

            if (_buildingAtlas) return vanillaAtlas;
            _buildingAtlas = true;
            try
            {
                Texture2D src = vanillaAtlas != null ? vanillaAtlas : VoxelMaterialAtlas.s_atlas;
                if (src == null) return vanillaAtlas;

                int totalSlots = VANILLA_SLOT_COUNT + OrderedStyles.Count * SLOTS_PER_STYLE;
                int totalH = totalSlots * SLOT_SIZE_PX;
                if (src.width == SLOT_SIZE_PX && src.height == totalH)
                {
                    _expandedAtlas = src;
                    _totalSlots = totalSlots;
                    _expandedReady = true;
                    return _expandedAtlas;
                }

                var srcPixels = ReadTexturePixelsSafe(src);
                int vanillaPxCount = VANILLA_SLOT_COUNT * SLOT_SIZE_PX * SLOT_SIZE_PX;
                if (srcPixels == null || srcPixels.Length < vanillaPxCount)
                {
                    ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 读取原版体素图集像素失败，回退原版图集。");
                    return src;
                }

                var merged = new Color32[SLOT_SIZE_PX * totalH];
                Array.Copy(srcPixels, 0, merged, 0, vanillaPxCount);

                int slotStride = SLOT_SIZE_PX * SLOT_SIZE_PX;
                int loadedStyleCount = 0;
                for (int s = 0; s < OrderedStyles.Count; s++)
                {
                    var st = OrderedStyles[s];
                    for (int f = 0; f < SLOTS_PER_STYLE; f++)
                    {
                        var facePx = LoadSlot128Pixels(st.SlotPngPaths[f]);
                        if (facePx == null)
                        {
                            // Safe fallback to Metal(3) or Stone(2) vanilla face
                            int fbMat = Math.Clamp((int)st.VanillaFallbackMaterial, 1, 5);
                            int fbFace = f <= 2 ? 0 : (f == 3 ? 1 : 2);
                            int fbSlot = (fbMat - 1) * 3 + fbFace;
                            Array.Copy(srcPixels, fbSlot * slotStride, merged, (st.BaseSlotIndex + f) * slotStride, slotStride);
                        }
                        else
                        {
                            Array.Copy(facePx, 0, merged, (st.BaseSlotIndex + f) * slotStride, slotStride);
                        }
                    }
                    loadedStyleCount++;
                }

                var expanded = new Texture2D(SLOT_SIZE_PX, totalH, TextureFormat.RGBA32, false);
                expanded.name = "NemesisExpandedVoxelAtlas";
                expanded.filterMode = FilterMode.Point;
                expanded.wrapMode = TextureWrapMode.Clamp;
                expanded.anisoLevel = 0;
                expanded.SetPixels32((Il2CppStructArray<Color32>)merged);
                expanded.Apply(false, false);
                NemesisAssets.PinObject(expanded);

                _expandedAtlas = expanded;
                _totalSlots = totalSlots;
                _expandedReady = true;
                VoxelMaterialAtlas.s_atlas = expanded;

                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 原版体素图集已无损扩展: {SLOT_SIZE_PX}x{totalH} (原版 25 槽位原位保留 + {loadedStyleCount} 套自定义阵营风格共 {totalSlots} 槽)。");
                return _expandedAtlas;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 扩展体素图集异常: " + ex.Message);
                return vanillaAtlas;
            }
            finally
            {
                _buildingAtlas = false;
            }
        }

        internal static void OnEnsureAtlasPostfix(ref Texture2D __result)
        {
            if (_buildingAtlas) return;
            var exp = EnsureExpandedAtlas(__result);
            if (exp != null) __result = exp;
        }

        internal static void OnCreateSharedMaterialPostfix(Material __result)
        {
            if (__result == null) return;
            var atlas = EnsureExpandedAtlas(VoxelMaterialAtlas.s_atlas);
            if (atlas == null || !_expandedReady) return;
            PatchMaterial( __result, atlas, _totalSlots);
        }

        private static void PatchMaterial(Material mat, Texture2D atlas, int totalSlots)
        {
            if (mat == null || atlas == null) return;
            try
            {
                mat.SetTexture(VoxelMaterialAtlas.s_mainTexId, atlas);
                mat.SetFloat(VoxelMaterialAtlas.s_atlasSlotsId, (float)totalSlots);
            }
            catch { }
        }

        internal static void TryPatchExistingVoxelControllerMaterial()
        {
            if (!EnsureRegistryLoaded() || OrderedStyles.Count == 0) return;
            var atlas = EnsureExpandedAtlas(VoxelMaterialAtlas.EnsureAtlas());
            if (atlas == null || !_expandedReady) return;

            var vc = VoxelController.instance;
            if (vc == null) return;

            bool needInvalidate = false;
            try
            {
                if (vc.m_material != null)
                {
                    float curSlots = vc.m_material.HasProperty(VoxelMaterialAtlas.s_atlasSlotsId)
                        ? vc.m_material.GetFloat(VoxelMaterialAtlas.s_atlasSlotsId)
                        : VANILLA_SLOT_COUNT;
                    Texture curTex = vc.m_material.GetTexture(VoxelMaterialAtlas.s_mainTexId);
                    if (curTex == null || curTex.Pointer != atlas.Pointer || curSlots < _totalSlots - 0.1f)
                    {
                        PatchMaterial(vc.m_material, atlas, _totalSlots);
                        needInvalidate = true;
                    }
                }
                if (vc.m_window != null && vc.m_window.m_material != null)
                {
                    bool needsWindowMatPatch = false;
                    float wSlots = vc.m_window.m_material.HasProperty(VoxelMaterialAtlas.s_atlasSlotsId)
                        ? vc.m_window.m_material.GetFloat(VoxelMaterialAtlas.s_atlasSlotsId)
                        : VANILLA_SLOT_COUNT;
                    Texture wTex = vc.m_window.m_material.GetTexture(VoxelMaterialAtlas.s_mainTexId);
                    if (wTex == null || wTex.Pointer != atlas.Pointer || wSlots < _totalSlots - 0.1f)
                    {
                        PatchMaterial(vc.m_window.m_material, atlas, _totalSlots);
                        needsWindowMatPatch = true;
                    }
                    if (needInvalidate || needsWindowMatPatch)
                    {
                        foreach (var kv in ChunkLedgers)
                        {
                            if (kv.Value != null && !kv.Value.IsEmpty)
                            {
                                try
                                {
                                    if (vc.m_window.m_summaries != null)
                                        vc.m_window.m_summaries.Remove(kv.Key);
                                    vc.m_window.InvalidateChunk(kv.Key);
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        internal static void InvalidateChunkVisuals(Vector2Int coord)
        {
            try
            {
                var vc = VoxelController.instance;
                if (vc != null && vc.m_window != null)
                {
                    if (vc.m_window.m_summaries != null)
                        vc.m_window.m_summaries.Remove(coord);
                    vc.m_window.InvalidateChunk(coord);
                }
            }
            catch { }
        }

        internal static int GetChunkBoxCount(Vector2Int coord)
        {
            return ChunkLedgers.TryGetValue(coord, out var l) && l != null ? l.Boxes.Count : 0;
        }

        // =====================================================================
        // Independent Zero-Corruption World Voxel Style Ledger
        // =====================================================================

        private static string GetLedgerPath(string planKey)
        {
            string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".";
            string dir = Path.Combine(modDir, "world_plans");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, planKey + "_voxel_styles.json");
        }

        internal static void OnWorldUnloaded()
        {
            SaveWorldLedger();
            ChunkLedgers.Clear();
            _loadedPlanKey = string.Empty;
        }

        internal static void LoadWorldLedger(string planKey)
        {
            if (string.IsNullOrEmpty(planKey)) return;
            if (string.Equals(_loadedPlanKey, planKey, StringComparison.Ordinal)) return;

            SaveWorldLedger();
            ChunkLedgers.Clear();
            _loadedPlanKey = planKey;

            string path = GetLedgerPath(planKey);
            if (!File.Exists(path)) return;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (!root.TryGetProperty("Chunks", out var chunksEl) || chunksEl.ValueKind != JsonValueKind.Array)
                    return;

                foreach (var cEl in chunksEl.EnumerateArray())
                {
                    int cx = cEl.GetProperty("X").GetInt32();
                    int cy = cEl.GetProperty("Y").GetInt32();
                    var coord = new Vector2Int(cx, cy);
                    var ledger = GetOrCreateLedger(coord);

                    if (cEl.TryGetProperty("Boxes", out var bArr) && bArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var bEl in bArr.EnumerateArray())
                        {
                            ledger.Boxes.Add(new VoxelStyleBoxEntry
                            {
                                Vx0 = bEl.GetProperty("x0").GetInt32(),
                                Vy0 = bEl.GetProperty("y0").GetInt32(),
                                Vx1 = bEl.GetProperty("x1").GetInt32(),
                                Vy1 = bEl.GetProperty("y1").GetInt32(),
                                VzMin = bEl.GetProperty("z0").GetInt32(),
                                VzMax = bEl.GetProperty("z1").GetInt32(),
                                StyleId = (byte)bEl.GetProperty("s").GetInt32(),
                            });
                        }
                    }

                    if (cEl.TryGetProperty("Overrides", out var oArr) && oArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var oEl in oArr.EnumerateArray())
                        {
                            int k = oEl.GetProperty("k").GetInt32();
                            byte sId = (byte)oEl.GetProperty("s").GetInt32();
                            ledger.SingleOverrides[k] = sId;
                        }
                    }

                    ledger.IndexDirty = true;
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 读取独立体素风格账本警告: " + ex.Message);
            }
        }

        internal static void SaveWorldLedger()
        {
            if (string.IsNullOrEmpty(_loadedPlanKey) || ChunkLedgers.Count == 0) return;
            try
            {
                string path = GetLedgerPath(_loadedPlanKey);
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = false });
                w.WriteStartObject();
                w.WriteNumber("Version", 1);
                w.WriteStartArray("Chunks");
                foreach (var kv in ChunkLedgers)
                {
                    if (kv.Value == null || kv.Value.IsEmpty) continue;
                    w.WriteStartObject();
                    w.WriteNumber("X", kv.Key.x);
                    w.WriteNumber("Y", kv.Key.y);

                    w.WriteStartArray("Boxes");
                    var boxes = kv.Value.Boxes;
                    for (int i = 0; i < boxes.Count; i++)
                    {
                        var b = boxes[i];
                        w.WriteStartObject();
                        w.WriteNumber("x0", b.Vx0);
                        w.WriteNumber("y0", b.Vy0);
                        w.WriteNumber("x1", b.Vx1);
                        w.WriteNumber("y1", b.Vy1);
                        w.WriteNumber("z0", b.VzMin);
                        w.WriteNumber("z1", b.VzMax);
                        w.WriteNumber("s", b.StyleId);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();

                    if (kv.Value.SingleOverrides.Count > 0)
                    {
                        w.WriteStartArray("Overrides");
                        foreach (var ov in kv.Value.SingleOverrides)
                        {
                            w.WriteStartObject();
                            w.WriteNumber("k", ov.Key);
                            w.WriteNumber("s", ov.Value);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    }

                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 保存独立体素风格账本警告: " + ex.Message);
            }
        }

        private static ChunkStyleLedger GetOrCreateLedger(Vector2Int coord)
        {
            if (!ChunkLedgers.TryGetValue(coord, out var l) || l == null)
            {
                l = new ChunkStyleLedger();
                ChunkLedgers[coord] = l;
            }
            return l;
        }

        internal static bool HasStylesInChunk(Vector2Int coord)
        {
            return ChunkLedgers.TryGetValue(coord, out var l) && l != null && !l.IsEmpty;
        }

        internal static void ClearStylesInVoxelRect(Vector2Int coord, int vx0, int vy0, int vx1, int vy1)
        {
            if (!ChunkLedgers.TryGetValue(coord, out var l) || l == null || l.IsEmpty) return;
            for (int i = l.Boxes.Count - 1; i >= 0; i--)
            {
                var b = l.Boxes[i];
                if (b.Vx1 >= vx0 && b.Vx0 <= vx1 && b.Vy1 >= vy0 && b.Vy0 <= vy1)
                    l.Boxes.RemoveAt(i);
            }
            if (l.SingleOverrides.Count > 0)
            {
                var toRemove = new List<int>();
                foreach (var kv in l.SingleOverrides)
                {
                    int vx = kv.Key & 0xFF;
                    int vy = (kv.Key >> 8) & 0xFF;
                    if (vx >= vx0 && vx <= vx1 && vy >= vy0 && vy <= vy1)
                        toRemove.Add(kv.Key);
                }
                for (int i = 0; i < toRemove.Count; i++) l.SingleOverrides.Remove(toRemove[i]);
            }
            l.IndexDirty = true;
        }

        internal static void RegisterStyleBoxVoxel(
            Vector2Int coord, int vx0, int vy0, int vx1, int vy1, int vzMin, int vzMax, byte styleId)
        {
            if (styleId == 0) return;
            vx0 = Math.Max(0, vx0); vy0 = Math.Max(0, vy0);
            vx1 = Math.Min(191, vx1); vy1 = Math.Min(191, vy1);
            vzMin = Math.Max(0, vzMin); vzMax = Math.Min(127, vzMax);
            if (vx0 > vx1 || vy0 > vy1 || vzMin > vzMax) return;
            var l = GetOrCreateLedger(coord);
            l.Boxes.Add(new VoxelStyleBoxEntry
            {
                Vx0 = vx0,
                Vy0 = vy0,
                Vx1 = vx1,
                Vy1 = vy1,
                VzMin = vzMin,
                VzMax = vzMax,
                StyleId = styleId,
            });
            l.IndexDirty = true;
        }

        internal static void RegisterStyleBoxWorld(Rect worldFootprint, int vzMin, int vzMax, byte styleId)
        {
            if (styleId == 0) return;
            int minGx = Mathf.FloorToInt(worldFootprint.xMin * 2f + 0.001f);
            int maxGx = Mathf.FloorToInt(worldFootprint.xMax * 2f - 0.001f);
            int minGy = Mathf.FloorToInt(worldFootprint.yMin * 2f + 0.001f);
            int maxGy = Mathf.FloorToInt(worldFootprint.yMax * 2f - 0.001f);

            // Split cleanly across 192-voxel chunk boundaries (voxel (0,0) = world (-48, -48))
            int cwV = 192;
            int minCx = Mathf.FloorToInt((minGx + 96) / (float)cwV);
            int maxCx = Mathf.FloorToInt((maxGx + 96) / (float)cwV);
            int minCy = Mathf.FloorToInt((minGy + 96) / (float)cwV);
            int maxCy = Mathf.FloorToInt((maxGy + 96) / (float)cwV);

            for (int cy = minCy; cy <= maxCy; cy++)
            {
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    int origGx = cx * cwV - 96;
                    int origGy = cy * cwV - 96;
                    int lx0 = Math.Max(0, minGx - origGx);
                    int lx1 = Math.Min(191, maxGx - origGx);
                    int ly0 = Math.Max(0, minGy - origGy);
                    int ly1 = Math.Min(191, maxGy - origGy);
                    if (lx0 <= lx1 && ly0 <= ly1)
                    {
                        RegisterStyleBoxVoxel(new Vector2Int(cx, cy), lx0, ly0, lx1, ly1, vzMin, vzMax, styleId);
                    }
                }
            }
        }

        internal static void SetSingleStyleVoxel(Vector2Int coord, int vx, int vy, int vz, byte styleId)
        {
            if ((uint)vx >= 192u || (uint)vy >= 192u || (uint)vz >= 128u) return;
            var l = GetOrCreateLedger(coord);
            int key = ((vz & 0x7F) << 16) | ((vy & 0xFF) << 8) | (vx & 0xFF);
            if (styleId == 0) l.SingleOverrides.Remove(key);
            else l.SingleOverrides[key] = styleId;
        }

        // =====================================================================
        // VoxelMeshBuilder.BuildRow Postfix — Zero-Corruption UV1 Slot Remap
        // =====================================================================

        internal static void OnBuildRowPostfix(
            VoxelGrid grid,
            int sectorIndex,
            int rowTileY,
            float chunkWorldOriginX,
            float chunkWorldOriginY,
            VoxelMeshBuilder.RowMeshData lower,
            VoxelMeshBuilder.RowMeshData upper)
        {
            if (grid == null || !_expandedReady) return;
            if (!ChunkLedgers.TryGetValue(grid.chunkCoordinate, out var ledger) || ledger == null || ledger.IsEmpty)
                return;

            float rowOriginY = rowTileY + 0.5f;
            if (lower != null && !lower.isEmpty)
                RewriteRowMesh(grid, ledger, chunkWorldOriginX, chunkWorldOriginY, rowOriginY, lower);
            if (upper != null && !upper.isEmpty)
                RewriteRowMesh(grid, ledger, chunkWorldOriginX, chunkWorldOriginY, rowOriginY, upper);
        }

        private static int ResolveFaceTargetSlot(
            VoxelGrid grid, ChunkStyleLedger ledger, int vx, int vy, int vz, int face, int vanillaSlot, ref bool hasGlass)
        {
            byte styleId = ledger.QueryStyle(vx, vy, vz);
            if (styleId == 0) return vanillaSlot;
            if (!StylesById.TryGetValue(styleId, out var style) || style == null)
                return vanillaSlot;

            if (string.Equals(style.Code, "iron_bulletproof_glass", StringComparison.OrdinalIgnoreCase))
                hasGlass = true;

            if (face == 1) return style.SlotFloorTop;
            if (face == 2) return style.SlotRoofTop;

            // 踢脚线仅贴在贴地墙根 vz == 0，避免门洞/窗洞正上方过梁 (vz=4/5/10) 误贴黄黑警戒条
            if (vz == 0) return style.SlotFacadeBase;

            bool hasAbove = grid.IsSolid(vx, vy, vz + 1);
            if (!hasAbove) return style.SlotFacadeTop;
            if (!style.ContinuousTallFacade && (vz % 6) == 5) return style.SlotFacadeTop;

            return style.SlotFacadeMid;
        }

        private static int ResolveTopVoxelZ(VoxelGrid grid, int vx, int vy, int approxVz)
        {
            int zClamp = Math.Clamp(approxVz, 0, 127);
            if (grid.IsSolid(vx, vy, zClamp)) return zClamp;
            if (zClamp > 0 && grid.IsSolid(vx, vy, zClamp - 1)) return zClamp - 1;
            if (zClamp < 127 && grid.IsSolid(vx, vy, zClamp + 1)) return zClamp + 1;
            int top = grid.GetColumnTop(vx, vy);
            return top >= 0 ? top : zClamp;
        }

        private static Color32 BilerpColor32(Color32 c0, Color32 c1, Color32 c2, Color32 c3, float tx, float ty)
        {
            float w00 = (1f - tx) * (1f - ty);
            float w10 = tx * (1f - ty);
            float w11 = tx * ty;
            float w01 = (1f - tx) * ty;
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(c0.r * w00 + c1.r * w10 + c2.r * w11 + c3.r * w01), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(c0.g * w00 + c1.g * w10 + c2.g * w11 + c3.g * w01), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(c0.b * w00 + c1.b * w10 + c2.b * w11 + c3.b * w01), 0, 255);
            byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(c0.a * w00 + c1.a * w10 + c2.a * w11 + c3.a * w01), 0, 255);
            return new Color32(r, g, b, a);
        }

        private static void RewriteRowMesh(
            VoxelGrid grid,
            ChunkStyleLedger ledger,
            float chunkOriginX,
            float chunkOriginY,
            float rowOriginY,
            VoxelMeshBuilder.RowMeshData data)
        {
            var verts = data.vertices;
            var uv0s = data.uv0;
            var uv1s = data.uv1;
            var cols = data.colors;
            var inds = data.indices;
            if (verts == null || uv0s == null || uv1s == null || cols == null || inds == null) return;

            int vCount = verts.Count;
            if (vCount < 4 || uv0s.Count != vCount || uv1s.Count != vCount || cols.Count != vCount) return;

            // Fast first pass: check whether ANY quad needs splitting; uniform-slot remaps happen in-place with zero allocations!
            bool needsSplit = false;
            bool extraGlass = data.hasGlassFacade;

            for (int qi = 0; qi + 3 < vCount; qi += 4)
            {
                Vector4 u1_0 = uv1s[qi];
                int origSlot = Mathf.RoundToInt(u1_0.z);
                if (origSlot < 0 || origSlot >= 15) continue;

                int face = origSlot % 3;
                Vector3 p0 = verts[qi];
                Vector3 p2 = verts[qi + 2];
                Vector2 t0 = uv0s[qi];
                Vector2 t2 = uv0s[qi + 2];
                Vector4 u1_2 = uv1s[qi + 2];

                int vxStart = Math.Clamp(Mathf.FloorToInt((u1_0.x - chunkOriginX) * 2f + 0.001f), 0, 191);
                int vxCount = Math.Clamp(Mathf.Max(1, Mathf.RoundToInt((u1_2.x - u1_0.x) * 2f)), 1, 192 - vxStart);

                int uCount = vxCount;
                int vCountGrid;
                int uniformSlot = -1;
                bool mixed = false;

                if (face == 0)
                {
                    int vy = Math.Clamp(Mathf.FloorToInt((u1_0.y - chunkOriginY) * 2f + 0.001f), 0, 191);
                    int vzStart = Math.Clamp(Mathf.RoundToInt(t0.y * 8f), 0, 127);
                    int vzEnd = Math.Clamp(Mathf.Max(vzStart + 1, Mathf.RoundToInt(t2.y * 8f)), vzStart + 1, 128);
                    vCountGrid = vzEnd - vzStart;

                    for (int dv = 0; dv < vCountGrid && !mixed; dv++)
                    {
                        int vz = vzStart + dv;
                        for (int du = 0; du < uCount; du++)
                        {
                            int ts = ResolveFaceTargetSlot(grid, ledger, vxStart + du, vy, vz, face, origSlot, ref extraGlass);
                            if (uniformSlot < 0) uniformSlot = ts;
                            else if (ts != uniformSlot) { mixed = true; break; }
                        }
                    }
                }
                else
                {
                    int vyStart = Math.Clamp(Mathf.FloorToInt((u1_0.y - chunkOriginY) * 2f + 0.001f), 0, 191);
                    int vyCount = Math.Clamp(Mathf.Max(1, Mathf.RoundToInt((u1_2.y - u1_0.y) * 2f)), 1, 192 - vyStart);
                    vCountGrid = vyCount;
                    int approxVz = Mathf.RoundToInt((p0.y + rowOriginY - (u1_0.y - chunkOriginY)) * 2f) - 1;

                    for (int dv = 0; dv < vCountGrid && !mixed; dv++)
                    {
                        int vy = vyStart + dv;
                        for (int du = 0; du < uCount; du++)
                        {
                            int vx = vxStart + du;
                            int vz = ResolveTopVoxelZ(grid, vx, vy, approxVz);
                            int ts = ResolveFaceTargetSlot(grid, ledger, vx, vy, vz, face, origSlot, ref extraGlass);
                            if (uniformSlot < 0) uniformSlot = ts;
                            else if (ts != uniformSlot) { mixed = true; break; }
                        }
                    }
                }

                if (mixed)
                {
                    needsSplit = true;
                    break;
                }
                if (uniformSlot >= 0 && uniformSlot != origSlot)
                {
                    float fs = (float)uniformSlot;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector4 vec = uv1s[qi + k];
                        vec.z = fs;
                        uv1s[qi + k] = vec;
                    }
                }
            }

            if (!needsSplit)
            {
                if (extraGlass) data.hasGlassFacade = true;
                return;
            }

            // Full rewrite path for rows with mixed-slot quads (splits cleanly along voxel boundaries using bilinear interpolation)
            var outVerts = new List<Vector3>(vCount + 64);
            var outUv0 = new List<Vector2>(vCount + 64);
            var outUv1 = new List<Vector4>(vCount + 64);
            var outCols = new List<Color32>(vCount + 64);
            var outInds = new List<int>(inds.Count + 96);

            void EmitOriginalQuad(int qi)
            {
                int baseV = outVerts.Count;
                for (int k = 0; k < 4; k++)
                {
                    outVerts.Add(verts[qi + k]);
                    outUv0.Add(uv0s[qi + k]);
                    outUv1.Add(uv1s[qi + k]);
                    outCols.Add(cols[qi + k]);
                }
                outInds.Add(baseV);
                outInds.Add(baseV + 2);
                outInds.Add(baseV + 1);
                outInds.Add(baseV);
                outInds.Add(baseV + 3);
                outInds.Add(baseV + 2);
            }

            for (int qi = 0; qi + 3 < vCount; qi += 4)
            {
                Vector4 u1_0 = uv1s[qi];
                int origSlot = Mathf.RoundToInt(u1_0.z);
                if (origSlot < 0 || origSlot >= 15)
                {
                    EmitOriginalQuad(qi);
                    continue;
                }

                int face = origSlot % 3;
                Vector3 p0 = verts[qi];
                Vector3 p2 = verts[qi + 2];
                Vector2 t0 = uv0s[qi];
                Vector2 t2 = uv0s[qi + 2];
                Vector4 u1_2 = uv1s[qi + 2];
                Color32 c0 = cols[qi];
                Color32 c1 = cols[qi + 1];
                Color32 c2 = cols[qi + 2];
                Color32 c3 = cols[qi + 3];

                int vxStart = Math.Clamp(Mathf.FloorToInt((u1_0.x - chunkOriginX) * 2f + 0.001f), 0, 191);
                int vxCount = Math.Clamp(Mathf.Max(1, Mathf.RoundToInt((u1_2.x - u1_0.x) * 2f)), 1, 192 - vxStart);
                int uCount = vxCount;
                int vCountGrid;

                if (face == 0)
                {
                    int vy = Math.Clamp(Mathf.FloorToInt((u1_0.y - chunkOriginY) * 2f + 0.001f), 0, 191);
                    int vzStart = Math.Clamp(Mathf.RoundToInt(t0.y * 8f), 0, 127);
                    int vzEnd = Math.Clamp(Mathf.Max(vzStart + 1, Mathf.RoundToInt(t2.y * 8f)), vzStart + 1, 128);
                    vCountGrid = vzEnd - vzStart;

                    for (int dv = 0; dv < vCountGrid; dv++)
                    {
                        int vz = vzStart + dv;
                        int rowBase = dv * uCount;
                        for (int du = 0; du < uCount; du++)
                        {
                            _cellSlotScratch[rowBase + du] = ResolveFaceTargetSlot(grid, ledger, vxStart + du, vy, vz, face, origSlot, ref extraGlass);
                            _cellDoneScratch[rowBase + du] = false;
                        }
                    }
                }
                else
                {
                    int vyStart = Math.Clamp(Mathf.FloorToInt((u1_0.y - chunkOriginY) * 2f + 0.001f), 0, 191);
                    int vyCount = Math.Clamp(Mathf.Max(1, Mathf.RoundToInt((u1_2.y - u1_0.y) * 2f)), 1, 192 - vyStart);
                    vCountGrid = vyCount;
                    int approxVz = Mathf.RoundToInt((p0.y + rowOriginY - (u1_0.y - chunkOriginY)) * 2f) - 1;

                    for (int dv = 0; dv < vCountGrid; dv++)
                    {
                        int vy = vyStart + dv;
                        int rowBase = dv * uCount;
                        for (int du = 0; du < uCount; du++)
                        {
                            int vx = vxStart + du;
                            int vz = ResolveTopVoxelZ(grid, vx, vy, approxVz);
                            _cellSlotScratch[rowBase + du] = ResolveFaceTargetSlot(grid, ledger, vx, vy, vz, face, origSlot, ref extraGlass);
                            _cellDoneScratch[rowBase + du] = false;
                        }
                    }
                }

                // Greedy maximal rectangle merge over (uCount x vCountGrid)
                _splitQuadsScratch.Clear();
                for (int dv = 0; dv < vCountGrid; dv++)
                {
                    for (int du = 0; du < uCount; du++)
                    {
                        int idx = dv * uCount + du;
                        if (_cellDoneScratch[idx]) continue;
                        int wantSlot = _cellSlotScratch[idx];
                        int maxU = du + 1;
                        while (maxU < uCount && !_cellDoneScratch[dv * uCount + maxU] && _cellSlotScratch[dv * uCount + maxU] == wantSlot)
                            maxU++;

                        int maxV = dv + 1;
                        while (maxV < vCountGrid)
                        {
                            bool rowOk = true;
                            int rOff = maxV * uCount;
                            for (int x = du; x < maxU; x++)
                            {
                                if (_cellDoneScratch[rOff + x] || _cellSlotScratch[rOff + x] != wantSlot)
                                {
                                    rowOk = false;
                                    break;
                                }
                            }
                            if (!rowOk) break;
                            maxV++;
                        }

                        for (int y = dv; y < maxV; y++)
                        {
                            int rOff = y * uCount;
                            for (int x = du; x < maxU; x++) _cellDoneScratch[rOff + x] = true;
                        }
                        _splitQuadsScratch.Add(new SplitRectQuad { U0 = du, V0 = dv, U1 = maxU, V1 = maxV, Slot = wantSlot });
                    }
                }

                if (_splitQuadsScratch.Count == 1)
                {
                    float fs = (float)_splitQuadsScratch[0].Slot;
                    int baseV = outVerts.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        outVerts.Add(verts[qi + k]);
                        outUv0.Add(uv0s[qi + k]);
                        Vector4 vec = uv1s[qi + k];
                        vec.z = fs;
                        outUv1.Add(vec);
                        outCols.Add(cols[qi + k]);
                    }
                    outInds.Add(baseV);
                    outInds.Add(baseV + 2);
                    outInds.Add(baseV + 1);
                    outInds.Add(baseV);
                    outInds.Add(baseV + 3);
                    outInds.Add(baseV + 2);
                    continue;
                }

                float invU = 1f / uCount;
                float invV = 1f / vCountGrid;
                float dmgVal = u1_0.w;
                float zVal = p0.z;

                for (int sqIdx = 0; sqIdx < _splitQuadsScratch.Count; sqIdx++)
                {
                    var sq = _splitQuadsScratch[sqIdx];
                    float tx0 = sq.U0 * invU;
                    float tx1 = sq.U1 * invU;
                    float ty0 = sq.V0 * invV;
                    float ty1 = sq.V1 * invV;

                    float qx0 = Mathf.Lerp(p0.x, p2.x, tx0);
                    float qx1 = Mathf.Lerp(p0.x, p2.x, tx1);
                    float qy0 = Mathf.Lerp(p0.y, p2.y, ty0);
                    float qy1 = Mathf.Lerp(p0.y, p2.y, ty1);

                    float qu0 = Mathf.Lerp(t0.x, t2.x, tx0);
                    float qu1 = Mathf.Lerp(t0.x, t2.x, tx1);
                    float qv0 = Mathf.Lerp(t0.y, t2.y, ty0);
                    float qv1 = Mathf.Lerp(t0.y, t2.y, ty1);

                    float qfx0 = Mathf.Lerp(u1_0.x, u1_2.x, tx0);
                    float qfx1 = Mathf.Lerp(u1_0.x, u1_2.x, tx1);
                    float qfy0 = Mathf.Lerp(u1_0.y, u1_2.y, ty0);
                    float qfy1 = Mathf.Lerp(u1_0.y, u1_2.y, ty1);
                    float slotF = (float)sq.Slot;

                    int baseV = outVerts.Count;
                    outVerts.Add(new Vector3(qx0, qy0, zVal));
                    outVerts.Add(new Vector3(qx1, qy0, zVal));
                    outVerts.Add(new Vector3(qx1, qy1, zVal));
                    outVerts.Add(new Vector3(qx0, qy1, zVal));

                    outUv0.Add(new Vector2(qu0, qv0));
                    outUv0.Add(new Vector2(qu1, qv0));
                    outUv0.Add(new Vector2(qu1, qv1));
                    outUv0.Add(new Vector2(qu0, qv1));

                    outUv1.Add(new Vector4(qfx0, qfy0, slotF, dmgVal));
                    outUv1.Add(new Vector4(qfx1, qfy0, slotF, dmgVal));
                    outUv1.Add(new Vector4(qfx1, qfy1, slotF, dmgVal));
                    outUv1.Add(new Vector4(qfx0, qfy1, slotF, dmgVal));

                    outCols.Add(BilerpColor32(c0, c1, c2, c3, tx0, ty0));
                    outCols.Add(BilerpColor32(c0, c1, c2, c3, tx1, ty0));
                    outCols.Add(BilerpColor32(c0, c1, c2, c3, tx1, ty1));
                    outCols.Add(BilerpColor32(c0, c1, c2, c3, tx0, ty1));

                    outInds.Add(baseV);
                    outInds.Add(baseV + 2);
                    outInds.Add(baseV + 1);
                    outInds.Add(baseV);
                    outInds.Add(baseV + 3);
                    outInds.Add(baseV + 2);
                }
            }

            verts.Clear();
            for (int i = 0; i < outVerts.Count; i++) verts.Add(outVerts[i]);
            uv0s.Clear();
            for (int i = 0; i < outUv0.Count; i++) uv0s.Add(outUv0[i]);
            uv1s.Clear();
            for (int i = 0; i < outUv1.Count; i++) uv1s.Add(outUv1[i]);
            cols.Clear();
            for (int i = 0; i < outCols.Count; i++) cols.Add(outCols[i]);
            inds.Clear();
            for (int i = 0; i < outInds.Count; i++) inds.Add(outInds[i]);
            if (extraGlass) data.hasGlassFacade = true;
        }
    }
}
