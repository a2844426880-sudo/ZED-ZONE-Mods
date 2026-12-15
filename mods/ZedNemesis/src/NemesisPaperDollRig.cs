using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedNemesis
{
    internal enum NemesisRigSubPose
    {
        Normal = 0,
        DogSit = 1,
        DogProne = 2,
        DogPounce = 3,
        DogBark = 4,
    }

    internal sealed class NemesisPaperDollRig
    {
        private const float Ppu = NemesisCatalog.StagePpu; // 64f
        private const int PoolSize = 22;

        private readonly string _enemyId;
        private readonly EnemyAtlasBundle _bundle;
        private readonly float _baseVisualScale;
        private readonly float _weaponScale;
        private readonly Transform _root;
        private readonly Transform _poseRoot;
        private readonly SpriteRenderer _shadowSr;
        private readonly GameObject[] _slotGos = new GameObject[PoolSize];
        private readonly SpriteRenderer[] _slotSrs = new SpriteRenderer[PoolSize];
        private readonly Transform[] _slotTfs = new Transform[PoolSize];

        private int _usedSlots;
        private bool _flipLeft;
        private float _bobPx;
        private int _baseSortingOrder = 20;
        private int _sortingLayerId;
        private int _renderLayer;
        private Color _currentTint = Color.white;

        // World-space dynamic FX anchors updated each pose
        public Vector2 AnchorMouthWorld { get; private set; }
        public Vector2 AnchorMuzzleWorld { get; private set; }
        public Vector2 AnchorLaserWorld { get; private set; }
        public Vector2 AnchorHammerWorld { get; private set; }
        public Vector2 AnchorDroneWorld { get; private set; }
        public readonly Vector2[] AnchorCoilsWorld = new Vector2[3];

        public NemesisPaperDollRig(string enemyId, float baseVisualScale = 1.08f, float weaponScale = 1.0f, Material spriteMaterial = null)
        {
            _enemyId = enemyId;
            if (baseVisualScale <= 0.01f && NemesisCatalog.ById.TryGetValue(enemyId, out var def))
            {
                baseVisualScale = def.VisualScale;
                weaponScale = def.WeaponScale;
            }
            _baseVisualScale = baseVisualScale > 0.01f ? baseVisualScale : 1.08f;
            _weaponScale = weaponScale > 0.01f ? weaponScale : 1.0f;
            NemesisAssets.Bundles.TryGetValue(enemyId, out _bundle);

            var rootGo = new GameObject("NemesisVisualRoot_" + enemyId);
            rootGo.hideFlags = HideFlags.HideAndDontSave;
            _root = rootGo.transform;
            _root.position = Vector3.zero;
            _root.rotation = Quaternion.identity;
            _root.localScale = Vector3.one;

            var shGo = new GameObject("NemesisGroundShadow");
            shGo.hideFlags = HideFlags.HideAndDontSave;
            shGo.transform.SetParent(_root, false);
            _shadowSr = shGo.AddComponent<SpriteRenderer>();
            _shadowSr.sprite = NemesisAssets.SoftShadowSprite;
            if (spriteMaterial != null) _shadowSr.sharedMaterial = spriteMaterial;

            var poseGo = new GameObject("NemesisPoseRoot");
            poseGo.hideFlags = HideFlags.HideAndDontSave;
            _poseRoot = poseGo.transform;
            _poseRoot.SetParent(_root, false);
            _poseRoot.localPosition = Vector3.zero;
            _poseRoot.localRotation = Quaternion.identity;
            _poseRoot.localScale = Vector3.one;

            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Part_" + i);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.SetActive(false);
                var tf = go.transform;
                tf.SetParent(_poseRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
                _slotGos[i] = go;
                _slotSrs[i] = sr;
                _slotTfs[i] = tf;
            }
        }

        public void SyncWorldTransform(Vector3 groundWorldPos, Quaternion spriteWorldRot)
        {
            if (_root == null) return;
            _root.position = new Vector3(groundWorldPos.x, groundWorldPos.y - 0.05f, groundWorldPos.z);
            _root.rotation = spriteWorldRot;
            _root.localScale = Vector3.one;
        }

        public void SetVisible(bool visible)
        {
            if (_root != null && _root.gameObject.activeSelf != visible)
            {
                _root.gameObject.SetActive(visible);
            }
        }

        public void DestroyRig()
        {
            if (_root != null && _root.gameObject != null)
            {
                UnityEngine.Object.Destroy(_root.gameObject);
            }
        }

        public void SyncSortingAndLayer(int renderLayer, int sortingLayerId, int baseOrder, Color tint, bool isCorpse = false)
        {
            _renderLayer = renderLayer;
            _sortingLayerId = sortingLayerId;
            _baseSortingOrder = isCorpse ? baseOrder - 15 : baseOrder;
            _currentTint = tint;

            if (_root != null) _root.gameObject.layer = renderLayer;
            if (_poseRoot != null) _poseRoot.gameObject.layer = renderLayer;
            if (_shadowSr != null)
            {
                _shadowSr.gameObject.layer = renderLayer;
                _shadowSr.sortingLayerID = sortingLayerId;
                _shadowSr.sortingOrder = _baseSortingOrder - 2;
                _shadowSr.enabled = !isCorpse;
            }
        }

        private float GetEffectiveScale()
        {
            float g = 1.0f;
            try
            {
                if (ZedNemesisPlugin.CfgGlobalVisualScale != null)
                {
                    g = ZedNemesisPlugin.CfgGlobalVisualScale.Value;
                }
            }
            catch { }
            return _baseVisualScale * Mathf.Clamp(g, 0.5f, 2.5f);
        }

        public void RenderPose(
            float aimDeg,
            float walkPhase,
            bool specialFx,
            bool altState,
            float collapseProg = 0f,
            NemesisRigSubPose subPose = NemesisRigSubPose.Normal)
        {
            if (_bundle == null || _root == null || _poseRoot == null) return;

            for (int i = 0; i < _usedSlots; i++)
            {
                if (_slotGos[i] != null && _slotGos[i].activeSelf) _slotGos[i].SetActive(false);
            }
            _usedSlots = 0;

            float rad = aimDeg * Mathf.Deg2Rad;
            float ax = Mathf.Cos(rad);
            float ay = Mathf.Sin(rad);
            _flipLeft = ax < -0.02f;
            bool isBack = (_enemyId == "bio_volt_hound" || _enemyId == "iron_war_hound") ? false : (ay < -0.22f);

            float localAx = Mathf.Max(0.32f, Mathf.Abs(ax));
            float rawPitch = Mathf.Atan2(ay, localAx) * Mathf.Rad2Deg;
            float gunPitch;
            if (_enemyId == "iron_sniper") gunPitch = Mathf.Clamp(rawPitch, -24f, 26f);
            else if (_enemyId == "iron_emp_eng") gunPitch = Mathf.Clamp(rawPitch, -26f, 28f);
            else gunPitch = Mathf.Clamp(rawPitch, -32f, 36f);

            bool walking = Mathf.Abs(walkPhase) > 0.001f && collapseProg <= 0.01f;
            float wSin = Mathf.Sin(walkPhase * Mathf.PI * 2f);
            float wCos = Mathf.Cos(walkPhase * Mathf.PI * 2f);
            _bobPx = walking ? Mathf.Round(2.5f * Mathf.Abs(wCos)) : 0f;

            float effScale = GetEffectiveScale();
            _poseRoot.localScale = new Vector3((_flipLeft ? -1f : 1f) * effScale, effScale, 1f);
            if (collapseProg > 0.001f)
            {
                _poseRoot.localRotation = Quaternion.Euler(0f, 0f, -88f * collapseProg);
                _poseRoot.localPosition = new Vector3(0f, -0.14f * collapseProg * effScale, 0f);
            }
            else
            {
                _poseRoot.localRotation = Quaternion.identity;
                _poseRoot.localPosition = Vector3.zero;
            }

            UpdateShadowGeometry(altState, effScale);

            switch (_enemyId)
            {
                case "iron_sniper":
                    PoseIronSniper(isBack, walking, wSin, walkPhase, gunPitch, altState);
                    break;
                case "iron_emp_eng":
                    PoseIronEmpEng(isBack, walking, wSin, walkPhase, gunPitch, specialFx, altState);
                    break;
                case "raider_welder":
                    PoseRaiderWelder(isBack, walking, wSin, walkPhase, specialFx, altState);
                    break;
                case "bio_acid_spitter":
                    PoseAcidSpitter(isBack, walking, wSin, walkPhase, specialFx, altState);
                    break;
                case "bio_volt_hound":
                    PoseVoltHound(walking, wSin, walkPhase, specialFx, altState);
                    break;
                case "iron_war_hound":
                    PoseIronWarHound(walking, wSin, specialFx, subPose);
                    break;
                case "bio_iron_behemoth":
                    PoseIronBehemoth(isBack, walking, wSin, walkPhase, specialFx, altState);
                    break;
            }
        }

        private void UpdateShadowGeometry(bool altState, float scale)
        {
            if (_shadowSr == null) return;
            float sgn = _flipLeft ? -1f : 1f;
            float shCx = 0f, shRx = 20f, shCy = -2f, shRy = 5f, alpha = 0.72f;

            switch (_enemyId)
            {
                case "iron_sniper":
                case "iron_emp_eng":
                    shCx = sgn * 3f; shRx = 20f; shCy = -2f; shRy = 5f;
                    break;
                case "raider_welder":
                    shCx = sgn * 3.5f; shRx = 23f; shCy = -2.5f; shRy = 5.5f;
                    break;
                case "bio_acid_spitter":
                    shCx = sgn * 6.5f; shRx = 26f; shCy = -3.5f; shRy = 4.5f;
                    break;
                case "bio_volt_hound":
                    if (altState)
                    {
                        shCx = -sgn * 8f; shRx = 38f; shCy = -4.5f; shRy = 3.5f; alpha = 0.56f;
                    }
                    else
                    {
                        shCx = 0f; shRx = 45f; shCy = -3.5f; shRy = 4.5f;
                    }
                    break;
                case "iron_war_hound":
                    shCx = 0f; shRx = 36f; shCy = -2.5f; shRy = 4.2f; alpha = 0.68f;
                    break;
                case "bio_iron_behemoth":
                    shCx = sgn * 4f; shRx = 55f; shCy = -5f; shRy = 9f;
                    break;
            }

            // SoftShadowSprite natural size is 64x32 at PPU=64 (half-width=32px=0.5u, half-height=16px=0.25u)
            _shadowSr.transform.localPosition = new Vector3((shCx * scale) / Ppu, (shCy * scale) / Ppu, 0f);
            _shadowSr.transform.localScale = new Vector3((shRx * scale) / 32f, (shRy * scale) / 16f, 1f);
            _shadowSr.color = new Color(1f, 1f, 1f, alpha);
        }

        // =====================================================================
        // Stage-1 v4 Kinematics Helpers (1:1 port of nemesis_renderer.py)
        // =====================================================================
        private static Vector2 Wpt(float dx, float dyUp, float bobPx) => new Vector2(dx, dyUp - bobPx); // Stage Y-down offset relative to feet! Wait:
        // Wait: in Stage coordinates, +dx = Right, +dy_up = Up! Keep stage coords in (dx, upFromBase)!
        private Vector2 StageWpt(float dx, float dyUp) => new Vector2(dx, dyUp + _bobPx);

        private Vector2 ChildPt(string partName, Vector2 worldSt, float lx, float lyTopDown, float rotDeg, bool partFlipX = false, float scale = 1f)
        {
            if (!_bundle.Parts.TryGetValue(partName, out var pr)) return worldSt;
            float pvx = partFlipX ? (pr.ScaledW - pr.PivotPxX) : pr.PivotPxX;
            float lxEff = partFlipX ? (pr.ScaledW - lx) : lx;
            float dx = (lxEff - pvx) * scale;
            float dyDown = (lyTopDown - pr.PivotPxY) * scale;
            float rad = rotDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float sx = dx * c - dyDown * s;
            float syDown = dx * s + dyDown * c;
            return new Vector2(worldSt.x + sx, worldSt.y - syDown);
        }

        private Vector2 StageToWorld2D(Vector2 st)
        {
            if (_poseRoot == null) return Vector2.zero;
            Vector3 w = _poseRoot.TransformPoint(new Vector3(st.x / Ppu, st.y / Ppu, 0f));
            return new Vector2(w.x, w.y);
        }

        private void PutPin(string partName, Vector2 st, float rotDeg = 0f, float scale = 1f, bool partFlipX = false)
        {
            if (_usedSlots >= PoolSize || !_bundle.Parts.TryGetValue(partName, out var pr)) return;
            int idx = _usedSlots++;
            var go = _slotGos[idx];
            var sr = _slotSrs[idx];
            var tf = _slotTfs[idx];

            sr.sprite = pr.Sprite;
            sr.flipX = false;
            sr.flipY = false;
            sr.color = _currentTint;
            sr.sortingLayerID = _sortingLayerId;
            sr.sortingOrder = _baseSortingOrder + idx * 2;

            tf.localPosition = new Vector3(st.x / Ppu, st.y / Ppu, 0f);
            tf.localRotation = Quaternion.Euler(0f, 0f, -rotDeg);
            tf.localScale = new Vector3(partFlipX ? -scale : scale, scale, 1f);
            go.layer = _renderLayer;
            if (!go.activeSelf) go.SetActive(true);
        }

        private static float AimLimbDeg(Vector2 shoulderSt, Vector2 targetSt)
        {
            // Stage +dy is UP, so downward screen vector (0, +1) corresponds to (0, -1) in Stage(dx, dyUp)!
            float vx = targetSt.x - shoulderSt.x;
            float vyScreenDown = -(targetSt.y - shoulderSt.y);
            if (Mathf.Abs(vx) < 1e-4f && Mathf.Abs(vyScreenDown) < 1e-4f) return 0f;
            return Mathf.Atan2(-vx, vyScreenDown) * Mathf.Rad2Deg;
        }

        private static void SolveTwoBoneIK(Vector2 shSt, Vector2 tgtSt, float l1, float l2, bool preferDown, out float uDeg, out float fDeg)
        {
            // Convert Stage(+Y up) to Screen(+Y down) for identical math with Stage 1
            float dx = tgtSt.x - shSt.x;
            float dy = -(tgtSt.y - shSt.y);
            float rawD = Mathf.Sqrt(dx * dx + dy * dy);
            float ux = rawD < 1e-4f ? 1f : dx / rawD;
            float uy = rawD < 1e-4f ? 0f : dy / rawD;

            float minD = Mathf.Abs(l1 - l2) + 0.5f;
            float maxD = Mathf.Max(minD + 0.5f, l1 + l2 - 0.5f);
            float d = Mathf.Clamp(rawD, minD, maxD);
            Vector2 tEffScreen = new Vector2(shSt.x + ux * d, -shSt.y + uy * d);

            float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
            float n1x = -uy, n1y = ux;
            float n2x = uy, n2y = -ux;
            float nx, ny;
            if (preferDown)
            {
                if (Mathf.Abs(n1y - n2y) > 1e-4f) { bool f1 = n1y > n2y; nx = f1 ? n1x : n2x; ny = f1 ? n1y : n2y; }
                else { bool f1 = n1x < n2x; nx = f1 ? n1x : n2x; ny = f1 ? n1y : n2y; }
            }
            else
            {
                bool f1 = n1y < n2y; nx = f1 ? n1x : n2x; ny = f1 ? n1y : n2y;
            }

            Vector2 elSt = new Vector2(shSt.x + ux * a + nx * h, -( -shSt.y + uy * a + ny * h ));
            Vector2 tEffSt = new Vector2(tEffScreen.x, -tEffScreen.y);
            uDeg = AimLimbDeg(shSt, elSt);
            fDeg = AimLimbDeg(elSt, tEffSt);
        }

        private void PutIkArm(string uName, string fName, Vector2 shSt, Vector2 tgtSt, bool drawUpper, bool drawFore, bool preferDown = true)
        {
            if (!_bundle.Parts.TryGetValue(uName, out var uPr) || !_bundle.Parts.TryGetValue(fName, out var fPr)) return;
            float l1 = Mathf.Max(4f, uPr.ScaledH * 0.78f - uPr.PivotPxY);
            float l2 = Mathf.Max(4f, fPr.ScaledH * 0.82f - fPr.PivotPxY);
            SolveTwoBoneIK(shSt, tgtSt, l1, l2, preferDown, out float uDeg, out float fDeg);
            Vector2 elSt = ChildPt(uName, shSt, uPr.ScaledW * 0.50f, uPr.ScaledH * 0.78f, uDeg);
            if (drawUpper) PutPin(uName, shSt, uDeg);
            if (drawFore) PutPin(fName, elSt, fDeg);
        }

        private static void LegAngles(float phi, bool isFar, bool walking, out float thD, out float shD, out float ftD)
        {
            if (!walking)
            {
                thD = isFar ? 5f : -4f;
                shD = isFar ? 10f : 5f;
                ftD = 0f;
                return;
            }
            float s = Mathf.Sin(2f * Mathf.PI * phi);
            thD = -23f * s;
            float flex = 6f + 28f * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * phi - 0.65f));
            shD = thD + flex;
            ftD = thD * 0.35f + (flex - 12f) * 0.25f;
        }

        private void PutJointedLeg(string thName, string shName, string ftName, float hipDx, float hipDyUp, float thDeg, float shDeg, float ftDeg, float kneeU = 0.50f, float kneeV = 0.74f, float ankleU = 0.50f, float ankleV = 0.76f, bool flipX = false)
        {
            if (!_bundle.Parts.TryGetValue(thName, out var tPr) || !_bundle.Parts.TryGetValue(shName, out var sPr)) return;
            Vector2 hipSt = StageWpt(hipDx, hipDyUp);
            PutPin(thName, hipSt, thDeg, 1f, flipX);
            Vector2 kneeSt = ChildPt(thName, hipSt, tPr.ScaledW * kneeU, tPr.ScaledH * kneeV, thDeg, flipX);
            PutPin(shName, kneeSt, shDeg, 1f, flipX);
            Vector2 ankleSt = ChildPt(shName, kneeSt, sPr.ScaledW * ankleU, sPr.ScaledH * ankleV, shDeg, flipX);
            PutPin(ftName, ankleSt, ftDeg, 1f, flipX);
        }

        // =====================================================================
        // Per-Enemy Stage 1 v5 Assembly
        // =====================================================================
        private void PoseIronSniper(bool isBack, bool walking, float wSin, float walkPhase, float gunPitch, bool altState)
        {
            float crouch = altState ? -8f : 0f;
            float ws = _weaponScale;
            string hd = isBack ? "head_b" : "head_f";
            string hm = isBack ? "helmet_b" : "helmet_f";
            string tr = isBack ? "torso_b" : "torso_f";

            Vector2 wMount = StageWpt(isBack ? 6f : 2f, 69f + crouch);
            Vector2 shR = StageWpt(-6f, 77f + crouch);
            Vector2 shL = StageWpt(7f, 76f + crouch);

            Vector2 gripSt = ChildPt("weapon", wMount, 39f, 32f, gunPitch, false, ws);
            Vector2 foreSt = ChildPt("weapon", wMount, 54f, 29f, gunPitch, false, ws);
            AnchorMuzzleWorld = StageToWorld2D(ChildPt("weapon", wMount, 115.5f, 20f, gunPitch, false, ws));
            AnchorLaserWorld = StageToWorld2D(ChildPt("weapon", wMount, 72f, 9f, gunPitch, false, ws));

            if (isBack)
            {
                PutPin("weapon", wMount, gunPitch, ws);
                PutIkArm("uarm2", "farm2", shL, foreSt, true, true);
                PutIkArm("uarm1", "farm1", shR, gripSt, true, true);
            }
            else
            {
                PutPin("backpack", StageWpt(-10f, 72f + crouch));
            }

            if (altState)
            {
                PutJointedLeg("thigh2", "shin2", "foot", 4f, 48f + crouch, -38f, 48f, 12f);
                PutJointedLeg("thigh1", "shin1", "foot", -4f, 47f + crouch, -50f, 8f, 0f);
            }
            else
            {
                LegAngles((walkPhase + 0.5f) % 1f, true, walking, out float tf, out float sf, out float ff);
                LegAngles(walkPhase, false, walking, out float tn, out float sn, out float fn);
                PutJointedLeg("thigh2", "shin2", "foot", 4f, 48f, tf, sf, ff);
                PutJointedLeg("thigh1", "shin1", "foot", -4f, 47f, tn, sn, fn);
            }

            if (!isBack) PutIkArm("uarm2", "farm2", shL, foreSt, true, false);
            PutPin(tr, StageWpt(0f, 48f + crouch));
            PutPin(hd, StageWpt(1f, 89f + crouch));
            PutPin(hm, StageWpt(1f, 100f + crouch));

            if (isBack)
            {
                PutPin("backpack", StageWpt(-2f, 72f + crouch));
            }
            else
            {
                PutIkArm("uarm2", "farm2", shL, foreSt, false, true);
                PutPin("weapon", wMount, gunPitch, ws);
                PutIkArm("uarm1", "farm1", shR, gripSt, true, true);
            }
        }

        private void PoseIronEmpEng(bool isBack, bool walking, float wSin, float walkPhase, float gunPitch, bool specialFx, bool altState)
        {
            float ws = _weaponScale;
            string hd = isBack ? "head_b" : "head_f";
            string hm = isBack ? "helmet_b" : "helmet_f";
            string tr = isBack ? "torso_b" : "torso_f";
            string hiveKey = (specialFx || altState) ? "hive_open" : "hive_closed";

            Vector2 wMount = StageWpt(isBack ? 5f : 2f, 68f);
            Vector2 shR = StageWpt(-6f, 77f);
            Vector2 shL = StageWpt(7f, 76f);

            Vector2 gripSt = ChildPt("weapon", wMount, 28.5f, 27.5f, gunPitch, false, ws);
            Vector2 foreSt = ChildPt("weapon", wMount, 45.5f, 26.5f, gunPitch, false, ws);
            AnchorMuzzleWorld = StageToWorld2D(ChildPt("weapon", wMount, 58f, 18f, gunPitch, false, ws));

            if (isBack)
            {
                PutPin("weapon", wMount, gunPitch, ws);
                PutIkArm("uarm2", "farm2", shL, foreSt, true, true);
                PutIkArm("uarm1", "farm1", shR, gripSt, true, true);
            }
            else
            {
                PutPin(hiveKey, StageWpt(-10f, 67f));
            }

            LegAngles((walkPhase + 0.5f) % 1f, true, walking, out float tf, out float sf, out float ff);
            LegAngles(walkPhase, false, walking, out float tn, out float sn, out float fn);
            PutJointedLeg("thigh2", "shin2", "foot", 4f, 48f, tf, sf, ff);
            PutJointedLeg("thigh1", "shin1", "foot", -4f, 47f, tn, sn, fn);

            if (!isBack) PutIkArm("uarm2", "farm2", shL, foreSt, true, false);
            PutPin(tr, StageWpt(0f, 48f));
            PutPin(hd, StageWpt(1f, 89f));
            PutPin(hm, StageWpt(1f, 100f));

            if (isBack)
            {
                PutPin(hiveKey, StageWpt(-1f, 67f));
            }
            else
            {
                PutIkArm("uarm2", "farm2", shL, foreSt, false, true);
                PutPin("weapon", wMount, gunPitch, ws);
                PutIkArm("uarm1", "farm1", shR, gripSt, true, true);
            }

            AnchorDroneWorld = StageToWorld2D(StageWpt(36f, 122f));
        }

        private void PoseRaiderWelder(bool isBack, bool walking, float wSin, float walkPhase, bool specialFx, bool altState)
        {
            float ws = _weaponScale;
            string hm = isBack ? "helmet_b" : "helmet_f";
            string tr = isBack ? "torso_b" : "torso_f";
            bool enraged = altState || specialFx;

            LegAngles((walkPhase + 0.5f) % 1f, true, walking, out float tf, out float sf, out float ff);
            LegAngles(walkPhase, false, walking, out float tn, out float sn, out float fn);
            PutJointedLeg("thigh2", "shin2", "foot", 5f, 49f, tf, sf, ff);
            PutJointedLeg("thigh1", "shin1", "foot", -5f, 48f, tn, sn, fn);

            if (!_bundle.Parts.TryGetValue("uarm1", out var uPr) || !_bundle.Parts.TryGetValue("farm1", out var fPr)) return;
            Vector2 pelvisSt = StageWpt(0f, 50f);

            if (isBack)
            {
                Vector2 shW = StageWpt(-10f, 69f);
                Vector2 shLeftB = StageWpt(-9f, 79f);
                PutPin("shield_taxi_b", shW, 4f, 1.08f);
                PutIkArm("uarm2", "farm2", shLeftB, new Vector2(shW.x + 2f, shW.y - 2f), true, true, true);

                PutPin(tr, pelvisSt);
                PutPin(hm, StageWpt(1f, 102f));

                Vector2 shRightB = StageWpt(10f, 79f);
                float u1 = enraged ? -130f : (-26f - 14f * wSin);
                float f1 = enraged ? -148f : (-8f - 14f * wSin);
                float hr = enraged ? -72f : (f1 - 12f);

                Vector2 elR = ChildPt("uarm1", shRightB, uPr.ScaledW * 0.50f, uPr.ScaledH * 0.78f, u1);
                Vector2 fiR = ChildPt("farm1", elR, fPr.ScaledW * 0.54f, fPr.ScaledH * 0.82f, f1);
                PutPin("uarm1", shRightB, u1);
                PutPin("farm1", elR, f1);
                PutPin("hammer_thermite", fiR, hr, ws, false);
                PutPin("pauldron_stims", StageWpt(13f, 80f), 0f, 1f, true);
                AnchorHammerWorld = StageToWorld2D(ChildPt("hammer_thermite", fiR, 46f, 5f, hr, false, ws));
            }
            else
            {
                Vector2 shFar = StageWpt(8f, 80f);
                Vector2 shNear = StageWpt(-10f, 79f);
                Vector2 shieldW = StageWpt(20f, 67f);
                Vector2 shieldGrip = new Vector2(shieldW.x - 2f, shieldW.y - 2f);

                PutIkArm("uarm2", "farm2", shFar, shieldGrip, true, false, true);
                PutPin(tr, pelvisSt);
                PutIkArm("uarm2", "farm2", shFar, shieldGrip, false, true, true);
                PutPin("shield_taxi", shieldW, -3f + (walking ? 3f * wSin : 0f), 1.08f);
                PutPin(hm, StageWpt(1f, 102f));

                float u1 = enraged ? -130f : (26f + 14f * wSin);
                float f1 = enraged ? -150f : (6f + 14f * wSin);
                bool hFlip = !enraged;
                float hr = enraged ? -72f : (f1 + 14f);

                Vector2 elN = ChildPt("uarm1", shNear, uPr.ScaledW * 0.50f, uPr.ScaledH * 0.78f, u1);
                Vector2 fiN = ChildPt("farm1", elN, fPr.ScaledW * 0.54f, fPr.ScaledH * 0.82f, f1);
                PutPin("uarm1", shNear, u1);
                PutPin("farm1", elN, f1);
                PutPin("hammer_thermite", fiN, hr, ws, hFlip);
                PutPin("pauldron_stims", StageWpt(-13f, 80f), 0f, 1f, false);
                AnchorHammerWorld = StageToWorld2D(ChildPt("hammer_thermite", fiN, 46f, 5f, hr, hFlip, ws));
            }
        }

        private void PoseAcidSpitter(bool isBack, bool walking, float wSin, float walkPhase, bool specialFx, bool altState)
        {
            string hd = isBack ? "head_b" : "head_f";
            string tr = isBack ? "torso_b" : "torso_f";
            string sacKey = altState ? "sacs_ruptured" : "sacs_intact";
            float sacScale = altState ? 1f : (1f + 0.05f * wSin);
            float headTilt = specialFx ? 10f : 0f;

            LegAngles((walkPhase + 0.5f) % 1f, true, walking, out float tf, out float sf, out float ff);
            LegAngles(walkPhase, false, walking, out float tn, out float sn, out float fn);

            if (!_bundle.Parts.TryGetValue("uarm_s", out var usPr) || !_bundle.Parts.TryGetValue("uarm_big", out var ubPr)) return;
            float usDeg = (specialFx ? -22f : -15f) + 16f * wSin;
            float fsDeg = usDeg - 38f;
            Vector2 hdSt;

            if (isBack)
            {
                string usK = _bundle.Parts.ContainsKey("uarm_s_b") ? "uarm_s_b" : "uarm_s";
                string fsK = _bundle.Parts.ContainsKey("farm_s_b") ? "farm_s_b" : "farm_s";
                string ubK = _bundle.Parts.ContainsKey("uarm_big_b") ? "uarm_big_b" : "uarm_big";
                string fbK = _bundle.Parts.ContainsKey("farm_big_b") ? "farm_big_b" : "farm_big";
                string thK = _bundle.Parts.ContainsKey("thigh_b") ? "thigh_b" : "thigh_m";
                string shK = _bundle.Parts.ContainsKey("shin_b") ? "shin_b" : "shin_m";
                string ftK = _bundle.Parts.ContainsKey("foot_b") ? "foot_b" : "foot_m";

                if (!_bundle.Parts.TryGetValue(usK, out var usBPr) || !_bundle.Parts.TryGetValue(ubK, out var ubBPr)) return;

                Vector2 shS = StageWpt(15f, 90f);
                float usBDeg = (specialFx ? -22f : -16f) + 14f * wSin;
                float fsBDeg = usBDeg + 10f;
                Vector2 elS = ChildPt(usK, shS, usBPr.ScaledW * 0.50f, usBPr.ScaledH * 0.78f, usBDeg, true);

                Vector2 shB = StageWpt(-17f, 90f);
                float ubDeg = 18f - 14f * wSin;
                float fbDeg = ubDeg - 12f;
                Vector2 elB = ChildPt(ubK, shB, ubBPr.ScaledW * 0.50f, ubBPr.ScaledH * 0.78f, ubDeg, false);

                PutPin(usK, shS, usBDeg, 1f, true);
                PutPin(fsK, elS, fsBDeg, 1f, true);
                PutPin(ubK, shB, ubDeg, 1f, false);
                PutPin(fbK, elB, fbDeg, 1f, false);

                hdSt = StageWpt(3f, 111f);
                PutPin(hd, hdSt, headTilt);
                PutJointedLeg(thK, shK, ftK, 8f, 46f, tf * 0.55f, tf * 0.55f + 4f, ff * 0.35f, 0.50f, 0.78f, 0.50f, 0.80f, false);
                PutJointedLeg(thK, shK, ftK, -8f, 45f, tn * 0.55f, tn * 0.55f + 4f, fn * 0.35f, 0.50f, 0.78f, 0.50f, 0.80f, true);
                PutPin(tr, StageWpt(0f, 54f));
                PutPin(sacKey, StageWpt(3f, 88f), 0f, sacScale);
            }
            else
            {
                Vector2 shS = StageWpt(15f, 91f);
                Vector2 elS = ChildPt("uarm_s", shS, usPr.ScaledW * 0.50f, usPr.ScaledH * 0.78f, usDeg);
                Vector2 shB = StageWpt(-10f, 87f);
                float ubDeg = 12f - 18f * wSin;
                float fbDeg = ubDeg - 34f;
                Vector2 elB = ChildPt("uarm_big", shB, ubPr.ScaledW * 0.50f, ubPr.ScaledH * 0.78f, ubDeg);

                PutPin(sacKey, StageWpt(-14f, 94f), 0f, sacScale);
                PutJointedLeg("thigh_m", "shin_m", "foot_m", 8f, 46f, tf * 0.75f, sf * 0.75f, ff * 0.75f, 0.52f, 0.78f, 0.50f, 0.78f);
                PutJointedLeg("thigh_m", "shin_m", "foot_m", -8f, 45f, tn * 0.75f, sn * 0.75f, fn * 0.75f, 0.52f, 0.78f, 0.50f, 0.78f);
                PutPin("uarm_s", shS, usDeg);
                PutPin("farm_s", elS, fsDeg);
                PutPin(tr, StageWpt(0f, 54f));
                hdSt = StageWpt(12f, 106f);
                PutPin(hd, hdSt, headTilt);
                PutPin("uarm_big", shB, ubDeg);
                PutPin("farm_big", elB, fbDeg);
            }

            AnchorMouthWorld = StageToWorld2D(ChildPt(hd, hdSt, 46f, 24f, headTilt));
        }

        private void PoseVoltHound(bool walking, float wSin, float walkPhase, bool specialFx, bool altState)
        {
            if (!_bundle.Parts.TryGetValue("b_thigh", out var btPr) || !_bundle.Parts.TryGetValue("f_uarm", out var fuPr)) return;
            const string bd = "body_f";
            const string sk = "skull_f";
            float bodyRot = altState ? -16f : (walking ? 3.5f * wSin : 0f);
            float pounceDy = altState ? 12f : 0f;

            Vector2 bodySt = StageWpt(-4f, 40f + pounceDy * 0.55f);
            Vector2 coilSt = ChildPt(bd, bodySt, 56f, 20f, bodyRot);
            Vector2 neckSt = ChildPt(bd, bodySt, 96f, 24f, bodyRot);
            Vector2 hipFar = ChildPt(bd, bodySt, 26f, 36f, bodyRot);
            Vector2 hipNear = ChildPt(bd, bodySt, 18f, 38f, bodyRot);
            Vector2 shFar = ChildPt(bd, bodySt, 86f, 38f, bodyRot);
            Vector2 shNear = ChildPt(bd, bodySt, 76f, 40f, bodyRot);

            float skullRot = bodyRot - (specialFx ? 6f : 0f);
            float jawRot = skullRot + ((altState || specialFx) ? 25f : 3f);

            float swHind = walking ? 24f * wSin : 0f;
            float swFront = walking ? -24f * wSin : 0f;

            void PutHind(Vector2 hSt, float sw)
            {
                float th = -18f + sw;
                Vector2 kn = ChildPt("b_thigh", hSt, btPr.ScaledW * 0.52f, btPr.ScaledH * 0.78f, th);
                PutPin("b_thigh", hSt, th);
                PutPin("b_shin", kn, th + 36f);
            }

            void PutFront(Vector2 sSt, float sw)
            {
                float ua = 14f + sw + (altState ? -28f : 0f);
                float fa = ua - (altState ? 34f : 28f);
                Vector2 el = ChildPt("f_uarm", sSt, fuPr.ScaledW * 0.50f, fuPr.ScaledH * 0.78f, ua);
                PutPin("f_uarm", sSt, ua);
                PutPin("f_farm", el, fa);
            }

            PutHind(hipFar, swHind);
            PutFront(shFar, swFront);

            PutPin(bd, bodySt, bodyRot);
            PutPin("volt_coils", coilSt, bodyRot);
            Vector2 jawSt = ChildPt(sk, neckSt, 24f, 23f, skullRot);
            PutPin("jaw_lower", jawSt, jawRot);
            PutPin(sk, neckSt, skullRot);

            AnchorCoilsWorld[0] = StageToWorld2D(ChildPt("volt_coils", coilSt, 16f, 8f, bodyRot));
            AnchorCoilsWorld[1] = StageToWorld2D(ChildPt("volt_coils", coilSt, 46f, 4f, bodyRot));
            AnchorCoilsWorld[2] = StageToWorld2D(ChildPt("volt_coils", coilSt, 76f, 8f, bodyRot));

            PutHind(hipNear, -swHind);
            PutFront(shNear, -swFront);
        }

        private void PoseIronWarHound(bool walking, float wSin, bool specialFx, NemesisRigSubPose subPose)
        {
            if (!_bundle.Parts.TryGetValue("b_thigh", out var btPr) || !_bundle.Parts.TryGetValue("f_uarm", out var fuPr)) return;
            const string bd = "body_f";
            const string hd = "head_f";
            const string jw = "jaw_lower";
            const string tl = "tail_f";

            float bodyRot;
            float baseUp;
            float tailRot;
            float headRot;
            float jawRot;
            float wag = Mathf.Sin(Time.time * 7.0f) * 7f;

            if (subPose == NemesisRigSubPose.DogSit && !walking)
            {
                bodyRot = -32f;
                baseUp = 43f;
                tailRot = -20f + wag * 0.6f;
                headRot = 4f;
                jawRot = 4f;
            }
            else if (subPose == NemesisRigSubPose.DogProne && !walking)
            {
                bodyRot = 2f;
                baseUp = 30f;
                tailRot = -14f + wag * 0.4f;
                headRot = -4f;
                jawRot = 2f;
            }
            else if (subPose == NemesisRigSubPose.DogPounce)
            {
                bodyRot = -14f;
                baseUp = 58f;
                tailRot = 10f;
                headRot = -8f;
                jawRot = 22f;
            }
            else if (subPose == NemesisRigSubPose.DogBark)
            {
                bodyRot = -4f;
                baseUp = 49f;
                tailRot = 16f + wag;
                headRot = -12f;
                jawRot = headRot + 18f + 6f * Mathf.Abs(Mathf.Sin(Time.time * 18f));
            }
            else
            {
                bodyRot = walking ? 3f * wSin : 0f;
                baseUp = 48f + (walking ? 2f * Mathf.Abs(wSin) : 0f);
                tailRot = (walking ? (8f + 14f * wSin) : (6f + wag));
                headRot = bodyRot * 0.6f;
                jawRot = headRot + (specialFx ? 16f : 2f);
            }

            Vector2 bodySt = StageWpt(-2f, baseUp);
            Vector2 tailSt = ChildPt(bd, bodySt, 15f, 17.5f, bodyRot);
            Vector2 neckSt = ChildPt(bd, bodySt, 92f, 15f, bodyRot);
            Vector2 hipFar = ChildPt(bd, bodySt, 23f, 35f, bodyRot);
            Vector2 hipNear = ChildPt(bd, bodySt, 15f, 37f, bodyRot);
            Vector2 shFar = ChildPt(bd, bodySt, 85f, 37f, bodyRot);
            Vector2 shNear = ChildPt(bd, bodySt, 75f, 39f, bodyRot);

            void PutDogHind(Vector2 hSt, bool isFar)
            {
                float th, sh;
                if (subPose == NemesisRigSubPose.DogSit && !walking)
                {
                    th = -76f; sh = 4f;
                }
                else if (subPose == NemesisRigSubPose.DogProne && !walking)
                {
                    th = 66f; sh = 80f;
                }
                else if (subPose == NemesisRigSubPose.DogPounce)
                {
                    th = 38f + (isFar ? 8f : -6f); sh = 54f;
                }
                else
                {
                    float sw = walking ? ((isFar ? 22f : -22f) * wSin) : 0f;
                    th = -8f + sw;
                    sh = th + 14f;
                }
                Vector2 kn = ChildPt("b_thigh", hSt, btPr.ScaledW * 0.50f, btPr.ScaledH * 0.78f, th);
                PutPin("b_thigh", hSt, th);
                PutPin("b_shin", kn, sh);
            }

            void PutDogFront(Vector2 sSt, bool isFar)
            {
                float ua, fa;
                if (subPose == NemesisRigSubPose.DogSit && !walking)
                {
                    ua = -8f; fa = 4f;
                }
                else if (subPose == NemesisRigSubPose.DogProne && !walking)
                {
                    ua = -66f; fa = -82f;
                }
                else if (subPose == NemesisRigSubPose.DogPounce)
                {
                    ua = -38f + (isFar ? -8f : 8f); fa = -58f;
                }
                else
                {
                    float sw = walking ? ((isFar ? -22f : 22f) * wSin) : 0f;
                    ua = 8f + sw;
                    fa = ua - 12f;
                }
                Vector2 el = ChildPt("f_uarm", sSt, fuPr.ScaledW * 0.50f, fuPr.ScaledH * 0.78f, ua);
                PutPin("f_uarm", sSt, ua);
                PutPin("f_farm", el, fa);
            }

            PutPin(tl, tailSt, tailRot);
            PutDogHind(hipFar, true);
            PutDogFront(shFar, true);
            PutPin(bd, bodySt, bodyRot);
            Vector2 jawSt = ChildPt(hd, neckSt, 28f, 29.5f, headRot);
            PutPin(jw, jawSt, jawRot);
            PutPin(hd, neckSt, headRot);
            PutDogHind(hipNear, false);
            PutDogFront(shNear, false);
        }

        private void PoseIronBehemoth(bool isBack, bool walking, float wSin, float walkPhase, bool specialFx, bool altState)
        {
            if (!_bundle.Parts.TryGetValue("uarm_big", out var uaPr) || !_bundle.Parts.TryGetValue("thigh_big", out var tbPr)) return;
            string tr = isBack ? "torso_back" : "torso_front";
            string hd = isBack ? "head_b" : "head_f";
            float torsoRot = specialFx ? 9f : (walking ? 2f * wSin : 0f);
            Vector2 pelvisSt = StageWpt(0f, 86f);

            Vector2 shFar = ChildPt(tr, pelvisSt, 134f, 74f, torsoRot);
            Vector2 shNear = ChildPt(tr, pelvisSt, 38f, 74f, torsoRot);

            void PutBossArm(Vector2 shSt, float uAng, float fBend, bool partFlipX, bool useBack)
            {
                string uk = (useBack && _bundle.Parts.ContainsKey("uarm_big_b")) ? "uarm_big_b" : "uarm_big";
                string fk = (useBack && _bundle.Parts.ContainsKey("farm_big_b")) ? "farm_big_b" : "farm_big";
                if (!_bundle.Parts.TryGetValue(uk, out var uBPr)) return;
                Vector2 el = ChildPt(uk, shSt, uBPr.ScaledW * 0.52f, uBPr.ScaledH * 0.80f, uAng, partFlipX);
                PutPin(uk, shSt, uAng, 1f, partFlipX);
                PutPin(fk, el, uAng + fBend, 1f, partFlipX);
            }

            void PutBossLeg(float hipDx, float hipDyUp, float phi, bool partFlipX, bool useBack)
            {
                string tk = (useBack && _bundle.Parts.ContainsKey("thigh_big_b")) ? "thigh_big_b" : "thigh_big";
                string sk = (useBack && _bundle.Parts.ContainsKey("shin_big_b")) ? "shin_big_b" : "shin_big";
                if (!_bundle.Parts.TryGetValue(tk, out var tBPr)) return;
                float s = walking ? Mathf.Sin(2f * Mathf.PI * phi) : 0f;
                float th;
                float sh;
                if (useBack)
                {
                    th = -10f * s;
                    sh = th;
                }
                else
                {
                    th = -6f - 18f * s;
                    float flex = 14f + (walking ? 14f * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * phi - 0.65f)) : 0f);
                    sh = th + flex;
                }
                Vector2 hSt = StageWpt(hipDx, hipDyUp);
                Vector2 kn = ChildPt(tk, hSt, tBPr.ScaledW * 0.52f, tBPr.ScaledH * 0.80f, th, partFlipX);
                PutPin(tk, hSt, th, 1f, partFlipX);
                PutPin(sk, kn, sh, 1f, partFlipX);
            }

            if (isBack)
            {
                Vector2 neckB = ChildPt(tr, pelvisSt, 86f, 38f, torsoRot);
                Vector2 coreSt = ChildPt(tr, pelvisSt, 86f, 102f, torsoRot);
                Vector2 hL = ChildPt(tr, pelvisSt, 50f, 128f, torsoRot);
                Vector2 hR = ChildPt(tr, pelvisSt, 122f, 128f, torsoRot);
                float coreScale = (altState || specialFx) ? 1.16f : 1.04f;
                float plateAng = (altState || specialFx) ? 28f : 10f;

                float uBackL = torsoRot + 16f + 14f * wSin;
                float uBackR = torsoRot - 16f - 14f * wSin;
                Vector2 shBackL = ChildPt(tr, pelvisSt, 16f, 56f, torsoRot);
                Vector2 shBackR = ChildPt(tr, pelvisSt, 156f, 56f, torsoRot);

                PutPin(hd, neckB, torsoRot * 0.7f);
                PutBossLeg(28f, 78f, (walkPhase + 0.5f) % 1f, true, true);
                PutBossLeg(-28f, 78f, walkPhase, false, true);
                PutBossArm(shBackR, uBackR, +16f, true, true);
                PutBossArm(shBackL, uBackL, -16f, false, true);
                PutPin(tr, pelvisSt, torsoRot);
                PutPin("bio_core", coreSt, torsoRot, coreScale);
                PutPin("rear_plate_l", hL, torsoRot - plateAng);
                PutPin("rear_plate_r", hR, torsoRot + plateAng);
            }
            else
            {
                float uFar = torsoRot - 14f - 16f * wSin;
                float uNear = torsoRot + 12f + 16f * wSin;

                PutBossArm(shFar, uFar, 20f, true, false);
                PutBossLeg(26f, 78f, (walkPhase + 0.5f) % 1f, false, false);
                PutBossLeg(-26f, 78f, walkPhase, false, false);

                Vector2 neckF = ChildPt(tr, pelvisSt, 98f, 74f, torsoRot);
                PutPin(tr, pelvisSt, torsoRot);
                PutPin(hd, neckF, torsoRot + (specialFx ? 10f : 0f));
                PutBossArm(shNear, uNear, -22f, false, false);
            }
        }
    }
}
