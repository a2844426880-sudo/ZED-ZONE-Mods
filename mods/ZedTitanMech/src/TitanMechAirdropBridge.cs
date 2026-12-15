using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    /// <summary>
    /// Soft reflection bridge invoked by AETerminal v2.1.0 Mode 3 (呼叫机甲) without compile-time assembly coupling.
    /// </summary>
    public static class TitanMechAirdropBridge
    {
        private const int StageLayer = 19;
        private const float StageBaseX = -6100f;
        private const float StageBaseY = 5200f;
        private const float StageStride = -75f;

        private sealed class SlungVisualRecord
        {
            public int Slot;
            public GameObject StageRoot;
            public Camera OffscreenCam;
            public RenderTexture Rt;
            public Material MeshMat;
            public List<Material> ExtraMats;
            public List<Texture2D> ExtraTexs;
            public Material QuadMat;
            public GameObject WrapperGo;
            public MeshRenderer QuadMr;
        }

        private static readonly Dictionary<IntPtr, SlungVisualRecord> _slungRecords = new Dictionary<IntPtr, SlungVisualRecord>();
        private static readonly HashSet<int> _usedSlots = new HashSet<int>();
        private static Mesh _unitQuadMesh;

        public static bool IsTitanModReady()
        {
            return ZedTitanMechPlugin.IsPluginLoaded;
        }

        public static bool IsTitanModularPartItemId(int itemId)
        {
            if (itemId < 0) return false;
            TitanModularCatalog.EnsureCatalogInitialized();
            if (TitanModularCatalog.PartsByItemId.ContainsKey(itemId)) return true;
            for (int i = 0; i < TitanModularCatalog.AllParts.Count; i++)
            {
                var p = TitanModularCatalog.AllParts[i];
                if (p != null && p.RuntimeItemId == itemId) return true;
            }
            return false;
        }

        public static List<ItemData> CreateFullMechSeedPack(int partCopiesEach, int ammoCratesEach)
        {
            TitanModularCatalog.EnsureItemsInjected();
            var list = new List<ItemData>();
            int partCopies = Math.Max(1, partCopiesEach);
            int ammoCrates = Math.Max(0, ammoCratesEach);

            for (int i = 0; i < TitanModularCatalog.AllParts.Count; i++)
            {
                var p = TitanModularCatalog.AllParts[i];
                if (p == null) continue;
                for (int k = 0; k < partCopies; k++)
                {
                    var it = TitanModularCatalog.CreatePartItemData(p.Id, 1f);
                    if (it != null) list.Add(it);
                }
            }
            for (int i = 0; i < TitanModularCatalog.AllAmmos.Count; i++)
            {
                var a = TitanModularCatalog.AllAmmos[i];
                if (a == null) continue;
                for (int k = 0; k < ammoCrates; k++)
                {
                    var it = TitanModularCatalog.CreateAmmoCrateItemData(a.Id, -1);
                    if (it != null) list.Add(it);
                }
            }
            return list;
        }

        public static bool IsMechInventoryId(string invId)
        {
            return !string.IsNullOrEmpty(invId) &&
                   invId.StartsWith(TitanMechAttachment.MechPersistPrefix, StringComparison.Ordinal);
        }

        public static bool IsMechDriveReady(string invId)
        {
            if (!IsMechInventoryId(invId)) return false;
            return TitanModularCatalog.ParseFromStrings(invId, "").IsDriveReady();
        }

        public static void DescribeMechForAirdrop(string invId, float hp, out string titleOut, out string detailOut)
        {
            var st = TitanModularCatalog.ParseFromStrings(invId ?? "", "");
            titleOut = TitanModularCatalog.BuildMechDisplayTitle(st);
            string shortDesc = TitanModularCatalog.BuildLoadoutShortDescription(st);
            float maxHp = TitanModularCatalog.GetTorsoMaxHp(st.TorsoId);
            float showHp = hp > 0f ? hp : maxHp;
            detailOut = $"{shortDesc} | 甲 {showHp:F0}/{maxHp:F0}";
        }

        private static int AllocateSlot()
        {
            for (int i = 0; i < 32; i++)
            {
                if (_usedSlots.Add(i)) return i;
            }
            return 31;
        }

        public static GameObject CreateSlungMech3DVisual(string invId, Transform parent, float localYOffset)
        {
            if (!TitanBlueprintLoader.EnsureLoaded(ZedTitanMechPlugin.ModDirectory))
                return null;

            var st = TitanModularCatalog.ParseFromStrings(invId ?? "", "");
            var nodes = new Dictionary<string, TitanPartNodeGeometry>(StringComparer.Ordinal);
            TitanBlueprintLoader.CollectSubmeshesForLoadout(st, nodes);
            if (nodes.Count == 0) return null;

            string liv = TitanBlueprintLoader.Liveries.ContainsKey(st.LiveryId) ? st.LiveryId : "wasteland_olive";
            var pal = TitanBlueprintLoader.Liveries[liv];

            int slot = AllocateSlot();
            float sx = StageBaseX + slot * StageStride;

            var stageRoot = new GameObject($"TM_SlungMechStage_{slot}");
            stageRoot.hideFlags = HideFlags.HideAndDontSave;
            stageRoot.layer = StageLayer;
            stageRoot.transform.position = new Vector3(sx, StageBaseY, 0f);

            var camGo = new GameObject("SlungMechCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            camGo.layer = StageLayer;
            camGo.transform.SetParent(stageRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 3.65f, -5.2f);
            camGo.transform.localRotation = Quaternion.Euler(35f, 0f, 0f);

            var rt = new RenderTexture(320, 320, 16, RenderTextureFormat.ARGB32);
            rt.name = $"TM_SlungMechRT_{slot}";
            rt.filterMode = FilterMode.Point;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();

            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 2.85f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 24f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << StageLayer;
            cam.targetTexture = rt;

            var modelRoot = new GameObject("SlungMechModel");
            modelRoot.hideFlags = HideFlags.HideAndDontSave;
            modelRoot.layer = StageLayer;
            modelRoot.transform.SetParent(stageRoot.transform, false);
            modelRoot.transform.localPosition = new Vector3(0f, -1.6f, 0f);
            // Isometric 3/4 view + gentle backward airlift tilt
            modelRoot.transform.localRotation = Quaternion.Euler(-6f, -35f, 0f);

            Shader meshSh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            var meshMat = new Material(meshSh != null ? meshSh : Shader.Find("Standard"));
            meshMat.hideFlags = HideFlags.HideAndDontSave;
            meshMat.mainTexture = pal.AtlasLampOff;
            if (meshMat.HasProperty("_BaseMap")) meshMat.SetTexture("_BaseMap", pal.AtlasLampOff);

            var hdMatByPart = new Dictionary<string, Material>(StringComparer.Ordinal);
            var extraMats = new List<Material>();
            var extraTexs = new List<Texture2D>();
            string themeId = !string.IsNullOrEmpty(st.CustomThemeId) ? TitanPaintThemes.NormalizeId(st.CustomThemeId) : "default";
            bool needCustomTheme = !string.Equals(themeId, "default", StringComparison.Ordinal) &&
                                   !string.Equals(themeId, "obsidian_guard", StringComparison.Ordinal);

            void SpawnNode(string nodeName, Transform pTf, Vector3 localPos, Vector3 euler)
            {
                if (!nodes.TryGetValue(nodeName, out var geom) || geom == null || geom.Mesh == null) return;
                var go = new GameObject("SM_" + nodeName);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.layer = StageLayer;
                go.transform.SetParent(pTf, false);
                go.transform.localPosition = localPos;
                go.transform.localRotation = Quaternion.Euler(euler);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = geom.Mesh;
                var mr = go.AddComponent<MeshRenderer>();

                Material useMat = meshMat;
                if (geom.IsHdMesh)
                {
                    string pKey = geom.PartId ?? nodeName;
                    if (!hdMatByPart.TryGetValue(pKey, out var cachedHdMat) || cachedHdMat == null)
                    {
                        Texture useTex = null;
                        if (needCustomTheme || !string.IsNullOrEmpty(st.PaintUid))
                        {
                            Color32[] olOff = TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOff ?? geom.HdTexObsidianOff, out int tw, out int th);
                            if (olOff != null && tw > 0 && th > 0)
                            {
                                Color32[] workLayer = null;
                                bool hasLayer = !string.IsNullOrEmpty(st.PaintUid) && !string.IsNullOrEmpty(geom.PartId) &&
                                    TitanPaintPersistence.LoadPartLayerPng(st.PaintUid, geom.PartId, tw, th, out workLayer) &&
                                    workLayer != null && TitanPaintThemes.HasAnyVisiblePixels(workLayer);
                                if (needCustomTheme || hasLayer)
                                {
                                    Color32[] olOn = geom.HdTexOliveOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexOliveOn, out _, out _) : olOff;
                                    Color32[] obOff = geom.HdTexObsidianOff != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOff, out _, out _) : olOff;
                                    Color32[] obOn = geom.HdTexObsidianOn != null ? TitanBlueprintLoader.GetHdTexturePixelsCached(geom.HdTexObsidianOn, out _, out _) : obOff;
                                    int total = tw * th;
                                    var themeBuf = new Color32[total];
                                    var compBuf = new Color32[total];
                                    var ilUploadBuf = new Il2CppStructArray<Color32>(total);
                                    TitanPaintThemes.ComputeThemeBasePixels(olOff, olOn, obOff, obOn, themeId, false, themeBuf);
                                    TitanPaintThemes.CompositePartPixels(themeBuf, hasLayer ? workLayer : null, st.PaintRealisticShade, compBuf);
                                    var dynTex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
                                    {
                                        name = $"TM_SlungCustom_{slot}_{pKey}",
                                        filterMode = geom.HdFilterMode,
                                        wrapMode = TextureWrapMode.Clamp,
                                        hideFlags = HideFlags.HideAndDontSave,
                                    };
                                    compBuf.AsSpan().CopyTo(ilUploadBuf.AsSpan());
                                    dynTex.SetPixels32(ilUploadBuf);
                                    dynTex.Apply(false, false);
                                    extraTexs.Add(dynTex);
                                    useTex = dynTex;
                                }
                            }
                        }
                        if (useTex == null)
                            useTex = TitanBlueprintLoader.ResolveHdTexture(geom, liv, false);
                        if (useTex != null)
                        {
                            cachedHdMat = new Material(meshMat);
                            cachedHdMat.hideFlags = HideFlags.HideAndDontSave;
                            cachedHdMat.mainTexture = useTex;
                            if (cachedHdMat.HasProperty("_BaseMap")) cachedHdMat.SetTexture("_BaseMap", useTex);
                            hdMatByPart[pKey] = cachedHdMat;
                            extraMats.Add(cachedHdMat);
                        }
                    }
                    if (cachedHdMat != null) useMat = cachedHdMat;
                }

                mr.sharedMaterial = useMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // Build slight suspended-legs pose for dramatic skycrane airlift look
            SpawnNode("pelvis_base", modelRoot.transform, Vector3.zero, Vector3.zero);

            var thL = new GameObject("SM_legL");
            thL.hideFlags = HideFlags.HideAndDontSave;
            thL.layer = StageLayer;
            thL.transform.SetParent(modelRoot.transform, false);
            thL.transform.localPosition = TitanBlueprintLoader.HipLeftLocal;
            thL.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            SpawnNode("leg_L_thigh", thL.transform, Vector3.zero, Vector3.zero);
            SpawnNode("leg_L_shin", thL.transform, TitanBlueprintLoader.ThighToKneeLocal, new Vector3(-22f, 0f, 0f));
            SpawnNode("leg_L_foot", thL.transform, TitanBlueprintLoader.ThighToKneeLocal + TitanBlueprintLoader.ShinToAnkleLocal, new Vector3(12f, 0f, 0f));

            var thR = new GameObject("SM_legR");
            thR.hideFlags = HideFlags.HideAndDontSave;
            thR.layer = StageLayer;
            thR.transform.SetParent(modelRoot.transform, false);
            thR.transform.localPosition = TitanBlueprintLoader.HipRightLocal;
            thR.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
            SpawnNode("leg_R_thigh", thR.transform, Vector3.zero, Vector3.zero);
            SpawnNode("leg_R_shin", thR.transform, TitanBlueprintLoader.ThighToKneeLocal, new Vector3(-26f, 0f, 0f));
            SpawnNode("leg_R_foot", thR.transform, TitanBlueprintLoader.ThighToKneeLocal + TitanBlueprintLoader.ShinToAnkleLocal, new Vector3(14f, 0f, 0f));

            var torsoGo = new GameObject("SM_torso");
            torsoGo.hideFlags = HideFlags.HideAndDontSave;
            torsoGo.layer = StageLayer;
            torsoGo.transform.SetParent(modelRoot.transform, false);
            torsoGo.transform.localPosition = TitanBlueprintLoader.WaistPivotLocal;
            SpawnNode("torso_hull", torsoGo.transform, Vector3.zero, Vector3.zero);
            SpawnNode("power_core", torsoGo.transform, Vector3.zero, Vector3.zero);
            SpawnNode("left_shoulder_gl", torsoGo.transform, Vector3.zero, Vector3.zero);
            SpawnNode("right_arm_mount", torsoGo.transform, Vector3.zero, Vector3.zero);
            SpawnNode("right_mg_body", torsoGo.transform, Vector3.zero, Vector3.zero);
            SpawnNode("right_mg_barrels", torsoGo.transform, TitanBlueprintLoader.MgBarrelPivotLocal, Vector3.zero);

            cam.Render();

            var wrapper = new GameObject("TM_SlungMechVisual");
            wrapper.hideFlags = HideFlags.HideAndDontSave;
            if (parent != null) wrapper.transform.SetParent(parent, false);
            wrapper.transform.localPosition = new Vector3(0f, localYOffset, 0f);
            wrapper.transform.localScale = new Vector3(5.2f, 5.2f, 1f);

            var qMf = wrapper.AddComponent<MeshFilter>();
            qMf.sharedMesh = GetOrCreateUnitQuadMesh();
            var qMr = wrapper.AddComponent<MeshRenderer>();
            Shader qSh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("UI/Default");
            var quadMat = new Material(qSh != null ? qSh : Shader.Find("Standard"));
            quadMat.hideFlags = HideFlags.HideAndDontSave;
            quadMat.mainTexture = rt;
            qMr.sharedMaterial = quadMat;

            _slungRecords[wrapper.Pointer] = new SlungVisualRecord
            {
                Slot = slot,
                StageRoot = stageRoot,
                OffscreenCam = cam,
                Rt = rt,
                MeshMat = meshMat,
                ExtraMats = extraMats,
                ExtraTexs = extraTexs,
                QuadMat = quadMat,
                WrapperGo = wrapper,
                QuadMr = qMr,
            };

            return wrapper;
        }

        public static void SyncSlungMechSorting(GameObject wrapper, int layer, int sortingLayerId, int sortingOrder)
        {
            if (wrapper == null) return;
            wrapper.layer = layer;
            if (_slungRecords.TryGetValue(wrapper.Pointer, out var rec) && rec?.QuadMr != null)
            {
                rec.QuadMr.sortingLayerID = sortingLayerId;
                rec.QuadMr.sortingOrder = sortingOrder;
            }
        }

        public static void DestroySlungMech3DVisual(GameObject wrapper)
        {
            if (wrapper == null) return;
            IntPtr ptr = wrapper.Pointer;
            if (_slungRecords.TryGetValue(ptr, out var rec) && rec != null)
            {
                _slungRecords.Remove(ptr);
                _usedSlots.Remove(rec.Slot);
                if (rec.OffscreenCam != null) rec.OffscreenCam.targetTexture = null;
                if (rec.StageRoot != null) UnityEngine.Object.Destroy(rec.StageRoot);
                if (rec.MeshMat != null) UnityEngine.Object.Destroy(rec.MeshMat);
                if (rec.ExtraMats != null)
                {
                    for (int i = 0; i < rec.ExtraMats.Count; i++)
                    {
                        if (rec.ExtraMats[i] != null) UnityEngine.Object.Destroy(rec.ExtraMats[i]);
                    }
                }
                if (rec.ExtraTexs != null)
                {
                    for (int i = 0; i < rec.ExtraTexs.Count; i++)
                    {
                        if (rec.ExtraTexs[i] != null) UnityEngine.Object.Destroy(rec.ExtraTexs[i]);
                    }
                }
                if (rec.QuadMat != null) UnityEngine.Object.Destroy(rec.QuadMat);
                if (rec.Rt != null)
                {
                    try { rec.Rt.Release(); } catch { }
                    UnityEngine.Object.Destroy(rec.Rt);
                }
            }
            UnityEngine.Object.Destroy(wrapper);
        }

        public static int GetVehicleNetId(BasicVehicle v)
        {
            if (v == null) return 0;
            try
            {
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null || !TitanNetSync.IsOnline()) return 0;
                if (TitanNetSync.IsHost())
                {
                    if (nvs.HostTryGetNetId(v, out int hid) && hid > 0) return hid;
                    return nvs.HostGetOrAssignNetId(v);
                }
                if (nvs.ClientTryGetNetId(v, out int cid) && cid > 0) return cid;
            }
            catch { }
            return 0;
        }

        public static bool DeployAirliftedMechAuthoritative(
            Vector2 dropPos,
            int zLevel,
            int targetNetId,
            int liveVehicleInstanceId,
            string savedInvId,
            float savedHp,
            float savedFuel)
        {
            if (TitanNetSync.IsClientOnly()) return false;

            // 1) Online Host: resolve live vehicle by netId first
            if (targetNetId > 0)
            {
                try
                {
                    var nvs = ZedZone.Net.NetVehicleSync.instance;
                    if (nvs != null && nvs.HostTryGetVehicleByNetId(targetNetId, out var nv) && nv != null &&
                        nv.gameObject != null && nv.gameObject.activeInHierarchy && nv.vehicleBodyWorkHP > 0f &&
                        nv.driverCharacterController == null && TitanMechAttachment.TryGet(nv, out var nm) && nm != null)
                    {
                        TitanMechManager.TeleportMechCleanly(nm, dropPos, zLevel);
                        nm.ExecuteTitanfallLandingImpact(dropPos, false);
                        return true;
                    }
                }
                catch { }
            }

            // 2) Live instance fallback (Host / Singleplayer)
            if (liveVehicleInstanceId != 0)
            {
                var mechs = TitanMechAttachment.GetAllActiveMechs();
                for (int i = 0; i < mechs.Count; i++)
                {
                    var m = mechs[i];
                    if (m?.Vehicle == null || m.Vehicle.gameObject == null || !m.Vehicle.gameObject.activeInHierarchy || m.Vehicle.vehicleBodyWorkHP <= 0f) continue;
                    if (m.Vehicle.GetInstanceID() == liveVehicleInstanceId && m.Vehicle.driverCharacterController == null)
                    {
                        TitanMechManager.TeleportMechCleanly(m, dropPos, zLevel);
                        m.ExecuteTitanfallLandingImpact(dropPos, false);
                        return true;
                    }
                }
            }

            // 3) Respawn from saved loadout / HP / fuel & broadcast to all clients
            var st = TitanModularCatalog.ParseFromStrings(savedInvId ?? "", "");
            if (!st.IsDriveReady()) return false;
            float maxHp = TitanModularCatalog.GetTorsoMaxHp(st.TorsoId);
            float ratio = savedHp > 0f ? Mathf.Clamp(savedHp / Mathf.Max(1f, maxHp), 0.01f, 1f) : 1f;
            var spawned = TitanMechManager.SpawnTitanMechWithLoadout(dropPos, zLevel, st, ratio, savedFuel);
            if (spawned != null)
            {
                spawned.ExecuteTitanfallLandingImpact(dropPos, false);
                return true;
            }
            return false;
        }

        public static bool DeployAirliftedMechAt(
            Vector2 dropPos, int liveVehicleInstanceId, string savedInvId, float savedHp, float savedFuel)
        {
            if (TitanNetSync.IsClientOnly()) return false;
            int zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            return DeployAirliftedMechAuthoritative(dropPos, zLevel, 0, liveVehicleInstanceId, savedInvId, savedHp, savedFuel);
        }

        private static void PlayLandingEffects(Vector2 pos)
        {
            try { GameController.instance?.SonarWaveEffect(pos, 5.2f, -24f, 4.8f, 0.020f, 0.42f, true); } catch { }
            try { TerrainGrassController._instance?.PressGrass(pos, 3.6f, 1.3f); } catch { }
            try
            {
                float stompVol = Mathf.Clamp01(0.85f * ZedTitanMechPlugin.GetMovementVolumeScale());
                if (stompVol > 0.001f && TitanAudioSynth.ClipShockwaveStomp != null)
                    AudioSource.PlayClipAtPoint(TitanAudioSynth.ClipShockwaveStomp, pos, stompVol);
            }
            catch { }
        }

        private static Mesh GetOrCreateUnitQuadMesh()
        {
            if (_unitQuadMesh != null) return _unitQuadMesh;
            var m = new Mesh();
            m.name = "TM_SlungUnitQuad";
            m.hideFlags = HideFlags.HideAndDontSave;
            m.SetVertices((Il2CppStructArray<Vector3>)new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            });
            m.SetUVs(0, (Il2CppStructArray<Vector2>)new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            });
            m.SetTriangles((Il2CppStructArray<int>)new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.RecalculateBounds();
            _unitQuadMesh = m;
            return _unitQuadMesh;
        }
    }
}
