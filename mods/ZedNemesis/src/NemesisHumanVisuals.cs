using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    internal sealed class HumanVisualPack
    {
        public string RoleId;
        public Il2CppReferenceArray<Sprite> ClothingSprites;
        public Sprite HatFront;
        public Sprite HatBack;
        public Il2CppReferenceArray<Sprite> HatPair;
        public Sprite MaskFront;
        public Sprite MaskBack;
        public Sprite BagFront;
        public Sprite BagBack;
        public Texture2D CloakTexture;
        public bool HasCloak;
    }

    internal static class NemesisHumanVisuals
    {
        private readonly struct ClothingSliceSpec
        {
            public readonly string Name;
            public readonly int X;
            public readonly int Y;
            public readonly int W;
            public readonly int H;

            public ClothingSliceSpec(string name, int x, int y, int w, int h)
            {
                Name = name;
                X = x;
                Y = y;
                W = w;
                H = h;
            }
        }

        // Exact vanilla HumanClothing 64x96 slice table (Unity bottom-up pixel rects, PPU=32, center pivot).
        private static readonly ClothingSliceSpec[] VanillaClothingSlices =
        {
            new ClothingSliceSpec("Foot", 32, 16, 16, 16),
            new ClothingSliceSpec("Hair", 0, 80, 16, 16),
            new ClothingSliceSpec("Hair_Back", 16, 80, 16, 16),
            new ClothingSliceSpec("Hand1", 32, 64, 16, 16),
            new ClothingSliceSpec("Hand2", 48, 64, 16, 16),
            new ClothingSliceSpec("Hat", 0, 0, 16, 16),
            new ClothingSliceSpec("Hat_Back", 16, 0, 16, 16),
            new ClothingSliceSpec("Head", 32, 80, 16, 16),
            new ClothingSliceSpec("Head_Back", 48, 80, 16, 16),
            new ClothingSliceSpec("Leg1", 32, 32, 16, 16),
            new ClothingSliceSpec("Leg2", 48, 32, 16, 16),
            new ClothingSliceSpec("Torse", 0, 48, 32, 32),
            new ClothingSliceSpec("Torse_Back", 0, 16, 32, 32),
        };

        internal static readonly Dictionary<string, HumanVisualPack> Packs =
            new Dictionary<string, HumanVisualPack>(StringComparer.Ordinal);

        private static readonly Dictionary<string, Texture2D> TextureCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Il2CppReferenceArray<Sprite>> ClothingCache =
            new Dictionary<string, Il2CppReferenceArray<Sprite>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Tuple<Sprite, Sprite>> HatCache =
            new Dictionary<string, Tuple<Sprite, Sprite>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Tuple<Sprite, Sprite>> MaskCache =
            new Dictionary<string, Tuple<Sprite, Sprite>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Tuple<Sprite, Sprite>> BagCache =
            new Dictionary<string, Tuple<Sprite, Sprite>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<IntPtr, string> RoleByHostPtr =
            new Dictionary<IntPtr, string>();

        [ThreadStatic]
        private static Stack<string> _clothRoleStack;

        [ThreadStatic]
        private static bool _applyingHat;

        private static bool _loaded;

        internal static bool IsLoaded => _loaded && Packs.Count >= 10;

        internal static void ResetForReload()
        {
            Packs.Clear();
            TextureCache.Clear();
            ClothingCache.Clear();
            HatCache.Clear();
            MaskCache.Clear();
            BagCache.Clear();
            _loaded = false;
        }

        internal static bool EnsureLoaded(string modDir)
        {
            if (_loaded && Packs.Count > 0) return true;
            if (string.IsNullOrEmpty(modDir)) return false;

            string humansDir = Path.Combine(Path.Combine(modDir, "assets"), "humans");
            string manifestPath = Path.Combine(humansDir, "human_visual_manifest.json");
            if (!File.Exists(manifestPath))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 未找到人类强敌外观清单: " + manifestPath);
                return false;
            }

            try
            {
                string jsonText = File.ReadAllText(manifestPath, Encoding.UTF8);
                var rolesMap = ParseManifestRoles(jsonText);
                Packs.Clear();

                foreach (var kv in rolesMap)
                {
                    string roleId = kv.Key;
                    var fields = kv.Value;

                    fields.TryGetValue("cloth", out var clothFile);
                    fields.TryGetValue("hat", out var hatFile);
                    fields.TryGetValue("mask", out var maskFile);
                    fields.TryGetValue("bag", out var bagFile);
                    fields.TryGetValue("cloak", out var cloakFile);

                    var clothingSprites = GetOrBuildClothingSprites(humansDir, clothFile);
                    var hatPair = GetOrBuildHatSprites(humansDir, hatFile);
                    var maskPair = GetOrBuildMaskSprites(humansDir, maskFile);
                    var bagPair = GetOrBuildBagSprites(humansDir, bagFile);
                    var cloakTex = GetOrLoadTexture(humansDir, cloakFile);

                    var hatArr = new Il2CppReferenceArray<Sprite>(2);
                    if (hatPair != null)
                    {
                        hatArr[0] = hatPair.Item1;
                        hatArr[1] = hatPair.Item2;
                    }

                    var pack = new HumanVisualPack
                    {
                        RoleId = roleId,
                        ClothingSprites = clothingSprites,
                        HatFront = hatPair?.Item1,
                        HatBack = hatPair?.Item2,
                        HatPair = hatArr,
                        MaskFront = maskPair?.Item1,
                        MaskBack = maskPair?.Item2,
                        BagFront = bagPair?.Item1,
                        BagBack = bagPair?.Item2,
                        CloakTexture = cloakTex,
                        HasCloak = cloakTex != null,
                    };

                    Packs[roleId] = pack;
                }

                _loaded = Packs.Count > 0;
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 人类三阵营定制像素套件加载完成: {Packs.Count} 个兵种外观已就绪！");
                return _loaded;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogError("[ZedNemesis] 加载人类三阵营外观失败: " + ex);
                return false;
            }
        }

        internal static bool HasCloakForRole(string roleId)
        {
            if (string.IsNullOrEmpty(roleId)) return false;
            return Packs.TryGetValue(roleId, out var pack) && pack.HasCloak;
        }

        internal static void RegisterHostRole(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            RoleByHostPtr[human.Pointer] = roleId;
        }

        internal static void UnregisterHostRole(HumanCharacterController human)
        {
            if (human == null) return;
            RoleByHostPtr.Remove(human.Pointer);
        }

        internal static bool TryResolveRoleId(HumanCharacterController human, out string roleId)
        {
            roleId = null;
            if (human == null) return false;

            if (NemesisHumanUnit.TryGet(human, out var unit) && unit.Def != null && Packs.ContainsKey(unit.Def.Id))
            {
                roleId = unit.Def.Id;
                RoleByHostPtr[human.Pointer] = roleId;
                return true;
            }

            if (human.characterData != null
                && NemesisCatalog.TryParseNemesisId(human.characterData.characterName, out var parsedId)
                && Packs.ContainsKey(parsedId))
            {
                roleId = parsedId;
                RoleByHostPtr[human.Pointer] = roleId;
                return true;
            }

            if (RoleByHostPtr.TryGetValue(human.Pointer, out var cached)
                && !string.IsNullOrEmpty(cached)
                && Packs.ContainsKey(cached))
            {
                if (PeekClothRole() == cached || human.GetComponent<NemesisHumanUnit>() != null)
                {
                    roleId = cached;
                    return true;
                }
                RoleByHostPtr.Remove(human.Pointer);
            }

            return false;
        }

        internal static void PushClothRole(string roleId)
        {
            if (string.IsNullOrEmpty(roleId)) return;
            if (_clothRoleStack == null) _clothRoleStack = new Stack<string>(4);
            _clothRoleStack.Push(roleId);
        }

        internal static void PopClothRole()
        {
            if (_clothRoleStack != null && _clothRoleStack.Count > 0)
            {
                _clothRoleStack.Pop();
            }
        }

        internal static string PeekClothRole()
        {
            return (_clothRoleStack != null && _clothRoleStack.Count > 0) ? _clothRoleStack.Peek() : null;
        }

        internal static bool TryGetActiveClothingSprites(out Il2CppReferenceArray<Sprite> sprites)
        {
            sprites = null;
            string roleId = PeekClothRole();
            if (string.IsNullOrEmpty(roleId)) return false;
            if (!Packs.TryGetValue(roleId, out var pack) || pack.ClothingSprites == null) return false;
            sprites = pack.ClothingSprites;
            return true;
        }

        internal static void ApplyAllVisualOverrides(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (!Packs.TryGetValue(roleId, out var pack)) return;

            RegisterHostRole(human, roleId);

            PushClothRole(roleId);
            try
            {
                try { human.RefreshAllEquippedItemVisuals(); } catch { }
                try
                {
                    human.refreshTorseEquipmentsFlag = true;
                    human.refreshLegEquipmentsFlag = true;
                    human.RefreshTorseEquipmentsExecute();
                    human.RefreshLegEquipmentsExecute();
                    human.RefreshOtherEquipments();
                }
                catch { }
            }
            finally
            {
                PopClothRole();
            }

            ApplyHeadgearOverride(human, pack);
            ApplyFaceMaskOverride(human, pack);
            ApplyBackpackOverride(human, pack);
            ApplyCloakOverride(human, pack);
        }

        internal static void ApplyHeadgearOverride(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (Packs.TryGetValue(roleId, out var pack)) ApplyHeadgearOverride(human, pack);
        }

        internal static void ApplyFaceMaskOverride(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (Packs.TryGetValue(roleId, out var pack)) ApplyFaceMaskOverride(human, pack);
        }

        internal static void ApplyBackpackOverride(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (Packs.TryGetValue(roleId, out var pack)) ApplyBackpackOverride(human, pack);
        }

        internal static void ApplyCloakOverride(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (Packs.TryGetValue(roleId, out var pack)) ApplyCloakOverride(human, pack);
        }

        // Zero-alloc steady-state guard called in NemesisHumanUnit.LateUpdate
        internal static void EnforcePersistentAccessories(HumanCharacterController human, string roleId)
        {
            if (human == null || string.IsNullOrEmpty(roleId)) return;
            if (!Packs.TryGetValue(roleId, out var pack)) return;

            bool facingBack = IsFacingBack(human);

            if (human.headDecorationObject != null && pack.HatFront != null && pack.HatBack != null)
            {
                var hatComp = human.headDecorationObject.GetComponent<CharacterSpecialAttachment_Hat>();
                if (hatComp == null) hatComp = human.headDecorationObject.GetComponentInChildren<CharacterSpecialAttachment_Hat>(true);
                if (hatComp != null)
                {
                    NormalizeHatScale(hatComp.transform);

                    bool needsHatAssign = hatComp.hatSprites == null || hatComp.hatSprites.Length < 2
                        || hatComp.hatSprites[0] != pack.HatFront || hatComp.hatSprites[1] != pack.HatBack;
                    bool needsPaintAssign = hatComp.paintedHatSprites == null || hatComp.paintedHatSprites.Length < 2
                        || hatComp.paintedHatSprites[0] != pack.HatFront || hatComp.paintedHatSprites[1] != pack.HatBack;

                    if (needsHatAssign || needsPaintAssign)
                    {
                        ApplyHatToAttachment(hatComp, pack);
                    }
                }
            }

            if (pack.MaskFront != null && pack.MaskBack != null)
            {
                if (human.faceMaskSprite != pack.MaskFront) human.faceMaskSprite = pack.MaskFront;
                if (human.faceMaskBackSprite != pack.MaskBack) human.faceMaskBackSprite = pack.MaskBack;
                if (human.faceMaskSR != null)
                {
                    var curMask = human.faceMaskSR.sprite;
                    if (curMask != pack.MaskFront && curMask != pack.MaskBack)
                    {
                        human.faceMaskSR.sprite = facingBack ? pack.MaskBack : pack.MaskFront;
                    }
                }
            }

            if (pack.BagFront != null && pack.BagBack != null)
            {
                if (human.backpackSprite_front != pack.BagFront) human.backpackSprite_front = pack.BagFront;
                if (human.backpackSprite_back != pack.BagBack) human.backpackSprite_back = pack.BagBack;
                if (human.backPackSR != null)
                {
                    var curBag = human.backPackSR.sprite;
                    if (curBag != pack.BagFront && curBag != pack.BagBack)
                    {
                        human.backPackSR.sprite = facingBack ? pack.BagBack : pack.BagFront;
                    }
                }
            }

            if (pack.HasCloak && pack.CloakTexture != null && human.proceduralCloak != null)
            {
                if (human.proceduralCloak.CurrentTexture != pack.CloakTexture)
                {
                    human.proceduralCloak.SetTexture(pack.CloakTexture);
                }
            }
        }

        private static bool IsFacingBack(HumanCharacterController human)
        {
            return (human.torseSR != null && human.torseSR.sprite == human.torseBackSprite)
                || human.lookDirection.y > 0.05f;
        }

        private static void NormalizeHatScale(Transform tr)
        {
            var s = tr.localScale;
            if (Mathf.Abs(Mathf.Abs(s.x) - 1f) > 0.01f || Mathf.Abs(s.y - 1f) > 0.01f)
            {
                tr.localScale = new Vector3(s.x < 0f ? -1f : 1f, 1f, 1f);
            }
        }

        private static void ApplyHeadgearOverride(HumanCharacterController human, HumanVisualPack pack)
        {
            if (_applyingHat || human.headDecorationObject == null || pack.HatFront == null || pack.HatBack == null) return;
            var hatComp = human.headDecorationObject.GetComponent<CharacterSpecialAttachment_Hat>();
            if (hatComp == null) hatComp = human.headDecorationObject.GetComponentInChildren<CharacterSpecialAttachment_Hat>(true);
            if (hatComp == null) return;

            _applyingHat = true;
            try
            {
                ApplyHatToAttachment(hatComp, pack);
            }
            finally
            {
                _applyingHat = false;
            }
        }

        private static void ApplyHatToAttachment(CharacterSpecialAttachment_Hat hatComp, HumanVisualPack pack)
        {
            NormalizeHatScale(hatComp.transform);

            var baseArr = new Il2CppReferenceArray<Sprite>(2);
            baseArr[0] = pack.HatFront;
            baseArr[1] = pack.HatBack;
            hatComp.hatSprites = baseArr;

            var paintArr = new Il2CppReferenceArray<Sprite>(2);
            paintArr[0] = pack.HatFront;
            paintArr[1] = pack.HatBack;
            hatComp.paintedHatSprites = paintArr;

            try { hatComp.UpdateAttachment(); } catch { }
        }

        private static void ApplyFaceMaskOverride(HumanCharacterController human, HumanVisualPack pack)
        {
            if (pack.MaskFront == null || pack.MaskBack == null) return;
            human.faceMaskSprite = pack.MaskFront;
            human.faceMaskBackSprite = pack.MaskBack;
            if (human.faceMaskSR != null)
            {
                human.faceMaskSR.sprite = IsFacingBack(human) ? pack.MaskBack : pack.MaskFront;
            }
        }

        private static void ApplyBackpackOverride(HumanCharacterController human, HumanVisualPack pack)
        {
            if (pack.BagFront == null || pack.BagBack == null) return;
            human.backpackSprite_front = pack.BagFront;
            human.backpackSprite_back = pack.BagBack;
            if (human.backPackSR != null)
            {
                human.backPackSR.sprite = IsFacingBack(human) ? pack.BagBack : pack.BagFront;
            }
        }

        private static void ApplyCloakOverride(HumanCharacterController human, HumanVisualPack pack)
        {
            if (human.proceduralCloak == null) return;
            if (pack.HasCloak && pack.CloakTexture != null)
            {
                human.proceduralCloak.SetTexture(pack.CloakTexture);
                human.proceduralCloak.SetTint(Color.white);
            }
        }

        private static Texture2D GetOrLoadTexture(string humansDir, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (TextureCache.TryGetValue(fileName, out var cached) && cached != null) return cached;

            string fullPath = Path.Combine(humansDir, fileName);
            if (!File.Exists(fullPath))
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 缺少人类配件贴图: " + fullPath);
                return null;
            }

            var tex = NemesisAssets.LoadCrispTexture(fullPath);
            if (tex != null)
            {
                tex.name = Path.GetFileNameWithoutExtension(fileName);
                TextureCache[fileName] = tex;
            }
            return tex;
        }

        private static Il2CppReferenceArray<Sprite> GetOrBuildClothingSprites(string humansDir, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (ClothingCache.TryGetValue(fileName, out var cached) && cached != null) return cached;

            var tex = GetOrLoadTexture(humansDir, fileName);
            if (tex == null) return null;

            var arr = new Il2CppReferenceArray<Sprite>(VanillaClothingSlices.Length);
            var pivot = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < VanillaClothingSlices.Length; i++)
            {
                var spec = VanillaClothingSlices[i];
                var rect = new Rect(spec.X, spec.Y, spec.W, spec.H);
                var sp = Sprite.Create(tex, rect, pivot, 32f, 0u, SpriteMeshType.FullRect);
                sp.name = spec.Name; // Exact native slice name WITHOUT prefix
                NemesisAssets.PinObject(sp);
                arr[i] = sp;
            }

            ClothingCache[fileName] = arr;
            return arr;
        }

        private static Tuple<Sprite, Sprite> GetOrBuildHatSprites(string humansDir, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (HatCache.TryGetValue(fileName, out var cached)) return cached;

            var tex = GetOrLoadTexture(humansDir, fileName);
            if (tex == null) return null;

            string baseName = Path.GetFileNameWithoutExtension(fileName);
            var front = Sprite.Create(tex, new Rect(0f, 0f, 32f, 32f), new Vector2(0.461f, 0.329f), 32f, 0u, SpriteMeshType.FullRect);
            front.name = baseName + "_0";
            var back = Sprite.Create(tex, new Rect(32f, 0f, 32f, 32f), new Vector2(0.483f, 0.313f), 32f, 0u, SpriteMeshType.FullRect);
            back.name = baseName + "_1";
            NemesisAssets.PinObject(front);
            NemesisAssets.PinObject(back);

            var pair = new Tuple<Sprite, Sprite>(front, back);
            HatCache[fileName] = pair;
            return pair;
        }

        private static Tuple<Sprite, Sprite> GetOrBuildMaskSprites(string humansDir, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (MaskCache.TryGetValue(fileName, out var cached)) return cached;

            var tex = GetOrLoadTexture(humansDir, fileName);
            if (tex == null) return null;

            string baseName = Path.GetFileNameWithoutExtension(fileName);
            var center = new Vector2(0.5f, 0.5f);
            var front = Sprite.Create(tex, new Rect(0f, 0f, 16f, 16f), center, 32f, 0u, SpriteMeshType.FullRect);
            front.name = baseName + "_0";
            var back = Sprite.Create(tex, new Rect(16f, 0f, 16f, 16f), center, 32f, 0u, SpriteMeshType.FullRect);
            back.name = baseName + "_1";
            NemesisAssets.PinObject(front);
            NemesisAssets.PinObject(back);

            var pair = new Tuple<Sprite, Sprite>(front, back);
            MaskCache[fileName] = pair;
            return pair;
        }

        private static Tuple<Sprite, Sprite> GetOrBuildBagSprites(string humansDir, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (BagCache.TryGetValue(fileName, out var cached)) return cached;

            var tex = GetOrLoadTexture(humansDir, fileName);
            if (tex == null) return null;

            string baseName = Path.GetFileNameWithoutExtension(fileName);
            var center = new Vector2(0.5f, 0.5f);
            var front = Sprite.Create(tex, new Rect(0f, 0f, 64f, 64f), center, 56f, 0u, SpriteMeshType.FullRect);
            front.name = baseName + "_0";
            var back = Sprite.Create(tex, new Rect(64f, 0f, 64f, 64f), center, 56f, 0u, SpriteMeshType.FullRect);
            back.name = baseName + "_1";
            NemesisAssets.PinObject(front);
            NemesisAssets.PinObject(back);

            var pair = new Tuple<Sprite, Sprite>(front, back);
            BagCache[fileName] = pair;
            return pair;
        }

        private static Dictionary<string, Dictionary<string, string>> ParseManifestRoles(string json)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return result;

            int rolesKeyIdx = json.IndexOf("\"roles\"", StringComparison.Ordinal);
            if (rolesKeyIdx < 0) return result;
            int idx = json.IndexOf('{', rolesKeyIdx);
            if (idx < 0) return result;
            idx++; // skip outer '{' of roles

            while (idx < json.Length)
            {
                SkipJsonWhitespace(json, ref idx);
                if (idx >= json.Length || json[idx] == '}') break;
                if (json[idx] == ',')
                {
                    idx++;
                    continue;
                }

                string roleId = ReadJsonString(json, ref idx);
                SkipJsonWhitespace(json, ref idx);
                if (idx < json.Length && json[idx] == ':') idx++;
                SkipJsonWhitespace(json, ref idx);

                if (idx < json.Length && json[idx] == '{')
                {
                    idx++; // skip '{' of role entry
                    var props = new Dictionary<string, string>(StringComparer.Ordinal);
                    while (idx < json.Length)
                    {
                        SkipJsonWhitespace(json, ref idx);
                        if (idx >= json.Length || json[idx] == '}')
                        {
                            if (idx < json.Length) idx++;
                            break;
                        }
                        if (json[idx] == ',')
                        {
                            idx++;
                            continue;
                        }

                        string key = ReadJsonString(json, ref idx);
                        SkipJsonWhitespace(json, ref idx);
                        if (idx < json.Length && json[idx] == ':') idx++;
                        SkipJsonWhitespace(json, ref idx);

                        string val = ReadJsonStringOrNull(json, ref idx);
                        if (!string.IsNullOrEmpty(key)) props[key] = val;
                    }
                    if (!string.IsNullOrEmpty(roleId)) result[roleId] = props;
                }
            }

            return result;
        }

        private static void SkipJsonWhitespace(string json, ref int idx)
        {
            while (idx < json.Length && char.IsWhiteSpace(json[idx])) idx++;
        }

        private static string ReadJsonStringOrNull(string json, ref int idx)
        {
            if (idx < json.Length && json[idx] == '"') return ReadJsonString(json, ref idx);
            if (idx + 4 <= json.Length && string.Compare(json, idx, "null", 0, 4, StringComparison.Ordinal) == 0)
            {
                idx += 4;
                return null;
            }
            while (idx < json.Length && json[idx] != ',' && json[idx] != '}') idx++;
            return null;
        }

        private static string ReadJsonString(string json, ref int idx)
        {
            if (idx >= json.Length || json[idx] != '"') return null;
            idx++;
            var sb = new StringBuilder();
            while (idx < json.Length)
            {
                char c = json[idx++];
                if (c == '\\' && idx < json.Length)
                {
                    char esc = json[idx++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        default: sb.Append(esc); break;
                    }
                }
                else if (c == '"')
                {
                    break;
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
